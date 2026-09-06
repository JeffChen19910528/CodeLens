using Pia.Core.Models;
using Xunit;

namespace Pia.Analyzers.Sql.Tests;

/// <summary>Covers Phase 3 spec §16 embedded-C#-SQL tests 11-18 and safety test 21.</summary>
public class EmbeddedSqlTests
{
    [Fact]
    public void SqlCommand_CommandText_IsDetected()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("OrderRepository.cs", """
            namespace Sample;
            public class OrderRepository
            {
                public void Load(System.Data.SqlClient.SqlConnection connection)
                {
                    var command = new System.Data.SqlClient.SqlCommand();
                    command.CommandText = "SELECT OrderId FROM dbo.Orders";
                }
            }
            """);

        var result = fx.AnalyzeCSharpFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Select, stmt.Operation);
        Assert.Contains(stmt.Tables, t => t.Table == "dbo.Orders");
    }

    [Fact]
    public void SqlCommand_ConstructorArgument_IsDetected()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("OrderRepository.cs", """
            using System.Data.SqlClient;
            namespace Sample;
            public class OrderRepository
            {
                public void Load()
                {
                    var command = new SqlCommand("DELETE FROM dbo.Orders WHERE OrderId = 1");
                }
            }
            """);

        var result = fx.AnalyzeCSharpFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Delete, stmt.Operation);
        Assert.Contains(stmt.Tables, t => t.Table == "dbo.Orders" && t.AccessKind == TableAccessKind.Write);
    }

    [Fact]
    public void ExecuteSqlRaw_IsDetected()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("OrderRepository.cs", """
            namespace Sample;
            public class OrderRepository
            {
                public void Purge(dynamic database)
                {
                    database.ExecuteSqlRaw("DELETE FROM dbo.Orders WHERE Status = 'Cancelled'");
                }
            }
            """);

        var result = fx.AnalyzeCSharpFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Delete, stmt.Operation);
        Assert.Contains(stmt.Tables, t => t.Table == "dbo.Orders");
    }

    [Fact]
    public void DapperStyleQuery_IsDetected()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("OrderRepository.cs", """
            namespace Sample;
            public class OrderRepository
            {
                public void GetAll(dynamic connection)
                {
                    connection.Query("SELECT OrderId, Status FROM dbo.Orders");
                }
            }
            """);

        var result = fx.AnalyzeCSharpFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Select, stmt.Operation);
        Assert.Contains("OrderId", stmt.SelectedColumns);
    }

    [Fact]
    public void PlainInlineSqlStringLiteral_IsDetected()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("OrderRepository.cs", """
            namespace Sample;
            public class OrderRepository
            {
                public string BuildQuery()
                {
                    return "SELECT OrderId FROM dbo.Orders";
                }
            }
            """);

        var result = fx.AnalyzeCSharpFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Select, stmt.Operation);
        Assert.Contains(stmt.Tables, t => t.Table == "dbo.Orders");
    }

    [Fact]
    public void VerbatimSqlString_IsDetected()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("OrderRepository.cs", "namespace Sample;\n" +
            "public class OrderRepository\n" +
            "{\n" +
            "    public string BuildQuery()\n" +
            "    {\n" +
            "        return @\"SELECT OrderId\nFROM dbo.Orders\";\n" +
            "    }\n" +
            "}\n");

        var result = fx.AnalyzeCSharpFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Select, stmt.Operation);
        Assert.Contains(stmt.Tables, t => t.Table == "dbo.Orders");
    }

    [Fact]
    public void RawStringLiteralSql_IsDetected()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("OrderRepository.cs", "namespace Sample;\n" +
            "public class OrderRepository\n" +
            "{\n" +
            "    public string BuildQuery()\n" +
            "    {\n" +
            "        return \"\"\"\n" +
            "            SELECT OrderId FROM dbo.Orders\n" +
            "            \"\"\";\n" +
            "    }\n" +
            "}\n");

        var result = fx.AnalyzeCSharpFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Select, stmt.Operation);
        Assert.Contains(stmt.Tables, t => t.Table == "dbo.Orders");
    }

    [Fact]
    public void InterpolatedSql_WithValueHole_ParsesAsNonDynamic()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("OrderRepository.cs", """
            namespace Sample;
            public class OrderRepository
            {
                public string BuildQuery(int orderId)
                {
                    return $"SELECT OrderId FROM dbo.Orders WHERE OrderId = {orderId}";
                }
            }
            """);

        var result = fx.AnalyzeCSharpFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Select, stmt.Operation);
        Assert.False(stmt.IsDynamic);
        Assert.Contains(stmt.Tables, t => t.Table == "dbo.Orders");
        Assert.Equal(Confidence.Medium, stmt.Confidence);
    }

    [Fact]
    public void DynamicSql_ConcatenatedTableName_DoesNotInventTableName()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("OrderRepository.cs", """
            namespace Sample;
            public class OrderRepository
            {
                public string BuildQuery(string tableName)
                {
                    return "SELECT * FROM " + tableName;
                }
            }
            """);

        var result = fx.AnalyzeCSharpFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Select, stmt.Operation);
        Assert.True(stmt.IsDynamic);
        Assert.Equal(Confidence.Low, stmt.Confidence);
        // Must not invent a table name from thin air.
        Assert.All(stmt.Tables, t => Assert.Null(t.Table));
    }

    [Fact]
    public void EmbeddedSql_IsAssociatedWithItsContainingMethod()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("OrderRepository.cs", """
            namespace Sample;
            public class OrderRepository
            {
                public string GetActiveOrders()
                {
                    return "SELECT OrderId FROM dbo.Orders WHERE Status = 'Active'";
                }
            }
            """);

        var result = fx.AnalyzeCSharpFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal("Sample.OrderRepository.GetActiveOrders()", stmt.CallerMethodId);
    }

    [Fact]
    public void EmbeddedSql_OutsideAnyMethod_HasNullCaller_NotFabricated()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("Constants.cs", """
            namespace Sample;
            public class Constants
            {
                public const string OrdersQuery = "SELECT OrderId FROM dbo.Orders";
            }
            """);

        var result = fx.AnalyzeCSharpFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Null(stmt.CallerMethodId);
    }

    [Fact]
    public void EfCoreDbSetAccess_IsRecordedAsOrmAccess()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("AppDbContext.cs", """
            namespace Sample;
            public class Order { }
            public class AppDbContext
            {
                public System.Collections.Generic.List<Order> Handler => null!;
                public DbSet<Order> Orders { get; set; }
            }
            public class OrderRepository
            {
                public void Remove(AppDbContext context, Order order)
                {
                    context.Orders.Remove(order);
                }
            }
            """);

        var result = fx.AnalyzeCSharpFiles(path);

        var access = Assert.Single(result.OrmAccesses);
        Assert.Equal("Orders", access.Table);
        Assert.Equal(TableAccessKind.Write, access.AccessKind);
        Assert.Equal("EFCore.DbSet", access.SourceKind);
    }

    // ---- Phase 8-8 real-world-validation finding: bare SQL-keyword strings are not statements ----

    [Fact]
    public void BareKeywordStringLiteral_IsNotDetectedAsASqlStatement()
    {
        // Discovered by analyzing this very repository's own src/Pia.Analyzers.Sql/EmbeddedSqlScanner.cs,
        // whose own SqlKeywords lookup array is a string[] of bare keyword names — none of which are
        // themselves executable SQL statements. Every real SQL statement has at least one token
        // after its leading keyword; a bare "SELECT"/"INSERT"/etc. with nothing else is a
        // false-positive this analyzer must not report.
        using var fx = new SqlFixture();
        var path = fx.WriteFile("KeywordTable.cs", """
            namespace Sample;
            public class KeywordTable
            {
                private static readonly string[] Keywords = { "SELECT", "INSERT", "UPDATE", "DELETE", "MERGE", "EXEC", "EXECUTE", "WITH" };
            }
            """);

        var result = fx.AnalyzeCSharpFiles(path);

        Assert.Empty(result.Statements);
    }

    [Fact]
    public void KeywordFollowedByRealContent_IsStillDetected_RegressionGuard()
    {
        // The bare-keyword fix must not affect genuine minimal statements, which always have
        // something after the leading keyword.
        using var fx = new SqlFixture();
        var path = fx.WriteFile("OrderRepository.cs", """
            using System.Data.SqlClient;
            namespace Sample;
            public class OrderRepository
            {
                public void Load()
                {
                    var command = new SqlCommand("SELECT 1");
                }
            }
            """);

        var result = fx.AnalyzeCSharpFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Select, stmt.Operation);
    }
}
