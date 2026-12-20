using Microsoft.Data.Sqlite;

public class OrderService
{
    private readonly string ConnectionString = new SqliteConnectionStringBuilder
    {
        DataSource = Environment.GetEnvironmentVariable("SQLITE_PATH") ?? "orders.db"
    }.ToString();

    public OrderService()
    {
        using SqliteConnection connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        using SqliteTransaction transaction = connection.BeginTransaction(deferred: false);
        command.Transaction = transaction;
        // to write:
        // 1. customer order in order
        // 2. peayment request in outbox
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS Orders (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                UserId INTEGER NOT NULL,
                Amount TEXT NOT NULL,
                Status INTEGER NOT NULL,
                Description TEXT NOT NULL DEFAULT ''
            );

            CREATE TABLE IF NOT EXISTS OrderOutbox (
                OrderId INTEGER PRIMARY KEY,
                UserId INTEGER NOT NULL,
                Amount TEXT NOT NULL
            );
            """;
        command.ExecuteNonQuery();

        command.CommandText = "SELECT COUNT(*) FROM pragma_table_info('Orders') WHERE name = 'Description'";
        if (Convert.ToInt32(command.ExecuteScalar()) == 0)
        {
            command.CommandText = "ALTER TABLE Orders ADD COLUMN Description TEXT NOT NULL DEFAULT ''";
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public CustomerOrder CreateOrder(int userId, decimal amount, string description = "")
    {
        if (amount <= 0m)
        {
            throw new ArgumentOutOfRangeException(nameof(amount), "Сумма заказа должна быть больше нуля:(");
        }

        CustomerOrderStatus status = CustomerOrderStatus.WaitingPayment;
        using SqliteConnection connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using SqliteTransaction transaction = connection.BeginTransaction();
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO Orders (UserId, Amount, Status, Description)
            VALUES ($userId, $amount, $status, $description)
            RETURNING Id;
            """;
        command.Parameters.AddWithValue("$userId", userId);
        command.Parameters.AddWithValue("$amount", amount);
        command.Parameters.AddWithValue("$status", (int)status);

        command.Parameters.AddWithValue("$description", description);

        int id = Convert.ToInt32(command.ExecuteScalar());

        using SqliteCommand outboxCommand = connection.CreateCommand();
        outboxCommand.Transaction = transaction;
        outboxCommand.CommandText = """
            INSERT INTO OrderOutbox (OrderId, UserId, Amount)
            VALUES ($orderId, $userId, $amount);
            """;
        outboxCommand.Parameters.AddWithValue("$orderId", id);
        outboxCommand.Parameters.AddWithValue("$userId", userId);
        outboxCommand.Parameters.AddWithValue("$amount", amount);
        outboxCommand.ExecuteNonQuery();

        transaction.Commit();
        return new CustomerOrder(id, userId, amount, status, description);
    }

    // all order by 1 client
    public List<CustomerOrder> GetAllCustomerOrders(int userId)
    {
        using SqliteConnection connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT Id, UserId, Amount, Status, Description FROM Orders WHERE UserId = $userId ORDER BY Id";
        command.Parameters.AddWithValue("$userId", userId);

        List<CustomerOrder> orders = new List<CustomerOrder>();
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            orders.Add(ReadOrder(reader));
        }
        return orders;
    }

    // get 1 order
    public CustomerOrder? GetCustomerOrder(int userId, int orderId)
    {
        using SqliteConnection connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT Id, UserId, Amount, Status, Description FROM Orders WHERE UserId = $userId AND Id = $orderId";
        command.Parameters.AddWithValue("$userId", userId);
        command.Parameters.AddWithValue("$orderId", orderId);

        using SqliteDataReader reader = command.ExecuteReader();
        if (reader.Read())
        {
            return ReadOrder(reader);
        }
        return null;
    }

    public List<PaymentRequest> GetPendingPayments()
    {
        using SqliteConnection connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT OrderId, UserId, Amount FROM OrderOutbox ORDER BY OrderId LIMIT 50";

        List<PaymentRequest> payments = new List<PaymentRequest>();
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            payments.Add(new PaymentRequest(reader.GetInt32(0), reader.GetInt32(1), reader.GetDecimal(2)));
        }

        return payments;
    }

    public void RemovePendingPayment(int orderId)
    {
        using SqliteConnection connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "DELETE FROM OrderOutbox WHERE OrderId = $orderId";
        command.Parameters.AddWithValue("$orderId", orderId);
        command.ExecuteNonQuery();
    }

    public void ApplyPaymentResult(int orderId, bool success)
    {
        CustomerOrderStatus status = success ? CustomerOrderStatus.Paid : CustomerOrderStatus.PaymentFailed;
        using SqliteConnection connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            UPDATE Orders SET Status = $status
            WHERE Id = $orderId AND Status = $waiting;
            """;
        command.Parameters.AddWithValue("$status", (int)status);
        command.Parameters.AddWithValue("$orderId", orderId);
        command.Parameters.AddWithValue("$waiting", (int)CustomerOrderStatus.WaitingPayment);
        command.ExecuteNonQuery();
    }

    private static CustomerOrder ReadOrder(SqliteDataReader reader)
    {
        return new CustomerOrder(reader.GetInt32(0), reader.GetInt32(1), reader.GetDecimal(2),
            (CustomerOrderStatus)reader.GetInt32(3), reader.GetString(4));
    }
}
