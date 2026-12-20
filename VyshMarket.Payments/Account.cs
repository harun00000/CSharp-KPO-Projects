public class Account
{
    public int UserId { get; }
    public decimal Balance { get; private set; }

    public Account(int userId) : this(userId, 0m)
    {
    }

    public Account(int userId, decimal balance)
    {
        UserId = userId;
        Balance = balance;
    }

    public void TopUp(decimal amount)
    {
        if (amount <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Сумма пополнения должна быть больше нуля:(");
        }

        Balance += amount;
    }

    public bool TryDebit(decimal amount)
    {
        if (amount <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Сумма списания должна быть больше нуля:(");
        }

        if (Balance < amount)
        {
            return false;
        }

        Balance -= amount;
        return true;
    }
}
