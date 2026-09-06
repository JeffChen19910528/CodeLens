using Pia.AI.Documentation;
using Pia.AI.Documentation.Diagrams;
using Pia.AI.Interpretation;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;

namespace Pia.AI.Tests;

/// <summary>
/// Phase 7-4D-3C tests against small hand-built <see cref="SystemUnderstanding.SystemUnderstanding"/>
/// instances: <see cref="ActivityDiagramDocumentGenerator"/> is a pure, no-AI, deterministic
/// projection of already-existing control-flow evidence — it never reconstructs control flow from
/// CALLS, ExecutionPath, method/line ordering, or AI inference.
/// </summary>
public class ActivityDiagramDocumentGeneratorTests
{
    private const string MethodId = "Sample.Order.Process(int)";
    private const string OtherMethodId = "Sample.Order.Cancel()";

    private static ControlFlowNode CfNode(string id, ControlFlowNodeKind kind, BranchCondition? condition = null, string file = "Test.cs", int line = 1) =>
        new(id, kind, new SourceEvidence(file, line, line, 1, 1), condition);

    private static ControlFlowEdge CfEdge(string sourceId, string targetId, ControlFlowEdgeKind kind, string file = "Test.cs", int line = 1) =>
        new(sourceId, targetId, kind, new SourceEvidence(file, line, line, 1, 1));

    private static BranchCondition Condition(string expression, string file = "Test.cs", int line = 1) =>
        new(expression, new SourceEvidence(file, line, line, 1, 1));

    private static KnowledgeGraph SampleGraph(IReadOnlyList<ControlFlowNode>? controlFlowNodes = null, IReadOnlyList<ControlFlowEdge>? controlFlowEdges = null) => Graph(
        [Node("Sample.Order", KnowledgeNodeKind.Class, "Order"), Node(MethodId, KnowledgeNodeKind.Method, "Process")],
        [],
        controlFlowNodes, controlFlowEdges);

    private static SystemUnderstanding.SystemUnderstanding BuildUnderstanding(KnowledgeGraph? graph = null) =>
        SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph ?? SampleGraph()),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            new BusinessProcess.BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

    private static Document GenerateActivity(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest? request = null) =>
        new ActivityDiagramDocumentGenerator().Generate(understanding, request ?? new DocumentGenerationRequest(Type: DocumentType.ActivityDiagram));

    private static DocumentGenerationResult GenerateValidated(SystemUnderstanding.SystemUnderstanding understanding) =>
        DocumentGenerationService.Generate(understanding, new DocumentGenerationRequest(Type: DocumentType.ActivityDiagram), new ActivityDiagramDocumentGenerator());

    // ---- Structure ----

    [Fact]
    public void DocumentType_ActivityDiagram_Exists()
    {
        Assert.True(Enum.IsDefined(DocumentType.ActivityDiagram));
    }

    [Fact]
    public void Generate_ProducesADocumentOfTypeActivityDiagram()
    {
        var document = GenerateActivity(BuildUnderstanding());
        Assert.Equal(DocumentType.ActivityDiagram, document.DocumentType);
    }

    [Fact]
    public void Generate_Produces12SectionsInFixedOrder()
    {
        var document = GenerateActivity(BuildUnderstanding());
        var expectedIds = new[]
        {
            "activity-diagram-overview", "methods-analyzed", "decisions", "branches", "merges", "loops",
            "returns", "throws", "exception-handling", "switch", "unknowns-limitations", "evidence-traceability",
        };
        Assert.Equal(expectedIds, document.Sections.OrderBy(s => s.Order).Select(s => s.Id).ToArray());
    }

    [Fact]
    public void DocumentGenerationService_Generate_AcceptsTheActivityGeneratorExplicitly()
    {
        var result = GenerateValidated(BuildUnderstanding());
        Assert.Equal(DocumentType.ActivityDiagram, result.Document.DocumentType);
        Assert.Empty(result.Errors);
    }

    // ---- 1. Simple method with Return evidence produces a valid diagram ----

    [Fact]
    public void SimpleReturn_ProducesAValidDiagram()
    {
        var returnNode = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Return);
        var diagrams = ActivityDiagramDocumentGenerator.ProjectActivityDiagrams(StructuralDiscovery.Build(SampleGraph([returnNode])));

        var diagram = Assert.Single(diagrams);
        Assert.Equal(MethodId, diagram.MethodId);
        Assert.Single(diagram.Nodes);
        Assert.False(diagram.HasBranching);
    }

    // ---- 2/3. Decision node + exact condition preserved ----

    [Fact]
    public void Decision_ProducesADecisionNode()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("order.Amount > 10000"));
        var diagrams = ActivityDiagramDocumentGenerator.ProjectActivityDiagrams(StructuralDiscovery.Build(SampleGraph([decision])));

        var diagram = Assert.Single(diagrams);
        Assert.True(diagram.HasBranching);
        Assert.Contains(diagram.Nodes, n => n.Kind == ControlFlowNodeKind.Decision);
    }

    [Fact]
    public void ExactBranchConditionExpression_IsPreserved_NeverRewritten()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("order.Status == OrderStatus.Active"));
        var document = GenerateActivity(BuildUnderstanding(SampleGraph([decision])));

        var section = document.Sections.Single(s => s.Id == "decisions");
        var claim = Assert.Single(section.Claims);
        Assert.Contains("order.Status == OrderStatus.Active", claim.Conclusion.Statement);
        Assert.DoesNotContain("Active order", claim.Conclusion.Statement, StringComparison.OrdinalIgnoreCase);
    }

    // ---- 4. TrueBranch represented correctly ----

    [Fact]
    public void TrueBranch_IsRepresented_ViaTheRealBranchEdge()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("x > 0"));
        var trueBranch = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.TrueBranch);
        var edge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.Branch);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([decision, trueBranch], [edge])));
        var section = document.Sections.Single(s => s.Id == "branches");
        var claim = Assert.Single(section.Claims);
        Assert.Contains("TrueBranch", claim.Conclusion.Statement);
    }

    // ---- 5/6. FalseBranch represented only when real; never fabricated ----

    [Fact]
    public void FalseBranch_IsRepresented_WhenEvidenceExists()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("x > 0"));
        var trueBranch = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.TrueBranch);
        var falseBranch = CfNode($"{MethodId}#cf:2", ControlFlowNodeKind.FalseBranch);
        var trueEdge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.Branch);
        var falseEdge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:2", ControlFlowEdgeKind.Branch);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([decision, trueBranch, falseBranch], [trueEdge, falseEdge])));
        var section = document.Sections.Single(s => s.Id == "branches");
        Assert.Equal(2, section.Claims.Count);
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("FalseBranch"));
    }

    [Fact]
    public void NoFalseBranchEvidence_NeverFabricatesOne()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("x > 0"));
        var trueBranch = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.TrueBranch);
        var edge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.Branch);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([decision, trueBranch], [edge])));
        var diagrams = ActivityDiagramDocumentGenerator.ProjectActivityDiagrams(BuildUnderstanding(SampleGraph([decision, trueBranch], [edge])).Structure);

        Assert.DoesNotContain(diagrams.Single().Nodes, n => n.Kind == ControlFlowNodeKind.FalseBranch);
        Assert.Single(document.Sections.Single(s => s.Id == "branches").Claims);
    }

    // ---- 7. Merge represented correctly ----

    [Fact]
    public void Merge_IsRepresentedWithBothConvergingSources()
    {
        var trueBranch = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.TrueBranch);
        var falseBranch = CfNode($"{MethodId}#cf:2", ControlFlowNodeKind.FalseBranch);
        var merge = CfNode($"{MethodId}#cf:3", ControlFlowNodeKind.Merge);
        var edge1 = CfEdge($"{MethodId}#cf:1", $"{MethodId}#cf:3", ControlFlowEdgeKind.Merge);
        var edge2 = CfEdge($"{MethodId}#cf:2", $"{MethodId}#cf:3", ControlFlowEdgeKind.Merge);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([trueBranch, falseBranch, merge], [edge1, edge2])));
        var section = document.Sections.Single(s => s.Id == "merges");
        var claim = Assert.Single(section.Claims);
        Assert.Contains($"{MethodId}#cf:1", claim.Conclusion.Statement);
        Assert.Contains($"{MethodId}#cf:2", claim.Conclusion.Statement);
    }

    // ---- 8. Return represented as terminal ----

    [Fact]
    public void Return_IsRepresentedAsTerminal()
    {
        var returnNode = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Return);
        var document = GenerateActivity(BuildUnderstanding(SampleGraph([returnNode])));

        var section = document.Sections.Single(s => s.Id == "returns");
        var claim = Assert.Single(section.Claims);
        Assert.Contains("terminal", claim.Conclusion.Statement, StringComparison.OrdinalIgnoreCase);
    }

    // ---- Phase 8-2: Loops ----

    [Fact]
    public void Loop_IsRepresentedInTheLoopsSection_WithItsCondition()
    {
        var loopStart = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.LoopStart, Condition("amount > 0"));
        var loopBody = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.LoopBody);
        var branchEdge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.Branch);
        var backEdge = CfEdge($"{MethodId}#cf:1", $"{MethodId}#cf:0", ControlFlowEdgeKind.LoopBack);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([loopStart, loopBody], [branchEdge, backEdge])));
        var section = document.Sections.Single(s => s.Id == "loops");
        var claim = Assert.Single(section.Claims);

        Assert.Contains("amount > 0", claim.Conclusion.Statement);
        Assert.Contains("has a back-edge", claim.Conclusion.Statement);
        Assert.Equal(ConclusionStatus.Confirmed, claim.Conclusion.Status);
    }

    [Fact]
    public void Loop_WithNoBackEdge_HonestlyReportsNoRepeat()
    {
        var loopBody = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.LoopBody);
        var document = GenerateActivity(BuildUnderstanding(SampleGraph([loopBody])));

        var section = document.Sections.Single(s => s.Id == "loops");
        var claim = Assert.Single(section.Claims);
        Assert.Contains("no back-edge", claim.Conclusion.Statement);
    }

    [Fact]
    public void ForEachLoop_WithNoCondition_NeverFabricatesOne()
    {
        var loopStart = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.LoopStart, condition: null);
        var loopBody = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.LoopBody);
        var branchEdge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.Branch);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([loopStart, loopBody], [branchEdge])));
        var claim = Assert.Single(document.Sections.Single(s => s.Id == "loops").Claims);
        Assert.Contains("no explicit source condition", claim.Conclusion.Statement);
    }

    [Fact]
    public void EntryNodeDetection_IgnoresTheLoopBackEdge_SoLoopStartIsStillTheRecognizedEntryPoint()
    {
        var loopStart = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.LoopStart, Condition("amount > 0"));
        var loopBody = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.LoopBody);
        var loopExit = CfNode($"{MethodId}#cf:2", ControlFlowNodeKind.LoopExit);
        var branchEdge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.Branch);
        var backEdge = CfEdge($"{MethodId}#cf:1", $"{MethodId}#cf:0", ControlFlowEdgeKind.LoopBack);
        var exitEdge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:2", ControlFlowEdgeKind.LoopExit);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([loopStart, loopBody, loopExit], [branchEdge, backEdge, exitEdge])));
        var claim = Assert.Single(document.Sections.Single(s => s.Id == "methods-analyzed").Claims);

        Assert.Contains($"{MethodId}#cf:0 (LoopStart)", claim.Conclusion.Statement);
        Assert.DoesNotContain("(none identified)", claim.Conclusion.Statement);
    }

    [Fact]
    public void Mermaid_RendersLoopStartAsADecisionShape_AndLabelsRepeatAndExitEdges()
    {
        var loopStart = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.LoopStart, Condition("amount > 0"));
        var loopBody = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.LoopBody);
        var loopExit = CfNode($"{MethodId}#cf:2", ControlFlowNodeKind.LoopExit);
        var branchEdge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.Branch);
        var backEdge = CfEdge($"{MethodId}#cf:1", $"{MethodId}#cf:0", ControlFlowEdgeKind.LoopBack);
        var exitEdge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:2", ControlFlowEdgeKind.LoopExit);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([loopStart, loopBody, loopExit], [branchEdge, backEdge, exitEdge])));
        var artifact = document.Sections.Single(s => s.Id == "methods-analyzed").Artifacts.Single();

        Assert.Contains("amount > 0", artifact.Content);
        Assert.Contains("|Repeat|", artifact.Content);
        Assert.Contains("|Exit|", artifact.Content);
    }

    // ---- Phase 8-2: Throw ----

    [Fact]
    public void Throw_IsRepresentedAsTerminal_InItsOwnSection()
    {
        var throwNode = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Throw);
        var document = GenerateActivity(BuildUnderstanding(SampleGraph([throwNode])));

        var section = document.Sections.Single(s => s.Id == "throws");
        var claim = Assert.Single(section.Claims);
        Assert.Contains("terminal", claim.Conclusion.Statement, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ConclusionStatus.Confirmed, claim.Conclusion.Status);
    }

    [Fact]
    public void Mermaid_RendersThrowAsATerminalShape_LikeReturn()
    {
        var throwNode = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Throw);
        var document = GenerateActivity(BuildUnderstanding(SampleGraph([throwNode])));

        var artifact = document.Sections.Single(s => s.Id == "methods-analyzed").Artifacts.Single();
        Assert.Contains("((Throw))", artifact.Content);
    }

    // ---- Phase 8-7: Exception Handling ----

    [Fact]
    public void TryCatchFinally_IsRepresentedInTheExceptionHandlingSection()
    {
        var tryBlock = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.TryBlock);
        var catchBlock = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.CatchBlock, Condition("System.ArgumentException"));
        var finallyNode = CfNode($"{MethodId}#cf:2", ControlFlowNodeKind.Finally);
        var exceptionEdge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.ExceptionPath);
        var tryToFinally = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:2", ControlFlowEdgeKind.Branch);
        var catchToFinally = CfEdge($"{MethodId}#cf:1", $"{MethodId}#cf:2", ControlFlowEdgeKind.Branch);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph(
            [tryBlock, catchBlock, finallyNode], [exceptionEdge, tryToFinally, catchToFinally])));

        var section = document.Sections.Single(s => s.Id == "exception-handling");
        var claim = Assert.Single(section.Claims);
        Assert.Contains("System.ArgumentException", claim.Conclusion.Statement);
        Assert.Contains("finally", claim.Conclusion.Statement, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ConclusionStatus.Confirmed, claim.Conclusion.Status);
        Assert.Contains(claim.Conclusion.Evidence, e => e.NodeId == finallyNode.Id);
    }

    [Fact]
    public void TryWithNoFinally_HonestlyReportsNoFinallyClause()
    {
        var tryBlock = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.TryBlock);
        var catchBlock = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.CatchBlock);
        var exceptionEdge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.ExceptionPath);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([tryBlock, catchBlock], [exceptionEdge])));

        var claim = document.Sections.Single(s => s.Id == "exception-handling").Claims.Single();
        Assert.Contains("no finally clause", claim.Conclusion.Statement);
    }

    [Fact]
    public void CatchWithNoDeclaredType_ReportsHonestly_NeverFabricatesAType()
    {
        var tryBlock = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.TryBlock);
        var catchBlock = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.CatchBlock, condition: null);
        var exceptionEdge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.ExceptionPath);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([tryBlock, catchBlock], [exceptionEdge])));

        var claim = document.Sections.Single(s => s.Id == "exception-handling").Claims.Single();
        Assert.Contains("(unspecified exception type)", claim.Conclusion.Statement);
    }

    [Fact]
    public void MultipleCatchClauses_AreAllListedInTheSameTryClaim()
    {
        var tryBlock = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.TryBlock);
        var catch1 = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.CatchBlock, Condition("System.ArgumentException"));
        var catch2 = CfNode($"{MethodId}#cf:2", ControlFlowNodeKind.CatchBlock, Condition("System.Exception"));
        var edge1 = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.ExceptionPath);
        var edge2 = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:2", ControlFlowEdgeKind.ExceptionPath);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([tryBlock, catch1, catch2], [edge1, edge2])));

        var claim = document.Sections.Single(s => s.Id == "exception-handling").Claims.Single();
        Assert.Contains("System.ArgumentException", claim.Conclusion.Statement);
        Assert.Contains("System.Exception", claim.Conclusion.Statement);
    }

    [Fact]
    public void Mermaid_RendersCatchBlockWithItsExceptionTypeCondition()
    {
        var tryBlock = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.TryBlock);
        var catchBlock = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.CatchBlock, Condition("System.ArgumentException"));
        var edge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.ExceptionPath);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([tryBlock, catchBlock], [edge])));
        var artifact = document.Sections.Single(s => s.Id == "methods-analyzed").Artifacts.Single();

        Assert.Contains("Catch: System.ArgumentException", artifact.Content);
        Assert.Contains("|Exception|", artifact.Content);
    }

    [Fact]
    public void Mermaid_RendersCatchWithNoDeclaredType_AsAny()
    {
        var tryBlock = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.TryBlock);
        var catchBlock = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.CatchBlock, condition: null);
        var edge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.ExceptionPath);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([tryBlock, catchBlock], [edge])));
        var artifact = document.Sections.Single(s => s.Id == "methods-analyzed").Artifacts.Single();

        Assert.Contains("Catch: any", artifact.Content);
    }

    [Fact]
    public void ControlFlowEdges_ForTryCatch_NeverAppearInOrdinaryKnowledgeGraphEdges()
    {
        var tryBlock = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.TryBlock);
        var catchBlock = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.CatchBlock);
        var edge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.ExceptionPath);

        var graph = SampleGraph([tryBlock, catchBlock], [edge]);

        Assert.DoesNotContain(graph.Edges, e => e.SourceId == tryBlock.Id);
        Assert.Contains(graph.ControlFlowEdges, e => e.SourceNodeId == tryBlock.Id && e.Kind == ControlFlowEdgeKind.ExceptionPath);
    }

    // ---- Phase 8-9: Switch / Pattern Matching ----

    [Fact]
    public void SwitchDecision_IsRepresentedInTheSwitchSection_WithEachCaseListed()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("amount"));
        var case1 = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.CaseBranch, Condition("1"));
        var caseDefault = CfNode($"{MethodId}#cf:2", ControlFlowNodeKind.CaseBranch, Condition("default"));
        var edge1 = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.Branch);
        var edge2 = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:2", ControlFlowEdgeKind.Branch);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([decision, case1, caseDefault], [edge1, edge2])));

        var section = document.Sections.Single(s => s.Id == "switch");
        var claim = Assert.Single(section.Claims);
        Assert.Contains("amount", claim.Conclusion.Statement);
        Assert.Contains("1", claim.Conclusion.Statement);
        Assert.Contains("default/discard present: yes", claim.Conclusion.Statement);
        Assert.Equal(ConclusionStatus.Confirmed, claim.Conclusion.Status);
    }

    [Fact]
    public void SwitchWithNoDefault_HonestlyReportsNoDefault_NeverFabricatesOne()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("amount"));
        var case1 = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.CaseBranch, Condition("1"));
        var edge1 = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.Branch);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([decision, case1], [edge1])));

        var claim = document.Sections.Single(s => s.Id == "switch").Claims.Single();
        Assert.Contains("default/discard present: no, not fabricated", claim.Conclusion.Statement);
    }

    [Fact]
    public void IfDecision_IsNeverMistakenForASwitchDecision()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("x > 0"));
        var trueBranch = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.TrueBranch);
        var edge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.Branch);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([decision, trueBranch], [edge])));

        Assert.Empty(document.Sections.Single(s => s.Id == "switch").Claims);
        Assert.Single(document.Sections.Single(s => s.Id == "decisions").Claims);
    }

    [Fact]
    public void Mermaid_RendersCaseBranchWithItsLabelCondition_AsAParallelogram()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("amount"));
        var case1 = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.CaseBranch, Condition("1, 2"));
        var edge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.Branch);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([decision, case1], [edge])));
        var artifact = document.Sections.Single(s => s.Id == "methods-analyzed").Artifacts.Single();

        Assert.Contains("[/\"1, 2\"/]", artifact.Content);
    }

    [Fact]
    public void Mermaid_NeverLabelsACaseBranchEdgeAsYesOrNo()
    {
        // The exact ambiguity this phase's CaseBranch kind exists to avoid: a switch case must
        // never render with the boolean "Yes"/"No" label EdgeLabel reserves for TrueBranch/FalseBranch.
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("amount"));
        var case1 = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.CaseBranch, Condition("1"));
        var edge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.Branch);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([decision, case1], [edge])));
        var artifact = document.Sections.Single(s => s.Id == "methods-analyzed").Artifacts.Single();

        Assert.DoesNotContain("|Yes|", artifact.Content);
        Assert.DoesNotContain("|No|", artifact.Content);
    }

    [Fact]
    public void SwitchExpressionDiscardArm_IsHonestlyReportedAsDefaultPresent()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("amount"));
        var discard = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.CaseBranch, Condition("_"));
        var edge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.Branch);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([decision, discard], [edge])));

        var claim = document.Sections.Single(s => s.Id == "switch").Claims.Single();
        Assert.Contains("default/discard present: yes", claim.Conclusion.Statement);
    }

    // ---- 9. Nested if evidence deterministic ----

    [Fact]
    public void NestedIf_IsRepresentedDeterministically()
    {
        var outer = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("amount > 10000"));
        var inner = CfNode($"{MethodId}#cf:2", ControlFlowNodeKind.Decision, Condition("amount > 100000"));

        var diagrams1 = ActivityDiagramDocumentGenerator.ProjectActivityDiagrams(StructuralDiscovery.Build(SampleGraph([outer, inner])));
        var diagrams2 = ActivityDiagramDocumentGenerator.ProjectActivityDiagrams(StructuralDiscovery.Build(SampleGraph([outer, inner])));

        Assert.Equal(2, diagrams1.Single().Nodes.Count(n => n.Kind == ControlFlowNodeKind.Decision));
        Assert.Equal(diagrams1.Single().Nodes.Select(n => n.Id), diagrams2.Single().Nodes.Select(n => n.Id));
    }

    // ---- 10. Multiple control-flow elements preserve evidence identity ----

    [Fact]
    public void MultipleMethods_EachProducesItsOwnDiagram_WithDistinctEvidence()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("x > 0"));
        var otherReturn = CfNode($"{OtherMethodId}#cf:0", ControlFlowNodeKind.Return);

        var graph = Graph(
            [Node("Sample.Order", KnowledgeNodeKind.Class, "Order"), Node(MethodId, KnowledgeNodeKind.Method, "Process"), Node(OtherMethodId, KnowledgeNodeKind.Method, "Cancel")],
            [], [decision, otherReturn]);

        var diagrams = ActivityDiagramDocumentGenerator.ProjectActivityDiagrams(StructuralDiscovery.Build(graph));

        Assert.Equal(2, diagrams.Count);
        Assert.Contains(diagrams, d => d.MethodId == MethodId && d.HasBranching);
        Assert.Contains(diagrams, d => d.MethodId == OtherMethodId && !d.HasBranching);
    }

    // ---- 11. SourceEvidence remains traceable ----

    [Fact]
    public void SourceEvidence_IsTraceable_ViaMermaidArtifactEvidence()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("x > 0"), file: "Order.cs", line: 12);
        var document = GenerateActivity(BuildUnderstanding(SampleGraph([decision])));

        var artifact = document.Sections.Single(s => s.Id == "methods-analyzed").Artifacts.Single();
        var evidence = Assert.Single(artifact.Evidence);
        Assert.Equal("Order.cs", evidence.Source!.FilePath);
        Assert.Equal(12, evidence.Source.StartLine);
    }

    // ---- 12. Empty control-flow evidence produces a valid honest result ----

    [Fact]
    public void EmptyControlFlowEvidence_ProducesAValidHonestResult()
    {
        var document = GenerateActivity(BuildUnderstanding());

        Assert.Contains("Activity diagrams generated: 0", document.Sections.Single(s => s.Id == "activity-diagram-overview").Summary);
        Assert.Empty(document.Sections.Single(s => s.Id == "methods-analyzed").Claims);
        Assert.Contains("No control-flow evidence was found", document.Sections.Single(s => s.Id == "unknowns-limitations").Summary);
    }

    // ---- 13. Return-only method never produces a fake Decision ----

    [Fact]
    public void ReturnOnlyMethod_NeverProducesAFakeDecision()
    {
        var returnNode = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Return);
        var document = GenerateActivity(BuildUnderstanding(SampleGraph([returnNode])));

        Assert.Empty(document.Sections.Single(s => s.Id == "decisions").Claims);
        Assert.Contains(document.Sections.Single(s => s.Id == "methods-analyzed").Claims, c => c.Conclusion.Statement.Contains("no branching detected"));
    }

    // ---- 14. Deterministic output ----

    [Fact]
    public void RepeatedGeneration_ProducesIdenticalSerializedOutput()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("x > 0"));
        var understanding = BuildUnderstanding(SampleGraph([decision]));

        var document1 = GenerateActivity(understanding);
        var document2 = GenerateActivity(understanding);

        Assert.Equal(DocumentSerializer.ToJson(document1), DocumentSerializer.ToJson(document2));
    }

    // ---- Evidence validation (the real DocumentValidationContext fix) ----

    [Fact]
    public void ControlFlowNodeEvidence_ValidatesAsConfirmed_ThroughTheFullPipeline()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("x > 0"));
        var result = GenerateValidated(BuildUnderstanding(SampleGraph([decision])));

        var claim = result.Document.Sections.Single(s => s.Id == "decisions").Claims.Single();
        Assert.Equal(ConclusionStatus.Confirmed, claim.Conclusion.Status);
        Assert.Equal(ValidationStatus.Validated, claim.Conclusion.ValidationStatus);
    }

    [Fact]
    public void FabricatedControlFlowNodeEvidence_IsRejectedByDocumentValidator()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding());
        var claim = new DocumentClaim("t#1", new Conclusion(
            "x", ConclusionStatus.Confirmed, Confidence.High, [EvidenceReference.ForNode("Sample.Order.Fake()#cf:0")], null, ValidationStatus.Validated, []));

        var validated = DocumentValidator.ValidateClaim(claim, context);
        Assert.NotEqual(ConclusionStatus.Confirmed, validated.Conclusion.Status);
    }

    // ---- No AI / Mermaid validity ----

    [Fact]
    public void Mermaid_ValidFlowchartSyntax_WithDecisionDiamondAndReturnCircle()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("x > 0"));
        var trueBranch = CfNode($"{MethodId}#cf:1", ControlFlowNodeKind.TrueBranch);
        var returnNode = CfNode($"{MethodId}#cf:2", ControlFlowNodeKind.Return);
        var branchEdge = CfEdge($"{MethodId}#cf:0", $"{MethodId}#cf:1", ControlFlowEdgeKind.Branch);

        var document = GenerateActivity(BuildUnderstanding(SampleGraph([decision, trueBranch, returnNode], [branchEdge])));
        var artifact = document.Sections.Single(s => s.Id == "methods-analyzed").Artifacts.Single();

        Assert.StartsWith("flowchart TD", artifact.Content);
        Assert.Contains("{\"x > 0\"}", artifact.Content);
        Assert.Contains("((Return))", artifact.Content);
        Assert.Contains("-->|Yes|", artifact.Content);
    }

    [Fact]
    public void Mermaid_ConditionContainingADoubleQuote_IsEscaped_NeverBreaksDiagramSyntax()
    {
        // A condition like `order.Status == "Active"` is completely ordinary real C# — the
        // Decision diamond wraps its condition text in Mermaid's own double-quote syntax
        // (N0{"..."}), so an embedded, unescaped `"` would break the diagram. This is the one
        // generator that embeds arbitrary source-derived text inside a quoted Mermaid shape at
        // all (Sequence/ERD only ever place fixed vocabulary/identifiers there) — verified here.
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("order.Status == \"Active\""));
        var document = GenerateActivity(BuildUnderstanding(SampleGraph([decision])));
        var artifact = document.Sections.Single(s => s.Id == "methods-analyzed").Artifacts.Single();

        Assert.Contains("order.Status == 'Active'", artifact.Content);
        // Exactly two literal double-quote characters may remain per Decision shape — the diamond's
        // own opening/closing delimiters — never more, which would indicate an unescaped condition.
        var quoteCount = artifact.Content.Count(c => c == '"');
        Assert.Equal(2, quoteCount);
    }

    [Fact]
    public void Mermaid_DeterministicAliases()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("x > 0"));
        var document1 = GenerateActivity(BuildUnderstanding(SampleGraph([decision])));
        var document2 = GenerateActivity(BuildUnderstanding(SampleGraph([decision])));

        var artifact1 = document1.Sections.Single(s => s.Id == "methods-analyzed").Artifacts.Single();
        var artifact2 = document2.Sections.Single(s => s.Id == "methods-analyzed").Artifacts.Single();
        Assert.Equal(artifact1.Content, artifact2.Content);
        Assert.Contains("N0", artifact1.Content);
    }

    // ---- Unsupported constructs never fabricated ----

    [Fact]
    public void UnsupportedConstructs_NeverAppearInOutput()
    {
        // Loops/throw (Phase 8-2) and try/catch/finally (Phase 8-7) are now expected to appear when
        // evidence exists; switch/switch-expression/break/continue remain genuinely unsupported.
        var document = GenerateActivity(BuildUnderstanding());
        var text = DocumentFormatter.Format(document);

        Assert.DoesNotContain("SwitchSection", text);
        Assert.DoesNotContain("SwitchExpression", text);
    }

    // ---- Immutability ----

    [Fact]
    public void Generate_NeverMutatesTheKnowledgeGraph()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("x > 0"));
        var graph = SampleGraph([decision]);
        var nodeCountBefore = graph.Nodes.Count;
        var cfNodeCountBefore = graph.ControlFlowNodes.Count;

        var understanding = BuildUnderstanding(graph);
        GenerateActivity(understanding);
        GenerateActivity(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(cfNodeCountBefore, graph.ControlFlowNodes.Count);
    }

    // ---- Truncation ----

    [Fact]
    public void MethodsCap_TruncatesAndReportsReason()
    {
        var decision = CfNode($"{MethodId}#cf:0", ControlFlowNodeKind.Decision, Condition("x > 0"));
        var otherReturn = CfNode($"{OtherMethodId}#cf:0", ControlFlowNodeKind.Return);
        var graph = Graph(
            [Node("Sample.Order", KnowledgeNodeKind.Class, "Order"), Node(MethodId, KnowledgeNodeKind.Method, "Process"), Node(OtherMethodId, KnowledgeNodeKind.Method, "Cancel")],
            [], [decision, otherReturn]);

        var document = GenerateActivity(BuildUnderstanding(graph), new DocumentGenerationRequest(Type: DocumentType.ActivityDiagram, MaximumClaims: 1));

        Assert.True(document.IsTruncated);
        Assert.NotNull(document.TruncationReason);
    }
}
