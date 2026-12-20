public class PaymentRequest
{
    public int OrderId { get; }
    public int UserId { get; }
    public decimal Amount { get; }

    public PaymentRequest(int orderId, int userId, decimal amount)
    {
        OrderId = orderId;
        UserId = userId;
        Amount = amount;
    }
}
