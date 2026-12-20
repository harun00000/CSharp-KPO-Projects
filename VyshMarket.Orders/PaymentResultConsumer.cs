using System.Text.Json;
using RabbitMQ.Client;

public class PaymentResultConsumer : BackgroundService
{
    private const string QueueName = "payment-results";
    private readonly OrderService orderService;
    private readonly ILogger<PaymentResultConsumer> logger;
    private readonly ConnectionFactory factory;

    public PaymentResultConsumer(OrderService orderService, ILogger<PaymentResultConsumer> logger)
    {
        this.orderService = orderService;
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
                logger.LogWarning(exception, "Не удалось обработать очередь результатов оплаты. Повторим попытку:(");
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
                await Task.Delay(TimeSpan.FromSeconds(1), token);
                continue;
            }

            PaymentResult? payment;
            try
            {
                payment = JsonSerializer.Deserialize<PaymentResult>(message.Body.Span, JsonSerializerOptions.Web);
            }
            catch (JsonException)
            {
                payment = null;
            }

            if (payment == null || payment.OrderId <= 0 || payment.Success == null)
            {
                logger.LogWarning("Получен некорректный результат оплаты:(");
                await channel.BasicRejectAsync(message.DeliveryTag, requeue: false, cancellationToken: token);
                continue;
            }

            // confirm after updating the order
            orderService.ApplyPaymentResult(payment.OrderId, payment.Success.Value);
            await channel.BasicAckAsync(message.DeliveryTag, multiple: false, cancellationToken: token);
        }
    }
}
