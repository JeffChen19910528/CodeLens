using Pia.AI.BusinessProcess;
using Pia.AI.Documentation;
using Pia.AI.Interpretation;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;
using BusinessProcessModel = Pia.AI.BusinessProcess.BusinessProcess;

namespace Pia.AI.Tests;

/// <summary>
/// Phase 7-1 generation tests (spec §19-C): <see cref="GenericDocumentGenerator"/> is a pure,
/// no-AI projection of an already-validated <see cref="SystemUnderstanding.SystemUnderstanding"/> —
/// covering structural/database/dependency/execution-path/business-process projection, the
/// Confirmed/Inferred/Unknown partition, warnings propagation, and bounded truncation.
/// </summary>
public class GenericDocumentGeneratorTests
{
    private const string ControllerId = "OrderSystem.OrderController";
    private const string ServiceId = "OrderSystem.OrderService";
    private const string InsertId = "OrderSystem.OrderRepository.Insert()";
    private const string TableId = "dbo.Orders";

    private static KnowledgeGraph SampleGraph() => Graph(
        [
            Node(ControllerId, KnowledgeNodeKind.Class),
            Node(ServiceId, KnowledgeNodeKind.Class),
            Node(InsertId, KnowledgeNodeKind.Method),
            Node(TableId, KnowledgeNodeKind.Table),
        ],
        [
            Edge(ControllerId, ServiceId, KnowledgeEdgeKind.DependsOn),
            Edge(InsertId, TableId, KnowledgeEdgeKind.Writes),
        ]);

    private static SystemUnderstanding.SystemUnderstanding BuildUnderstanding(
        SystemInterpretation? interpretation = null, BusinessProcessResult? businessProcesses = null) =>
        SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(SampleGraph()),
            interpretation ?? new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            businessProcesses ?? new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

    private static Conclusion Conclusion(string statement, ConclusionStatus status, params EvidenceReference[] evidence) =>
        new(statement, status, Confidence.Medium, evidence, null, ValidationStatus.Validated, []);

    [Fact]
    public void Generate_RequiresNoAIProvider_WorksFromSystemUnderstandingAlone()
    {
        // No IAIProvider anywhere in this call — the whole point of Phase 7-1's no-AI requirement.
        var document = new GenericDocumentGenerator().Generate(BuildUnderstanding(), new DocumentGenerationRequest());

        Assert.NotEmpty(document.Sections);
    }

    [Fact]
    public void Generate_ComponentsTypesSection_ProjectsRealStructuralTypes()
    {
        var document = new GenericDocumentGenerator().Generate(BuildUnderstanding(), new DocumentGenerationRequest());

        var section = document.Sections.Single(s => s.Id == "components-types");
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains(ControllerId));
        Assert.All(section.Claims, c => Assert.Equal(ConclusionStatus.Confirmed, c.Conclusion.Status));
    }

    [Fact]
    public void Generate_DatabaseObjectsSection_ProjectsRealTables()
    {
        var document = new GenericDocumentGenerator().Generate(BuildUnderstanding(), new DocumentGenerationRequest());

        var section = document.Sections.Single(s => s.Id == "database-objects");
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains(TableId));
    }

    [Fact]
    public void Generate_DependenciesSection_ProjectsRealEdges()
    {
        var document = new GenericDocumentGenerator().Generate(BuildUnderstanding(), new DocumentGenerationRequest());

        var section = document.Sections.Single(s => s.Id == "dependencies");
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains(ControllerId) && c.Conclusion.Statement.Contains(ServiceId));
    }

    [Fact]
    public void Generate_ExecutionPathsSection_ProjectsRealPaths()
    {
        var document = new GenericDocumentGenerator().Generate(BuildUnderstanding(), new DocumentGenerationRequest());

        var section = document.Sections.Single(s => s.Id == "execution-paths");
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains(InsertId) && c.Conclusion.Statement.Contains(TableId));
    }

    [Fact]
    public void Generate_BusinessProcessesSection_ProjectsProcessAndStepConclusions()
    {
        var step = new BusinessProcessStep(1, "Persist order", [InsertId], Conclusion("Persists the order.", ConclusionStatus.Inferred, EvidenceReference.ForNode(InsertId)));
        var process = new BusinessProcessModel("process:A", "Create Order", [step], [], Conclusion("Creates an order.", ConclusionStatus.Inferred, EvidenceReference.ForNode(ControllerId)), []);
        var businessProcesses = new BusinessProcessResult(null, [process], [], ValidationStatus.Validated, false, null);

        var document = new GenericDocumentGenerator().Generate(BuildUnderstanding(businessProcesses: businessProcesses), new DocumentGenerationRequest());

        var section = document.Sections.Single(s => s.Id == "business-processes");
        Assert.Contains(section.Claims, c => c.Conclusion.Statement == "Creates an order.");
        Assert.Contains(section.Claims, c => c.Conclusion.Statement == "Persists the order.");
    }

    [Fact]
    public void Generate_ConfirmedInferredUnknownSections_PartitionFromUnderstanding()
    {
        var interpretation = new SystemInterpretation(
            null, null, [], [], [],
            [Conclusion("A confirmed fact.", ConclusionStatus.Confirmed, EvidenceReference.ForNode(ControllerId))],
            [Conclusion("An inferred claim.", ConclusionStatus.Inferred, EvidenceReference.ForNode(ControllerId))],
            [Conclusion("An unknown claim.", ConclusionStatus.Unknown)],
            [], [], ValidationStatus.Downgraded, false, null);

        var document = new GenericDocumentGenerator().Generate(BuildUnderstanding(interpretation), new DocumentGenerationRequest());

        Assert.Contains(document.Sections.Single(s => s.Id == "confirmed-findings").Claims, c => c.Conclusion.Statement == "A confirmed fact.");
        Assert.Contains(document.Sections.Single(s => s.Id == "inferred-findings").Claims, c => c.Conclusion.Statement == "An inferred claim.");
        Assert.Contains(document.Sections.Single(s => s.Id == "unknowns").Claims, c => c.Conclusion.Statement == "An unknown claim.");
    }

    [Fact]
    public void Generate_IncludeInferredFalse_OmitsInferredFindings()
    {
        var interpretation = new SystemInterpretation(
            null, null, [], [], [], [],
            [Conclusion("An inferred claim.", ConclusionStatus.Inferred, EvidenceReference.ForNode(ControllerId))],
            [], [], [], ValidationStatus.Validated, false, null);

        var document = new GenericDocumentGenerator().Generate(BuildUnderstanding(interpretation), new DocumentGenerationRequest(IncludeInferred: false));

        Assert.Empty(document.Sections.Single(s => s.Id == "inferred-findings").Claims);
    }

    [Fact]
    public void Generate_IncludeUnknownsFalse_OmitsUnknowns()
    {
        var interpretation = new SystemInterpretation(
            null, null, [], [], [], [], [],
            [Conclusion("An unknown claim.", ConclusionStatus.Unknown)],
            [], [], ValidationStatus.Validated, false, null);

        var document = new GenericDocumentGenerator().Generate(BuildUnderstanding(interpretation), new DocumentGenerationRequest(IncludeUnknowns: false));

        Assert.Empty(document.Sections.Single(s => s.Id == "unknowns").Claims);
    }

    [Fact]
    public void Generate_WarningsFromUnderstanding_SurviveIntoTheFinalResult()
    {
        var understanding = BuildUnderstanding() with { Warnings = ["a structural warning"] };
        var result = DocumentGenerationService.Generate(understanding);

        Assert.Contains("a structural warning", result.Warnings);
    }

    [Fact]
    public void Generate_ClaimsAreTruncated_WhenMaximumClaimsIsSmall()
    {
        var manyTypes = Enumerable.Range(0, 20).Select(i => Node($"Type{i}", KnowledgeNodeKind.Class)).ToList();
        var graph = Graph(manyTypes, []);
        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

        var document = new GenericDocumentGenerator().Generate(understanding, new DocumentGenerationRequest(MaximumClaims: 5));

        var section = document.Sections.Single(s => s.Id == "components-types");
        Assert.Equal(5, section.Claims.Count);
        Assert.True(document.IsTruncated);
        Assert.NotNull(document.TruncationReason);
    }

    [Fact]
    public void Generate_SectionsAreTruncated_WhenMaximumSectionsIsSmall()
    {
        var document = new GenericDocumentGenerator().Generate(BuildUnderstanding(), new DocumentGenerationRequest(MaximumSections: 3));

        Assert.Equal(3, document.Sections.Count);
        Assert.True(document.IsTruncated);
    }

    [Fact]
    public void Generate_IsDeterministic_ForIdenticalInput()
    {
        var understanding = BuildUnderstanding();
        var document1 = new GenericDocumentGenerator().Generate(understanding, new DocumentGenerationRequest());
        var document2 = new GenericDocumentGenerator().Generate(understanding, new DocumentGenerationRequest());

        Assert.Equal(DocumentSerializer.ToJson(document1), DocumentSerializer.ToJson(document2));
    }

    [Fact]
    public void Generate_NeverMutatesTheUnderlyingKnowledgeGraphOrStructuralModel()
    {
        var graph = SampleGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;
        var structure = StructuralDiscovery.Build(graph);
        var typeCountBefore = structure.Types.Count;

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, structure,
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

        new GenericDocumentGenerator().Generate(understanding, new DocumentGenerationRequest());

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(typeCountBefore, structure.Types.Count);
    }

    [Fact]
    public void DocumentGenerationService_Generate_ProducesAFullyValidatedDocument()
    {
        var result = DocumentGenerationService.Generate(BuildUnderstanding());

        Assert.Empty(result.Errors);
        Assert.NotNull(result.Document);
    }

    [Fact]
    public void DocumentGenerationService_EvidenceCoverageSection_IsFilledInPostValidation()
    {
        var result = DocumentGenerationService.Generate(BuildUnderstanding());

        var section = result.Document.Sections.Single(s => s.Id == "evidence-coverage");
        Assert.NotNull(section.Summary);
        Assert.DoesNotContain("(pending)", section.Summary);
        Assert.Contains("Confirmed claims:", section.Summary);
    }

    [Fact]
    public void DocumentGenerationService_WarningsSection_IsFilledInPostValidation()
    {
        var result = DocumentGenerationService.Generate(BuildUnderstanding());

        var section = result.Document.Sections.Single(s => s.Id == "warnings");
        Assert.DoesNotContain("(pending)", section.Summary);
    }
}
