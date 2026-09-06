using System.Data.SqlClient;

namespace OrderSystem;

public interface IOrderRepository
{
    void Insert(int customerId, string status);
    string BuildActiveOrdersQuery(int customerId);
}

public class OrderRepository : IOrderRepository
{
    public void Insert(int customerId, string status)
    {
        var command = new SqlCommand();
        command.CommandText = "INSERT INTO dbo.Orders (CustomerId, Status) VALUES (@CustomerId, @Status)";
    }

    public string BuildActiveOrdersQuery(int customerId)
    {
        return $"SELECT OrderId, Status FROM dbo.Orders WHERE CustomerId = {customerId} AND Status = 'Active'";
    }

    public string BuildDynamicReport(string tableName)
    {
        return "SELECT COUNT(*) FROM " + tableName;
    }
}
