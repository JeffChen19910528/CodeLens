using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;

namespace Pia.AI.Tests;

/// <summary>
/// Phase 7-4D-3B-2C: <see cref="StructuralSystemModel"/> is the established consumption boundary for
/// basic control-flow evidence — <see cref="StructuralDiscovery.Build"/> now exposes
/// <see cref="StructuralSystemModel.ControlFlowNodes"/>/<see cref="StructuralSystemModel.ControlFlowEdges"/>
/// as a straight, capped, deterministically-sorted pass-through of
/// <see cref="KnowledgeGraph.ControlFlowNodes"/>/<see cref="KnowledgeGraph.ControlFlowEdges"/> (Phase
/// 7-4D-3B-2B), reusing the exact <see cref="ControlFlowNode"/>/<see cref="ControlFlowEdge"/> records
/// — no new model, no re-derivation. This file proves the boundary and, just as importantly, that
/// every existing structural list, traversal, and higher-level consumer remains completely
/// unaffected.
/// </summary>
public class ControlFlowStructuralExposureTests
{
    private static ControlFlowNode CfNode(string id, ControlFlowNodeKind kind, BranchCondition? condition = null, string file = "Test.cs", int line = 1) =>
        new(id, kind, new SourceEvidence(file, line, line, 1, 1), condition);

    private static ControlFlowEdge CfEdge(string sourceId, string targetId, ControlFlowEdgeKind kind, string file = "Test.cs", int line = 1) =>
        new(sourceId, targetId, kind, new SourceEvidence(file, line, line, 1, 1));

    private static KnowledgeGraph SampleGraph(IReadOnlyList<ControlFlowNode>? controlFlowNodes = null, IReadOnlyList<ControlFlowEdge>? controlFlowEdges = null) => Graph(
        [
            Node("Sample.Order", KnowledgeNodeKind.Class, "Order"),
            Node("Sample.Order.Process(int)", KnowledgeNodeKind.Method, "Process"),
            Node("Sample.Order.Approve()", KnowledgeNodeKind.Method, "Approve"),
        ],
        [
            Edge("Sample.Order.Process(int)", "Sample.Order.Approve()", KnowledgeEdgeKind.Calls),
        ],
        controlFlowNodes, controlFlowEdges);

    // ---- 1. Survives from KnowledgeGraph into StructuralSystemModel ----

    [Fact]
    public void ControlFlowEvidence_SurvivesFromKnowledgeGraphIntoStructuralSystemModel()
    {
        var decision = CfNode("Sample.Order.Process(int)#cf:0", ControlFlowNodeKind.Decision, new BranchCondition("amount > 10000", new SourceEvidence("Test.cs", 1, 1, 1, 1)));
        var graph = SampleGraph(controlFlowNodes: [decision]);

        var model = StructuralDiscovery.Build(graph);

        Assert.Contains(model.ControlFlowNodes, n => n.Id == decision.Id);
    }

    // ---- 2-5. Decision/TrueBranch/FalseBranch/Merge/Return preserved ----

    [Fact]
    public void Decision_IsPreserved()
    {
        var decision = CfNode("cf:0", ControlFlowNodeKind.Decision, new BranchCondition("x > 0", new SourceEvidence("Test.cs", 1, 1, 1, 1)));
        var model = StructuralDiscovery.Build(SampleGraph(controlFlowNodes: [decision]));

        Assert.Contains(model.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Decision);
    }

    [Fact]
    public void TrueAndFalseBranch_ArePreserved()
    {
        var trueBranch = CfNode("cf:1", ControlFlowNodeKind.TrueBranch);
        var falseBranch = CfNode("cf:2", ControlFlowNodeKind.FalseBranch);
        var model = StructuralDiscovery.Build(SampleGraph(controlFlowNodes: [trueBranch, falseBranch]));

        Assert.Contains(model.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.TrueBranch);
        Assert.Contains(model.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.FalseBranch);
    }

    [Fact]
    public void Merge_IsPreserved_WithItsConvergingEdges()
    {
        var merge = CfNode("cf:3", ControlFlowNodeKind.Merge);
        var edge1 = CfEdge("cf:1", "cf:3", ControlFlowEdgeKind.Merge);
        var edge2 = CfEdge("cf:2", "cf:3", ControlFlowEdgeKind.Merge);
        var model = StructuralDiscovery.Build(SampleGraph(controlFlowNodes: [merge], controlFlowEdges: [edge1, edge2]));

        Assert.Contains(model.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
        Assert.Equal(2, model.ControlFlowEdges.Count(e => e.Kind == ControlFlowEdgeKind.Merge));
    }

    [Fact]
    public void Return_IsPreserved()
    {
        var returnNode = CfNode("cf:4", ControlFlowNodeKind.Return);
        var model = StructuralDiscovery.Build(SampleGraph(controlFlowNodes: [returnNode]));

        Assert.Contains(model.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Return);
    }

    // ---- 6. BranchCondition exact source text ----

    [Fact]
    public void BranchCondition_ExactSourceTextIsPreserved()
    {
        var decision = CfNode("cf:0", ControlFlowNodeKind.Decision, new BranchCondition("order.Amount > 10000", new SourceEvidence("Order.cs", 5, 5, 1, 1)));
        var model = StructuralDiscovery.Build(SampleGraph(controlFlowNodes: [decision]));

        var projected = model.ControlFlowNodes.Single(n => n.Id == "cf:0");
        Assert.Equal("order.Amount > 10000", projected.Condition!.Expression);
    }

    // ---- 7. SourceEvidence remains unchanged ----

    [Fact]
    public void SourceEvidence_IsPreservedVerbatim_ThroughStructuralDiscovery()
    {
        var decision = CfNode("cf:0", ControlFlowNodeKind.Decision, file: "Order.cs", line: 42);
        var model = StructuralDiscovery.Build(SampleGraph(controlFlowNodes: [decision]));

        var projected = model.ControlFlowNodes.Single(n => n.Id == "cf:0");
        Assert.Equal("Order.cs", projected.Evidence.FilePath);
        Assert.Equal(42, projected.Evidence.StartLine);
    }

    // ---- 8. Control-flow IDs remain deterministic ----

    [Fact]
    public void RepeatedBuild_ProducesIdenticalControlFlowOrderingAndIds()
    {
        var decision = CfNode("cf:0", ControlFlowNodeKind.Decision, new BranchCondition("x > 0", new SourceEvidence("Test.cs", 1, 1, 1, 1)));
        var trueBranch = CfNode("cf:1", ControlFlowNodeKind.TrueBranch);
        var edge = CfEdge("cf:0", "cf:1", ControlFlowEdgeKind.Branch);
        var graph = SampleGraph(controlFlowNodes: [decision, trueBranch], controlFlowEdges: [edge]);

        var model1 = StructuralDiscovery.Build(graph);
        var model2 = StructuralDiscovery.Build(graph);

        Assert.Equal(model1.ControlFlowNodes.Select(n => n.Id), model2.ControlFlowNodes.Select(n => n.Id));
        Assert.Equal(model1.ControlFlowEdges.Select(e => (e.SourceNodeId, e.TargetNodeId, e.Kind)), model2.ControlFlowEdges.Select(e => (e.SourceNodeId, e.TargetNodeId, e.Kind)));
    }

    [Fact]
    public void ControlFlowNodes_AreSortedDeterministically_ByOrdinalId()
    {
        var nodeB = CfNode("cf:b", ControlFlowNodeKind.Return);
        var nodeA = CfNode("cf:a", ControlFlowNodeKind.Return);
        var model = StructuralDiscovery.Build(SampleGraph(controlFlowNodes: [nodeB, nodeA]));

        Assert.Equal(["cf:a", "cf:b"], model.ControlFlowNodes.Select(n => n.Id).ToArray());
    }

    // ---- 9. Existing structural Nodes/Edges remain unchanged ----

    [Fact]
    public void ExistingStructuralLists_AreUnaffectedByControlFlowExposure()
    {
        var decision = CfNode("cf:0", ControlFlowNodeKind.Decision);
        var model = StructuralDiscovery.Build(SampleGraph(controlFlowNodes: [decision]));

        Assert.Contains(model.Types, t => t.Id == "Sample.Order");
        Assert.Equal(2, model.Methods.Count);
        Assert.Contains(model.CallRelationships, e => e.SourceId == "Sample.Order.Process(int)" && e.TargetId == "Sample.Order.Approve()");
        // The Decision node never leaks into the structural Methods/Types lists.
        Assert.DoesNotContain(model.Methods, m => m.Id == "cf:0");
    }

    // ---- 10. Existing traversal (ExecutionPaths) does not traverse control-flow evidence ----

    [Fact]
    public void ExecutionPaths_NeverContainControlFlowNodeIds()
    {
        var decision = CfNode("cf:0", ControlFlowNodeKind.Decision);
        var branchEdge = CfEdge("cf:0", "cf:1", ControlFlowEdgeKind.Branch);
        var model = StructuralDiscovery.Build(SampleGraph(controlFlowNodes: [decision], controlFlowEdges: [branchEdge]));

        Assert.DoesNotContain(model.ExecutionPaths.SelectMany(p => p.NodeIds), id => id.Contains("#cf:") || id == "cf:0" || id == "cf:1");
    }

    // ---- 11. Existing ExecutionPath behavior remains unchanged ----

    [Fact]
    public void ExecutionPath_StillReachesTheRealCallChain_UnaffectedByControlFlowEvidence()
    {
        var decision = CfNode("cf:0", ControlFlowNodeKind.Decision);
        var model = StructuralDiscovery.Build(SampleGraph(controlFlowNodes: [decision]));

        Assert.Contains(model.ExecutionPaths, p => p.NodeIds.Contains("Sample.Order.Process(int)") && p.NodeIds.Contains("Sample.Order.Approve()"));
    }

    // ---- 12. Existing BusinessProcess behavior remains unchanged ----

    [Fact]
    public async Task BusinessProcess_RemainsUnaffectedByControlFlowEvidence()
    {
        var decision = CfNode("cf:0", ControlFlowNodeKind.Decision);
        var graph = SampleGraph(controlFlowNodes: [decision]);

        var provider = new Providers.MockAIProvider(_ => "{}");
        var understanding = await new SystemUnderstandingService(provider).UnderstandAsync(graph, new ProjectOverview("Sample", ["C#"], 1, 0, 1, []));

        // BusinessProcess construction runs exactly as before; a no-op provider yields an honestly
        // empty result, same as any other phase's own no-provider tests.
        Assert.NotNull(understanding.BusinessProcesses);
        Assert.Empty(understanding.BusinessProcesses.Processes);
    }

    // ---- 13. SystemUnderstanding gains no new top-level field ----

    [Fact]
    public void SystemUnderstanding_ExposesControlFlowOnlyThroughStructure_NoNewTopLevelField()
    {
        var properties = typeof(SystemUnderstanding.SystemUnderstanding).GetProperties();
        Assert.DoesNotContain(properties, p => p.Name.Contains("ControlFlow", StringComparison.Ordinal));

        var structureProperties = typeof(StructuralSystemModel).GetProperties();
        Assert.Contains(structureProperties, p => p.Name == "ControlFlowNodes");
        Assert.Contains(structureProperties, p => p.Name == "ControlFlowEdges");
    }

    // ---- 14. Empty control-flow evidence remains valid ----

    [Fact]
    public void EmptyControlFlowEvidence_IsAValidState()
    {
        var model = StructuralDiscovery.Build(SampleGraph());

        Assert.Empty(model.ControlFlowNodes);
        Assert.Empty(model.ControlFlowEdges);
        Assert.Equal(0, model.Summary.ControlFlowNodeCount);
        Assert.Equal(0, model.Summary.ControlFlowEdgeCount);
    }

    [Fact]
    public void SummaryCounts_ReflectControlFlowEvidence_WhenPresent()
    {
        var decision = CfNode("cf:0", ControlFlowNodeKind.Decision);
        var trueBranch = CfNode("cf:1", ControlFlowNodeKind.TrueBranch);
        var edge = CfEdge("cf:0", "cf:1", ControlFlowEdgeKind.Branch);
        var model = StructuralDiscovery.Build(SampleGraph(controlFlowNodes: [decision, trueBranch], controlFlowEdges: [edge]));

        Assert.Equal(2, model.Summary.ControlFlowNodeCount);
        Assert.Equal(1, model.Summary.ControlFlowEdgeCount);
    }

    // ---- Immutability / no mutation ----

    [Fact]
    public void Build_NeverMutatesTheKnowledgeGraph()
    {
        var decision = CfNode("cf:0", ControlFlowNodeKind.Decision);
        var graph = SampleGraph(controlFlowNodes: [decision]);
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;
        var cfNodeCountBefore = graph.ControlFlowNodes.Count;

        StructuralDiscovery.Build(graph);
        StructuralDiscovery.Build(graph);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(cfNodeCountBefore, graph.ControlFlowNodes.Count);
    }
}
