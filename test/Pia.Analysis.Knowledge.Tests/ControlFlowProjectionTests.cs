using Pia.Core.Models;
using Xunit;
using static Pia.Analysis.Knowledge.Tests.KnowledgeTestHelpers;

namespace Pia.Analysis.Knowledge.Tests;

/// <summary>
/// Phase 7-4D-3B-2B: <see cref="KnowledgeGraphBuilder.Build"/> already carries
/// <see cref="CodeAnalysisResult.ControlFlowNodes"/>/<see cref="CodeAnalysisResult.ControlFlowEdges"/>
/// (Phase 7-4D-3B-2A's Roslyn extraction) straight through onto <see cref="KnowledgeGraph.ControlFlowNodes"/>/
/// <see cref="KnowledgeGraph.ControlFlowEdges"/> — the exact same <see cref="ControlFlowNode"/>/
/// <see cref="ControlFlowEdge"/> records, never converted into <see cref="KnowledgeNode"/>/
/// <see cref="KnowledgeEdge"/> and never merged into <see cref="KnowledgeGraph.Nodes"/>/
/// <see cref="KnowledgeGraph.Edges"/>. This file verifies that pass-through and, just as
/// importantly, that every existing CALLS/SQL/dependency/query behavior remains completely
/// unaffected by the new, independent lists.
/// </summary>
public class ControlFlowProjectionTests
{
    private static KnowledgeGraph Build(CodeAnalysisResult? code = null, SqlAnalysisResult? sql = null, ProjectOverview? overview = null)
    {
        code ??= CodeResult();
        sql ??= SqlResult();
        var graphResult = Graph.GraphBuilder.Build(code, sql);
        return KnowledgeGraphBuilder.Build(overview ?? Overview(), code, sql, graphResult);
    }

    // ---- 1-3: Decision / TrueBranch / FalseBranch projection ----

    [Fact]
    public void Decision_IsProjectedOntoTheKnowledgeGraph()
    {
        var decision = CfNode("M#cf:0", ControlFlowNodeKind.Decision, Condition("amount > 10000"));
        var code = CodeResult(controlFlowNodes: [decision]);

        var graph = Build(code: code);

        Assert.Contains(graph.ControlFlowNodes, n => n.Id == "M#cf:0" && n.Kind == ControlFlowNodeKind.Decision);
    }

    [Fact]
    public void TrueBranch_IsProjectedOntoTheKnowledgeGraph()
    {
        var trueBranch = CfNode("M#cf:1", ControlFlowNodeKind.TrueBranch);
        var code = CodeResult(controlFlowNodes: [trueBranch]);

        var graph = Build(code: code);

        Assert.Contains(graph.ControlFlowNodes, n => n.Id == "M#cf:1" && n.Kind == ControlFlowNodeKind.TrueBranch);
    }

    [Fact]
    public void FalseBranch_IsProjectedOntoTheKnowledgeGraph()
    {
        var falseBranch = CfNode("M#cf:2", ControlFlowNodeKind.FalseBranch);
        var code = CodeResult(controlFlowNodes: [falseBranch]);

        var graph = Build(code: code);

        Assert.Contains(graph.ControlFlowNodes, n => n.Id == "M#cf:2" && n.Kind == ControlFlowNodeKind.FalseBranch);
    }

    // ---- 4: Branch edge preservation ----

    [Fact]
    public void BranchEdge_IsProjectedWithCorrectSourceAndTarget()
    {
        var edge = CfEdge("M#cf:0", "M#cf:1", ControlFlowEdgeKind.Branch);
        var code = CodeResult(controlFlowEdges: [edge]);

        var graph = Build(code: code);

        var projected = Assert.Single(graph.ControlFlowEdges);
        Assert.Equal("M#cf:0", projected.SourceNodeId);
        Assert.Equal("M#cf:1", projected.TargetNodeId);
        Assert.Equal(ControlFlowEdgeKind.Branch, projected.Kind);
    }

    // ---- 5: Nested if projection ----

    [Fact]
    public void NestedIf_BothDecisionsAreProjected_StructurallyDistinct()
    {
        var outer = CfNode("M#cf:0", ControlFlowNodeKind.Decision, Condition("amount > 10000"));
        var inner = CfNode("M#cf:2", ControlFlowNodeKind.Decision, Condition("amount > 100000"));
        var code = CodeResult(controlFlowNodes: [outer, inner]);

        var graph = Build(code: code);

        var decisions = graph.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.Decision).ToList();
        Assert.Equal(2, decisions.Count);
        Assert.Contains(decisions, d => d.Condition!.Expression == "amount > 10000");
        Assert.Contains(decisions, d => d.Condition!.Expression == "amount > 100000");
    }

    // ---- 6: Merge projection ----

    [Fact]
    public void Merge_IsProjectedWithItsConvergingEdges()
    {
        var merge = CfNode("M#cf:3", ControlFlowNodeKind.Merge);
        var trueToMerge = CfEdge("M#cf:1", "M#cf:3", ControlFlowEdgeKind.Merge);
        var falseToMerge = CfEdge("M#cf:2", "M#cf:3", ControlFlowEdgeKind.Merge);
        var code = CodeResult(controlFlowNodes: [merge], controlFlowEdges: [trueToMerge, falseToMerge]);

        var graph = Build(code: code);

        Assert.Contains(graph.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
        Assert.Equal(2, graph.ControlFlowEdges.Count(e => e.Kind == ControlFlowEdgeKind.Merge));
    }

    // ---- 7: Return projection ----

    [Fact]
    public void Return_IsProjectedOntoTheKnowledgeGraph()
    {
        var returnNode = CfNode("M#cf:4", ControlFlowNodeKind.Return);
        var code = CodeResult(controlFlowNodes: [returnNode]);

        var graph = Build(code: code);

        Assert.Contains(graph.ControlFlowNodes, n => n.Id == "M#cf:4" && n.Kind == ControlFlowNodeKind.Return);
    }

    // ---- 8: BranchCondition preservation ----

    [Fact]
    public void BranchCondition_ExactSourceTextIsPreservedThroughProjection()
    {
        var decision = CfNode("M#cf:0", ControlFlowNodeKind.Decision, Condition("order.Amount > 10000"));
        var code = CodeResult(controlFlowNodes: [decision]);

        var graph = Build(code: code);

        var projected = graph.ControlFlowNodes.Single(n => n.Id == "M#cf:0");
        Assert.Equal("order.Amount > 10000", projected.Condition!.Expression);
    }

    // ---- 9: SourceEvidence preservation ----

    [Fact]
    public void SourceEvidence_IsPreservedThroughProjection_NeverSynthesized()
    {
        var decision = CfNode("M#cf:0", ControlFlowNodeKind.Decision, file: "Order.cs", line: 42);
        var code = CodeResult(controlFlowNodes: [decision]);

        var graph = Build(code: code);

        var projected = graph.ControlFlowNodes.Single(n => n.Id == "M#cf:0");
        Assert.Equal("Order.cs", projected.Evidence.FilePath);
        Assert.Equal(42, projected.Evidence.StartLine);
    }

    [Fact]
    public void Edge_SourceEvidence_IsPreservedVerbatim()
    {
        var edge = CfEdge("M#cf:0", "M#cf:1", ControlFlowEdgeKind.Branch, file: "Order.cs", line: 7);
        var code = CodeResult(controlFlowEdges: [edge]);

        var graph = Build(code: code);

        var projected = graph.ControlFlowEdges.Single();
        Assert.Equal("Order.cs", projected.Evidence.FilePath);
        Assert.Equal(7, projected.Evidence.StartLine);
    }

    // ---- 10: Stable/deterministic IDs ----

    [Fact]
    public void RepeatedBuild_ProducesIdenticalControlFlowIdsAndOrdering()
    {
        var decision = CfNode("M#cf:0", ControlFlowNodeKind.Decision, Condition("amount > 10000"));
        var trueBranch = CfNode("M#cf:1", ControlFlowNodeKind.TrueBranch);
        var edge = CfEdge("M#cf:0", "M#cf:1", ControlFlowEdgeKind.Branch);
        var code = CodeResult(controlFlowNodes: [decision, trueBranch], controlFlowEdges: [edge]);

        var graph1 = Build(code: code);
        var graph2 = Build(code: code);

        Assert.Equal(graph1.ControlFlowNodes.Select(n => n.Id), graph2.ControlFlowNodes.Select(n => n.Id));
        Assert.Equal(graph1.ControlFlowEdges.Select(e => (e.SourceNodeId, e.TargetNodeId, e.Kind)), graph2.ControlFlowEdges.Select(e => (e.SourceNodeId, e.TargetNodeId, e.Kind)));
    }

    // ---- 11: Existing CALLS relationships remain unchanged ----

    [Fact]
    public void ExistingCallsRelationship_IsUnaffectedByControlFlowEvidence()
    {
        var caller = MethodDecl("Sample.Order.Process(int)", "Sample.Order");
        var callee = MethodDecl("Sample.Order.Approve()", "Sample.Order");
        var invocation = Invocation("Sample.Order.Process(int)", "Sample.Order.Approve()", "Approve", InvocationKind.InstanceMethod);
        var decision = CfNode("Sample.Order.Process(int)#cf:0", ControlFlowNodeKind.Decision, Condition("amount > 10000"));

        var code = CodeResult(
            types: [TypeDecl("Sample.Order")],
            methods: [caller, callee],
            invocations: [invocation],
            controlFlowNodes: [decision]);

        var graph = Build(code: code);

        Assert.Contains(graph.Edges, e => e.Kind == KnowledgeEdgeKind.Calls && e.SourceId == "Sample.Order.Process(int)" && e.TargetId == "Sample.Order.Approve()");
        // The Decision node is never mixed into the same Nodes/Edges lists CALLS lives in.
        Assert.DoesNotContain(graph.Nodes, n => n.Id == "Sample.Order.Process(int)#cf:0");
        Assert.DoesNotContain(graph.Edges, e => e.Kind.ToString() == "Branch");
    }

    // ---- 12: Existing SQL relationships remain unchanged ----

    [Fact]
    public void ExistingSqlRelationships_AreUnaffectedByControlFlowEvidence()
    {
        var table = DbObject("dbo.Orders", DatabaseObjectKind.Table, schema: "dbo", columns: ["OrderId"]);
        var sqlStatement = Sql("Order.cs#0", SqlOperationKind.Insert, tables: [new TableAccess("dbo.Orders", TableAccessKind.Write)], callerMethodId: "Sample.Order.Process(int)");
        var decision = CfNode("Sample.Order.Process(int)#cf:0", ControlFlowNodeKind.Decision);

        var code = CodeResult(methods: [MethodDecl("Sample.Order.Process(int)", "Sample.Order")], controlFlowNodes: [decision]);
        var sql = SqlResult(objects: [table], statements: [sqlStatement]);

        var graph = Build(code: code, sql: sql);

        Assert.Contains(graph.Edges, e => e.Kind == KnowledgeEdgeKind.Writes && e.TargetId == "dbo.Orders");
        Assert.Contains(graph.Nodes, n => n.Kind == KnowledgeNodeKind.Table && n.Id == "dbo.Orders");
    }

    // ---- 13: Existing dependency relationships remain unchanged ----

    [Fact]
    public void ExistingDependencyRelationships_AreUnaffectedByControlFlowEvidence()
    {
        var baseType = TypeDecl("Sample.Base");
        var derivedType = TypeDecl("Sample.Derived", baseType: "Sample.Base");
        var decision = CfNode("cf:0", ControlFlowNodeKind.Decision);

        var code = CodeResult(types: [baseType, derivedType], controlFlowNodes: [decision]);

        var graph = Build(code: code);

        Assert.Contains(graph.Edges, e => e.Kind == KnowledgeEdgeKind.Inherits && e.SourceId == "Sample.Derived" && e.TargetId == "Sample.Base");
    }

    // ---- 14: Control-flow and CALLS remain distinguishable ----

    [Fact]
    public void ControlFlowAndCalls_NeverConflated_LiveInSeparateLists()
    {
        var caller = MethodDecl("Sample.Order.Process(int)", "Sample.Order");
        var callee = MethodDecl("Sample.Order.Approve()", "Sample.Order");
        var invocation = Invocation("Sample.Order.Process(int)", "Sample.Order.Approve()", "Approve", InvocationKind.InstanceMethod);
        var decision = CfNode("Sample.Order.Process(int)#cf:0", ControlFlowNodeKind.Decision, Condition("amount > 10000"));
        var trueBranch = CfNode("Sample.Order.Process(int)#cf:1", ControlFlowNodeKind.TrueBranch);
        var branchEdge = CfEdge("Sample.Order.Process(int)#cf:0", "Sample.Order.Process(int)#cf:1", ControlFlowEdgeKind.Branch);

        var code = CodeResult(
            types: [TypeDecl("Sample.Order")],
            methods: [caller, callee],
            invocations: [invocation],
            controlFlowNodes: [decision, trueBranch],
            controlFlowEdges: [branchEdge]);

        var graph = Build(code: code);

        // CALLS is a real KnowledgeEdge in graph.Edges; Branch is a real ControlFlowEdge in
        // graph.ControlFlowEdges — the two facts exist side by side without merging.
        Assert.Contains(graph.Edges, e => e.Kind == KnowledgeEdgeKind.Calls);
        Assert.Contains(graph.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Branch);
        Assert.DoesNotContain(graph.Edges, e => e.SourceId == decision.Id);
        Assert.DoesNotContain(graph.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Branch && e.SourceNodeId == caller.Id);
    }

    // ---- 15: Control-flow and ExecutionPath remain distinguishable ----

    [Fact]
    public void ControlFlowEdges_NeverAppearInQueryOutgoingEdges_PathTraversalUnaffected()
    {
        var caller = MethodDecl("Sample.Order.Process(int)", "Sample.Order");
        var callee = MethodDecl("Sample.Order.Approve()", "Sample.Order");
        var invocation = Invocation("Sample.Order.Process(int)", "Sample.Order.Approve()", "Approve", InvocationKind.InstanceMethod);
        var decision = CfNode("Sample.Order.Process(int)#cf:0", ControlFlowNodeKind.Decision);
        var trueBranch = CfNode("Sample.Order.Process(int)#cf:1", ControlFlowNodeKind.TrueBranch);
        var branchEdge = CfEdge("Sample.Order.Process(int)#cf:0", "Sample.Order.Process(int)#cf:1", ControlFlowEdgeKind.Branch);

        var code = CodeResult(
            types: [TypeDecl("Sample.Order")],
            methods: [caller, callee],
            invocations: [invocation],
            controlFlowNodes: [decision, trueBranch],
            controlFlowEdges: [branchEdge]);

        var graph = Build(code: code);
        var query = new KnowledgeGraphQuery(graph);

        // KnowledgeGraphQuery only ever knows about graph.Edges — a Branch edge in the separate
        // ControlFlowEdges list can never surface via GetOutgoing/FindPath/GetReachable.
        var outgoing = query.GetOutgoing("Sample.Order.Process(int)");
        Assert.Contains(outgoing, e => e.Kind == KnowledgeEdgeKind.Calls);
        Assert.DoesNotContain(outgoing, e => e.TargetId == "Sample.Order.Process(int)#cf:0" || e.TargetId == "Sample.Order.Process(int)#cf:1");

        var path = query.FindPath("Sample.Order.Process(int)", "Sample.Order.Approve()");
        Assert.NotNull(path);
        Assert.DoesNotContain(path, id => id.Contains("#cf:"));
    }

    // ---- 16: Existing KnowledgeGraph queries continue to behave correctly ----

    [Fact]
    public void ExistingQueries_GetNeighborsAndGetReachable_UnaffectedByControlFlowEvidence()
    {
        var caller = MethodDecl("Sample.Order.Process(int)", "Sample.Order");
        var callee = MethodDecl("Sample.Order.Approve()", "Sample.Order");
        var invocation = Invocation("Sample.Order.Process(int)", "Sample.Order.Approve()", "Approve", InvocationKind.InstanceMethod);
        var decision = CfNode("Sample.Order.Process(int)#cf:0", ControlFlowNodeKind.Decision);

        var code = CodeResult(types: [TypeDecl("Sample.Order")], methods: [caller, callee], invocations: [invocation], controlFlowNodes: [decision]);
        var graph = Build(code: code);
        var query = new KnowledgeGraphQuery(graph);

        var neighbors = query.GetNeighbors("Sample.Order.Process(int)");
        Assert.Contains(neighbors, n => n.Id == "Sample.Order.Approve()");
        Assert.DoesNotContain(neighbors, n => n.Id == "Sample.Order.Process(int)#cf:0");

        var reachable = query.GetReachable("Sample.Order.Process(int)", 5);
        Assert.Contains(reachable, n => n.Id == "Sample.Order.Approve()");
        Assert.DoesNotContain(reachable, n => n.Id == "Sample.Order.Process(int)#cf:0");
    }

    [Fact]
    public void KnowledgeGraphFilters_PreserveControlFlowLists_Unchanged()
    {
        var decision = CfNode("Sample.Order.Process(int)#cf:0", ControlFlowNodeKind.Decision);
        var code = CodeResult(types: [TypeDecl("Sample.Order")], methods: [MethodDecl("Sample.Order.Process(int)", "Sample.Order")], controlFlowNodes: [decision]);
        var graph = Build(code: code);

        var filtered = KnowledgeGraphFilters.ByNodeKinds(graph, new HashSet<KnowledgeNodeKind> { KnowledgeNodeKind.Method });

        Assert.Single(filtered.ControlFlowNodes);
        Assert.Equal(graph.ControlFlowNodes, filtered.ControlFlowNodes);
    }

    // ---- 17: Empty control-flow collections remain valid ----

    [Fact]
    public void EmptyControlFlowCollections_AreAValidState_DoNotAlterExistingBehavior()
    {
        var caller = MethodDecl("Sample.Order.Process(int)", "Sample.Order");
        var callee = MethodDecl("Sample.Order.Approve()", "Sample.Order");
        var invocation = Invocation("Sample.Order.Process(int)", "Sample.Order.Approve()", "Approve", InvocationKind.InstanceMethod);
        var code = CodeResult(types: [TypeDecl("Sample.Order")], methods: [caller, callee], invocations: [invocation]);

        var graph = Build(code: code);

        Assert.Empty(graph.ControlFlowNodes);
        Assert.Empty(graph.ControlFlowEdges);
        Assert.Contains(graph.Edges, e => e.Kind == KnowledgeEdgeKind.Calls);
    }

    // ---- 18: OrderSystem remains unaffected (no control-flow constructs present) ----

    [Fact]
    public void OrderSystem_HasOnlyReturnEvidence_NoDecisionBranchOrMerge_MatchingItsRealSource()
    {
        // OrderSystem's own source contains no if/switch/loop/try-catch construct (Phase 7-4D-3A
        // finding, still true) — but it DOES contain two plain "return ...;" statements
        // (OrderRepository.BuildActiveOrdersQuery/BuildDynamicReport), so Phase 7-4D-3B-2A's
        // extractor correctly produces two Return nodes and nothing else. This is confirmed here at
        // the KnowledgeGraph level rather than assumed — the correct, evidence-accurate result is
        // "some control-flow evidence, but no branching," not "none at all."
        var overview = new ProjectOverview(FindSampleRoot(), ["C#", "SQL"], 3, 0, 3, []);
        var csharpFiles = new[] { "OrderController.cs", "OrderRepository.cs", "OrderService.cs" };
        var sources = csharpFiles.ToDictionary(f => f, f => File.ReadAllText(Path.Combine(FindSampleRoot(), f)));
        var code = Analyzers.CSharp.CSharpAnalyzer.AnalyzeSources(sources);

        Assert.Equal(2, code.ControlFlowNodes.Count);
        Assert.All(code.ControlFlowNodes, n => Assert.Equal(ControlFlowNodeKind.Return, n.Kind));
        Assert.Empty(code.ControlFlowEdges);

        var graph = KnowledgeGraphBuilder.Build(overview, code, SqlResult(), Graph.GraphBuilder.Build(code, SqlResult()));
        Assert.Equal(2, graph.ControlFlowNodes.Count);
        Assert.All(graph.ControlFlowNodes, n => Assert.Equal(ControlFlowNodeKind.Return, n.Kind));
        Assert.Empty(graph.ControlFlowEdges);
        Assert.DoesNotContain(graph.ControlFlowNodes, n => n.Kind is ControlFlowNodeKind.Decision or ControlFlowNodeKind.TrueBranch or ControlFlowNodeKind.FalseBranch or ControlFlowNodeKind.Merge);
    }

    private static string FindSampleRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "samples", "OrderSystem");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate samples/OrderSystem relative to the test run directory.");
    }
}
