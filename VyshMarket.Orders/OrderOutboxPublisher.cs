using System.Globalization;
using System.Text.Json;
using RabbitMQ.Client;

// send on rabbit mq
public class OrderOutboxPublisher : BackgroundService
{
    private const string QueueName = "payment-requests";
    private readonly OrderService orderService;
    private readonly ILogger<OrderOutboxPublisher> logger;
    private readonly ConnectionFactory factory;

    public OrderOutboxPublisher(OrderService orderService, ILogger<OrderOutboxPublisher> logger)
    {
        this.orderService = orderService;
        this.logger = logger;
        string url = Environment.GetEnvironmentVariable("RABBITMQ_URL") ?? "amqp://guest:guest@localhost:5672/";
        factory = new ConnectionFactory { Uri = new Uri(url), AutomaticRecoveryEnabled = false };
    }


    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // check outbox every 2 seconds
        using PeriodicTimer timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                List<PaymentRequest> payments = orderService.GetPendingPayments();
                if (payments.Count > 0)
                {
                    await PublishAsync(payments, stoppingToken);
                }
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Не удалось отправить запросы на оплату. Повторим отправку:(");
            }
        }
    }

    private async Task PublishAsync(List<PaymentRequest> payments, CancellationToken stoppingToken)
    {
        // timeout for the whole batch
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        CancellationToken token = timeout.Token;

        await using IConnection connection = await factory.CreateConnectionAsync(token);
        CreateChannelOptions options = new CreateChannelOptions(
            publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true);

        await using IChannel channel = await connection.CreateChannelAsync(options, token);

        await channel.QueueDeclareAsync(QueueName, durable: true, exclusive: false,
            autoDelete: false, cancellationToken: token);

        foreach (PaymentRequest payment in payments)
        {
            BasicProperties properties = new BasicProperties
            {
                Persistent = true,
                ContentType = "application/json",
                MessageId = payment.OrderId.ToString(CultureInfo.InvariantCulture)
            };
            byte[] body = JsonSerializer.SerializeToUtf8Bytes(payment, JsonSerializerOptions.Web);

            // wait for RabbitMQ ok
            await channel.BasicPublishAsync("", QueueName, mandatory: true,
                basicProperties: properties, body: body, cancellationToken: token);
            // remove from outbox
            orderService.RemovePendingPayment(payment.OrderId);
        }
    }
}
