using Pia.AI.Context;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;

namespace Pia.AI.Tests;

/// <summary>Covers Phase 6-2 spec §23 items 7-20.</summary>
public class ContextBuilderTests
{
    [Fact]
    public void Context_CanBeBuilt_FromAKnowledgeGraphNode()
    {
        var graph = Graph([Node("A", KnowledgeNodeKind.Method)], []);

        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("A"));

        Assert.Equal("A", context.Query);
        Assert.Contains(context.Nodes, n => n.NodeId == "A");
    }

    [Fact]
    public void OutgoingRelationships_AreIncluded()
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method), Node("B", KnowledgeNodeKind.Method)],
            [Edge("A", "B", KnowledgeEdgeKind.Calls)]);

        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("A"));

        Assert.Contains(context.Nodes, n => n.NodeId == "B");
        Assert.Contains(context.Edges, e => e.SourceId == "A" && e.TargetId == "B" && e.Kind == KnowledgeEdgeKind.Calls);
    }

    [Fact]
    public void IncomingRelationships_CanBeIncluded()
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method), Node("B", KnowledgeNodeKind.Method)],
            [Edge("A", "B", KnowledgeEdgeKind.Calls)]);

        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("B") with { IncludeOutgoing = false, IncludeIncoming = true });

        Assert.Contains(context.Nodes, n => n.NodeId == "A");
        Assert.Contains(context.Edges, e => e.SourceId == "A" && e.TargetId == "B");
    }

    [Fact]
    public void IncomingRelationships_AreExcluded_WhenNotRequested()
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method), Node("B", KnowledgeNodeKind.Method)],
            [Edge("A", "B", KnowledgeEdgeKind.Calls)]);

        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("B") with { IncludeIncoming = false, IncludeOutgoing = true });

        Assert.DoesNotContain(context.Nodes, n => n.NodeId == "A");
    }

    [Fact]
    public void PathInformation_IsPreserved()
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method), Node("B", KnowledgeNodeKind.Method), Node("C", KnowledgeNodeKind.Table)],
            [Edge("A", "B", KnowledgeEdgeKind.Calls), Edge("B", "C", KnowledgeEdgeKind.Writes)]);

        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("A"));

        var path = Assert.Single(context.Paths);
        Assert.Equal(["A", "B", "C"], path.NodeIds);
    }

    [Fact]
    public void NodeConfidence_IsNeverFabricated_StaysNull()
    {
        var graph = Graph([Node("A", KnowledgeNodeKind.Method)], []);

        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("A"));

        Assert.Null(context.Nodes.Single(n => n.NodeId == "A").Confidence);
    }

    [Fact]
    public void EdgeConfidence_IsPreservedVerbatim()
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method), Node("B", KnowledgeNodeKind.Method)],
            [Edge("A", "B", KnowledgeEdgeKind.Calls, confidence: Confidence.Medium)]);

        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("A"));

        Assert.Equal(Confidence.Medium, context.Edges.Single().Confidence);
    }

    [Fact]
    public void Evidence_IsPreserved_ForNodesAndEdgesThatHaveIt()
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method, evidence: Ev("A.cs", 10)), Node("B", KnowledgeNodeKind.Method)],
            [Edge("A", "B", KnowledgeEdgeKind.Calls, evidence: Ev("A.cs", 58))]);

        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("A"));

        Assert.Contains(context.Evidence, e => e.SourceFile == "A.cs" && e.LineStart == 10);
        Assert.Contains(context.Evidence, e => e.SourceFile == "A.cs" && e.LineStart == 58);
    }

    [Fact]
    public void UnresolvedRelationships_RemainUnresolved()
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method)],
            [Edge("A", null, KnowledgeEdgeKind.Calls, confidence: Confidence.Low, status: ResolutionStatus.Unresolved)]);

        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("A"));

        var edge = Assert.Single(context.Edges);
        Assert.Null(edge.TargetId);
        Assert.Equal(ResolutionStatus.Unresolved, edge.ResolutionStatus);
        Assert.Equal(Confidence.Low, edge.Confidence);
    }

    [Fact]
    public void DynamicSql_DoesNotFabricateATableTarget()
    {
        // Mirrors Phase 3/5: a dynamic SQL statement has an ExecutesSql edge but Phase 5 never
        // emitted a Reads/Writes edge for it, since the table was unresolved. The context must
        // not invent one either.
        var graph = Graph(
            [Node("Method.A", KnowledgeNodeKind.Method), Node("SQL-1", KnowledgeNodeKind.SqlStatement, "Select ?")],
            [Edge("Method.A", "SQL-1", KnowledgeEdgeKind.ExecutesSql, confidence: Confidence.Low)]);

        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("Method.A"));

        Assert.DoesNotContain(context.Edges, e => e.Kind is KnowledgeEdgeKind.Reads or KnowledgeEdgeKind.Writes);
    }

    [Fact]
    public void Cycles_DoNotCauseInfiniteTraversal()
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method), Node("B", KnowledgeNodeKind.Method)],
            [Edge("A", "B", KnowledgeEdgeKind.Calls), Edge("B", "A", KnowledgeEdgeKind.Calls)]);

        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("A") with { RelatedNodeDepth = 50 });

        Assert.Equal(2, context.Nodes.Count);
        Assert.Equal(2, context.Edges.Count);
    }

    [Fact]
    public void MaxNodes_IsRespected_AndTruncationIsReported()
    {
        var nodes = new List<KnowledgeNode> { Node("Root", KnowledgeNodeKind.Method) };
        var edges = new List<KnowledgeEdge>();
        for (var i = 0; i < 10; i++)
        {
            nodes.Add(Node($"N{i}", KnowledgeNodeKind.Method));
            edges.Add(Edge("Root", $"N{i}", KnowledgeEdgeKind.Calls));
        }

        var graph = Graph(nodes, edges);
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("Root") with { MaxNodes = 3 });

        Assert.Equal(3, context.Nodes.Count);
        Assert.True(context.IsTruncated);
        Assert.Contains("nodes truncated", context.TruncationReason);
    }

    [Fact]
    public void MaxEdges_IsRespected_AndTruncationIsReported()
    {
        var nodes = new List<KnowledgeNode> { Node("Root", KnowledgeNodeKind.Method) };
        var edges = new List<KnowledgeEdge>();
        for (var i = 0; i < 10; i++)
        {
            nodes.Add(Node($"N{i}", KnowledgeNodeKind.Method));
            edges.Add(Edge("Root", $"N{i}", KnowledgeEdgeKind.Calls));
        }

        var graph = Graph(nodes, edges);
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("Root") with { MaxEdges = 4 });

        Assert.Equal(4, context.Edges.Count);
        Assert.True(context.IsTruncated);
        Assert.Contains("edges truncated", context.TruncationReason);
    }

    [Fact]
    public void NoTruncation_IsReported_WhenEverythingFits()
    {
        var graph = Graph([Node("A", KnowledgeNodeKind.Method)], []);

        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("A"));

        Assert.False(context.IsTruncated);
        Assert.Null(context.TruncationReason);
    }

    [Fact]
    public void Serialization_IsDeterministic_AcrossRepeatedCalls()
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method), Node("B", KnowledgeNodeKind.Method)],
            [Edge("A", "B", KnowledgeEdgeKind.Calls)]);
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("A"));

        var json1 = EvidenceContextSerializer.ToJson(context);
        var json2 = EvidenceContextSerializer.ToJson(context);

        Assert.Equal(json1, json2);
    }

    [Fact]
    public void MissingTargetNode_ProducesEmptyContext_NotAnException()
    {
        var graph = Graph([], []);

        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("DoesNotExist"));

        Assert.Empty(context.Nodes);
        Assert.Contains("was not found", context.Summary);
    }
}
