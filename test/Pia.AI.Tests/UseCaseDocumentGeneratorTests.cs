using Pia.AI.BusinessProcess;
using Pia.AI.Context;
using Pia.AI.Documentation;
using Pia.AI.Documentation.BusinessAnalysis;
using Pia.AI.Interpretation;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;
using BusinessProcessModel = Pia.AI.BusinessProcess.BusinessProcess;

namespace Pia.AI.Tests;

/// <summary>
/// Phase 7-4B tests against small hand-built <see cref="SystemUnderstanding.SystemUnderstanding"/>
/// instances: <see cref="UseCaseDocumentGenerator"/> is a pure, no-AI projection of already-validated
/// <see cref="BusinessProcessResult"/> data reusing the exact Phase 7-1 Document/Claim/Evidence/
/// Validator infrastructure — never a second business-process analysis engine, never a fabricated
/// Actor identity, never a Confirmed Use Case promoted purely from a Confirmed process.
/// </summary>
public class UseCaseDocumentGeneratorTests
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

    private static BusinessProcessModel CreateOrderProcess(ConclusionStatus processStatus = ConclusionStatus.Inferred) => new(
        "process:" + ControllerId, "Create Order",
        [
            new BusinessProcessStep(1, "Process order creation request", [ControllerId], Conclusion("Receives the order request.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(ControllerId))),
            new BusinessProcessStep(2, "Persist order", [RepositoryId, TableId], Conclusion("Persists the order.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(RepositoryId))),
        ],
        [PrimaryPath()],
        Conclusion("Creates and persists an order.", processStatus, Confidence.Medium, EvidenceReference.ForNode(ControllerId)),
        []);

    private static SystemUnderstanding.SystemUnderstanding BuildUnderstanding(BusinessProcessResult? businessProcesses = null, KnowledgeGraph? graph = null) =>
        SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph ?? SampleGraph()),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            businessProcesses ?? new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));

    private static Document GenerateUseCase(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest? request = null) =>
        new UseCaseDocumentGenerator().Generate(understanding, request ?? new DocumentGenerationRequest(Type: DocumentType.UseCase));

    // ---- Model / structure ----

    [Fact]
    public void DocumentType_UseCase_Exists()
    {
        Assert.True(Enum.IsDefined(DocumentType.UseCase));
    }

    [Fact]
    public void Generate_ProducesADocumentOfTypeUseCase()
    {
        var document = GenerateUseCase(BuildUnderstanding());
        Assert.Equal(DocumentType.UseCase, document.DocumentType);
    }

    [Fact]
    public void Generate_Produces9SectionsInFixedOrder()
    {
        var document = GenerateUseCase(BuildUnderstanding());

        var expectedIds = new[]
        {
            "usecase-overview", "actors", "use-cases", "actor-usecase-relationships", "usecase-flow",
            "business-process-mapping", "data-effects", "unknowns-limitations", "evidence-traceability",
        };

        Assert.Equal(expectedIds, document.Sections.OrderBy(s => s.Order).Select(s => s.Id).ToArray());
    }

    [Fact]
    public void DocumentGenerationService_Generate_AcceptsTheUseCaseGeneratorExplicitly()
    {
        var result = DocumentGenerationService.Generate(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.UseCase), new UseCaseDocumentGenerator());

        Assert.Equal(DocumentType.UseCase, result.Document.DocumentType);
        Assert.Empty(result.Errors);
    }

    // ---- A. Actor model ----

    [Fact]
    public void Actors_Default_IsExactlyOneUnknownActor()
    {
        var document = GenerateUseCase(BuildUnderstanding());
        var claim = document.Sections.Single(s => s.Id == "actors").Claims.Single();

        Assert.Contains("Unknown Actor", claim.Conclusion.Statement);
        Assert.Equal(ConclusionStatus.Unknown, claim.Conclusion.Status);
    }

    [Theory]
    [InlineData("Customer")]
    [InlineData("Administrator")]
    [InlineData("Employee")]
    [InlineData("Manager")]
    [InlineData("Operator")]
    public void Actors_NeverInventsARealWorldRole_FromMethodOrClassNames(string forbiddenRole)
    {
        var document = GenerateUseCase(BuildUnderstanding());
        var claim = document.Sections.Single(s => s.Id == "actors").Claims.Single();

        Assert.DoesNotContain(forbiddenRole, claim.Conclusion.Statement, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Actor_InvalidEvidence_NeverBecomesConfirmed()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding());
        var claim = new DocumentClaim("t#1", new Conclusion(
            "The customer performs Create Order.", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForNode("OrderSystem.CustomerActor")], null, ValidationStatus.Validated, []));

        var validated = DocumentValidator.ValidateClaim(claim, context);
        Assert.NotEqual(ConclusionStatus.Confirmed, validated.Conclusion.Status);
    }

    // ---- B. Use case model ----

    [Fact]
    public void UseCases_ProjectsNameEntryPointBusinessProcess()
    {
        var document = GenerateUseCase(BuildUnderstanding());
        var claim = document.Sections.Single(s => s.Id == "use-cases").Claims.Single();

        Assert.Contains("Create Order", claim.Conclusion.Statement);
        Assert.Contains($"entry point: {ControllerId}", claim.Conclusion.Statement);
        Assert.Contains($"business process: process:{ControllerId}", claim.Conclusion.Statement);
    }

    [Fact]
    public void UseCases_ConfirmedBusinessProcess_NeverAutomaticallyBecomesConfirmedUseCase()
    {
        var businessProcesses = new BusinessProcessResult(null, [CreateOrderProcess(ConclusionStatus.Confirmed)], [], ValidationStatus.Validated, false, null);
        var document = GenerateUseCase(BuildUnderstanding(businessProcesses));
        var claim = document.Sections.Single(s => s.Id == "use-cases").Claims.Single();

        Assert.Equal(ConclusionStatus.Inferred, claim.Conclusion.Status);
        Assert.NotEqual(ConclusionStatus.Confirmed, claim.Conclusion.Status);
    }

    [Fact]
    public void UseCases_UnknownBusinessProcess_StaysUnknown()
    {
        var businessProcesses = new BusinessProcessResult(null, [CreateOrderProcess(ConclusionStatus.Unknown)], [], ValidationStatus.Downgraded, false, null);
        var document = GenerateUseCase(BuildUnderstanding(businessProcesses));
        var claim = document.Sections.Single(s => s.Id == "use-cases").Claims.Single();

        Assert.Equal(ConclusionStatus.Unknown, claim.Conclusion.Status);
    }

    [Fact]
    public void UseCases_NoProcesses_HonestlyReportsNone()
    {
        var document = GenerateUseCase(BuildUnderstanding(new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null)));

        Assert.Empty(document.Sections.Single(s => s.Id == "use-cases").Claims);
        Assert.Contains("Identified use cases: 0", document.Sections.Single(s => s.Id == "usecase-overview").Summary);
    }

    // ---- C. Actor/use case relationship ----

    [Fact]
    public void Relationships_HonestlyReportsNoConfirmedRelationship()
    {
        var document = GenerateUseCase(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "actor-usecase-relationships");

        Assert.Empty(section.Claims);
        Assert.Contains("No actor-to-use-case relationship was confirmed", section.Summary);
    }

    [Fact]
    public void Relationships_NeverFabricatesACustomerToUseCaseEdge()
    {
        var document = GenerateUseCase(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "actor-usecase-relationships");

        Assert.DoesNotContain("Customer", section.Summary!, StringComparison.OrdinalIgnoreCase);
    }

    // ---- D. Business process mapping ----

    [Fact]
    public void BusinessProcessMapping_ProjectsExistingProcessId_NeverRecreatesTheProcess()
    {
        var document = GenerateUseCase(BuildUnderstanding());
        var claim = document.Sections.Single(s => s.Id == "business-process-mapping").Claims.Single();

        Assert.Contains($"process:{ControllerId}", claim.Conclusion.Statement);
        Assert.Equal(ConclusionStatus.Confirmed, claim.Conclusion.Status);
    }

    [Fact]
    public void BusinessProcessMapping_MultipleProcesses_AllMapped()
    {
        var second = CreateOrderProcess() with { Id = "process:" + ServiceId, Name = "Update Order" };
        var businessProcesses = new BusinessProcessResult(null, [CreateOrderProcess(), second], [], ValidationStatus.Validated, false, null);

        var document = GenerateUseCase(BuildUnderstanding(businessProcesses));
        var claims = document.Sections.Single(s => s.Id == "business-process-mapping").Claims;

        Assert.Equal(2, claims.Count);
    }

    // ---- Use Case Flow (step order preserved) ----

    [Fact]
    public void UseCaseFlow_PreservesExactStepOrder()
    {
        var document = GenerateUseCase(BuildUnderstanding());
        var claims = document.Sections.Single(s => s.Id == "usecase-flow").Claims;

        // BuildBusinessProcessClaims yields process conclusion first, then steps in order.
        Assert.Equal("Creates and persists an order.", claims[0].Conclusion.Statement);
        Assert.Equal("Receives the order request.", claims[1].Conclusion.Statement);
        Assert.Equal("Persists the order.", claims[2].Conclusion.Statement);
    }

    [Fact]
    public void UseCaseFlow_PartialProcess_UnresolvedStepPreserved_NeverGuessed()
    {
        var unresolvedStepProcess = CreateOrderProcess() with
        {
            Steps =
            [
                new BusinessProcessStep(1, "Process order creation request", [ControllerId], Conclusion("Receives the order request.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(ControllerId))),
                new BusinessProcessStep(2, "Authorize payment", [], Conclusion("Cannot be established.", ConclusionStatus.Unknown, Confidence.Unknown)),
            ],
        };
        var businessProcesses = new BusinessProcessResult(null, [unresolvedStepProcess], [], ValidationStatus.Downgraded, false, null);

        var document = GenerateUseCase(BuildUnderstanding(businessProcesses));
        var claims = document.Sections.Single(s => s.Id == "usecase-flow").Claims;

        Assert.Contains(claims, c => c.Conclusion.Status == ConclusionStatus.Unknown);
        Assert.DoesNotContain(claims, c => c.Conclusion.Statement.Contains("PaymentService"));
    }

    // ---- E. Data effects ----

    [Fact]
    public void DataEffects_ProjectsWriteToOrders()
    {
        var document = GenerateUseCase(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "data-effects");

        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("Writes") && c.Conclusion.Statement.Contains(TableId));
    }

    // ---- F/L. Mermaid ----

    [Fact]
    public void Mermaid_ArtifactExists_ForEachUseCase()
    {
        var document = GenerateUseCase(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "use-cases");

        Assert.Single(section.Artifacts);
        Assert.Equal(DocumentArtifactKind.Mermaid, section.Artifacts[0].Kind);
    }

    [Fact]
    public void Mermaid_ArtifactId_IsDeterministic_UsesUseCaseConvention()
    {
        var document1 = GenerateUseCase(BuildUnderstanding());
        var document2 = GenerateUseCase(BuildUnderstanding());

        var id1 = document1.Sections.Single(s => s.Id == "use-cases").Artifacts[0].Id;
        var id2 = document2.Sections.Single(s => s.Id == "use-cases").Artifacts[0].Id;

        Assert.Equal(id1, id2);
        Assert.Equal($"usecase:usecase:process:{ControllerId}", id1);
    }

    [Fact]
    public void Mermaid_ShowsActorAndUseCaseNodes_WithArrow()
    {
        var document = GenerateUseCase(BuildUnderstanding());
        var content = document.Sections.Single(s => s.Id == "use-cases").Artifacts[0].Content;

        Assert.Contains("flowchart LR", content);
        Assert.Contains("Unknown Actor", content);
        Assert.Contains("Create Order", content);
        Assert.Contains("A --> U", content);
    }

    [Fact]
    public void Mermaid_NoFabricatedActorNode()
    {
        var document = GenerateUseCase(BuildUnderstanding());
        var content = document.Sections.Single(s => s.Id == "use-cases").Artifacts[0].Content;

        Assert.DoesNotContain("Customer", content);
        Assert.DoesNotContain("Administrator", content);
    }

    [Fact]
    public void Mermaid_EvidenceTracesToEntryPointNode()
    {
        var document = GenerateUseCase(BuildUnderstanding());
        var artifact = document.Sections.Single(s => s.Id == "use-cases").Artifacts[0];

        Assert.Contains(artifact.Evidence, e => e.Reference.NodeId == ControllerId);
    }

    [Fact]
    public void Mermaid_ArtifactWithFabricatedEvidence_IsStrippedByValidator()
    {
        var document = GenerateUseCase(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "use-cases");
        var realArtifact = section.Artifacts[0];
        var poisoned = realArtifact with { Evidence = [.. realArtifact.Evidence, new DocumentEvidence(EvidenceReference.ForNode("OrderSystem.PaymentService"), "fake", null)] };
        var poisonedDocument = document with { Sections = document.Sections.Select(s => s.Id == "use-cases" ? s with { Artifacts = [poisoned] } : s).ToList() };

        var context = DocumentValidationContext.From(BuildUnderstanding());
        var (validated, warnings) = DocumentValidator.Validate(poisonedDocument, context);

        var validatedArtifact = validated.Sections.Single(s => s.Id == "use-cases").Artifacts[0];
        Assert.DoesNotContain(validatedArtifact.Evidence, e => e.Reference.NodeId == "OrderSystem.PaymentService");
        Assert.NotEmpty(warnings);
    }

    // ---- G. Status ----

    [Fact]
    public void Confidence_IsPreserved_FromTheUnderlyingProcess()
    {
        var lowConfidenceProcess = CreateOrderProcess() with { Conclusion = Conclusion("x", ConclusionStatus.Inferred, Confidence.Low, EvidenceReference.ForNode(ControllerId)) };
        var businessProcesses = new BusinessProcessResult(null, [lowConfidenceProcess], [], ValidationStatus.Validated, false, null);

        var document = GenerateUseCase(BuildUnderstanding(businessProcesses));
        var claim = document.Sections.Single(s => s.Id == "use-cases").Claims.Single();

        Assert.Equal(Confidence.Low, claim.Conclusion.Confidence);
    }

    // ---- H. Evidence ----

    [Fact]
    public void FabricatedUseCaseEvidence_IsRejected()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding());
        var claim = new DocumentClaim("t#1", new Conclusion(
            "Process Payment.", ConclusionStatus.Confirmed, Confidence.High, [EvidenceReference.ForNode("OrderSystem.PaymentService")], null, ValidationStatus.Validated, []));

        var validated = DocumentValidator.ValidateClaim(claim, context);
        Assert.NotEqual(ConclusionStatus.Confirmed, validated.Conclusion.Status);
    }

    // ---- I. Hallucination ----

    [Theory]
    [InlineData("Process Payment")]
    [InlineData("Manage Inventory")]
    [InlineData("Send Email")]
    [InlineData("Synchronize ERP")]
    [InlineData("Authenticate User")]
    [InlineData("Approve Order")]
    public void FabricatedUseCase_NeverBecomesConfirmed(string fabricatedUseCaseName)
    {
        // Built through the real BusinessProcessInterpretationService/EvidenceValidator pipeline
        // (like every other phase's hallucination test), never a hand-crafted invalid
        // Confirmed+fabricated-evidence Conclusion.
        var graph = SampleGraph();
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode(ControllerId) with { IncludeIncoming = false });
        var mockJson = $$"""
            { "processes": [
                { "name": "{{fabricatedUseCaseName}}", "description": "x", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "nodeId": "OrderSystem.PaymentService" } ], "steps": [] }
              ] }
            """;
        var (processes, _) = BusinessProcessInterpretationService.BuildProcessesFromResponse(ControllerId, context.Paths, mockJson, context);
        var businessProcesses = new BusinessProcessResult(null, processes, [], ValidationStatus.Rejected, false, null);

        var understanding = BuildUnderstanding(businessProcesses, graph);
        var result = DocumentGenerationService.Generate(understanding, new DocumentGenerationRequest(Type: DocumentType.UseCase), new UseCaseDocumentGenerator());

        Assert.DoesNotContain(result.Document.Sections.SelectMany(s => s.Claims),
            c => c.Conclusion.Statement.Contains(fabricatedUseCaseName) && c.Conclusion.Status == ConclusionStatus.Confirmed);
    }

    // ---- J. Business rule safety ----

    [Fact]
    public void UseCaseDocument_NeverProducesBusinessRuleContent_BusinessRuleIsItsOwnIndependentGenerator()
    {
        // Phase 7-4C introduces BusinessRule under the same Pia.AI.Documentation.BusinessAnalysis
        // namespace as its own independent generator (BusinessRuleDocumentGenerator) — a namespace-
        // level reflection guard can no longer distinguish the two, so this asserts behaviorally
        // instead: a generated Use Case Document itself never carries a Business Rule section or
        // Business Rule Document type, proving UseCaseDocumentGenerator never references or produces one.
        var document = GenerateUseCase(BuildUnderstanding());
        Assert.NotEqual(DocumentType.BusinessRule, document.DocumentType);
        Assert.DoesNotContain(document.Sections, s => s.Id.StartsWith("business-rule", StringComparison.Ordinal) || s.Id.StartsWith("rule-", StringComparison.Ordinal));
    }

    // ---- K. Use case relationship safety ----

    [Fact]
    public void NoIncludeExtendOrGeneralizationTypeExists()
    {
        var assembly = typeof(UseCaseDocumentGenerator).Assembly;
        Assert.DoesNotContain(assembly.GetTypes(), t => t.Name.Contains("Include") || t.Name.Contains("Extend") || t.Name.Contains("Generalization"));
    }

    // ---- N. Truncation ----

    [Fact]
    public void UseCasesCap_TruncatesAndReportsReason()
    {
        var processes = Enumerable.Range(0, 5).Select(i => CreateOrderProcess() with { Id = $"process:node{i}", Name = $"Process {i}" }).ToList();
        var businessProcesses = new BusinessProcessResult(null, processes, [], ValidationStatus.Validated, false, null);

        var document = GenerateUseCase(BuildUnderstanding(businessProcesses), new DocumentGenerationRequest(Type: DocumentType.UseCase, MaximumClaims: 2));

        Assert.True(document.IsTruncated);
        Assert.NotNull(document.TruncationReason);
    }

    [Fact]
    public void ArtifactsCap_LimitsUseCaseDiagramCount()
    {
        var processes = Enumerable.Range(0, 3).Select(i => CreateOrderProcess() with { Id = $"process:node{i}", Name = $"Process {i}" }).ToList();
        var businessProcesses = new BusinessProcessResult(null, processes, [], ValidationStatus.Validated, false, null);

        var document = GenerateUseCase(BuildUnderstanding(businessProcesses), new DocumentGenerationRequest(Type: DocumentType.UseCase, MaximumArtifacts: 1, MaximumClaims: 200));

        Assert.Single(document.Sections.Single(s => s.Id == "use-cases").Artifacts);
    }

    // ---- O. Formatter ----

    [Fact]
    public void Format_RendersAll9SectionTitles()
    {
        var document = GenerateUseCase(BuildUnderstanding());
        var text = DocumentFormatter.Format(document);

        Assert.Contains("Use Case Overview", text);
        Assert.Contains("Actors", text);
        Assert.Contains("Use Cases", text);
        Assert.Contains("Actor / Use Case Relationships", text);
        Assert.Contains("Use Case Flow", text);
        Assert.Contains("Business Process Mapping", text);
        Assert.Contains("Data Effects", text);
        Assert.Contains("Unknowns and Limitations", text);
        Assert.Contains("Evidence and Traceability", text);
    }

    [Fact]
    public void Json_RoundTrips_AndIsDeterministic()
    {
        var document = GenerateUseCase(BuildUnderstanding());
        var json1 = DocumentSerializer.ToJson(document);
        var json2 = DocumentSerializer.ToJson(document);
        var roundTripped = DocumentSerializer.FromJson(json1);

        Assert.Equal(json1, json2);
        Assert.NotNull(roundTripped);
        Assert.Equal(9, roundTripped.Sections.Count);
    }

    // ---- Immutability ----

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

        GenerateUseCase(understanding);
        GenerateUseCase(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(stepCountBefore, businessProcesses.Processes[0].Steps.Count);
    }

    [Fact]
    public void Generate_RequiresNoAIProvider()
    {
        var document = GenerateUseCase(BuildUnderstanding());
        Assert.NotEmpty(document.Sections);
    }
}
