using System.Globalization;
using System.Text.Json;
using RabbitMQ.Client;

// send on rabbit mq
public class PaymentResultPublisher : BackgroundService
{
    private const string QueueName = "payment-results";
    private readonly AccountService accountService;
    private readonly ILogger<PaymentResultPublisher> logger;
    private readonly ConnectionFactory factory;

    public PaymentResultPublisher(AccountService accountService, ILogger<PaymentResultPublisher> logger)
    {
        this.accountService = accountService;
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
                List<PaymentResult> payments = accountService.GetPendingResults();
                if (payments.Count > 0)
                {
                    await PublishAsync(payments, stoppingToken);
                }
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Не удалось отправить результаты оплаты. Повторим отправку:(");
            }
        }
    }

    private async Task PublishAsync(List<PaymentResult> payments, CancellationToken stoppingToken)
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

        foreach (PaymentResult payment in payments)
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
            // mark result as sent
            accountService.MarkResultSent(payment.OrderId);
        }
    }
}
