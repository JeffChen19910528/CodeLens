using System.Reflection;
using Pia.Core.Models;

namespace Pia.Analyzers.CSharp.Tests;

/// <summary>
/// Phase 7-4D-3B-1: pure Core-model tests for the new control-flow evidence types
/// (<see cref="ControlFlowNode"/>/<see cref="ControlFlowEdge"/>/<see cref="BranchCondition"/>/
/// <see cref="ControlFlowNodeKind"/>/<see cref="ControlFlowEdgeKind"/>). These types are not yet
/// produced or consumed by any analyzer, the Knowledge Graph, or any documentation generator — this
/// file verifies only that the data structures themselves are correct, immutable, and evidence-
/// backed. No if/else/switch/loop/try-catch *extraction* is tested here; that belongs to a future
/// phase once <c>CSharpSemanticWalker</c> actually produces these facts. Placed in
/// <c>Pia.Analyzers.CSharp.Tests</c> (rather than a new <c>Pia.Core.Tests</c> project, which does not
/// exist in this repository) since that project already references <c>Pia.Core</c> directly and is
/// where the future Roslyn control-flow extraction phase will naturally add its own tests alongside
/// these.
/// </summary>
public class ControlFlowEvidenceModelTests
{
    private static SourceEvidence Evidence(int line = 10) => new("Order.cs", line, line, 1, 40);

    // ---- Test 1: ControlFlowNode creation ----

    [Fact]
    public void ControlFlowNode_Decision_PreservesIdKindAndEvidence()
    {
        var evidence = Evidence();
        var node = new ControlFlowNode("cf:decision:1", ControlFlowNodeKind.Decision, evidence, null);

        Assert.Equal("cf:decision:1", node.Id);
        Assert.Equal(ControlFlowNodeKind.Decision, node.Kind);
        Assert.Equal(evidence, node.Evidence);
    }

    // ---- Test 2: BranchCondition creation ----

    [Fact]
    public void BranchCondition_PreservesExactSourceTextVerbatim()
    {
        var evidence = Evidence();
        var condition = new BranchCondition("order.Amount > 10000", evidence);

        Assert.Equal("order.Amount > 10000", condition.Expression);
        Assert.Equal(evidence, condition.Evidence);
    }

    [Fact]
    public void BranchCondition_NeverParaphrasedOrClassified_ByTheModelItself()
    {
        // The model is a plain data holder — it has no method that could evaluate, simplify, or
        // relabel Expression. This is verified by asserting round-trip equality: constructing from
        // and reading back the same raw text never differs.
        const string raw = "customer != null";
        var condition = new BranchCondition(raw, Evidence());

        Assert.Same(raw, condition.Expression);
        Assert.DoesNotContain("High Value", condition.Expression, StringComparison.OrdinalIgnoreCase);
    }

    // ---- Test 3: ControlFlowEdge creation (Decision -> TrueBranch) ----

    [Fact]
    public void ControlFlowEdge_DecisionToTrueBranch_PreservesAllValues()
    {
        var evidence = Evidence();
        var edge = new ControlFlowEdge("cf:decision:1", "cf:true:1", ControlFlowEdgeKind.Branch, evidence);

        Assert.Equal("cf:decision:1", edge.SourceNodeId);
        Assert.Equal("cf:true:1", edge.TargetNodeId);
        Assert.Equal(ControlFlowEdgeKind.Branch, edge.Kind);
        Assert.Equal(evidence, edge.Evidence);
    }

    [Fact]
    public void ControlFlowEdge_ReferencesNodesByIdOnly_NeverEmbedsNodeObjects()
    {
        // Structural check: the edge's own properties are exactly SourceNodeId/TargetNodeId/Kind/
        // Evidence — no ControlFlowNode-typed property exists anywhere on the edge.
        var properties = typeof(ControlFlowEdge).GetProperties();
        Assert.DoesNotContain(properties, p => p.PropertyType == typeof(ControlFlowNode));
        Assert.Contains(properties, p => p.Name == "SourceNodeId" && p.PropertyType == typeof(string));
        Assert.Contains(properties, p => p.Name == "TargetNodeId" && p.PropertyType == typeof(string));
    }

    // ---- Test 4: LoopBack ----

    [Fact]
    public void ControlFlowEdge_LoopBodyToLoopStart_RepresentsLoopBack()
    {
        var edge = new ControlFlowEdge("cf:loopbody:1", "cf:loopstart:1", ControlFlowEdgeKind.LoopBack, Evidence());

        Assert.Equal(ControlFlowEdgeKind.LoopBack, edge.Kind);
        Assert.Equal("cf:loopbody:1", edge.SourceNodeId);
        Assert.Equal("cf:loopstart:1", edge.TargetNodeId);
    }

    [Fact]
    public void ControlFlowNode_LoopStartBodyExit_AllConstructible()
    {
        var loopStart = new ControlFlowNode("cf:loopstart:1", ControlFlowNodeKind.LoopStart, Evidence(), null);
        var loopBody = new ControlFlowNode("cf:loopbody:1", ControlFlowNodeKind.LoopBody, Evidence(), null);
        var loopExit = new ControlFlowNode("cf:loopexit:1", ControlFlowNodeKind.LoopExit, Evidence(), null);

        Assert.Equal(ControlFlowNodeKind.LoopStart, loopStart.Kind);
        Assert.Equal(ControlFlowNodeKind.LoopBody, loopBody.Kind);
        Assert.Equal(ControlFlowNodeKind.LoopExit, loopExit.Kind);
    }

    [Fact]
    public void ControlFlowEdge_LoopBodyToLoopExit_RepresentsLoopExit()
    {
        var edge = new ControlFlowEdge("cf:loopbody:1", "cf:loopexit:1", ControlFlowEdgeKind.LoopExit, Evidence());
        Assert.Equal(ControlFlowEdgeKind.LoopExit, edge.Kind);
    }

    // ---- Test 5: ExceptionPath ----

    [Fact]
    public void ControlFlowEdge_TryBlockToCatchBlock_RepresentsExceptionPath()
    {
        var edge = new ControlFlowEdge("cf:try:1", "cf:catch:1", ControlFlowEdgeKind.ExceptionPath, Evidence());

        Assert.Equal(ControlFlowEdgeKind.ExceptionPath, edge.Kind);
        Assert.Equal("cf:try:1", edge.SourceNodeId);
        Assert.Equal("cf:catch:1", edge.TargetNodeId);
    }

    [Fact]
    public void ControlFlowNode_TryCatchFinally_AllConstructible()
    {
        var tryBlock = new ControlFlowNode("cf:try:1", ControlFlowNodeKind.TryBlock, Evidence(), null);
        var catchBlock = new ControlFlowNode("cf:catch:1", ControlFlowNodeKind.CatchBlock, Evidence(), null);
        var finallyBlock = new ControlFlowNode("cf:finally:1", ControlFlowNodeKind.Finally, Evidence(), null);

        Assert.Equal(ControlFlowNodeKind.TryBlock, tryBlock.Kind);
        Assert.Equal(ControlFlowNodeKind.CatchBlock, catchBlock.Kind);
        Assert.Equal(ControlFlowNodeKind.Finally, finallyBlock.Kind);
    }

    // ---- Test 6: Return ----

    [Fact]
    public void ControlFlowNode_Return_ConstructibleWithRealSourceEvidence()
    {
        var evidence = Evidence(42);
        var node = new ControlFlowNode("cf:return:1", ControlFlowNodeKind.Return, evidence, null);

        Assert.Equal(ControlFlowNodeKind.Return, node.Kind);
        Assert.Equal(evidence, node.Evidence);
        Assert.Null(node.Condition);
    }

    // ---- Test 7: Throw ----

    [Fact]
    public void ControlFlowNode_Throw_ConstructibleWithRealSourceEvidence()
    {
        var evidence = Evidence(43);
        var node = new ControlFlowNode("cf:throw:1", ControlFlowNodeKind.Throw, evidence, null);

        Assert.Equal(ControlFlowNodeKind.Throw, node.Kind);
        Assert.Equal(evidence, node.Evidence);
    }

    // ---- Test 8: Immutability ----

    [Theory]
    [InlineData(typeof(ControlFlowNode))]
    [InlineData(typeof(ControlFlowEdge))]
    [InlineData(typeof(BranchCondition))]
    public void Models_ExposeNoMutablePublicSetters(Type type)
    {
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            var setter = property.GetSetMethod(nonPublic: false);
            Assert.True(setter is null || setter.ReturnParameter.GetRequiredCustomModifiers().Any(m => m.Name == "IsExternalInit"),
                $"{type.Name}.{property.Name} exposes a mutable public setter.");
        }
    }

    [Fact]
    public void Models_AreSealedRecordTypes()
    {
        Assert.True(typeof(ControlFlowNode).IsSealed);
        Assert.True(typeof(ControlFlowEdge).IsSealed);
        Assert.True(typeof(BranchCondition).IsSealed);
    }

    // ---- Test 9: No Roslyn dependency ----

    [Fact]
    public void PiaCore_HasNoRoslynDependency()
    {
        var coreAssembly = typeof(ControlFlowNode).Assembly;
        var referencedAssemblyNames = coreAssembly.GetReferencedAssemblies().Select(a => a.Name).ToList();

        Assert.DoesNotContain(referencedAssemblyNames, name => name is not null && name.Contains("CodeAnalysis", StringComparison.Ordinal));
        Assert.Equal("Pia.Core", coreAssembly.GetName().Name);
    }

    // ---- Test 10: Determinism ----

    [Fact]
    public void ControlFlowNode_EquivalentConstruction_ProducesEqualValues()
    {
        var evidenceA = new SourceEvidence("Order.cs", 10, 10, 1, 40);
        var evidenceB = new SourceEvidence("Order.cs", 10, 10, 1, 40);
        var conditionA = new BranchCondition("order.Amount > 10000", evidenceA);
        var conditionB = new BranchCondition("order.Amount > 10000", evidenceB);

        var nodeA = new ControlFlowNode("cf:decision:1", ControlFlowNodeKind.Decision, evidenceA, conditionA);
        var nodeB = new ControlFlowNode("cf:decision:1", ControlFlowNodeKind.Decision, evidenceB, conditionB);

        Assert.Equal(nodeA, nodeB);
        Assert.Equal(nodeA.GetHashCode(), nodeB.GetHashCode());
    }

    [Fact]
    public void ControlFlowEdge_EquivalentConstruction_ProducesEqualValues()
    {
        var edgeA = new ControlFlowEdge("cf:decision:1", "cf:true:1", ControlFlowEdgeKind.Branch, new SourceEvidence("Order.cs", 10, 10, 1, 40));
        var edgeB = new ControlFlowEdge("cf:decision:1", "cf:true:1", ControlFlowEdgeKind.Branch, new SourceEvidence("Order.cs", 10, 10, 1, 40));

        Assert.Equal(edgeA, edgeB);
        Assert.Equal(edgeA.GetHashCode(), edgeB.GetHashCode());
    }

    // ---- No duplicate taxonomy / no semantic inference guards ----

    [Fact]
    public void ControlFlowNodeKind_HasExactlyTheMinimalTaxonomy()
    {
        // Phase 8-9 added exactly one member, CaseBranch — see its own doc comment for why reusing
        // TrueBranch/FalseBranch for a switch case would have been a genuine, concrete ambiguity
        // (ActivityDiagramDocumentGenerator already hard-codes "Yes"/"No" labels for those two kinds
        // specifically), not a speculative taxonomy expansion.
        var expected = new[]
        {
            "Decision", "TrueBranch", "FalseBranch", "Merge", "LoopStart", "LoopBody", "LoopExit",
            "TryBlock", "CatchBlock", "Finally", "Return", "Throw", "CaseBranch",
        };

        Assert.Equal(expected, Enum.GetNames<ControlFlowNodeKind>());
    }

    [Fact]
    public void ControlFlowEdgeKind_HasExactlyTheMinimalTaxonomy()
    {
        var expected = new[] { "Branch", "LoopBack", "LoopExit", "Merge", "ExceptionPath" };
        Assert.Equal(expected, Enum.GetNames<ControlFlowEdgeKind>());
    }

    [Fact]
    public void ControlFlowModels_ContainNoSemanticOrBusinessInferenceFields()
    {
        var forbidden = new[] { "IsBusinessRule", "BusinessMeaning", "IsValidation", "IsAuthorization", "Actor", "UseCase", "BusinessProcess", "BusinessRule" };
        var types = new[] { typeof(ControlFlowNode), typeof(ControlFlowEdge), typeof(BranchCondition) };

        foreach (var type in types)
        {
            foreach (var property in type.GetProperties())
            {
                Assert.All(forbidden, term => Assert.DoesNotContain(term, property.Name, StringComparison.Ordinal));
            }
        }
    }

    [Fact]
    public void Condition_IsNullForNonDecisionKinds_WhenProducerFollowsConvention()
    {
        // The type does not enforce this itself (no validation logic was added in this phase) — it
        // is a producer responsibility for the future analyzer phase. This test only documents the
        // convention and confirms the type permits both states (null and populated).
        var returnNode = new ControlFlowNode("cf:return:1", ControlFlowNodeKind.Return, Evidence(), null);
        var decisionNode = new ControlFlowNode("cf:decision:1", ControlFlowNodeKind.Decision, Evidence(), new BranchCondition("x > 0", Evidence()));

        Assert.Null(returnNode.Condition);
        Assert.NotNull(decisionNode.Condition);
    }
}
