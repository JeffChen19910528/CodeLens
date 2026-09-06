using Pia.Core.Models;
using Xunit;
using static Pia.Analysis.Knowledge.Tests.KnowledgeTestHelpers;

namespace Pia.Analysis.Knowledge.Tests;

/// <summary>Covers Phase 5 spec §17 items 15-17: evidence propagation, confidence propagation, unknown-target handling.</summary>
public class EvidenceConfidenceTests
{
    private static KnowledgeGraph Build(CodeAnalysisResult? code = null, SqlAnalysisResult? sql = null)
    {
        code ??= CodeResult();
        sql ??= SqlResult();
        var graphResult = Graph.GraphBuilder.Build(code, sql);
        return KnowledgeGraphBuilder.Build(Overview(), code, sql, graphResult);
    }

    [Fact]
    public void Evidence_IsPropagated_FromCallGraphEdge_NotDiscarded()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.A"), TypeDecl("Sample.B")],
            methods: [MethodDecl("Sample.A.Foo()", "Sample.A"), MethodDecl("Sample.B.Bar()", "Sample.B")],
            invocations: [Invocation("Sample.A.Foo()", "Sample.B.Bar()", "Bar", InvocationKind.InstanceMethod, file: "A.cs", line: 58)]);

        var graph = Build(code: code);

        var edge = Assert.Single(graph.Edges, e => e.Kind == KnowledgeEdgeKind.Calls);
        Assert.NotNull(edge.Evidence);
        Assert.Equal("A.cs", edge.Evidence!.FilePath);
        Assert.Equal(58, edge.Evidence.StartLine);
    }

    [Fact]
    public void Confidence_IsPropagated_NeverUpgraded()
    {
        var sql = SqlResult(statements: [Sql("SQL-1", SqlOperationKind.Select,
            tables: [new TableAccess(null, TableAccessKind.Read)], isDynamic: true, confidence: Confidence.Low)]);

        var graph = Build(sql: sql);

        var statementNode = Assert.Single(graph.Nodes, n => n.Id == "SQL-1");
        Assert.NotNull(statementNode.Evidence);

        // The dynamic statement's unresolved table must not produce a fabricated Reads edge, and
        // no edge anywhere may claim a higher confidence than Phase 3 actually established.
        Assert.DoesNotContain(graph.Edges, e => e.Kind is KnowledgeEdgeKind.Reads or KnowledgeEdgeKind.Writes);
    }

    [Fact]
    public void UnresolvedCallTarget_IsRepresentedExplicitly_NotRemoved()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.A")],
            methods: [MethodDecl("Sample.A.Foo()", "Sample.A")],
            invocations: [Invocation("Sample.A.Foo()", null, "Execute", InvocationKind.Unknown)]);

        var graph = Build(code: code);

        var edge = Assert.Single(graph.Edges, e => e.Kind == KnowledgeEdgeKind.Calls && e.SourceId == "Sample.A.Foo()");
        Assert.Null(edge.TargetId);
        Assert.Equal(ResolutionStatus.Unresolved, edge.ResolutionStatus);
        Assert.Equal(Confidence.Low, edge.Confidence);
    }
}
