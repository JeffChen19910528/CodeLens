using Pia.AI.BusinessProcess;
using Pia.AI.Context;
using Pia.AI.Documentation;
using Pia.AI.Documentation.BusinessFlow;
using Pia.AI.Interpretation;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;
using BusinessProcessModel = Pia.AI.BusinessProcess.BusinessProcess;

namespace Pia.AI.Tests;

/// <summary>
/// Phase 7-4A tests (spec's A-T categories) against small hand-built <see cref="SystemUnderstanding.SystemUnderstanding"/>
/// instances: <see cref="BusinessFlowDocumentGenerator"/> is a pure, no-AI projection of already-
/// validated <see cref="BusinessProcessResult"/> data reusing the exact Phase 7-1 Document/Claim/
/// Evidence/Validator infrastructure — never a second business-process analysis engine, never an
/// Actor/UseCase/BusinessRule model, never a fabricated entity.
/// </summary>
public class BusinessFlowDocumentGeneratorTests
{
    private const string ControllerId = "OrderSystem.OrderController.CreateOrder()";
    private const string ServiceId = "OrderSystem.OrderService.CreateOrder()";
    private const string RepositoryId = "OrderSystem.OrderRepository.Insert()";
    private const string TableId = "dbo.Orders";

    private static Conclusion Conclusion(string statement, ConclusionStatus status, Confidence confidence = Confidence.Medium, params EvidenceReference[] evidence) =>
        new(statement, status, confidence, evidence, "reasoning", ValidationStatus.Validated, []);

    private static KnowledgeGraph SampleGraph() => Graph(
        [
            Node(ControllerId, KnowledgeNodeKind.Method, "CreateOrder"),
            Node(ServiceId, KnowledgeNodeKind.Method, "CreateOrder"),
            Node(RepositoryId, KnowledgeNodeKind.Method, "Insert"),
            Node(TableId, KnowledgeNodeKind.Table, "Orders"),
        ],
        [
            Edge(ControllerId, ServiceId, KnowledgeEdgeKind.Calls),
            Edge(ServiceId, RepositoryId, KnowledgeEdgeKind.Calls),
            Edge(RepositoryId, TableId, KnowledgeEdgeKind.Writes),
        ]);

    private static EvidenceContextPath PrimaryPath() => new([ControllerId, ServiceId, RepositoryId, TableId]);

    private static BusinessProcessModel CreateOrderProcess(ConclusionStatus lastStepStatus = ConclusionStatus.Inferred) => new(
        "process:" + ControllerId, "Create Order",
        [
            new BusinessProcessStep(1, "Process order creation request", [ControllerId], Conclusion("Receives the order request.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(ControllerId))),
            new BusinessProcessStep(2, "Execute order creation logic", [ServiceId], Conclusion("Runs order creation logic.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(ServiceId))),
            new BusinessProcessStep(3, "Persist order", [RepositoryId, TableId], Conclusion("Persists the order.", lastStepStatus, Confidence.Medium, lastStepStatus == ConclusionStatus.Unknown ? [] : [EvidenceReference.ForNode(RepositoryId), EvidenceReference.ForNode(TableId)])),
        ],
        [PrimaryPath()],
        Conclusion("Creates and persists an order.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(ControllerId)),
        []);

    private static SystemUnderstanding.SystemUnderstanding BuildUnderstanding(BusinessProcessResult? businessProcesses = null, KnowledgeGraph? graph = null) =>
        SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph ?? SampleGraph()),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            businessProcesses ?? new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));

    private static Document GenerateFlow(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest? request = null) =>
        new BusinessFlowDocumentGenerator().Generate(understanding, request ?? new DocumentGenerationRequest(Type: DocumentType.BusinessFlow));

    // ---- A. Model ----

    [Fact]
    public void DocumentType_BusinessFlow_Exists()
    {
        Assert.True(Enum.IsDefined(DocumentType.BusinessFlow));
    }

    [Fact]
    public void Generate_ProducesADocumentOfTypeBusinessFlow()
    {
        var document = GenerateFlow(BuildUnderstanding());
        Assert.Equal(DocumentType.BusinessFlow, document.DocumentType);
    }

    [Fact]
    public void Generate_Produces8SectionsInFixedOrder()
    {
        var document = GenerateFlow(BuildUnderstanding());

        var expectedIds = new[]
        {
            "business-flow-overview", "business-processes", "process-flow", "system-interaction",
            "data-effects", "process-input-output", "process-limitations-unknowns", "evidence-traceability",
        };

        Assert.Equal(expectedIds, document.Sections.OrderBy(s => s.Order).Select(s => s.Id).ToArray());
    }

    [Fact]
    public void DocumentGenerationService_Generate_AcceptsTheBusinessFlowGeneratorExplicitly()
    {
        var result = DocumentGenerationService.Generate(
            BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.BusinessFlow), new BusinessFlowDocumentGenerator());

        Assert.Equal(DocumentType.BusinessFlow, result.Document.DocumentType);
        Assert.Empty(result.Errors);
    }

    // ---- B. Business process ----

    [Fact]
    public void BusinessProcesses_ProjectsNameEntryPointStatusConfidence()
    {
        var document = GenerateFlow(BuildUnderstanding());
        var claim = document.Sections.Single(s => s.Id == "business-processes").Claims.Single();

        Assert.Contains("Create Order", claim.Conclusion.Statement);
        Assert.Contains($"entry point: {ControllerId}", claim.Conclusion.Statement);
        Assert.Equal(ConclusionStatus.Inferred, claim.Conclusion.Status);
        Assert.Equal(Confidence.Medium, claim.Conclusion.Confidence);
    }

    [Fact]
    public void BusinessProcesses_MultipleProcesses_AreAllProjected_InStableOrder()
    {
        var second = CreateOrderProcess() with { Id = "process:" + ServiceId, Name = "Update Order" };
        var businessProcesses = new BusinessProcessResult(null, [CreateOrderProcess(), second], [], ValidationStatus.Validated, false, null);

        var document = GenerateFlow(BuildUnderstanding(businessProcesses));
        var claims = document.Sections.Single(s => s.Id == "business-processes").Claims;

        Assert.Equal(2, claims.Count);
        Assert.Contains(claims, c => c.Conclusion.Statement.Contains("Create Order"));
        Assert.Contains(claims, c => c.Conclusion.Statement.Contains("Update Order"));
    }

    [Fact]
    public void BusinessProcesses_NoProcesses_HonestlyReportsNone()
    {
        var document = GenerateFlow(BuildUnderstanding(new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null)));
        var overview = document.Sections.Single(s => s.Id == "business-flow-overview");

        Assert.Contains("No validated business process", overview.Summary);
        Assert.Empty(document.Sections.Single(s => s.Id == "business-processes").Claims);
    }

    // ---- C. Step order ----

    [Fact]
    public void ProcessFlow_PreservesExactStepOrder_NeverAlphabetical()
    {
        var document = GenerateFlow(BuildUnderstanding());
        var claims = document.Sections.Single(s => s.Id == "process-flow").Claims;

        Assert.Equal(
            ["Process order creation request", "Execute order creation logic", "Persist order"],
            claims.Select(c => c.Conclusion.Statement.Split(':')[1].Trim().Split('.')[0]).ToArray());
    }

    [Fact]
    public void ProcessFlow_PartialProcess_UnknownStepPreserved_NotDiscarded()
    {
        var businessProcesses = new BusinessProcessResult(null, [CreateOrderProcess(ConclusionStatus.Unknown)], [], ValidationStatus.Downgraded, false, null);
        var document = GenerateFlow(BuildUnderstanding(businessProcesses));
        var claims = document.Sections.Single(s => s.Id == "process-flow").Claims;

        Assert.Equal(3, claims.Count);
        Assert.Equal(ConclusionStatus.Unknown, claims[2].Conclusion.Status);
    }

    [Fact]
    public void ProcessFlow_UnresolvedStep_NeverGuessesATarget()
    {
        var businessProcesses = new BusinessProcessResult(null, [CreateOrderProcess(ConclusionStatus.Unknown)], [], ValidationStatus.Downgraded, false, null);
        var document = GenerateFlow(BuildUnderstanding(businessProcesses));
        var lastClaim = document.Sections.Single(s => s.Id == "process-flow").Claims[2];

        Assert.DoesNotContain("PaymentService", lastClaim.Conclusion.Statement);
    }

    // ---- D. System interaction ----

    [Fact]
    public void SystemInteraction_ProjectsMethodToDatabaseChain()
    {
        var document = GenerateFlow(BuildUnderstanding());
        var claim = document.Sections.Single(s => s.Id == "system-interaction").Claims.Single();

        Assert.Contains(ControllerId, claim.Conclusion.Statement);
        Assert.Contains(ServiceId, claim.Conclusion.Statement);
        Assert.Contains(RepositoryId, claim.Conclusion.Statement);
        Assert.Contains(TableId, claim.Conclusion.Statement);
        Assert.Equal(ConclusionStatus.Confirmed, claim.Conclusion.Status);
    }

    [Fact]
    public void SystemInteraction_NeverPerformsNewTraversal_UsesOnlyProcessExecutionPaths()
    {
        var noPathProcess = CreateOrderProcess() with { ExecutionPaths = [] };
        var businessProcesses = new BusinessProcessResult(null, [noPathProcess], [], ValidationStatus.Validated, false, null);

        var document = GenerateFlow(BuildUnderstanding(businessProcesses));
        Assert.Empty(document.Sections.Single(s => s.Id == "system-interaction").Claims);
    }

    // ---- E. Data effects ----

    [Fact]
    public void DataEffects_ProjectsWriteToOrders()
    {
        var document = GenerateFlow(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "data-effects");

        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("Writes") && c.Conclusion.Statement.Contains(TableId));
    }

    [Fact]
    public void DataEffects_ForeignKey_ProjectedWhenTouchedByProcess()
    {
        var graph = Graph(
            [Node(RepositoryId, KnowledgeNodeKind.Method), Node(TableId, KnowledgeNodeKind.Table), Node("dbo.Customers", KnowledgeNodeKind.Table)],
            [
                Edge(RepositoryId, TableId, KnowledgeEdgeKind.Writes),
                Edge("dbo.Orders.CustomerId", "dbo.Customers.CustomerId", KnowledgeEdgeKind.ForeignKey),
            ]);
        var process = new BusinessProcessModel(
            "process:" + RepositoryId, "Persist Order", [], [new EvidenceContextPath([RepositoryId, TableId, "dbo.Orders.CustomerId", "dbo.Customers.CustomerId"])],
            Conclusion("Persists.", ConclusionStatus.Inferred), []);
        var businessProcesses = new BusinessProcessResult(null, [process], [], ValidationStatus.Validated, false, null);

        var document = GenerateFlow(BuildUnderstanding(businessProcesses, graph));
        var section = document.Sections.Single(s => s.Id == "data-effects");

        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("ForeignKey"));
    }

    [Fact]
    public void DataEffects_NoProcesses_HonestlyReportsNone()
    {
        var document = GenerateFlow(BuildUnderstanding(new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null)));
        var section = document.Sections.Single(s => s.Id == "data-effects");

        Assert.Empty(section.Claims);
        Assert.NotNull(section.Summary);
    }

    // ---- F. Input/Output ----

    [Fact]
    public void ProcessInputOutput_AlwaysHonestlyAbsent_NeverInventsHttpOrUserInput()
    {
        var document = GenerateFlow(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "process-input-output");

        Assert.Empty(section.Claims);
        Assert.DoesNotContain("the customer's order details", section.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not established", section.Summary, StringComparison.OrdinalIgnoreCase);
    }

    // ---- G. Unknown ----

    [Fact]
    public void ProcessLimitations_ProjectsUnknownProcessConclusion()
    {
        var unknownProcess = CreateOrderProcess() with { Conclusion = Conclusion("Cannot be established.", ConclusionStatus.Unknown, Confidence.Unknown) };
        var businessProcesses = new BusinessProcessResult(null, [unknownProcess], [], ValidationStatus.Downgraded, false, null);

        var document = GenerateFlow(BuildUnderstanding(businessProcesses));
        var section = document.Sections.Single(s => s.Id == "process-limitations-unknowns");

        Assert.Contains(section.Claims, c => c.Conclusion.Status == ConclusionStatus.Unknown);
    }

    [Fact]
    public void ProcessLimitations_IncludeUnknownsFalse_OmitsUnknownClaims()
    {
        var businessProcesses = new BusinessProcessResult(null, [CreateOrderProcess(ConclusionStatus.Unknown)], [], ValidationStatus.Downgraded, false, null);
        var document = GenerateFlow(BuildUnderstanding(businessProcesses), new DocumentGenerationRequest(Type: DocumentType.BusinessFlow, IncludeUnknowns: false));

        Assert.Empty(document.Sections.Single(s => s.Id == "process-limitations-unknowns").Claims);
    }

    // ---- H. Actor safety ----

    [Theory]
    [InlineData("Customer")]
    [InlineData("Administrator")]
    [InlineData("Employee")]
    [InlineData("User")]
    public void NoActorTypeExists_InTheBusinessFlowAssembly(string forbiddenTypeName)
    {
        var assembly = typeof(BusinessFlowDocumentGenerator).Assembly;
        Assert.DoesNotContain(assembly.GetTypes(), t => t.Name == forbiddenTypeName);
    }

    [Fact]
    public void EntryPoint_IsShownAsRawMethodId_NeverPromotedToAnActorStatement()
    {
        var document = GenerateFlow(BuildUnderstanding());
        var claim = document.Sections.Single(s => s.Id == "business-processes").Claims.Single();

        Assert.DoesNotContain("customer creates", claim.Conclusion.Statement, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(ControllerId, claim.Conclusion.Statement);
    }

    // ---- I. Use case safety ----

    [Fact]
    public void NoUseCaseTypeExistsInThisGenerator_UseCaseIsItsOwnIndependentGenerator()
    {
        // Phase 7-4B introduces UseCase/Actor under Pia.AI.Documentation.BusinessAnalysis as their
        // own independent generator (UseCaseDocumentGenerator) — BusinessFlowDocumentGenerator
        // itself still never references or produces a UseCase.
        var businessFlowNamespace = typeof(BusinessFlowDocumentGenerator).Namespace!;
        var assembly = typeof(BusinessFlowDocumentGenerator).Assembly;
        Assert.DoesNotContain(
            assembly.GetTypes().Where(t => t.Namespace == businessFlowNamespace),
            t => t.Name.Contains("UseCase"));
    }

    // ---- J. Business rule safety ----

    [Fact]
    public void NoBusinessRuleTypeExistsInThisGenerator_BusinessRuleIsItsOwnIndependentGenerator()
    {
        // Phase 7-4C introduces BusinessRule under Pia.AI.Documentation.BusinessAnalysis as its own
        // independent generator (BusinessRuleDocumentGenerator) — BusinessFlowDocumentGenerator
        // itself still never references or produces a BusinessRule.
        var businessFlowNamespace = typeof(BusinessFlowDocumentGenerator).Namespace!;
        var assembly = typeof(BusinessFlowDocumentGenerator).Assembly;
        Assert.DoesNotContain(
            assembly.GetTypes().Where(t => t.Namespace == businessFlowNamespace),
            t => t.Name == "BusinessRule");
    }

    // ---- K. Hallucination ----

    [Theory]
    [InlineData("OrderSystem.PaymentService")]
    [InlineData("OrderSystem.PaymentRepository")]
    [InlineData("dbo.Payments")]
    [InlineData("OrderSystem.InventoryService")]
    [InlineData("OrderSystem.EmailService")]
    [InlineData("OrderSystem.PaymentGateway")]
    public void FabricatedEntity_NeverBecomesConfirmed(string fabricatedId)
    {
        // Built through the real BusinessProcessInterpretationService/EvidenceValidator pipeline
        // (like Phase 6-6-4B's/7-2's/7-3's own hallucination tests) rather than hand-crafting an
        // invalid Confirmed+fabricated-evidence Conclusion directly — EvidenceValidator never
        // produces that combination, so a hand-built one proves nothing about the real pipeline.
        var graph = SampleGraph();
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode(ControllerId) with { IncludeIncoming = false });
        var mockJson = $$"""
            { "processes": [
                { "name": "Create Order", "description": "x", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "nodeId": "{{fabricatedId}}" } ], "steps": [] }
              ] }
            """;
        var (processes, _) = BusinessProcessInterpretationService.BuildProcessesFromResponse(ControllerId, context.Paths, mockJson, context);
        var businessProcesses = new BusinessProcessResult(null, processes, [], ValidationStatus.Rejected, false, null);

        var document = GenerateFlow(BuildUnderstanding(businessProcesses, graph));

        Assert.DoesNotContain(document.Sections.SelectMany(s => s.Claims),
            c => c.Conclusion.Statement.Contains(fabricatedId) && c.Conclusion.Status == ConclusionStatus.Confirmed);
    }

    // ---- L. Mermaid ----

    [Fact]
    public void Mermaid_ArtifactExists_ForProcessWithExecutionPath()
    {
        var document = GenerateFlow(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "process-flow");

        Assert.Single(section.Artifacts);
        Assert.Equal(DocumentArtifactKind.Mermaid, section.Artifacts[0].Kind);
    }

    [Fact]
    public void Mermaid_ArtifactId_IsDeterministic()
    {
        var document1 = GenerateFlow(BuildUnderstanding());
        var document2 = GenerateFlow(BuildUnderstanding());

        Assert.Equal(document1.Sections.Single(s => s.Id == "process-flow").Artifacts[0].Id, document2.Sections.Single(s => s.Id == "process-flow").Artifacts[0].Id);
        Assert.Equal($"business-flow:process:{ControllerId}", document1.Sections.Single(s => s.Id == "process-flow").Artifacts[0].Id);
    }

    [Fact]
    public void Mermaid_NodeOrder_MatchesExecutionPathOrder()
    {
        var document = GenerateFlow(BuildUnderstanding());
        var content = document.Sections.Single(s => s.Id == "process-flow").Artifacts[0].Content;

        var controllerIndex = content.IndexOf("CreateOrder", StringComparison.Ordinal);
        var tableIndex = content.IndexOf("Orders", StringComparison.Ordinal);
        Assert.True(controllerIndex < tableIndex);
        Assert.Contains("flowchart TD", content);
        Assert.Contains("n0 --> n1", content);
        Assert.Contains("n2 --> n3", content);
    }

    [Fact]
    public void Mermaid_NoFabricatedNodes_OnlyRealPathNodes()
    {
        var document = GenerateFlow(BuildUnderstanding());
        var content = document.Sections.Single(s => s.Id == "process-flow").Artifacts[0].Content;

        Assert.DoesNotContain("PaymentService", content);
        Assert.DoesNotContain("ERP", content);
    }

    [Fact]
    public void Mermaid_NoExecutionPath_ProducesNoArtifact()
    {
        var noPathProcess = CreateOrderProcess() with { ExecutionPaths = [] };
        var businessProcesses = new BusinessProcessResult(null, [noPathProcess], [], ValidationStatus.Validated, false, null);

        var document = GenerateFlow(BuildUnderstanding(businessProcesses));
        Assert.Empty(document.Sections.Single(s => s.Id == "process-flow").Artifacts);
    }

    [Fact]
    public void Mermaid_ArtifactEvidence_TracesToRealNodes()
    {
        var document = GenerateFlow(BuildUnderstanding());
        var artifact = document.Sections.Single(s => s.Id == "process-flow").Artifacts[0];

        Assert.NotEmpty(artifact.Evidence);
        Assert.Contains(artifact.Evidence, e => e.Reference.NodeId == ControllerId);
    }

    [Fact]
    public void Mermaid_ArtifactWithFabricatedEvidence_IsStrippedByValidator()
    {
        var document = GenerateFlow(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "process-flow");
        var realArtifact = section.Artifacts[0];
        var poisoned = realArtifact with { Evidence = [.. realArtifact.Evidence, new DocumentEvidence(EvidenceReference.ForNode("OrderSystem.PaymentService"), "fake", null)] };
        var poisonedDocument = document with { Sections = document.Sections.Select(s => s.Id == "process-flow" ? s with { Artifacts = [poisoned] } : s).ToList() };

        var context = DocumentValidationContext.From(BuildUnderstanding());
        var (validated, warnings) = DocumentValidator.Validate(poisonedDocument, context);

        var validatedArtifact = validated.Sections.Single(s => s.Id == "process-flow").Artifacts[0];
        Assert.DoesNotContain(validatedArtifact.Evidence, e => e.Reference.NodeId == "OrderSystem.PaymentService");
        Assert.NotEmpty(warnings);
    }

    // ---- N. Formatter ----

    [Fact]
    public void Format_RendersAll8SectionTitles()
    {
        var document = GenerateFlow(BuildUnderstanding());
        var text = DocumentFormatter.Format(document);

        Assert.Contains("Business Flow Overview", text);
        Assert.Contains("Business Processes", text);
        Assert.Contains("Process Flow", text);
        Assert.Contains("System Interaction", text);
        Assert.Contains("Data Effects", text);
        Assert.Contains("Process Input / Output", text);
        Assert.Contains("Process Limitations and Unknowns", text);
        Assert.Contains("Evidence and Traceability", text);
    }

    [Fact]
    public void Format_RendersMermaidArtifactContent()
    {
        var document = GenerateFlow(BuildUnderstanding());
        var text = DocumentFormatter.Format(document);

        Assert.Contains("flowchart TD", text);
    }

    [Fact]
    public void Json_RoundTrips_AndIsDeterministic()
    {
        var document = GenerateFlow(BuildUnderstanding());
        var json1 = DocumentSerializer.ToJson(document);
        var json2 = DocumentSerializer.ToJson(document);
        var roundTripped = DocumentSerializer.FromJson(json1);

        Assert.Equal(json1, json2);
        Assert.NotNull(roundTripped);
        Assert.Equal(8, roundTripped.Sections.Count);
        Assert.Single(roundTripped.Sections.Single(s => s.Id == "process-flow").Artifacts);
    }

    // ---- O. Truncation ----

    [Fact]
    public void ProcessesCap_TruncatesAndReportsReason()
    {
        var processes = Enumerable.Range(0, 5)
            .Select(i => CreateOrderProcess() with { Id = $"process:node{i}", Name = $"Process {i}" })
            .ToList();
        var businessProcesses = new BusinessProcessResult(null, processes, [], ValidationStatus.Validated, false, null);

        var document = GenerateFlow(BuildUnderstanding(businessProcesses), new DocumentGenerationRequest(Type: DocumentType.BusinessFlow, MaximumClaims: 2));

        Assert.True(document.IsTruncated);
        Assert.NotNull(document.TruncationReason);
    }

    [Fact]
    public void ArtifactsCap_LimitsMermaidDiagramCount()
    {
        var processes = Enumerable.Range(0, 3)
            .Select(i => CreateOrderProcess() with { Id = $"process:node{i}", Name = $"Process {i}" })
            .ToList();
        var businessProcesses = new BusinessProcessResult(null, processes, [], ValidationStatus.Validated, false, null);

        var document = GenerateFlow(BuildUnderstanding(businessProcesses), new DocumentGenerationRequest(Type: DocumentType.BusinessFlow, MaximumArtifacts: 1, MaximumClaims: 200));

        Assert.Single(document.Sections.Single(s => s.Id == "process-flow").Artifacts);
    }

    // ---- P. Immutability ----

    [Fact]
    public void Generate_NeverMutatesTheKnowledgeGraphOrBusinessProcessResult()
    {
        var graph = SampleGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;
        var businessProcesses = new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null);
        var stepCountBefore = businessProcesses.Processes[0].Steps.Count;

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            businessProcesses);

        GenerateFlow(understanding);
        GenerateFlow(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(stepCountBefore, businessProcesses.Processes[0].Steps.Count);
    }

    [Fact]
    public void Generate_RequiresNoAIProvider()
    {
        var document = GenerateFlow(BuildUnderstanding());
        Assert.NotEmpty(document.Sections);
    }
}
