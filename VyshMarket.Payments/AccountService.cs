using Microsoft.Data.Sqlite;

public class AccountService
{
    private readonly string ConnectionString = new SqliteConnectionStringBuilder
    {
        DataSource = Environment.GetEnvironmentVariable("SQLITE_PATH") ?? "payments.db"
    }.ToString();

    public AccountService()
    {
        using SqliteConnection connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS Accounts (
                UserId INTEGER PRIMARY KEY,
                Balance TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS PaymentResults (
                OrderId INTEGER PRIMARY KEY,
                Success INTEGER NOT NULL
            );

            CREATE TABLE IF NOT EXISTS SentPaymentResults (
                OrderId INTEGER PRIMARY KEY
            );
            """;
        command.ExecuteNonQuery();
    }

    public Account CreateAccount(int userId)
    {
        using SqliteConnection connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO Accounts (UserId, Balance)
            VALUES ($userId, $balance)
            ON CONFLICT(UserId) DO NOTHING;
            """;
        command.Parameters.AddWithValue("$userId", userId);
        command.Parameters.AddWithValue("$balance", 0m);
        command.ExecuteNonQuery();

        return ReadAccount(connection, userId)!;
    }

    public decimal? TopUp(int userId, decimal amount)
    {
        using SqliteConnection connection = new SqliteConnection(ConnectionString);
        connection.Open();

        // lock while reading and updating the balance
        using SqliteTransaction transaction = connection.BeginTransaction(deferred: false);
        Account? account = ReadAccount(connection, userId, transaction);
        if (account == null)
        {
            return null;
        }

        account.TopUp(amount);
        SaveBalance(connection, transaction, account);

        transaction.Commit();
        return account.Balance;
    }

    public bool PayOrder(int orderId, int userId, decimal amount)
    {
        using SqliteConnection connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using SqliteTransaction transaction = connection.BeginTransaction(deferred: false);

        // return the saved result for a repeated request
        using SqliteCommand findResult = connection.CreateCommand();
        findResult.Transaction = transaction;
        findResult.CommandText = "SELECT Success FROM PaymentResults WHERE OrderId = $orderId";
        findResult.Parameters.AddWithValue("$orderId", orderId);
        object? savedResult = findResult.ExecuteScalar();
        if (savedResult != null)
        {
            return Convert.ToBoolean(savedResult);
        }

        Account? account = ReadAccount(connection, userId, transaction);
        bool success = false;
        if (account != null && amount > 0m && account.TryDebit(amount))
        {
            SaveBalance(connection, transaction, account);
            success = true;
        }

        // save the result in the same transaction as the debit
        using SqliteCommand saveResult = connection.CreateCommand();
        saveResult.Transaction = transaction;
        saveResult.CommandText = "INSERT INTO PaymentResults (OrderId, Success) VALUES ($orderId, $success)";
        saveResult.Parameters.AddWithValue("$orderId", orderId);
        saveResult.Parameters.AddWithValue("$success", success);
        saveResult.ExecuteNonQuery();

        transaction.Commit();
        return success;
    }

    public List<PaymentResult> GetPendingResults()
    {
        using SqliteConnection connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        // read results RabbitMQ has not confirmed yet
        command.CommandText = """
            SELECT results.OrderId, results.Success
            FROM PaymentResults AS results
            LEFT JOIN SentPaymentResults AS sent ON sent.OrderId = results.OrderId
            WHERE sent.OrderId IS NULL
            ORDER BY results.OrderId
            LIMIT 50;
            """;

        List<PaymentResult> results = new List<PaymentResult>();
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            results.Add(new PaymentResult { OrderId = reader.GetInt32(0), Success = reader.GetBoolean(1) });
        }

        return results;
    }

    public void MarkResultSent(int orderId)
    {
        using SqliteConnection connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "INSERT INTO SentPaymentResults (OrderId) VALUES ($orderId) ON CONFLICT(OrderId) DO NOTHING";
        command.Parameters.AddWithValue("$orderId", orderId);
        command.ExecuteNonQuery();
    }

    private static void SaveBalance(SqliteConnection connection, SqliteTransaction transaction, Account account)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "UPDATE Accounts SET Balance = $balance WHERE UserId = $userId";
        command.Parameters.AddWithValue("$balance", account.Balance);
        command.Parameters.AddWithValue("$userId", account.UserId);
        command.ExecuteNonQuery();
    }

    public Account? GetAccount(int userId)
    {
        using SqliteConnection connection = new SqliteConnection(ConnectionString);
        connection.Open();
        return ReadAccount(connection, userId);
    }

    private static Account? ReadAccount(SqliteConnection connection, int userId, SqliteTransaction? transaction = null)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT Balance FROM Accounts WHERE UserId = $userId";
        command.Parameters.AddWithValue("$userId", userId);

        using SqliteDataReader reader = command.ExecuteReader();
        if (reader.Read())
        {
            return new Account(userId, reader.GetDecimal(0));
        }

        return null;
    }
}
