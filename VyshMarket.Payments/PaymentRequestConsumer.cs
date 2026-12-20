using System.Text.Json;
using RabbitMQ.Client;

public class PaymentRequestConsumer : BackgroundService
{
    private const string QueueName = "payment-requests";
    private readonly AccountService accountService;
    private readonly ILogger<PaymentRequestConsumer> logger;
    private readonly ConnectionFactory factory;

    public PaymentRequestConsumer(AccountService accountService, ILogger<PaymentRequestConsumer> logger)
    {
        this.accountService = accountService;
        this.logger = logger;
        string url = Environment.GetEnvironmentVariable("RABBITMQ_URL") ?? "amqp://guest:guest@localhost:5672/";
        factory = new ConnectionFactory { Uri = new Uri(url), AutomaticRecoveryEnabled = false };
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ReceiveAsync(stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(exception, "Не удалось обработать очередь оплаты. Повторим попытку:(");
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
            }
        }
    }

    private async Task ReceiveAsync(CancellationToken token)
    {
        await using IConnection connection = await factory.CreateConnectionAsync(token);
        await using IChannel channel = await connection.CreateChannelAsync(cancellationToken: token);
        await channel.QueueDeclareAsync(QueueName, durable: true, exclusive: false,
            autoDelete: false, cancellationToken: token);

        while (!token.IsCancellationRequested)
        {
            BasicGetResult? message = await channel.BasicGetAsync(QueueName, autoAck: false, cancellationToken: token);
            if (message == null)
            {
                // wait a bit before checking an empty queue again
                await Task.Delay(TimeSpan.FromSeconds(1), token);
                continue;
            }

            PaymentRequest? payment;
            try
            {
                payment = JsonSerializer.Deserialize<PaymentRequest>(message.Body.Span, JsonSerializerOptions.Web);
            }
            catch (JsonException)
            {
                payment = null;
            }

            if (payment == null || payment.OrderId <= 0)
            {
                logger.LogWarning("Получен некорректный запрос на оплату:(");
                // skip bad messages so they do not come back
                await channel.BasicRejectAsync(message.DeliveryTag, requeue: false, cancellationToken: token);
                continue;
            }

            // confirm only after the result is saved
            accountService.PayOrder(payment.OrderId, payment.UserId, payment.Amount);
            await channel.BasicAckAsync(message.DeliveryTag, multiple: false, cancellationToken: token);
        }
    }
}
