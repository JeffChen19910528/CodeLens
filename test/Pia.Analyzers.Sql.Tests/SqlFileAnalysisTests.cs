using Pia.Core.Models;
using Xunit;

namespace Pia.Analyzers.Sql.Tests;

/// <summary>Covers Phase 3 spec §16 SQL-file tests 1-10, plus evidence (19-20) and FK-confirmation (22-23).</summary>
public class SqlFileAnalysisTests
{
    [Fact]
    public void Select_IsDetected_AsRead()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("Orders.sql", "SELECT OrderId, Status FROM dbo.Orders WHERE CustomerId = 1;");

        var result = fx.AnalyzeSqlFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Select, stmt.Operation);
        Assert.Contains(stmt.Tables, t => t.Table == "dbo.Orders" && t.AccessKind == TableAccessKind.Read);
        Assert.Contains("OrderId", stmt.SelectedColumns);
        Assert.Contains("Status", stmt.SelectedColumns);
        Assert.Contains(stmt.WhereColumns, c => c.Column == "CustomerId");
    }

    [Fact]
    public void Insert_IsDetected_AsWrite()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("Orders.sql", "INSERT INTO dbo.Orders (CustomerId, Status) VALUES (1, 'New');");

        var result = fx.AnalyzeSqlFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Insert, stmt.Operation);
        Assert.Contains(stmt.Tables, t => t.Table == "dbo.Orders" && t.AccessKind == TableAccessKind.Write);
        Assert.Equal(["CustomerId", "Status"], stmt.InsertedColumns);
    }

    [Fact]
    public void Update_IsDetected_AsWrite()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("Orders.sql", "UPDATE dbo.Orders SET Status = 'Done' WHERE OrderId = 1;");

        var result = fx.AnalyzeSqlFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Update, stmt.Operation);
        Assert.Contains(stmt.Tables, t => t.Table == "dbo.Orders" && t.AccessKind == TableAccessKind.Write);
        Assert.Contains("Status", stmt.UpdatedColumns);
        Assert.Contains(stmt.WhereColumns, c => c.Column == "OrderId");
    }

    [Fact]
    public void Delete_IsDetected_AsWrite()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("Orders.sql", "DELETE FROM dbo.Orders WHERE OrderId = 1;");

        var result = fx.AnalyzeSqlFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Delete, stmt.Operation);
        Assert.Contains(stmt.Tables, t => t.Table == "dbo.Orders" && t.AccessKind == TableAccessKind.Write);
    }

    [Fact]
    public void Merge_IsDetected_WithTargetAsWrite()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("Orders.sql", """
            MERGE INTO dbo.Orders AS target
            USING dbo.StagedOrders AS source
            ON target.OrderId = source.OrderId
            WHEN MATCHED THEN UPDATE SET Status = source.Status
            WHEN NOT MATCHED THEN INSERT (OrderId, Status) VALUES (source.OrderId, source.Status);
            """);

        var result = fx.AnalyzeSqlFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Merge, stmt.Operation);
        Assert.Contains(stmt.Tables, t => t.Table == "dbo.Orders" && t.AccessKind == TableAccessKind.Write);
        Assert.Contains(stmt.Tables, t => t.Table == "dbo.StagedOrders" && t.AccessKind == TableAccessKind.Read);
    }

    [Fact]
    public void SelectSubqueryAndCte_AreNotMisclassifiedAsWrites()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("Orders.sql", """
            WITH RecentOrders AS (
                SELECT OrderId, CustomerId FROM dbo.Orders WHERE CreatedAt > '2024-01-01'
            )
            SELECT * FROM RecentOrders WHERE CustomerId IN (SELECT CustomerId FROM dbo.Customers);
            """);

        var result = fx.AnalyzeSqlFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Select, stmt.Operation);
        Assert.All(stmt.Tables, t => Assert.Equal(TableAccessKind.Read, t.AccessKind));
        // "RecentOrders" is the CTE alias, not a physical table, and must not appear as a table fact.
        Assert.DoesNotContain(stmt.Tables, t => t.Table == "RecentOrders");
        Assert.Contains(stmt.Tables, t => t.Table == "dbo.Orders");
    }

    [Fact]
    public void StoredProcedure_IsDetected_WithParametersAndBodyWrites()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("CreateOrder.sql", """
            CREATE PROCEDURE dbo.CreateOrder
                @CustomerId INT,
                @Status VARCHAR(20)
            AS
            BEGIN
                INSERT INTO dbo.Orders (CustomerId, Status) VALUES (@CustomerId, @Status);
            END
            """);

        var result = fx.AnalyzeSqlFiles(path);

        var proc = Assert.Single(result.DatabaseObjects);
        Assert.Equal("dbo.CreateOrder", proc.Id);
        Assert.Equal(DatabaseObjectKind.StoredProcedure, proc.Kind);
        Assert.Equal(["CustomerId", "Status"], proc.Parameters);

        var bodyStatement = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Insert, bodyStatement.Operation);
        Assert.Contains(bodyStatement.Tables, t => t.Table == "dbo.Orders" && t.AccessKind == TableAccessKind.Write);
    }

    [Fact]
    public void CreateTable_ExtractsColumnsAndPrimaryKey()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("Orders.sql", """
            CREATE TABLE dbo.Orders
            (
                OrderId INT PRIMARY KEY,
                CustomerId INT,
                Status VARCHAR(20)
            );
            """);

        var result = fx.AnalyzeSqlFiles(path);

        var table = Assert.Single(result.DatabaseObjects);
        Assert.Equal("dbo.Orders", table.Id);
        Assert.Equal("Orders", table.Name);
        Assert.Equal("dbo", table.Schema);
        Assert.Equal(DatabaseObjectKind.Table, table.Kind);
        Assert.Equal(["OrderId", "CustomerId", "Status"], table.Columns);
        Assert.Equal(["OrderId"], table.PrimaryKeyColumns);
        Assert.Equal(Confidence.High, table.Confidence);
    }

    [Fact]
    public void CreateView_IsDetected()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("ActiveOrders.sql", "CREATE VIEW dbo.ActiveOrders AS SELECT OrderId FROM dbo.Orders WHERE Status = 'Active';");

        var result = fx.AnalyzeSqlFiles(path);

        var view = Assert.Single(result.DatabaseObjects);
        Assert.Equal("dbo.ActiveOrders", view.Id);
        Assert.Equal(DatabaseObjectKind.View, view.Kind);
    }

    [Fact]
    public void ForeignKey_IsReportedAsConfirmedRelationship()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("Orders.sql", """
            CREATE TABLE dbo.Orders
            (
                OrderId INT PRIMARY KEY,
                CustomerId INT,
                FOREIGN KEY (CustomerId) REFERENCES dbo.Customers(CustomerId)
            );
            """);

        var result = fx.AnalyzeSqlFiles(path);

        var relationship = Assert.Single(result.Relationships);
        Assert.Equal("dbo.Orders", relationship.FromTable);
        Assert.Equal("CustomerId", relationship.FromColumn);
        Assert.Equal("dbo.Customers", relationship.ToTable);
        Assert.Equal("CustomerId", relationship.ToColumn);
        Assert.Equal(Confidence.High, relationship.Confidence);
    }

    [Fact]
    public void NoExplicitForeignKey_ProducesNoRelationship_EvenWithMatchingColumnNames()
    {
        using var fx = new SqlFixture();
        // CustomerId appears on both tables, but with no declared FK — must not be inferred.
        var path = fx.WriteFile("Schema.sql", """
            CREATE TABLE dbo.Customers (CustomerId INT PRIMARY KEY, Name VARCHAR(100));
            CREATE TABLE dbo.Orders (OrderId INT PRIMARY KEY, CustomerId INT);
            """);

        var result = fx.AnalyzeSqlFiles(path);

        Assert.Empty(result.Relationships);
        Assert.Equal(2, result.DatabaseObjects.Count);
    }

    [Fact]
    public void SchemaQualifiedName_IsPreserved_NotCollapsedToBareName()
    {
        using var fx = new SqlFixture();
        var path = fx.WriteFile("Orders.sql", "CREATE TABLE dbo.Orders (OrderId INT);");

        var result = fx.AnalyzeSqlFiles(path);

        var table = Assert.Single(result.DatabaseObjects);
        Assert.Equal("dbo.Orders", table.Id);
        Assert.NotEqual("Orders", table.Id);
    }

    [Fact]
    public void MultipleBatchesInOneFile_SeparatedByGo_AreAllAnalyzed()
    {
        using var fx = new SqlFixture();
        // CREATE PROCEDURE/VIEW/FUNCTION/TRIGGER must be the only statement in their batch in
        // real T-SQL — GO is how a single .sql script expresses that boundary.
        var path = fx.WriteFile("Schema.sql", """
            CREATE TABLE dbo.Orders (OrderId INT PRIMARY KEY, CustomerId INT);
            GO

            CREATE PROCEDURE dbo.CreateOrder
                @CustomerId INT
            AS
            BEGIN
                INSERT INTO dbo.Orders (CustomerId) VALUES (@CustomerId);
            END
            GO
            """);

        var result = fx.AnalyzeSqlFiles(path);

        Assert.Contains(result.DatabaseObjects, o => o.Id == "dbo.Orders" && o.Kind == DatabaseObjectKind.Table);
        Assert.Contains(result.DatabaseObjects, o => o.Id == "dbo.CreateOrder" && o.Kind == DatabaseObjectKind.StoredProcedure);

        var bodyStatement = Assert.Single(result.Statements);
        Assert.Equal(SqlOperationKind.Insert, bodyStatement.Operation);
        Assert.Contains(bodyStatement.Tables, t => t.Table == "dbo.Orders" && t.AccessKind == TableAccessKind.Write);
    }

    [Fact]
    public void MultipleSqlFiles_AreAllAnalyzed()
    {
        using var fx = new SqlFixture();
        var ordersPath = fx.WriteFile("Orders.sql", "CREATE TABLE dbo.Orders (OrderId INT PRIMARY KEY);");
        var customersPath = fx.WriteFile("Customers.sql", "CREATE TABLE dbo.Customers (CustomerId INT PRIMARY KEY);");

        var result = fx.AnalyzeSqlFiles(ordersPath, customersPath);

        Assert.Equal(2, result.DatabaseObjects.Count);
        Assert.Contains(result.DatabaseObjects, o => o.Id == "dbo.Orders" && o.Evidence.FilePath == "Orders.sql");
        Assert.Contains(result.DatabaseObjects, o => o.Id == "dbo.Customers" && o.Evidence.FilePath == "Customers.sql");
    }

    [Fact]
    public void Evidence_PointsAtTheSqlFile_WithCorrectLineRange()
    {
        using var fx = new SqlFixture();
        const string sql = """
            SELECT OrderId
            FROM dbo.Orders
            WHERE Status = 'Active';
            """;
        var path = fx.WriteFile("Orders.sql", sql);

        var result = fx.AnalyzeSqlFiles(path);

        var stmt = Assert.Single(result.Statements);
        Assert.Equal("Orders.sql", stmt.Evidence.FilePath);
        Assert.Equal(1, stmt.Evidence.StartLine);
        Assert.Equal(3, stmt.Evidence.EndLine);
    }
}
