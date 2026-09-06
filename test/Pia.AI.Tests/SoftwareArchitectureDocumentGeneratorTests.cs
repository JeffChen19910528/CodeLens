using Pia.AI.BusinessProcess;
using Pia.AI.Context;
using Pia.AI.Documentation;
using Pia.AI.Documentation.SoftwareArchitecture;
using Pia.AI.Interpretation;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;
using BusinessProcessModel = Pia.AI.BusinessProcess.BusinessProcess;

namespace Pia.AI.Tests;

/// <summary>
/// Phase 7-2 tests (spec's A-M categories) against small hand-built <see cref="SystemUnderstanding.SystemUnderstanding"/>
/// instances: <see cref="SoftwareArchitectureDocumentGenerator"/> is a pure, no-AI projection reusing
/// the exact Phase 7-1 Document/Claim/Evidence/Validator infrastructure — never a second analysis
/// engine, never a naming-convention heuristic, never a fabricated external system/actor/business rule.
/// </summary>
public class SoftwareArchitectureDocumentGeneratorTests
{
    private const string ControllerId = "OrderSystem.OrderController";
    private const string ServiceId = "OrderSystem.OrderService";
    private const string RepositoryId = "OrderSystem.OrderRepository";
    private const string InsertId = "OrderSystem.OrderRepository.Insert()";
    private const string TableId = "dbo.Orders";
    private const string CustomerTableId = "dbo.Customers";

    private static KnowledgeGraph SampleGraph() => Graph(
        [
            Node(ControllerId, KnowledgeNodeKind.Class, "OrderController"),
            Node(ServiceId, KnowledgeNodeKind.Class, "OrderService"),
            Node(RepositoryId, KnowledgeNodeKind.Class, "OrderRepository"),
            Node(InsertId, KnowledgeNodeKind.Method, "Insert"),
            Node(TableId, KnowledgeNodeKind.Table, "Orders"),
            Node(CustomerTableId, KnowledgeNodeKind.Table, "Customers"),
            Node("dbo.Orders.CustomerId", KnowledgeNodeKind.Column, "CustomerId"),
            Node("dbo.Customers.CustomerId", KnowledgeNodeKind.Column, "CustomerId"),
            Node("namespace:OrderSystem", KnowledgeNodeKind.Namespace, "OrderSystem"),
        ],
        [
            Edge("namespace:OrderSystem", ControllerId, KnowledgeEdgeKind.Contains, evidence: null),
            Edge("namespace:OrderSystem", ServiceId, KnowledgeEdgeKind.Contains, evidence: null),
            Edge("namespace:OrderSystem", RepositoryId, KnowledgeEdgeKind.Contains, evidence: null),
            Edge(ControllerId, ServiceId, KnowledgeEdgeKind.DependsOn),
            Edge(ServiceId, RepositoryId, KnowledgeEdgeKind.DependsOn),
            Edge(InsertId, TableId, KnowledgeEdgeKind.Writes),
            Edge("dbo.Orders.CustomerId", "dbo.Customers.CustomerId", KnowledgeEdgeKind.ForeignKey),
            Edge(RepositoryId, null, KnowledgeEdgeKind.Calls, status: ResolutionStatus.Unresolved),
        ]);

    private static Conclusion Conclusion(string statement, ConclusionStatus status, Confidence confidence = Confidence.Medium, params EvidenceReference[] evidence) =>
        new(statement, status, confidence, evidence, "reasoning", ValidationStatus.Validated, []);

    private static SystemUnderstanding.SystemUnderstanding BuildUnderstanding(
        SystemInterpretation? interpretation = null, BusinessProcessResult? businessProcesses = null) =>
        SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(SampleGraph()),
            interpretation ?? new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            businessProcesses ?? new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

    private static Document GenerateSa(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest? request = null) =>
        new SoftwareArchitectureDocumentGenerator().Generate(understanding, request ?? new DocumentGenerationRequest(Type: DocumentType.SoftwareArchitecture));

    // ---- A. Model / type ----

    [Fact]
    public void DocumentType_SoftwareArchitecture_Exists()
    {
        Assert.True(Enum.IsDefined(DocumentType.SoftwareArchitecture));
    }

    [Fact]
    public void Generate_ProducesADocumentOfTypeSoftwareArchitecture()
    {
        var document = GenerateSa(BuildUnderstanding());

        Assert.Equal(DocumentType.SoftwareArchitecture, document.DocumentType);
    }

    [Fact]
    public void Generate_Produces14SectionsInFixedOrder()
    {
        var document = GenerateSa(BuildUnderstanding());

        var expectedIds = new[]
        {
            "system-overview", "functional-areas", "architecture-overview", "components", "project-structure",
            "dependency-architecture", "execution-architecture", "data-architecture", "database-access",
            "external-interactions", "architectural-observations", "business-process-summary",
            "known-limitations-unknowns", "evidence-traceability",
        };

        Assert.Equal(expectedIds, document.Sections.OrderBy(s => s.Order).Select(s => s.Id).ToArray());
    }

    [Fact]
    public void DocumentGenerationService_Generate_AcceptsTheSoftwareArchitectureGeneratorExplicitly()
    {
        var result = DocumentGenerationService.Generate(
            BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.SoftwareArchitecture), new SoftwareArchitectureDocumentGenerator());

        Assert.Equal(DocumentType.SoftwareArchitecture, result.Document.DocumentType);
        Assert.Empty(result.Errors);
    }

    // ---- B. System overview ----

    [Fact]
    public void SystemOverview_ConfirmedPurpose_IsPresentedAsConfirmed()
    {
        var interpretation = new SystemInterpretation(
            null, new SystemPurpose(Conclusion("The system provides order creation functionality.", ConclusionStatus.Confirmed, Confidence.High, EvidenceReference.ForNode(ControllerId))),
            [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null);

        var document = GenerateSa(BuildUnderstanding(interpretation));
        var claim = document.Sections.Single(s => s.Id == "system-overview").Claims.Single();

        Assert.Equal(ConclusionStatus.Confirmed, claim.Conclusion.Status);
    }

    [Fact]
    public void SystemOverview_InferredPurpose_IsExplicitlyMarkedInferred()
    {
        var interpretation = new SystemInterpretation(
            null, new SystemPurpose(Conclusion("The analyzed code appears to support order management.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(ControllerId))),
            [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null);

        var document = GenerateSa(BuildUnderstanding(interpretation));
        var claim = document.Sections.Single(s => s.Id == "system-overview").Claims.Single();

        Assert.Equal(ConclusionStatus.Inferred, claim.Conclusion.Status);
    }

    [Fact]
    public void SystemOverview_NoPurpose_StatesItCannotBeEstablished_NeverFabricated()
    {
        var document = GenerateSa(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "system-overview");

        Assert.Empty(section.Claims);
        Assert.Contains("could not be established", section.Summary);
    }

    [Fact]
    public void SystemOverview_NeverInfersPurposeFromProjectOrClassNames()
    {
        // No SystemInterpretation.Purpose supplied at all — even though the graph contains
        // "OrderController"/"OrderService"/"OrderRepository", the generator must not synthesize a
        // purpose statement from those names.
        var document = GenerateSa(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "system-overview");

        Assert.DoesNotContain(section.Claims, c => c.Conclusion.Statement.Contains("Order", StringComparison.Ordinal));
    }

    // ---- C. Functional areas ----

    [Fact]
    public void FunctionalAreas_ValidArea_IsProjected()
    {
        var area = new FunctionalArea("Order Management", Conclusion("Manages orders.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(ControllerId)));
        var interpretation = new SystemInterpretation(null, null, [area], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null);

        var document = GenerateSa(BuildUnderstanding(interpretation));
        var claim = document.Sections.Single(s => s.Id == "functional-areas").Claims.Single();

        Assert.Equal("Manages orders.", claim.Conclusion.Statement);
    }

    [Fact]
    public void FunctionalAreas_InferredArea_RemainsInferred()
    {
        var area = new FunctionalArea("Order Management", Conclusion("Manages orders.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(ControllerId)));
        var interpretation = new SystemInterpretation(null, null, [area], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null);

        var document = GenerateSa(BuildUnderstanding(interpretation));
        var claim = document.Sections.Single(s => s.Id == "functional-areas").Claims.Single();

        Assert.Equal(ConclusionStatus.Inferred, claim.Conclusion.Status);
    }

    [Fact]
    public void FunctionalAreas_NoneEstablished_ExplainsWhyRatherThanShowingBlank()
    {
        var document = GenerateSa(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "functional-areas");

        Assert.Empty(section.Claims);
        Assert.NotNull(section.Summary);
    }

    [Fact]
    public void FunctionalAreas_FabricatedPaymentManagement_NeverAppearsAsConfirmed()
    {
        // A hypothetical fabricated area citing nonexistent evidence — proves the section merely
        // projects whatever SystemInterpretation validated; it never independently re-confirms.
        var area = new FunctionalArea("Payment Management", Conclusion("Handles payments.", ConclusionStatus.Unknown, Confidence.Unknown));
        var interpretation = new SystemInterpretation(null, null, [area], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null);

        var document = GenerateSa(BuildUnderstanding(interpretation));
        var claim = document.Sections.Single(s => s.Id == "functional-areas").Claims.Single();

        Assert.NotEqual(ConclusionStatus.Confirmed, claim.Conclusion.Status);
    }

    // ---- D. Architecture ----

    [Fact]
    public void Components_AreOrderedByNamespaceThenLabelThenId()
    {
        var document = GenerateSa(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "components");

        var labels = section.Claims.Select(c => c.Conclusion.Statement).ToList();
        Assert.Equal(labels.OrderBy(x => x, StringComparer.Ordinal).ToList(), labels);
    }

    [Fact]
    public void Components_IncludeNamespaceInStatement_WhenKnown()
    {
        var document = GenerateSa(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "components");

        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("namespace 'OrderSystem'"));
    }

    [Fact]
    public void DependencyArchitecture_ConfirmedRelationship_IsProjected()
    {
        var document = GenerateSa(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "dependency-architecture");

        Assert.Contains(section.Claims, c =>
            c.Conclusion.Statement.Contains(ControllerId) && c.Conclusion.Statement.Contains(ServiceId) &&
            c.Conclusion.Status == ConclusionStatus.Confirmed);
    }

    [Fact]
    public void ArchitectureOverview_InferredObservation_IsMarkedInferred_NeverConfirmedFromNamingAlone()
    {
        var observation = new ArchitecturalObservation(Conclusion(
            "The observed relationships are consistent with a Controller -> Service -> Repository structure.",
            ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForEdge(ControllerId, ServiceId, KnowledgeEdgeKind.DependsOn)));
        var interpretation = new SystemInterpretation(null, null, [], [], [observation], [], [], [], [], [], ValidationStatus.Validated, false, null);

        var document = GenerateSa(BuildUnderstanding(interpretation));
        var claim = document.Sections.Single(s => s.Id == "architecture-overview").Claims.Single();

        Assert.Equal(ConclusionStatus.Inferred, claim.Conclusion.Status);
    }

    [Fact]
    public void ArchitectureOverview_NoObservation_NeverClaimsAConfirmedThreeTierArchitecture()
    {
        // Naming alone (OrderController/OrderService/OrderRepository all exist in the graph) must
        // never be converted into an architecture claim without an actual ArchitecturalObservation.
        var document = GenerateSa(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "architecture-overview");

        Assert.Empty(section.Claims);
        Assert.DoesNotContain("Confirmed three-tier", section.Summary ?? string.Empty);
    }

    [Fact]
    public void UnresolvedCallRelationship_CannotBeCitedAsAConfirmedArchitectureClaim()
    {
        var understanding = BuildUnderstanding();
        var context = DocumentValidationContext.From(understanding);
        var claim = new DocumentClaim("test#1", new Conclusion(
            $"{RepositoryId} resolves its dynamic call.", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForEdge(RepositoryId, null, KnowledgeEdgeKind.Calls)], null, ValidationStatus.Validated, []));

        var validated = DocumentValidator.ValidateClaim(claim, context);

        Assert.NotEqual(ConclusionStatus.Confirmed, validated.Conclusion.Status);
    }

    [Fact]
    public void Generate_DeterministicOrdering_ForRepeatedCalls()
    {
        var understanding = BuildUnderstanding();
        var document1 = GenerateSa(understanding);
        var document2 = GenerateSa(understanding);

        Assert.Equal(DocumentSerializer.ToJson(document1), DocumentSerializer.ToJson(document2));
    }

    // ---- Phase 8-3: Project Structure ----

    [Fact]
    public void ProjectStructure_WithNoModules_HonestlyReportsASingleAnalyzedProject()
    {
        var document = GenerateSa(BuildUnderstanding());

        var section = document.Sections.Single(s => s.Id == "project-structure");
        Assert.Empty(section.Claims);
        Assert.Contains("Single analyzed project", section.Summary);
    }

    [Fact]
    public void ProjectStructure_WithModules_ListsEachProjectAndItsReferences()
    {
        var graph = Graph(
            [
                Node("module:Web/Web.csproj", KnowledgeNodeKind.Module, "Web"),
                Node("module:Application/Application.csproj", KnowledgeNodeKind.Module, "Application"),
            ],
            [
                Edge("module:Web/Web.csproj", "module:Application/Application.csproj", KnowledgeEdgeKind.DependsOn),
            ]);

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

        var document = GenerateSa(understanding);
        var section = document.Sections.Single(s => s.Id == "project-structure");

        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("Web") && c.Conclusion.Status == ConclusionStatus.Confirmed);
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("Application") && c.Conclusion.Status == ConclusionStatus.Confirmed);
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("module:Web/Web.csproj") && c.Conclusion.Statement.Contains("module:Application/Application.csproj"));
    }

    [Fact]
    public void ProjectStructure_IsAtASectionDistinctFromDependencyArchitecture_ButSharesTheSameEdgeEvidence()
    {
        var graph = Graph(
            [
                Node("module:Web/Web.csproj", KnowledgeNodeKind.Module, "Web"),
                Node("module:Application/Application.csproj", KnowledgeNodeKind.Module, "Application"),
            ],
            [
                Edge("module:Web/Web.csproj", "module:Application/Application.csproj", KnowledgeEdgeKind.DependsOn),
            ]);

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

        var document = GenerateSa(understanding);

        Assert.NotEmpty(document.Sections.Single(s => s.Id == "project-structure").Claims);
        Assert.NotEmpty(document.Sections.Single(s => s.Id == "dependency-architecture").Claims);
    }

    [Fact]
    public void ProjectStructure_NeverFabricatesAModule_WhenNoneExistInEvidence()
    {
        var document = GenerateSa(BuildUnderstanding());
        var text = DocumentFormatter.Format(document);

        Assert.DoesNotContain("module:", text);
    }

    // ---- E. Execution ----

    [Fact]
    public void ExecutionArchitecture_ProjectsRealPaths_NoNewTraversal()
    {
        var document = GenerateSa(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "execution-architecture");

        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains(InsertId) && c.Conclusion.Statement.Contains(TableId));
    }

    [Fact]
    public void ExecutionArchitecture_PreservesOrder_AsGivenByStructuralSystemModel()
    {
        var understanding = BuildUnderstanding();
        var document = GenerateSa(understanding);

        var section = document.Sections.Single(s => s.Id == "execution-architecture");
        var expectedTexts = understanding.Structure.ExecutionPaths.Select(p => "Execution path: " + string.Join(" -> ", p.NodeIds)).ToList();

        Assert.Equal(expectedTexts, section.Claims.Select(c => c.Conclusion.Statement).ToList());
    }

    [Fact]
    public void ExecutionArchitecture_Truncates_WhenMaximumClaimsIsSmall()
    {
        var document = GenerateSa(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.SoftwareArchitecture, MaximumClaims: 1));

        var section = document.Sections.Single(s => s.Id == "execution-architecture");
        Assert.True(section.Claims.Count <= 1);
        Assert.True(document.IsTruncated);
    }

    // ---- F. Database ----

    [Fact]
    public void DataArchitecture_ProjectsTablesAndForeignKeys()
    {
        var document = GenerateSa(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "data-architecture");

        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains(TableId));
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("ForeignKey"));
    }

    [Fact]
    public void DatabaseAccess_PreservesWriteSemantics()
    {
        var document = GenerateSa(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "database-access");

        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("Writes") && c.Conclusion.Statement.Contains(TableId));
    }

    [Fact]
    public void DynamicSqlWithNoResolvedTarget_NeverInventsADatabaseTarget()
    {
        var dynamicGraph = Graph(
            [Node(InsertId, KnowledgeNodeKind.Method), Node("Insert.cs#0", KnowledgeNodeKind.SqlStatement)],
            [Edge(InsertId, "Insert.cs#0", KnowledgeEdgeKind.ExecutesSql)]);
        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(dynamicGraph),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

        var document = GenerateSa(understanding);
        var section = document.Sections.Single(s => s.Id == "database-access");

        Assert.DoesNotContain(section.Claims, c => c.Conclusion.Statement.Contains("dbo."));
    }

    // ---- G. External systems ----

    [Fact]
    public void ExternalInteractions_NoEvidence_StatesNotConfirmed_NeverGuesses()
    {
        var document = GenerateSa(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "external-interactions");

        Assert.Contains("not confirmed", section.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ERP", section.Summary!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExternalInteractions_NeverInventsRestApiOrErpOrRedisFromNamingAlone()
    {
        var document = GenerateSa(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "external-interactions");

        Assert.Empty(section.Claims);
    }

    // ---- H. Business process ----

    [Fact]
    public void BusinessProcessSummary_ProjectsExistingProcess_StepOrderPreserved()
    {
        var step1 = new BusinessProcessStep(1, "Receive request", [ControllerId], Conclusion("Handles the request.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(ControllerId)));
        var step2 = new BusinessProcessStep(2, "Persist order", [InsertId], Conclusion("Persists the order.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(InsertId)));
        var process = new BusinessProcessModel("process:A", "Create Order", [step1, step2], [], Conclusion("Creates an order.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(ControllerId)), []);
        var businessProcesses = new BusinessProcessResult(null, [process], [], ValidationStatus.Validated, false, null);

        var document = GenerateSa(BuildUnderstanding(businessProcesses: businessProcesses));
        var section = document.Sections.Single(s => s.Id == "business-process-summary");

        Assert.Equal(
            ["Creates an order.", "Handles the request.", "Persists the order."],
            section.Claims.Select(c => c.Conclusion.Statement).ToArray());
    }

    [Fact]
    public void BusinessProcessSummary_FabricatedProcess_RejectedByValidator_NeverConfirmed()
    {
        // Built through the real BusinessProcessInterpretationService/EvidenceValidator pipeline
        // (like Phase 6-6-4B's own hallucination tests) rather than hand-crafting an invalid
        // Confirmed+fabricated-evidence Conclusion directly — EvidenceValidator never produces that
        // combination, so a hand-built one would prove nothing about the real pipeline's behavior.
        var context = KnowledgeGraphContextBuilder.Build(SampleGraph(), ContextRequest.ForNode(ControllerId) with { IncludeIncoming = false });
        const string mockJson = """
            { "processes": [
                { "name": "Create Order", "description": "x", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "nodeId": "OrderSystem.PaymentService" } ], "steps": [] }
              ] }
            """;
        var (processes, _) = BusinessProcessInterpretationService.BuildProcessesFromResponse(ControllerId, context.Paths, mockJson, context);
        var businessProcesses = new BusinessProcessResult(null, processes, [], ValidationStatus.Rejected, false, null);

        var result = DocumentGenerationService.Generate(
            BuildUnderstanding(businessProcesses: businessProcesses),
            new DocumentGenerationRequest(Type: DocumentType.SoftwareArchitecture),
            new SoftwareArchitectureDocumentGenerator());

        var claim = result.Document.Sections.Single(s => s.Id == "business-process-summary").Claims.Single();
        Assert.Equal(ConclusionStatus.Unknown, claim.Conclusion.Status);
        Assert.DoesNotContain(result.Document.Sections.SelectMany(s => s.Claims),
            c => c.Conclusion.Status == ConclusionStatus.Confirmed && c.Conclusion.Statement.Contains("PaymentService"));
    }

    // ---- I. Status / confidence preserved ----

    [Fact]
    public void ArchitecturalObservations_PreservesConfidence()
    {
        var observation = new ArchitecturalObservation(Conclusion("x", ConclusionStatus.Inferred, Confidence.Low, EvidenceReference.ForNode(ControllerId)));
        var interpretation = new SystemInterpretation(null, null, [], [], [observation], [], [], [], [], [], ValidationStatus.Validated, false, null);

        var document = GenerateSa(BuildUnderstanding(interpretation));
        var claim = document.Sections.Single(s => s.Id == "architectural-observations").Claims.Single();

        Assert.Equal(Confidence.Low, claim.Conclusion.Confidence);
    }

    // ---- J. Evidence ----

    [Fact]
    public void KnownLimitations_ProjectsUnknownFindings_AndWarnings()
    {
        var unknown = Conclusion("Payment authorization mechanism cannot be established.", ConclusionStatus.Unknown, Confidence.Unknown);
        var interpretation = new SystemInterpretation(null, null, [], [], [], [], [], [unknown], [], [], ValidationStatus.Validated, false, null);
        var understanding = BuildUnderstanding(interpretation) with { Warnings = ["a relevant warning"] };

        var document = GenerateSa(understanding);
        var section = document.Sections.Single(s => s.Id == "known-limitations-unknowns");

        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("Payment authorization"));
        Assert.Contains("a relevant warning", section.Summary);
    }

    [Fact]
    public void EvidenceTraceabilitySection_IsAlwaysPresent_AndExplanatory()
    {
        var document = GenerateSa(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "evidence-traceability");

        Assert.NotNull(section.Summary);
        Assert.Contains("Evidence", section.Summary);
    }

    // ---- K. Hallucination protection ----

    [Theory]
    [InlineData("OrderSystem.PaymentService")]
    [InlineData("OrderSystem.PaymentController")]
    [InlineData("dbo.Payments")]
    [InlineData("OrderSystem.InventoryService")]
    [InlineData("OrderSystem.EmailService")]
    public void FabricatedEntities_NeverBecomeConfirmedClaims_AnywhereInTheDocument(string fabricatedId)
    {
        var interpretation = new SystemInterpretation(
            null, new SystemPurpose(Conclusion($"The system uses {fabricatedId}.", ConclusionStatus.Confirmed, Confidence.High, EvidenceReference.ForNode(fabricatedId))),
            [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null);

        var result = DocumentGenerationService.Generate(
            BuildUnderstanding(interpretation), new DocumentGenerationRequest(Type: DocumentType.SoftwareArchitecture), new SoftwareArchitectureDocumentGenerator());

        Assert.DoesNotContain(result.Document.Sections.SelectMany(s => s.Claims),
            c => c.Conclusion.Statement.Contains(fabricatedId) && c.Conclusion.Status == ConclusionStatus.Confirmed);
    }

    // ---- L. Formatter ----

    [Fact]
    public void Format_RendersAllThirteenSectionTitles()
    {
        var document = GenerateSa(BuildUnderstanding());
        var text = DocumentFormatter.Format(document);

        Assert.Contains("System Overview", text);
        Assert.Contains("Functional Areas", text);
        Assert.Contains("Architecture Overview", text);
        Assert.Contains("Components / Type Overview", text);
        Assert.Contains("Dependency Architecture", text);
        Assert.Contains("Execution Architecture", text);
        Assert.Contains("Data Architecture", text);
        Assert.Contains("Database Access Summary", text);
        Assert.Contains("External Interactions", text);
        Assert.Contains("Architectural Observations", text);
        Assert.Contains("Business Process Summary", text);
        Assert.Contains("Known Limitations and Unknowns", text);
        Assert.Contains("Evidence and Traceability", text);
    }

    [Fact]
    public void Json_RoundTrips_AndIsDeterministic()
    {
        var document = GenerateSa(BuildUnderstanding());
        var json1 = DocumentSerializer.ToJson(document);
        var json2 = DocumentSerializer.ToJson(document);
        var roundTripped = DocumentSerializer.FromJson(json1);

        Assert.Equal(json1, json2);
        Assert.NotNull(roundTripped);
        Assert.Equal(14, roundTripped.Sections.Count);
    }

    // ---- M. Immutability ----

    [Fact]
    public void Generate_NeverMutatesTheKnowledgeGraphOrStructuralModel()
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

        GenerateSa(understanding);
        GenerateSa(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(typeCountBefore, structure.Types.Count);
    }

    [Fact]
    public void Generate_RequiresNoAIProvider()
    {
        // No IAIProvider anywhere in this call.
        var document = GenerateSa(BuildUnderstanding());

        Assert.NotEmpty(document.Sections);
    }
}
