using Pia.Core.Models;
using Xunit;
using static Pia.Analysis.Knowledge.Tests.KnowledgeTestHelpers;

namespace Pia.Analysis.Knowledge.Tests;

/// <summary>Covers Phase 5 spec §17 items 9-14: the required edge kinds.</summary>
public class EdgeCreationTests
{
    private static KnowledgeGraph Build(CodeAnalysisResult? code = null, SqlAnalysisResult? sql = null)
    {
        code ??= CodeResult();
        sql ??= SqlResult();
        var graphResult = Graph.GraphBuilder.Build(code, sql);
        return KnowledgeGraphBuilder.Build(Overview(), code, sql, graphResult);
    }

    [Fact]
    public void ClassDependsOnEdge_IsMaterializedFromPhase4()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.OrderService"), TypeDecl("Sample.IOrderRepository", TypeKind.Interface)],
            methods: [MethodDecl("Sample.OrderService.OrderService(Sample.IOrderRepository)", "Sample.OrderService",
                parameters: [new ParameterInfo("repo", "Sample.IOrderRepository")], isConstructor: true)]);

        var graph = Build(code: code);

        Assert.Contains(graph.Edges, e =>
            e.SourceId == "Sample.OrderService" && e.TargetId == "Sample.IOrderRepository" && e.Kind == KnowledgeEdgeKind.DependsOn);
    }

    [Fact]
    public void MethodCallsEdge_IsMaterializedFromPhase4()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.A"), TypeDecl("Sample.B")],
            methods: [MethodDecl("Sample.A.Foo()", "Sample.A"), MethodDecl("Sample.B.Bar()", "Sample.B")],
            invocations: [Invocation("Sample.A.Foo()", "Sample.B.Bar()", "Bar", InvocationKind.InstanceMethod)]);

        var graph = Build(code: code);

        Assert.Contains(graph.Edges, e =>
            e.SourceId == "Sample.A.Foo()" && e.TargetId == "Sample.B.Bar()" && e.Kind == KnowledgeEdgeKind.Calls);
    }

    [Fact]
    public void MethodExecutesSqlEdge_IsMaterialized()
    {
        var code = CodeResult(types: [TypeDecl("Sample.Repo")], methods: [MethodDecl("Sample.Repo.Insert()", "Sample.Repo")]);
        var sql = SqlResult(statements: [Sql("SQL-1", SqlOperationKind.Insert, callerMethodId: "Sample.Repo.Insert()")]);

        var graph = Build(code: code, sql: sql);

        Assert.Contains(graph.Edges, e => e.SourceId == "Sample.Repo.Insert()" && e.TargetId == "SQL-1" && e.Kind == KnowledgeEdgeKind.ExecutesSql);
    }

    [Fact]
    public void SqlReadsEdge_IsMaterialized()
    {
        var sql = SqlResult(statements: [Sql("SQL-1", SqlOperationKind.Select, tables: [new TableAccess("dbo.Orders", TableAccessKind.Read)])]);

        var graph = Build(sql: sql);

        Assert.Contains(graph.Edges, e => e.SourceId == "SQL-1" && e.TargetId == "dbo.Orders" && e.Kind == KnowledgeEdgeKind.Reads);
    }

    [Fact]
    public void SqlWritesEdge_IsMaterialized()
    {
        var sql = SqlResult(statements: [Sql("SQL-1", SqlOperationKind.Insert, tables: [new TableAccess("dbo.Orders", TableAccessKind.Write)])]);

        var graph = Build(sql: sql);

        Assert.Contains(graph.Edges, e => e.SourceId == "SQL-1" && e.TargetId == "dbo.Orders" && e.Kind == KnowledgeEdgeKind.Writes);
    }

    [Fact]
    public void ExplicitForeignKeyEdge_IsMaterialized()
    {
        var sql = SqlResult(
            objects:
            [
                DbObject("dbo.Orders", DatabaseObjectKind.Table, "dbo", columns: ["CustomerId"]),
                DbObject("dbo.Customers", DatabaseObjectKind.Table, "dbo", columns: ["CustomerId"]),
            ],
            relationships: [Fk("dbo.Orders", "CustomerId", "dbo.Customers", "CustomerId")]);

        var graph = Build(sql: sql);

        var edge = Assert.Single(graph.Edges, e => e.Kind == KnowledgeEdgeKind.ForeignKey);
        Assert.Equal("dbo.Orders.CustomerId", edge.SourceId);
        Assert.Equal("dbo.Customers.CustomerId", edge.TargetId);
        Assert.Equal(Confidence.High, edge.Confidence);
    }
}
