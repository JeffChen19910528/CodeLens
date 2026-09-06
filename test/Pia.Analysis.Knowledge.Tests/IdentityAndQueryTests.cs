using Pia.Core.Models;
using Xunit;
using static Pia.Analysis.Knowledge.Tests.KnowledgeTestHelpers;

namespace Pia.Analysis.Knowledge.Tests;

/// <summary>Covers Phase 5 spec §17 items 18-20: stable ids, path query, cycle-safe traversal.</summary>
public class IdentityAndQueryTests
{
    private static KnowledgeGraph Build(CodeAnalysisResult? code = null, SqlAnalysisResult? sql = null)
    {
        code ??= CodeResult();
        sql ??= SqlResult();
        var graphResult = Graph.GraphBuilder.Build(code, sql);
        return KnowledgeGraphBuilder.Build(Overview(), code, sql, graphResult);
    }

    [Fact]
    public void NodeIds_ReuseThePhase2SymbolIdConvention_Verbatim()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.OrderService")],
            methods: [MethodDecl("Sample.OrderService.CreateOrder(int, string)", "Sample.OrderService")]);

        var graph = Build(code: code);

        // Building the graph twice from the same inputs must yield the exact same ids both times.
        var graphAgain = Build(code: code);
        Assert.Equal(graph.Nodes.Select(n => n.Id).OrderBy(x => x), graphAgain.Nodes.Select(n => n.Id).OrderBy(x => x));
        Assert.Contains(graph.Nodes, n => n.Id == "Sample.OrderService.CreateOrder(int, string)");
    }

    [Fact]
    public void FindPath_ReturnsShortestRouteThroughCallsAndSql()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.Controller"), TypeDecl("Sample.Repo")],
            methods: [MethodDecl("Sample.Controller.Do()", "Sample.Controller"), MethodDecl("Sample.Repo.Insert()", "Sample.Repo")],
            invocations: [Invocation("Sample.Controller.Do()", "Sample.Repo.Insert()", "Insert", InvocationKind.InstanceMethod)]);
        var sql = SqlResult(statements: [Sql("SQL-1", SqlOperationKind.Insert,
            tables: [new TableAccess("dbo.Orders", TableAccessKind.Write)], callerMethodId: "Sample.Repo.Insert()")]);

        var graph = Build(code: code, sql: sql);
        var query = new KnowledgeGraphQuery(graph);

        var path = query.FindPath("Sample.Controller.Do()", "dbo.Orders");

        Assert.NotNull(path);
        Assert.Equal(["Sample.Controller.Do()", "Sample.Repo.Insert()", "SQL-1", "dbo.Orders"], path);
    }

    [Fact]
    public void FindPath_ReturnsNull_WhenUnreachable()
    {
        var code = CodeResult(types: [TypeDecl("Sample.A"), TypeDecl("Sample.B")]);
        var graph = Build(code: code);
        var query = new KnowledgeGraphQuery(graph);

        Assert.Null(query.FindPath("Sample.A", "Sample.B"));
    }

    [Fact]
    public void CyclicGraph_TraversalTerminates_AndDoesNotThrow()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.A"), TypeDecl("Sample.B")],
            methods: [MethodDecl("Sample.A.Foo()", "Sample.A"), MethodDecl("Sample.B.Bar()", "Sample.B")],
            invocations:
            [
                Invocation("Sample.A.Foo()", "Sample.B.Bar()", "Bar", InvocationKind.InstanceMethod),
                Invocation("Sample.B.Bar()", "Sample.A.Foo()", "Foo", InvocationKind.InstanceMethod),
            ]);

        var graph = Build(code: code);
        var query = new KnowledgeGraphQuery(graph);

        var reachable = query.GetReachable("Sample.A.Foo()", maxDepth: 50);
        var path = query.FindPath("Sample.A.Foo()", "Sample.B.Bar()");

        Assert.Contains(reachable, n => n.Id == "Sample.B.Bar()");
        Assert.Equal(["Sample.A.Foo()", "Sample.B.Bar()"], path);
    }

    [Fact]
    public void GetOutgoingAndIncoming_AndNeighbors_WorkTogether()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.A"), TypeDecl("Sample.B")],
            methods: [MethodDecl("Sample.A.Foo()", "Sample.A"), MethodDecl("Sample.B.Bar()", "Sample.B")],
            invocations: [Invocation("Sample.A.Foo()", "Sample.B.Bar()", "Bar", InvocationKind.InstanceMethod)]);

        var graph = Build(code: code);
        var query = new KnowledgeGraphQuery(graph);

        Assert.Contains(query.GetOutgoing("Sample.A.Foo()"), e => e.Kind == KnowledgeEdgeKind.Calls && e.TargetId == "Sample.B.Bar()");
        Assert.Contains(query.GetIncoming("Sample.B.Bar()"), e => e.Kind == KnowledgeEdgeKind.Calls && e.SourceId == "Sample.A.Foo()");
        Assert.Contains(query.GetNeighbors("Sample.A.Foo()"), n => n.Id == "Sample.B.Bar()");
    }

    [Fact]
    public void FindNodes_MatchesByLabelOrId_CaseInsensitively()
    {
        var code = CodeResult(types: [TypeDecl("Sample.OrderService")]);
        var graph = Build(code: code);
        var query = new KnowledgeGraphQuery(graph);

        Assert.Contains(query.FindNodes("orderservice"), n => n.Id == "Sample.OrderService");
    }
}
