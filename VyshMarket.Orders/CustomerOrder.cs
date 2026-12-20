public class CustomerOrder
{
    public int Id { get; }
    public int UserId { get; }
    public decimal Amount { get; }
    public string Description { get; }
    public CustomerOrderStatus Status { get; private set; }

    public CustomerOrder(int id, int userId, decimal amount)
        : this(id, userId, amount, CustomerOrderStatus.WaitingPayment)
    {
    }

    public CustomerOrder(int id, int userId, decimal amount, CustomerOrderStatus status, string description = "")
    {
        if (amount <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Сумма заказа должна быть больше нуля:(");
        }

        Id = id;
        UserId = userId;
        Amount = amount;
        Description = description;
        Status = status;
    }
}
