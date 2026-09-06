using Pia.Core.Models;
using Xunit;

namespace Pia.Analyzers.CSharp.Tests;

/// <summary>
/// Phase 7-4D-3B-2A (if/if-else/nested-if/merge/return) extended by Phase 8-2 (loops + throw) for
/// the Roslyn producer of <see cref="ControlFlowNode"/>/<see cref="ControlFlowEdge"/> evidence
/// (<see cref="ControlFlowExtractor"/>). <c>switch</c>/<c>try</c>/<c>catch</c>/<c>finally</c>/
/// <c>break</c>/<c>continue</c> remain out of scope, and this file still verifies those constructs
/// produce zero control-flow evidence rather than being silently (and incorrectly) recognized.
/// </summary>
public class ControlFlowExtractionTests
{
    private const string MethodId = "Sample.Order.Process(int)";

    private static CodeAnalysisResult Analyze(string methodBody) => CSharpAnalyzer.AnalyzeSources(new Dictionary<string, string>
    {
        ["Test.cs"] = $$"""
            namespace Sample;
            public class Order
            {
                public void Process(int amount)
                {
            {{methodBody}}
                }
            }
            """,
    });

    // ---- if (no else) ----

    [Fact]
    public void BareIf_ProducesDecisionAndTrueBranchOnly()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        Approve();
                    }
            """);

        Assert.Equal(2, result.ControlFlowNodes.Count);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Decision);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.TrueBranch);
        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.FalseBranch);
        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
    }

    [Fact]
    public void BareIf_ProducesExactlyOneBranchEdge()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        Approve();
                    }
            """);

        var edge = Assert.Single(result.ControlFlowEdges);
        Assert.Equal(ControlFlowEdgeKind.Branch, edge.Kind);

        var decision = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.Decision);
        var trueBranch = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.TrueBranch);
        Assert.Equal(decision.Id, edge.SourceNodeId);
        Assert.Equal(trueBranch.Id, edge.TargetNodeId);
    }

    [Fact]
    public void BareIf_NeverFabricatesAMergePoint()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        Approve();
                    }
                    Save();
            """);

        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
        Assert.DoesNotContain(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Merge);
    }

    // ---- if / else ----

    [Fact]
    public void IfElse_ProducesDecisionTrueBranchFalseBranchAndMerge()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        Approve();
                    }
                    else
                    {
                        Reject();
                    }
            """);

        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Decision);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.TrueBranch);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.FalseBranch);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
    }

    [Fact]
    public void IfElse_BothBranchesConverge_ProducesTwoMergeEdges()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        Approve();
                    }
                    else
                    {
                        Reject();
                    }
            """);

        var mergeEdges = result.ControlFlowEdges.Where(e => e.Kind == ControlFlowEdgeKind.Merge).ToList();
        Assert.Equal(2, mergeEdges.Count);

        var trueBranch = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.TrueBranch);
        var falseBranch = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.FalseBranch);
        var merge = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.Merge);

        Assert.Contains(mergeEdges, e => e.SourceNodeId == trueBranch.Id && e.TargetNodeId == merge.Id);
        Assert.Contains(mergeEdges, e => e.SourceNodeId == falseBranch.Id && e.TargetNodeId == merge.Id);
    }

    [Fact]
    public void IfElse_DecisionHasTwoOutgoingBranchEdges()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        Approve();
                    }
                    else
                    {
                        Reject();
                    }
            """);

        var decision = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.Decision);
        var branchEdges = result.ControlFlowEdges.Where(e => e.SourceNodeId == decision.Id && e.Kind == ControlFlowEdgeKind.Branch).ToList();
        Assert.Equal(2, branchEdges.Count);
    }

    // ---- Asymmetric termination (the spec's own "Return" requirement) ----

    [Fact]
    public void IfElse_TrueBranchReturns_OnlyFalseBranchConnectsToMerge()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        return;
                    }
                    else
                    {
                        Reject();
                    }
            """);

        var merge = Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
        var mergeEdges = result.ControlFlowEdges.Where(e => e.Kind == ControlFlowEdgeKind.Merge).ToList();
        var falseBranch = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.FalseBranch);
        var trueBranch = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.TrueBranch);

        var mergeEdge = Assert.Single(mergeEdges);
        Assert.Equal(falseBranch.Id, mergeEdge.SourceNodeId);
        Assert.Equal(merge.Id, mergeEdge.TargetNodeId);
        Assert.DoesNotContain(mergeEdges, e => e.SourceNodeId == trueBranch.Id);
    }

    [Fact]
    public void IfElse_BothBranchesReturn_NoMergeIsFabricated()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        return;
                    }
                    else
                    {
                        return;
                    }
            """);

        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
        Assert.DoesNotContain(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Merge);
    }

    // ---- Nested if ----

    [Fact]
    public void NestedIf_ProducesTwoStructurallyDistinctDecisions()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        if (amount > 100000)
                        {
                            Escalate();
                        }
                    }
            """);

        var decisions = result.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.Decision).ToList();
        Assert.Equal(2, decisions.Count);
        Assert.NotEqual(decisions[0].Id, decisions[1].Id);
        Assert.NotEqual(decisions[0].Condition!.Expression, decisions[1].Condition!.Expression);
    }

    [Fact]
    public void NestedIf_OuterAndInnerConditionsBothPreserved()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        if (amount > 100000)
                        {
                            Escalate();
                        }
                    }
            """);

        var conditions = result.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.Decision).Select(n => n.Condition!.Expression).ToList();
        Assert.Contains("amount > 10000", conditions);
        Assert.Contains("amount > 100000", conditions);
    }

    [Fact]
    public void ElseIfChain_ProducesTwoIndependentDecisions_NeverMergedIntoOne()
    {
        var result = Analyze("""
                    if (amount > 100000)
                    {
                        Escalate();
                    }
                    else if (amount > 10000)
                    {
                        Approve();
                    }
                    else
                    {
                        Reject();
                    }
            """);

        var decisions = result.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.Decision).ToList();
        Assert.Equal(2, decisions.Count);
    }

    // ---- Return ----

    [Fact]
    public void ConditionalReturn_NeverFallsThroughToFollowingStatement()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        return;
                    }

                    Save();
            """);

        // A bare if produces no merge/false-branch at all, so there is structurally no edge that
        // could ever connect the Return branch onward to Save() — the required behavior.
        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
        Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Return);
        Assert.DoesNotContain(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Merge);
    }

    [Fact]
    public void UnconditionalReturn_ProducesAReturnNode()
    {
        var result = Analyze("""
                    Save();
                    return;
            """);

        var returnNode = Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Return);
        Assert.Equal("Test.cs", returnNode.Evidence.FilePath);
    }

    [Fact]
    public void MultipleReturns_EachProducesItsOwnNode()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        return;
                    }

                    if (amount < 0)
                    {
                        return;
                    }
            """);

        var returnNodes = result.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.Return).ToList();
        Assert.Equal(2, returnNodes.Count);
        Assert.NotEqual(returnNodes[0].Id, returnNodes[1].Id);
    }

    // ---- Exact condition text ----

    [Fact]
    public void Condition_PreservesExactSourceTextVerbatim_NeverParaphrased()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        Approve();
                    }
            """);

        var decision = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.Decision);
        Assert.Equal("amount > 10000", decision.Condition!.Expression);
        Assert.DoesNotContain("High Value", decision.Condition.Expression, StringComparison.OrdinalIgnoreCase);
    }

    // ---- SourceEvidence ----

    [Fact]
    public void AllControlFlowNodes_CarryRealSourceEvidence()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        Approve();
                    }
                    else
                    {
                        Reject();
                    }
            """);

        Assert.All(result.ControlFlowNodes, n =>
        {
            Assert.Equal("Test.cs", n.Evidence.FilePath);
            Assert.True(n.Evidence.StartLine > 0);
        });
    }

    // ---- Deterministic output ----

    [Fact]
    public void RepeatedAnalysis_ProducesIdenticalNodeAndEdgeIds()
    {
        const string body = """
                    if (amount > 10000)
                    {
                        Approve();
                    }
                    else
                    {
                        Reject();
                    }
            """;

        var result1 = Analyze(body);
        var result2 = Analyze(body);

        Assert.Equal(result1.ControlFlowNodes.Select(n => n.Id), result2.ControlFlowNodes.Select(n => n.Id));
        Assert.Equal(result1.ControlFlowEdges.Select(e => (e.SourceNodeId, e.TargetNodeId, e.Kind)), result2.ControlFlowEdges.Select(e => (e.SourceNodeId, e.TargetNodeId, e.Kind)));
    }

    [Fact]
    public void NodeIds_AreStableStringsScopedToTheOwningMethod_NeverRandomGuids()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        Approve();
                    }
            """);

        var decision = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.Decision);
        Assert.StartsWith(MethodId + "#cf:", decision.Id);
        Assert.False(Guid.TryParse(decision.Id, out _));
    }

    // ---- Existing CALLS behavior preserved ----

    [Fact]
    public void CallsInsideABranch_StillProduceOrdinaryInvocationRecords()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        Approve();
                    }
                    else
                    {
                        Reject();
                    }
            """);

        Assert.Contains(result.Invocations, i => i.TargetDisplayName == "Approve");
        Assert.Contains(result.Invocations, i => i.TargetDisplayName == "Reject");
    }

    [Fact]
    public void MethodDeclarations_AreUnaffectedByControlFlowExtraction()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        Approve();
                    }
            """);

        var method = Assert.Single(result.Methods);
        Assert.Equal("Process", method.Name);
    }

    // ---- while ----

    [Fact]
    public void WhileLoop_ProducesLoopStartLoopBodyAndLoopExit()
    {
        var result = Analyze("""
                    while (amount > 0)
                    {
                        amount--;
                    }
            """);

        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.LoopStart);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.LoopBody);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.LoopExit);
        Assert.Equal(3, result.ControlFlowNodes.Count);
    }

    [Fact]
    public void WhileLoop_PreservesExactConditionText()
    {
        var result = Analyze("""
                    while (amount > 0)
                    {
                        amount--;
                    }
            """);

        var loopStart = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.LoopStart);
        Assert.Equal("amount > 0", loopStart.Condition!.Expression);
    }

    [Fact]
    public void WhileLoop_ProducesEntryBranchBackEdgeAndExitEdge()
    {
        var result = Analyze("""
                    while (amount > 0)
                    {
                        amount--;
                    }
            """);

        var loopStart = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.LoopStart);
        var loopBody = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.LoopBody);
        var loopExit = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.LoopExit);

        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Branch && e.SourceNodeId == loopStart.Id && e.TargetNodeId == loopBody.Id);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.LoopBack && e.SourceNodeId == loopBody.Id && e.TargetNodeId == loopStart.Id);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.LoopExit && e.SourceNodeId == loopStart.Id && e.TargetNodeId == loopExit.Id);
        Assert.Equal(3, result.ControlFlowEdges.Count);
    }

    [Fact]
    public void WhileLoop_BodyEndingInReturn_OmitsTheBackEdge_ButKeepsEntryAndExit()
    {
        var result = Analyze("""
                    while (amount > 0)
                    {
                        return;
                    }
            """);

        Assert.DoesNotContain(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.LoopBack);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Branch);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.LoopExit);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Return);
    }

    [Fact]
    public void WhileLoop_BodyEndingInThrow_OmitsTheBackEdge()
    {
        var result = Analyze("""
                    while (amount > 0)
                    {
                        throw new System.InvalidOperationException();
                    }
            """);

        Assert.DoesNotContain(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.LoopBack);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Throw);
    }

    // ---- do/while ----

    [Fact]
    public void DoWhile_BodyIsTheEntryPoint_ItsOnlyIncomingEdgeIsTheLoopBackRepeat()
    {
        var result = Analyze("""
                    do
                    {
                        amount--;
                    }
                    while (amount > 0);
            """);

        var loopBody = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.LoopBody);

        // Unlike while/for/foreach (where LoopStart is the entry and has no incoming edge at all),
        // a do-while's real entry is LoopBody — its only incoming edge is the LoopBack repeat, never
        // an ordinary Branch/Merge, which is what proves it is the construct's true starting point.
        var incoming = result.ControlFlowEdges.Where(e => e.TargetNodeId == loopBody.Id).ToList();
        var incomingEdge = Assert.Single(incoming);
        Assert.Equal(ControlFlowEdgeKind.LoopBack, incomingEdge.Kind);
    }

    [Fact]
    public void DoWhile_ProducesBodyToConditionThenBackEdgeAndExit()
    {
        var result = Analyze("""
                    do
                    {
                        amount--;
                    }
                    while (amount > 0);
            """);

        var loopBody = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.LoopBody);
        var loopStart = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.LoopStart);
        var loopExit = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.LoopExit);

        Assert.Equal("amount > 0", loopStart.Condition!.Expression);
        Assert.Contains(result.ControlFlowEdges, e => e.SourceNodeId == loopBody.Id && e.TargetNodeId == loopStart.Id);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.LoopBack && e.SourceNodeId == loopStart.Id && e.TargetNodeId == loopBody.Id);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.LoopExit && e.SourceNodeId == loopStart.Id && e.TargetNodeId == loopExit.Id);
    }

    [Fact]
    public void DoWhile_BodyAlwaysReturns_TheUnreachableConditionIsNeverFabricated()
    {
        var result = Analyze("""
                    do
                    {
                        return;
                    }
                    while (amount > 0);
            """);

        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.LoopStart);
        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.LoopExit);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.LoopBody);
    }

    // ---- for ----

    [Fact]
    public void ForLoop_WithCondition_ProducesLoopStartConditionBodyAndExit()
    {
        var result = Analyze("""
                    for (var i = 0; i < amount; i++)
                    {
                    }
            """);

        var loopStart = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.LoopStart);
        Assert.Equal("i < amount", loopStart.Condition!.Expression);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.LoopBody);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.LoopExit);
    }

    [Fact]
    public void InfiniteFor_NeverFabricatesALoopExit()
    {
        var result = Analyze("""
                    for (;;)
                    {
                        DoWork();
                    }
            """);

        var loopStart = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.LoopStart);
        Assert.Null(loopStart.Condition);
        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.LoopExit);
        Assert.DoesNotContain(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.LoopExit);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.LoopBack);
    }

    // ---- foreach ----

    [Fact]
    public void ForEachLoop_NeverFabricatesABooleanCondition_ButStillProducesAnExit()
    {
        var result = Analyze("""
                    foreach (var item in new int[0])
                    {
                    }
            """);

        var loopStart = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.LoopStart);
        Assert.Null(loopStart.Condition);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.LoopExit);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.LoopBack);
    }

    // ---- Nested constructs (Phase 8-2's own "must work correctly when nested" requirement) ----

    [Fact]
    public void IfInsideWhile_BothProduceIndependentEvidence()
    {
        var result = Analyze("""
                    while (amount > 0)
                    {
                        if (amount > 10000)
                        {
                            Approve();
                        }
                        amount--;
                    }
            """);

        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.LoopStart);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Decision);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.LoopBack);
    }

    [Fact]
    public void WhileInsideIf_BothProduceIndependentEvidence()
    {
        var result = Analyze("""
                    if (amount > 0)
                    {
                        while (amount > 0)
                        {
                            amount--;
                        }
                    }
            """);

        var decision = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.Decision);
        var loopStart = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.LoopStart);
        Assert.NotEqual(decision.Id, loopStart.Id);
    }

    [Fact]
    public void NestedLoops_EachProducesItsOwnIndependentEvidence()
    {
        var result = Analyze("""
                    while (amount > 0)
                    {
                        for (var i = 0; i < amount; i++)
                        {
                        }
                        amount--;
                    }
            """);

        var loopStarts = result.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.LoopStart).ToList();
        Assert.Equal(2, loopStarts.Count);
        Assert.NotEqual(loopStarts[0].Id, loopStarts[1].Id);
        Assert.Contains(loopStarts, n => n.Condition!.Expression == "amount > 0");
        Assert.Contains(loopStarts, n => n.Condition!.Expression == "i < amount");
    }

    // ---- Determinism (loops) ----

    [Fact]
    public void RepeatedAnalysis_OfALoop_ProducesIdenticalNodeAndEdgeIds()
    {
        const string body = """
                    while (amount > 0)
                    {
                        amount--;
                    }
            """;

        var result1 = Analyze(body);
        var result2 = Analyze(body);

        Assert.Equal(result1.ControlFlowNodes.Select(n => n.Id), result2.ControlFlowNodes.Select(n => n.Id));
        Assert.Equal(
            result1.ControlFlowEdges.Select(e => (e.SourceNodeId, e.TargetNodeId, e.Kind)),
            result2.ControlFlowEdges.Select(e => (e.SourceNodeId, e.TargetNodeId, e.Kind)));
    }

    // ---- throw ----

    [Fact]
    public void ThrowStatement_ProducesAThrowNode()
    {
        var result = Analyze("""
                    if (amount < 0)
                    {
                        throw new System.InvalidOperationException();
                    }
            """);

        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Throw);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Decision);
    }

    [Fact]
    public void IfElse_TrueBranchThrows_OnlyFalseBranchConnectsToMerge()
    {
        // Regression test for the documented Phase 7-4D-3B-2A limitation: throw was not treated as
        // terminal, so a branch ending in throw was incorrectly wired to a fabricated merge/fall-
        // through. Fixed in Phase 8-2.
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        throw new System.InvalidOperationException();
                    }
                    else
                    {
                        Reject();
                    }
            """);

        var merge = Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
        var mergeEdges = result.ControlFlowEdges.Where(e => e.Kind == ControlFlowEdgeKind.Merge).ToList();
        var falseBranch = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.FalseBranch);
        var trueBranch = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.TrueBranch);

        var mergeEdge = Assert.Single(mergeEdges);
        Assert.Equal(falseBranch.Id, mergeEdge.SourceNodeId);
        Assert.Equal(merge.Id, mergeEdge.TargetNodeId);
        Assert.DoesNotContain(mergeEdges, e => e.SourceNodeId == trueBranch.Id);
    }

    [Fact]
    public void IfElse_BothBranchesThrow_NoMergeIsFabricated()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        throw new System.InvalidOperationException("high");
                    }
                    else
                    {
                        throw new System.InvalidOperationException("low");
                    }
            """);

        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
        Assert.DoesNotContain(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Merge);
    }

    [Fact]
    public void IfElse_OneBranchReturnsOtherThrows_NeitherConnectsToAFabricatedMerge()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        return;
                    }
                    else
                    {
                        throw new System.InvalidOperationException();
                    }
            """);

        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
        Assert.DoesNotContain(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Merge);
    }

    [Fact]
    public void MultipleThrows_EachProducesItsOwnNode()
    {
        var result = Analyze("""
                    if (amount > 10000)
                    {
                        throw new System.InvalidOperationException("a");
                    }

                    if (amount < 0)
                    {
                        throw new System.InvalidOperationException("b");
                    }
            """);

        var throwNodes = result.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.Throw).ToList();
        Assert.Equal(2, throwNodes.Count);
        Assert.NotEqual(throwNodes[0].Id, throwNodes[1].Id);
    }

    // ---- Unsupported constructs must not accidentally produce evidence ----

    // ---- switch statement ----

    [Fact]
    public void SwitchStatement_ProducesDecisionAndOneCaseBranchPerSection()
    {
        var result = Analyze("""
                    switch (amount)
                    {
                        case 1:
                            Approve();
                            break;
                        default:
                            Reject();
                            break;
                    }
            """);

        var decision = Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Decision);
        Assert.Equal("amount", decision.Condition!.Expression);

        var caseBranches = result.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.CaseBranch).ToList();
        Assert.Equal(2, caseBranches.Count);
        Assert.Contains(caseBranches, c => c.Condition!.Expression == "1");
        Assert.Contains(caseBranches, c => c.Condition!.Expression == "default");
    }

    [Fact]
    public void SwitchStatement_DecisionHasOneBranchEdgePerSection()
    {
        var result = Analyze("""
                    switch (amount)
                    {
                        case 1:
                            Approve();
                            break;
                        case 2:
                            Reject();
                            break;
                    }
            """);

        var decision = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.Decision);
        var branchEdges = result.ControlFlowEdges.Where(e => e.SourceNodeId == decision.Id && e.Kind == ControlFlowEdgeKind.Branch).ToList();
        Assert.Equal(2, branchEdges.Count);
    }

    [Fact]
    public void SwitchStatement_SectionsEndingInBreak_ConvergeOnAMerge()
    {
        var result = Analyze("""
                    switch (amount)
                    {
                        case 1:
                            Approve();
                            break;
                        default:
                            Reject();
                            break;
                    }
            """);

        var merge = Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
        var mergeEdges = result.ControlFlowEdges.Where(e => e.Kind == ControlFlowEdgeKind.Merge).ToList();
        Assert.Equal(2, mergeEdges.Count);
        Assert.All(mergeEdges, e => Assert.Equal(merge.Id, e.TargetNodeId));
    }

    [Fact]
    public void SwitchStatement_WithNoDefault_NeverFabricatesOne()
    {
        var result = Analyze("""
                    switch (amount)
                    {
                        case 1:
                            Approve();
                            break;
                    }
            """);

        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.CaseBranch && n.Condition!.Expression == "default");
        Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.CaseBranch);
    }

    [Fact]
    public void MultipleLabelsSharingOneSection_ProduceOneCombinedCaseBranch_NeverTwoBodies()
    {
        var result = Analyze("""
                    switch (amount)
                    {
                        case 1:
                        case 2:
                            Approve();
                            break;
                    }
            """);

        var caseBranch = Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.CaseBranch);
        Assert.Equal("1, 2", caseBranch.Condition!.Expression);

        var decision = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.Decision);
        Assert.Single(result.ControlFlowEdges, e => e.SourceNodeId == decision.Id && e.Kind == ControlFlowEdgeKind.Branch);
    }

    [Fact]
    public void EnumCaseLabel_IsPreservedVerbatim()
    {
        var result = Analyze("""
                    switch (status)
                    {
                        case System.DayOfWeek.Monday:
                            Approve();
                            break;
                    }
            """);

        var caseBranch = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.CaseBranch);
        Assert.Equal("System.DayOfWeek.Monday", caseBranch.Condition!.Expression);
    }

    [Fact]
    public void StringCaseLabel_IsPreservedVerbatim()
    {
        var result = Analyze("""
                    switch (name)
                    {
                        case "Active":
                            Approve();
                            break;
                    }
            """);

        var caseBranch = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.CaseBranch);
        Assert.Equal("\"Active\"", caseBranch.Condition!.Expression);
    }

    [Fact]
    public void PatternCaseLabel_IsPreservedVerbatim()
    {
        var result = Analyze("""
                    switch (value)
                    {
                        case int x:
                            Approve();
                            break;
                    }
            """);

        var caseBranch = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.CaseBranch);
        Assert.Equal("int x", caseBranch.Condition!.Expression);
    }

    [Fact]
    public void GuardedCaseLabel_CombinesPatternAndWhenClauseVerbatim()
    {
        var result = Analyze("""
                    switch (value)
                    {
                        case int x when x > 10:
                            Approve();
                            break;
                    }
            """);

        var caseBranch = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.CaseBranch);
        Assert.Equal("int x when (x > 10)", caseBranch.Condition!.Expression);
    }

    [Fact]
    public void ReturnInsideCase_IsTerminal_NeverConnectsToAFabricatedMerge()
    {
        var result = Analyze("""
                    switch (amount)
                    {
                        case 1:
                            return;
                        default:
                            Reject();
                            break;
                    }
            """);

        var merge = Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
        var caseOne = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.CaseBranch && n.Condition!.Expression == "1");
        Assert.DoesNotContain(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Merge && e.SourceNodeId == caseOne.Id);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Return);
    }

    [Fact]
    public void ThrowInsideCase_IsTerminal()
    {
        var result = Analyze("""
                    switch (amount)
                    {
                        case 1:
                            throw new System.InvalidOperationException();
                        default:
                            Reject();
                            break;
                    }
            """);

        var caseOne = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.CaseBranch && n.Condition!.Expression == "1");
        Assert.DoesNotContain(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Merge && e.SourceNodeId == caseOne.Id);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Throw);
    }

    [Fact]
    public void AllSectionsTerminal_NoMergeIsFabricated()
    {
        var result = Analyze("""
                    switch (amount)
                    {
                        case 1:
                            return;
                        default:
                            throw new System.InvalidOperationException();
                    }
            """);

        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
    }

    [Fact]
    public void IfInsideCase_ProducesIndependentEvidence()
    {
        var result = Analyze("""
                    switch (amount)
                    {
                        case 1:
                            if (amount > 100)
                            {
                                Escalate();
                            }
                            break;
                    }
            """);

        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.CaseBranch);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Decision && n.Condition!.Expression == "amount > 100");
    }

    [Fact]
    public void LoopInsideCase_ProducesIndependentEvidence()
    {
        var result = Analyze("""
                    switch (amount)
                    {
                        case 1:
                            while (amount > 0)
                            {
                                amount--;
                            }
                            break;
                    }
            """);

        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.CaseBranch);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.LoopStart);
    }

    [Fact]
    public void TryCatchInsideCase_ProducesIndependentEvidence()
    {
        var result = Analyze("""
                    switch (amount)
                    {
                        case 1:
                            try
                            {
                                Approve();
                            }
                            catch
                            {
                                Reject();
                            }
                            break;
                    }
            """);

        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.CaseBranch);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.TryBlock);
    }

    [Fact]
    public void NestedSwitch_EachProducesItsOwnIndependentEvidence()
    {
        var result = Analyze("""
                    switch (amount)
                    {
                        case 1:
                            switch (status)
                            {
                                case "A":
                                    Approve();
                                    break;
                            }
                            break;
                    }
            """);

        var decisions = result.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.Decision).ToList();
        Assert.Equal(2, decisions.Count);
        Assert.Contains(decisions, d => d.Condition!.Expression == "amount");
        Assert.Contains(decisions, d => d.Condition!.Expression == "status");
    }

    [Fact]
    public void RepeatedAnalysis_OfASwitchStatement_ProducesIdenticalNodeAndEdgeIds()
    {
        const string body = """
                    switch (amount)
                    {
                        case 1:
                            Approve();
                            break;
                        case 2:
                        case 3:
                            Escalate();
                            break;
                        default:
                            Reject();
                            break;
                    }
            """;

        var result1 = Analyze(body);
        var result2 = Analyze(body);

        Assert.Equal(result1.ControlFlowNodes.Select(n => n.Id), result2.ControlFlowNodes.Select(n => n.Id));
        Assert.Equal(
            result1.ControlFlowEdges.Select(e => (e.SourceNodeId, e.TargetNodeId, e.Kind)),
            result2.ControlFlowEdges.Select(e => (e.SourceNodeId, e.TargetNodeId, e.Kind)));
    }

    // ---- switch expression ----

    [Fact]
    public void SwitchExpression_ProducesDecisionAndOneCaseBranchPerArm()
    {
        var result = Analyze("""
                    var result = amount switch
                    {
                        1 => "one",
                        2 => "two",
                        _ => "other",
                    };
            """);

        var decision = Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Decision);
        Assert.Equal("amount", decision.Condition!.Expression);

        var caseBranches = result.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.CaseBranch).ToList();
        Assert.Equal(3, caseBranches.Count);
        Assert.Contains(caseBranches, c => c.Condition!.Expression == "1");
        Assert.Contains(caseBranches, c => c.Condition!.Expression == "2");
    }

    [Fact]
    public void SwitchExpression_DiscardArm_IsRepresentedHonestly()
    {
        var result = Analyze("""
                    var result = amount switch
                    {
                        1 => "one",
                        _ => "other",
                    };
            """);

        var caseBranches = result.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.CaseBranch).ToList();
        Assert.Contains(caseBranches, c => c.Condition!.Expression == "_");
    }

    [Fact]
    public void SwitchExpression_PatternArm_IsPreservedVerbatim()
    {
        var result = Analyze("""
                    var result = value switch
                    {
                        int x => "int",
                        string s => "string",
                        _ => "other",
                    };
            """);

        var caseBranches = result.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.CaseBranch).ToList();
        Assert.Contains(caseBranches, c => c.Condition!.Expression == "int x");
        Assert.Contains(caseBranches, c => c.Condition!.Expression == "string s");
    }

    [Fact]
    public void SwitchExpression_GuardedArm_CombinesPatternAndWhenClauseVerbatim()
    {
        var result = Analyze("""
                    var result = value switch
                    {
                        int x when x > 10 => "big",
                        _ => "other",
                    };
            """);

        var caseBranches = result.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.CaseBranch).ToList();
        Assert.Contains(caseBranches, c => c.Condition!.Expression == "int x when (x > 10)");
    }

    [Fact]
    public void SwitchExpression_ProducesNoMergeNode()
    {
        var result = Analyze("""
                    var result = amount switch
                    {
                        1 => "one",
                        _ => "other",
                    };
            """);

        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
    }

    [Fact]
    public void RepeatedAnalysis_OfASwitchExpression_ProducesIdenticalNodeAndEdgeIds()
    {
        const string body = """
                    var result = amount switch
                    {
                        1 => "one",
                        int x when x > 10 => "big",
                        _ => "other",
                    };
            """;

        var result1 = Analyze(body);
        var result2 = Analyze(body);

        Assert.Equal(result1.ControlFlowNodes.Select(n => n.Id), result2.ControlFlowNodes.Select(n => n.Id));
    }

    // ---- try/catch/finally ----

    [Fact]
    public void TryAlone_WithFinally_ProducesTryBlockAndFinally()
    {
        var result = Analyze("""
                    try
                    {
                        Approve();
                    }
                    finally
                    {
                        Cleanup();
                    }
            """);

        var tryBlock = Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.TryBlock);
        var finallyNode = Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Finally);
        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.CatchBlock);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Branch && e.SourceNodeId == tryBlock.Id && e.TargetNodeId == finallyNode.Id);
    }

    [Fact]
    public void TryCatch_ProducesTryBlockCatchBlockAndExceptionPath()
    {
        var result = Analyze("""
                    try
                    {
                        Approve();
                    }
                    catch
                    {
                        Reject();
                    }
            """);

        var tryBlock = Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.TryBlock);
        var catchBlock = Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.CatchBlock);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.ExceptionPath && e.SourceNodeId == tryBlock.Id && e.TargetNodeId == catchBlock.Id);
        Assert.Null(catchBlock.Condition);
    }

    [Fact]
    public void TryCatch_BothNonTerminal_ConvergeOnAMerge()
    {
        var result = Analyze("""
                    try
                    {
                        Approve();
                    }
                    catch
                    {
                        Reject();
                    }
            """);

        var tryBlock = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.TryBlock);
        var catchBlock = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.CatchBlock);
        var merge = Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);

        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Merge && e.SourceNodeId == tryBlock.Id && e.TargetNodeId == merge.Id);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Merge && e.SourceNodeId == catchBlock.Id && e.TargetNodeId == merge.Id);
    }

    [Fact]
    public void TryFinally_NoCatch_ProducesTryBlockAndFinally_NoMerge()
    {
        var result = Analyze("""
                    try
                    {
                        Approve();
                    }
                    finally
                    {
                        Cleanup();
                    }
            """);

        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
        Assert.Equal(2, result.ControlFlowNodes.Count);
    }

    [Fact]
    public void TryCatchFinally_AllThreeRegionsFlowIntoFinally()
    {
        var result = Analyze("""
                    try
                    {
                        Approve();
                    }
                    catch
                    {
                        Reject();
                    }
                    finally
                    {
                        Cleanup();
                    }
            """);

        var tryBlock = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.TryBlock);
        var catchBlock = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.CatchBlock);
        var finallyNode = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.Finally);

        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Branch && e.SourceNodeId == tryBlock.Id && e.TargetNodeId == finallyNode.Id);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Branch && e.SourceNodeId == catchBlock.Id && e.TargetNodeId == finallyNode.Id);
    }

    [Fact]
    public void MultipleCatchClauses_AreEachRepresentedIndependently_InSourceOrder()
    {
        var result = Analyze("""
                    try
                    {
                        repository.Save();
                    }
                    catch (System.ArgumentException ex)
                    {
                        Log(ex);
                    }
                    catch (System.Exception ex)
                    {
                        Log(ex);
                    }
            """);

        var catches = result.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.CatchBlock).ToList();
        Assert.Equal(2, catches.Count);
        Assert.NotEqual(catches[0].Id, catches[1].Id);
        Assert.Equal("System.ArgumentException", catches[0].Condition!.Expression);
        Assert.Equal("System.Exception", catches[1].Condition!.Expression);

        var tryBlock = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.TryBlock);
        Assert.Equal(2, result.ControlFlowEdges.Count(e => e.Kind == ControlFlowEdgeKind.ExceptionPath && e.SourceNodeId == tryBlock.Id));
    }

    [Fact]
    public void CatchClauseType_IsPreservedVerbatim_AsCondition()
    {
        var result = Analyze("""
                    try
                    {
                        Approve();
                    }
                    catch (System.InvalidOperationException ex)
                    {
                        Log(ex);
                    }
            """);

        var catchBlock = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.CatchBlock);
        Assert.Equal("System.InvalidOperationException", catchBlock.Condition!.Expression);
    }

    [Fact]
    public void CatchClauseWithNoDeclaration_NeverFabricatesAnExceptionType()
    {
        var result = Analyze("""
                    try
                    {
                        Approve();
                    }
                    catch
                    {
                        Reject();
                    }
            """);

        var catchBlock = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.CatchBlock);
        Assert.Null(catchBlock.Condition);
    }

    [Fact]
    public void CatchFilter_IsPreservedVerbatim_CombinedWithTheExceptionType()
    {
        var result = Analyze("""
                    try
                    {
                        Approve();
                    }
                    catch (System.Exception ex) when (ex.Message.Length > 0)
                    {
                        Log(ex);
                    }
            """);

        var catchBlock = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.CatchBlock);
        Assert.Equal("System.Exception when (ex.Message.Length > 0)", catchBlock.Condition!.Expression);
    }

    // ---- throw inside try/catch/finally ----

    [Fact]
    public void ThrowInsideTry_ProducesAThrowNode_TryStillProducesItsExceptionPaths()
    {
        var result = Analyze("""
                    try
                    {
                        throw new System.InvalidOperationException();
                    }
                    catch
                    {
                        Reject();
                    }
            """);

        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Throw);
        var tryBlock = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.TryBlock);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.ExceptionPath && e.SourceNodeId == tryBlock.Id);

        // The try body always-throws, so it never merges — but the ExceptionPath into the catch
        // still exists, since an exception can occur at any point in the try body regardless of
        // its last statement.
        var merge = result.ControlFlowNodes.SingleOrDefault(n => n.Kind == ControlFlowNodeKind.Merge);
        if (merge is not null)
        {
            Assert.DoesNotContain(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Merge && e.TargetNodeId == merge.Id && e.SourceNodeId == tryBlock.Id);
        }
    }

    [Fact]
    public void ThrowInsideCatch_IsTerminal_CatchNeverMergesWithoutFinally()
    {
        var result = Analyze("""
                    try
                    {
                        Approve();
                    }
                    catch
                    {
                        throw;
                    }
            """);

        // try is non-terminal, catch is terminal (rethrow) -> a Merge is still created (for the try
        // path alone), but the catch never connects to it.
        var merge = Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
        var catchBlock = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.CatchBlock);
        Assert.DoesNotContain(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Merge && e.SourceNodeId == catchBlock.Id);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Merge && e.TargetNodeId == merge.Id);
    }

    [Fact]
    public void ThrowInsideFinally_StillProducesAThrowNode()
    {
        var result = Analyze("""
                    try
                    {
                        Approve();
                    }
                    finally
                    {
                        throw new System.InvalidOperationException();
                    }
            """);

        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Throw);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Finally);
    }

    [Fact]
    public void BothTryAndCatchThrow_WithNoFinally_NoMergeIsFabricated()
    {
        var result = Analyze("""
                    try
                    {
                        throw new System.InvalidOperationException("a");
                    }
                    catch
                    {
                        throw new System.InvalidOperationException("b");
                    }
            """);

        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
    }

    // ---- return inside try, with finally ----

    [Fact]
    public void ReturnInsideTry_WithFinally_FinallyStillReachable_NotFabricatedUnreachable()
    {
        var result = Analyze("""
                    try
                    {
                        return;
                    }
                    finally
                    {
                        Cleanup();
                    }
            """);

        var tryBlock = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.TryBlock);
        var finallyNode = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.Finally);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Branch && e.SourceNodeId == tryBlock.Id && e.TargetNodeId == finallyNode.Id);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Return);
    }

    [Fact]
    public void ReturnInsideTry_NoFinally_NoCatchNonTerminal_StillConverges()
    {
        var result = Analyze("""
                    try
                    {
                        return;
                    }
                    catch
                    {
                        Reject();
                    }
            """);

        var merge = Assert.Single(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
        var tryBlock = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.TryBlock);
        var catchBlock = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.CatchBlock);

        // try is terminal (return) -> no merge edge from it; catch is non-terminal -> merges.
        Assert.DoesNotContain(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Merge && e.SourceNodeId == tryBlock.Id);
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Merge && e.SourceNodeId == catchBlock.Id && e.TargetNodeId == merge.Id);
    }

    // ---- nested try/catch ----

    [Fact]
    public void NestedTryCatch_EachProducesItsOwnIndependentEvidence()
    {
        var result = Analyze("""
                    try
                    {
                        try
                        {
                            Approve();
                        }
                        catch (System.ArgumentException ex)
                        {
                            Log(ex);
                        }
                    }
                    catch (System.Exception ex)
                    {
                        Log(ex);
                    }
            """);

        var tryBlocks = result.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.TryBlock).ToList();
        var catchBlocks = result.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.CatchBlock).ToList();
        Assert.Equal(2, tryBlocks.Count);
        Assert.Equal(2, catchBlocks.Count);
        Assert.Contains(catchBlocks, c => c.Condition!.Expression == "System.ArgumentException");
        Assert.Contains(catchBlocks, c => c.Condition!.Expression == "System.Exception");
    }

    [Fact]
    public void IfInsideTry_AndTryInsideIf_BothProduceIndependentEvidence()
    {
        var result = Analyze("""
                    if (amount > 0)
                    {
                        try
                        {
                            Approve();
                        }
                        catch
                        {
                            Reject();
                        }
                    }
            """);

        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Decision);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.TryBlock);
        Assert.Contains(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.CatchBlock);
    }

    // ---- Determinism ----

    [Fact]
    public void RepeatedAnalysis_OfATryCatchFinally_ProducesIdenticalNodeAndEdgeIds()
    {
        const string body = """
                    try
                    {
                        repository.Save();
                    }
                    catch (System.ArgumentException ex)
                    {
                        Log(ex);
                    }
                    catch (System.Exception ex)
                    {
                        Log(ex);
                        throw;
                    }
                    finally
                    {
                        repository.Close();
                    }
            """;

        var result1 = Analyze(body);
        var result2 = Analyze(body);

        Assert.Equal(result1.ControlFlowNodes.Select(n => n.Id), result2.ControlFlowNodes.Select(n => n.Id));
        Assert.Equal(
            result1.ControlFlowEdges.Select(e => (e.SourceNodeId, e.TargetNodeId, e.Kind)),
            result2.ControlFlowEdges.Select(e => (e.SourceNodeId, e.TargetNodeId, e.Kind)));
    }

    // ---- End-to-end fixture (Phase 8-7's own example) ----

    [Fact]
    public void EndToEndFixture_TryTwoCatchesFinally_ProducesTheExpectedShape()
    {
        var result = Analyze("""
                    try
                    {
                        repository.Save();
                    }
                    catch (System.ArgumentException ex)
                    {
                        logger.Error(ex);
                    }
                    catch (System.Exception ex)
                    {
                        logger.Error(ex);
                        throw;
                    }
                    finally
                    {
                        repository.Close();
                    }
            """);

        var tryBlock = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.TryBlock);
        var catches = result.ControlFlowNodes.Where(n => n.Kind == ControlFlowNodeKind.CatchBlock).ToList();
        var finallyNode = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.Finally);
        var throwNode = result.ControlFlowNodes.Single(n => n.Kind == ControlFlowNodeKind.Throw);

        Assert.Equal(2, catches.Count);
        Assert.Equal(2, result.ControlFlowEdges.Count(e => e.Kind == ControlFlowEdgeKind.ExceptionPath && e.SourceNodeId == tryBlock.Id));
        Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Branch && e.SourceNodeId == tryBlock.Id && e.TargetNodeId == finallyNode.Id);
        Assert.All(catches, c => Assert.Contains(result.ControlFlowEdges, e => e.Kind == ControlFlowEdgeKind.Branch && e.SourceNodeId == c.Id && e.TargetNodeId == finallyNode.Id));
        Assert.NotNull(throwNode);
        Assert.DoesNotContain(result.ControlFlowNodes, n => n.Kind == ControlFlowNodeKind.Merge);
    }

    [Fact]
    public void MethodWithNoBody_ProducesNoControlFlowEvidence()
    {
        var result = CSharpAnalyzer.AnalyzeSources(new Dictionary<string, string>
        {
            ["Test.cs"] = """
                namespace Sample;
                public interface IOrder
                {
                    void Process(int amount);
                }
                """,
        });

        Assert.Empty(result.ControlFlowNodes);
        Assert.Empty(result.ControlFlowEdges);
    }
}
