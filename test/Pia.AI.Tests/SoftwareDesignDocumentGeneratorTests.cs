using Pia.AI.BusinessProcess;
using Pia.AI.Context;
using Pia.AI.Documentation;
using Pia.AI.Documentation.SoftwareDesign;
using Pia.AI.Interpretation;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;

namespace Pia.AI.Tests;

/// <summary>
/// Phase 7-3 tests (spec's A-S categories) against small hand-built <see cref="SystemUnderstanding.SystemUnderstanding"/>
/// instances: <see cref="SoftwareDesignDocumentGenerator"/> is a pure, no-AI projection reusing the
/// exact Phase 7-1/7-2 Document/Claim/Evidence/Validator infrastructure — never a second analysis
/// engine, never a naming-convention heuristic, never a fabricated entity.
/// </summary>
public class SoftwareDesignDocumentGeneratorTests
{
    private const string ControllerId = "OrderSystem.OrderController";
    private const string ServiceId = "OrderSystem.OrderService";
    private const string RepositoryId = "OrderSystem.OrderRepository";
    private const string InterfaceId = "OrderSystem.IOrderRepository";
    private const string InsertId = "OrderSystem.OrderRepository.Insert()";
    private const string CreateOrderId = "OrderSystem.OrderService.CreateOrder()";
    private const string TableId = "dbo.Orders";
    private const string ParamId = "OrderSystem.OrderRepository.Insert()#param:orderId";
    private const string PropertyId = "OrderSystem.OrderService.Repository";
    private const string FieldId = "OrderSystem.OrderService._repository";

    private static KnowledgeGraph SampleGraph() => Graph(
        [
            Node(ControllerId, KnowledgeNodeKind.Class, "OrderController"),
            Node(ServiceId, KnowledgeNodeKind.Class, "OrderService"),
            Node(RepositoryId, KnowledgeNodeKind.Class, "OrderRepository"),
            Node(InterfaceId, KnowledgeNodeKind.Interface, "IOrderRepository"),
            Node(InsertId, KnowledgeNodeKind.Method, "Insert"),
            Node(CreateOrderId, KnowledgeNodeKind.Method, "CreateOrder"),
            Node(TableId, KnowledgeNodeKind.Table, "Orders"),
            Node(ParamId, KnowledgeNodeKind.Parameter, "orderId"),
            Node(PropertyId, KnowledgeNodeKind.Property, "Repository"),
            Node(FieldId, KnowledgeNodeKind.Field, "_repository"),
            Node("namespace:OrderSystem", KnowledgeNodeKind.Namespace, "OrderSystem"),
        ],
        [
            Edge("namespace:OrderSystem", ControllerId, KnowledgeEdgeKind.Contains, evidence: null),
            Edge("namespace:OrderSystem", ServiceId, KnowledgeEdgeKind.Contains, evidence: null),
            Edge("namespace:OrderSystem", RepositoryId, KnowledgeEdgeKind.Contains, evidence: null),
            Edge("namespace:OrderSystem", InterfaceId, KnowledgeEdgeKind.Contains, evidence: null),
            Edge(RepositoryId, InterfaceId, KnowledgeEdgeKind.Implements),
            Edge(CreateOrderId, InsertId, KnowledgeEdgeKind.Calls),
            Edge(InsertId, TableId, KnowledgeEdgeKind.Writes),
            Edge("dbo.Orders.CustomerId", "dbo.Customers.CustomerId", KnowledgeEdgeKind.ForeignKey),
            Edge(RepositoryId, InsertId, KnowledgeEdgeKind.Declares, evidence: null),
            Edge(ServiceId, CreateOrderId, KnowledgeEdgeKind.Declares, evidence: null),
            Edge(ServiceId, PropertyId, KnowledgeEdgeKind.Declares, evidence: null),
            Edge(ServiceId, FieldId, KnowledgeEdgeKind.Declares, evidence: null),
            Edge(InsertId, ParamId, KnowledgeEdgeKind.HasParameter, evidence: null),
            Edge(RepositoryId, null, KnowledgeEdgeKind.Calls, status: ResolutionStatus.Unresolved),
            Edge(InsertId, null, KnowledgeEdgeKind.Calls, status: ResolutionStatus.Unresolved),
        ]);

    private static SystemUnderstanding.SystemUnderstanding BuildUnderstanding(
        SystemInterpretation? interpretation = null, BusinessProcessResult? businessProcesses = null) =>
        SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(SampleGraph()),
            interpretation ?? new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            businessProcesses ?? new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

    private static Document GenerateSd(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest? request = null) =>
        new SoftwareDesignDocumentGenerator().Generate(understanding, request ?? new DocumentGenerationRequest(Type: DocumentType.SoftwareDesign));

    // ---- A. Model / type ----

    [Fact]
    public void DocumentType_SoftwareDesign_Exists()
    {
        Assert.True(Enum.IsDefined(DocumentType.SoftwareDesign));
    }

    [Fact]
    public void Generate_ProducesADocumentOfTypeSoftwareDesign()
    {
        var document = GenerateSd(BuildUnderstanding());
        Assert.Equal(DocumentType.SoftwareDesign, document.DocumentType);
    }

    [Fact]
    public void Generate_Produces16SectionsInFixedOrder()
    {
        var document = GenerateSd(BuildUnderstanding());

        var expectedIds = new[]
        {
            "design-overview", "type-class-design", "inheritance-implementation", "interface-design",
            "method-design", "parameter-design", "property-design", "field-design", "dependency-design",
            "call-relationship-design", "sql-database-design", "detailed-execution-design",
            "database-relationships", "implementation-constraints", "design-unknowns", "evidence-traceability",
        };

        Assert.Equal(expectedIds, document.Sections.OrderBy(s => s.Order).Select(s => s.Id).ToArray());
    }

    [Fact]
    public void DocumentGenerationService_Generate_AcceptsTheSoftwareDesignGeneratorExplicitly()
    {
        var result = DocumentGenerationService.Generate(
            BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.SoftwareDesign), new SoftwareDesignDocumentGenerator());

        Assert.Equal(DocumentType.SoftwareDesign, result.Document.DocumentType);
        Assert.Empty(result.Errors);
    }

    // ---- B. Type design ----

    [Fact]
    public void TypeClassDesign_ProjectsClassAndInterface_OrderedByNamespaceThenLabelThenId()
    {
        var document = GenerateSd(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "type-class-design");

        // All four types share namespace "OrderSystem", so order falls through to (label, id):
        // IOrderRepository, OrderController, OrderRepository, OrderService.
        var labels = section.Claims.Select(c => c.Conclusion.Statement.Split('\'')[1]).ToList();
        Assert.Equal(["IOrderRepository", "OrderController", "OrderRepository", "OrderService"], labels);
    }

    [Fact]
    public void TypeClassDesign_IncludesNamespace_AndEvidence()
    {
        var document = GenerateSd(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "type-class-design");
        var claim = section.Claims.Single(c => c.Conclusion.Statement.Contains("OrderController"));

        Assert.Contains("namespace 'OrderSystem'", claim.Conclusion.Statement);
        Assert.Contains(claim.Conclusion.Evidence, e => e.NodeId == ControllerId);
    }

    [Fact]
    public void TypeClassDesign_Truncates_WhenMaximumClaimsIsSmall()
    {
        var document = GenerateSd(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.SoftwareDesign, MaximumClaims: 1));

        var section = document.Sections.Single(s => s.Id == "type-class-design");
        Assert.Single(section.Claims);
        Assert.True(document.IsTruncated);
    }

    // ---- C. Inheritance ----

    [Fact]
    public void Inheritance_ProjectsImplementsRelationship()
    {
        var document = GenerateSd(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "inheritance-implementation");

        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains(RepositoryId) && c.Conclusion.Statement.Contains(InterfaceId));
    }

    [Fact]
    public void Inheritance_NeverInfersFromNaming_WhenNoRelationshipExists()
    {
        var graph = Graph([Node(ControllerId, KnowledgeNodeKind.Class), Node(ServiceId, KnowledgeNodeKind.Class)], []);
        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

        var document = GenerateSd(understanding);
        var section = document.Sections.Single(s => s.Id == "inheritance-implementation");

        Assert.Empty(section.Claims);
    }

    [Fact]
    public void Interface_UnresolvedImplementsRelationship_CannotBeCitedAsConfirmed()
    {
        var understanding = BuildUnderstanding();
        var context = DocumentValidationContext.From(understanding);
        var claim = new DocumentClaim("test#1", new Conclusion(
            $"{RepositoryId} resolves its dynamic call.", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForEdge(RepositoryId, null, KnowledgeEdgeKind.Calls)], null, ValidationStatus.Validated, []));

        var validated = DocumentValidator.ValidateClaim(claim, context);
        Assert.NotEqual(ConclusionStatus.Confirmed, validated.Conclusion.Status);
    }

    // ---- D. Methods ----

    [Fact]
    public void MethodDesign_ProjectsDeclaringTypeAndCalls()
    {
        var document = GenerateSd(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "method-design");
        var claim = section.Claims.Single(c => c.Conclusion.Statement.Contains(CreateOrderId));

        Assert.Contains($"declared by {ServiceId}", claim.Conclusion.Statement);
        Assert.Contains("calls 1 method", claim.Conclusion.Statement);
        Assert.Contains(claim.Conclusion.Evidence, e => e.EdgeSourceId == CreateOrderId && e.EdgeKind == KnowledgeEdgeKind.Calls);
    }

    [Fact]
    public void MethodDesign_DeterministicOrdering_ByDeclaringTypeThenLabel()
    {
        var document = GenerateSd(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "method-design");

        // Declared by OrderRepository sorts before declared by OrderService (Ordinal), regardless
        // of the method names' own alphabetical order (Insert vs CreateOrder).
        var insertIndex = section.Claims.ToList().FindIndex(c => c.Conclusion.Statement.Contains(InsertId));
        var createOrderIndex = section.Claims.ToList().FindIndex(c => c.Conclusion.Statement.Contains(CreateOrderId));
        Assert.True(insertIndex < createOrderIndex);
    }

    [Fact]
    public void MethodDesign_UnresolvedCall_IsUnknown_NeverConfirmed()
    {
        var validated = DocumentGenerationService.Generate(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.SoftwareDesign), new SoftwareDesignDocumentGenerator());
        var section = validated.Document.Sections.Single(s => s.Id == "method-design");
        var claim = section.Claims.Single(c => c.Conclusion.Statement.Contains(InsertId));

        Assert.NotEqual(ConclusionStatus.Confirmed, claim.Conclusion.Status);
    }

    // ---- E. Properties ----

    [Fact]
    public void PropertyDesign_ProjectsDeclaringType()
    {
        var document = GenerateSd(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "property-design");
        var claim = section.Claims.Single();

        Assert.Contains("Repository", claim.Conclusion.Statement);
        Assert.Contains($"on {ServiceId}", claim.Conclusion.Statement);
        Assert.Contains(claim.Conclusion.Evidence, e => e.NodeId == PropertyId);
    }

    // ---- F. Fields ----

    [Fact]
    public void FieldDesign_ProjectsDeclaringType()
    {
        var document = GenerateSd(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "field-design");
        var claim = section.Claims.Single();

        Assert.Contains("_repository", claim.Conclusion.Statement);
        Assert.Contains($"on {ServiceId}", claim.Conclusion.Statement);
    }

    [Fact]
    public void FieldDesign_NeverInfersSemanticsFromNaming()
    {
        var graph = Graph(
            [Node(ServiceId, KnowledgeNodeKind.Class), Node("OrderSystem.OrderService._connection", KnowledgeNodeKind.Field, "_connection")],
            [Edge(ServiceId, "OrderSystem.OrderService._connection", KnowledgeEdgeKind.Declares, evidence: null)]);
        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

        var document = GenerateSd(understanding);
        var claim = document.Sections.Single(s => s.Id == "field-design").Claims.Single();

        Assert.DoesNotContain("database connection", claim.Conclusion.Statement, StringComparison.OrdinalIgnoreCase);
    }

    // ---- G. Dependencies ----

    [Fact]
    public void DependencyDesign_ProjectsRealEdges()
    {
        var document = GenerateSd(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "dependency-design");

        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains(RepositoryId) && c.Conclusion.Statement.Contains(InterfaceId));
    }

    [Fact]
    public void DependencyDesign_UnresolvedDependency_NeverConfirmed()
    {
        var graph = Graph(
            [Node(ControllerId, KnowledgeNodeKind.Class)],
            [Edge(ControllerId, null, KnowledgeEdgeKind.DependsOn, status: ResolutionStatus.Unresolved)]);
        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

        var result = DocumentGenerationService.Generate(understanding, new DocumentGenerationRequest(Type: DocumentType.SoftwareDesign), new SoftwareDesignDocumentGenerator());
        var claim = result.Document.Sections.Single(s => s.Id == "dependency-design").Claims.Single();

        Assert.NotEqual(ConclusionStatus.Confirmed, claim.Conclusion.Status);
    }

    // ---- H. Calls ----

    [Theory]
    [InlineData(Confidence.High)]
    [InlineData(Confidence.Medium)]
    [InlineData(Confidence.Low)]
    public void CallRelationshipDesign_PreservesConfidence(Confidence confidence)
    {
        var graph = Graph(
            [Node(ControllerId, KnowledgeNodeKind.Method), Node(ServiceId, KnowledgeNodeKind.Method)],
            [Edge(ControllerId, ServiceId, KnowledgeEdgeKind.Calls, confidence)]);
        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

        var document = GenerateSd(understanding);
        var claim = document.Sections.Single(s => s.Id == "call-relationship-design").Claims.Single();

        Assert.Equal(confidence, claim.Conclusion.Confidence);
    }

    [Fact]
    public void CallRelationshipDesign_UnknownUnresolvedCall_NeverNormalizedToConfirmed()
    {
        var result = DocumentGenerationService.Generate(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.SoftwareDesign), new SoftwareDesignDocumentGenerator());
        var section = result.Document.Sections.Single(s => s.Id == "call-relationship-design");
        var unresolvedClaims = section.Claims.Where(c => c.Conclusion.Statement.Contains("(unresolved)")).ToList();

        Assert.NotEmpty(unresolvedClaims);
        Assert.All(unresolvedClaims, c => Assert.Equal(ConclusionStatus.Unknown, c.Conclusion.Status));
    }

    // ---- I. SQL ----

    [Theory]
    [InlineData(KnowledgeEdgeKind.Reads)]
    [InlineData(KnowledgeEdgeKind.Writes)]
    [InlineData(KnowledgeEdgeKind.ExecutesSql)]
    public void SqlDatabaseDesign_PreservesOperationKind(KnowledgeEdgeKind kind)
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method), Node("B", KnowledgeNodeKind.Table)],
            [Edge("A", "B", kind)]);
        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

        var document = GenerateSd(understanding);
        var claim = document.Sections.Single(s => s.Id == "sql-database-design").Claims.Single();

        Assert.Contains(kind.ToString(), claim.Conclusion.Statement);
    }

    [Fact]
    public void DynamicSql_NoResolvedTarget_NeverInventsADatabaseObject()
    {
        var graph = Graph(
            [Node(RepositoryId, KnowledgeNodeKind.Method), Node("Insert.cs#0", KnowledgeNodeKind.SqlStatement)],
            [Edge(RepositoryId, "Insert.cs#0", KnowledgeEdgeKind.ExecutesSql)]);
        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

        var document = GenerateSd(understanding);
        var section = document.Sections.Single(s => s.Id == "sql-database-design");

        Assert.DoesNotContain(section.Claims, c => c.Conclusion.Statement.Contains("dbo."));
    }

    // ---- J. Execution ----

    [Fact]
    public void DetailedExecutionDesign_PreservesExactStepOrder()
    {
        var understanding = BuildUnderstanding();
        var document = GenerateSd(understanding);
        var section = document.Sections.Single(s => s.Id == "detailed-execution-design");

        var expected = understanding.Structure.ExecutionPaths.Select(p => "Execution path: " + string.Join(" -> ", p.NodeIds)).ToList();
        Assert.Equal(expected, section.Claims.Select(c => c.Conclusion.Statement).ToList());
    }

    [Fact]
    public void DetailedExecutionDesign_Truncates_WhenMaximumClaimsIsSmall()
    {
        var document = GenerateSd(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.SoftwareDesign, MaximumClaims: 1));
        var section = document.Sections.Single(s => s.Id == "detailed-execution-design");

        Assert.True(section.Claims.Count <= 1);
    }

    // ---- K. Database ----

    [Fact]
    public void DatabaseRelationships_ProjectsForeignKey()
    {
        var document = GenerateSd(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "database-relationships");

        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("dbo.Orders.CustomerId") && c.Conclusion.Statement.Contains("dbo.Customers.CustomerId"));
    }

    // ---- L. Status ----

    [Fact]
    public void DesignUnknowns_PreservesUnknownFindings()
    {
        var unknown = new Conclusion("Payment authorization mechanism cannot be established.", ConclusionStatus.Unknown, Confidence.Unknown, [], null, ValidationStatus.Validated, []);
        var interpretation = new SystemInterpretation(null, null, [], [], [], [], [], [unknown], [], [], ValidationStatus.Validated, false, null);

        var document = GenerateSd(BuildUnderstanding(interpretation));
        var section = document.Sections.Single(s => s.Id == "design-unknowns");

        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("Payment authorization"));
    }

    // ---- M. Hallucination ----

    [Theory]
    [InlineData("OrderSystem.PaymentService")]
    [InlineData("OrderSystem.PaymentRepository")]
    [InlineData("OrderSystem.PaymentController")]
    [InlineData("dbo.Payments")]
    [InlineData("OrderSystem.InventoryService")]
    [InlineData("OrderSystem.EmailService")]
    [InlineData("OrderSystem.PaymentGateway")]
    public void FabricatedEntities_NeverBecomeConfirmedClaims(string fabricatedId)
    {
        var interpretation = new SystemInterpretation(
            null, new SystemPurpose(new Conclusion($"Uses {fabricatedId}.", ConclusionStatus.Confirmed, Confidence.High, [EvidenceReference.ForNode(fabricatedId)], null, ValidationStatus.Validated, [])),
            [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null);

        var context = DocumentValidationContext.From(BuildUnderstanding(interpretation));
        var claim = new DocumentClaim("t#1", new Conclusion(
            $"Uses {fabricatedId}.", ConclusionStatus.Confirmed, Confidence.High, [EvidenceReference.ForNode(fabricatedId)], null, ValidationStatus.Validated, []));

        var validated = DocumentValidator.ValidateClaim(claim, context);
        Assert.NotEqual(ConclusionStatus.Confirmed, validated.Conclusion.Status);
    }

    // ---- N. Evidence ----

    [Fact]
    public void EvidenceTraceabilitySection_IsAlwaysPresent()
    {
        var document = GenerateSd(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "evidence-traceability");

        Assert.NotNull(section.Summary);
        Assert.Contains("Evidence", section.Summary);
    }

    [Fact]
    public void ImplementationConstraints_ProjectsWarnings()
    {
        var understanding = BuildUnderstanding() with { Warnings = ["a relevant constraint"] };
        var document = GenerateSd(understanding);
        var section = document.Sections.Single(s => s.Id == "implementation-constraints");

        Assert.Contains("a relevant constraint", section.Summary);
    }

    // ---- O. Formatter ----

    [Fact]
    public void Format_RendersAll16SectionTitles()
    {
        var document = GenerateSd(BuildUnderstanding());
        var text = DocumentFormatter.Format(document);

        Assert.Contains("Design Overview", text);
        Assert.Contains("Type / Class Design", text);
        Assert.Contains("Inheritance and Implementation", text);
        Assert.Contains("Interface Design", text);
        Assert.Contains("Method Design", text);
        Assert.Contains("Parameter Design", text);
        Assert.Contains("Property Design", text);
        Assert.Contains("Field Design", text);
        Assert.Contains("Dependency Design", text);
        Assert.Contains("Call Relationship Design", text);
        Assert.Contains("SQL / Database Design", text);
        Assert.Contains("Detailed Execution Design", text);
        Assert.Contains("Database Relationships", text);
        Assert.Contains("Implementation Constraints", text);
        Assert.Contains("Design Unknowns", text);
        Assert.Contains("Evidence and Traceability", text);
    }

    [Fact]
    public void Json_RoundTrips_AndIsDeterministic()
    {
        var document = GenerateSd(BuildUnderstanding());
        var json1 = DocumentSerializer.ToJson(document);
        var json2 = DocumentSerializer.ToJson(document);
        var roundTripped = DocumentSerializer.FromJson(json1);

        Assert.Equal(json1, json2);
        Assert.NotNull(roundTripped);
        Assert.Equal(16, roundTripped.Sections.Count);
    }

    // ---- P. Immutability ----

    [Fact]
    public void Generate_NeverMutatesTheKnowledgeGraphOrStructuralModel()
    {
        var graph = SampleGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;
        var structure = StructuralDiscovery.Build(graph);
        var typeCountBefore = structure.Types.Count;
        var parameterCountBefore = structure.Parameters.Count;

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, structure,
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

        GenerateSd(understanding);
        GenerateSd(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(typeCountBefore, structure.Types.Count);
        Assert.Equal(parameterCountBefore, structure.Parameters.Count);
    }

    [Fact]
    public void Generate_RequiresNoAIProvider()
    {
        var document = GenerateSd(BuildUnderstanding());
        Assert.NotEmpty(document.Sections);
    }
}
