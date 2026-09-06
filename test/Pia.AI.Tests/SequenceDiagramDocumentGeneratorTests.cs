using Pia.AI.BusinessProcess;
using Pia.AI.Context;
using Pia.AI.Documentation;
using Pia.AI.Documentation.Diagrams;
using Pia.AI.Interpretation;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;
using BusinessProcessModel = Pia.AI.BusinessProcess.BusinessProcess;

namespace Pia.AI.Tests;

/// <summary>
/// Phase 7-4D-1 tests against small hand-built <see cref="SystemUnderstanding.SystemUnderstanding"/>
/// instances: <see cref="SequenceDiagramDocumentGenerator"/> is a pure, no-AI, deterministic
/// projection of already-existing <see cref="EvidenceContextPath"/>s — it never performs a new graph
/// traversal, never reparses source, and never upgrades an evidence status.
/// </summary>
public class SequenceDiagramDocumentGeneratorTests
{
    private const string ControllerType = "OrderSystem.OrderController";
    private const string ServiceType = "OrderSystem.OrderService";
    private const string RepositoryType = "OrderSystem.OrderRepository";
    private const string ControllerMethod = "OrderSystem.OrderController.CreateOrder()";
    private const string ServiceMethod = "OrderSystem.OrderService.CreateOrder()";
    private const string RepositoryMethod = "OrderSystem.OrderRepository.Insert()";
    private const string SqlStatementId = "OrderRepository.cs#0";
    private const string TableId = "dbo.Orders";
    private const string ParamId = "OrderSystem.OrderController.CreateOrder()#param:customerId";
    private const string ColumnId = "dbo.Orders.CustomerId";

    private static Conclusion Conclusion(string statement, ConclusionStatus status, Confidence confidence = Confidence.Medium, params EvidenceReference[] evidence) =>
        new(statement, status, confidence, evidence, "reasoning", ValidationStatus.Validated, []);

    private static KnowledgeGraph SampleGraph(bool includeDeclares = true, bool includeUnresolvedTail = false) => Graph(
        [
            Node(ControllerType, KnowledgeNodeKind.Class, "OrderController"),
            Node(ServiceType, KnowledgeNodeKind.Class, "OrderService"),
            Node(RepositoryType, KnowledgeNodeKind.Class, "OrderRepository"),
            Node(ControllerMethod, KnowledgeNodeKind.Method, "CreateOrder"),
            Node(ServiceMethod, KnowledgeNodeKind.Method, "CreateOrder"),
            Node(RepositoryMethod, KnowledgeNodeKind.Method, "Insert"),
            Node(SqlStatementId, KnowledgeNodeKind.SqlStatement, "Insert dbo.Orders"),
            Node(TableId, KnowledgeNodeKind.Table, "Orders"),
            Node(ParamId, KnowledgeNodeKind.Parameter, "customerId"),
            Node(ColumnId, KnowledgeNodeKind.Column, "CustomerId"),
        ],
        [
            .. includeDeclares
                ?
                [
                    Edge(ControllerType, ControllerMethod, KnowledgeEdgeKind.Declares),
                    Edge(ServiceType, ServiceMethod, KnowledgeEdgeKind.Declares),
                    Edge(RepositoryType, RepositoryMethod, KnowledgeEdgeKind.Declares),
                ]
                : Array.Empty<KnowledgeEdge>(),
            Edge(ControllerMethod, ServiceMethod, KnowledgeEdgeKind.Calls),
            Edge(ServiceMethod, RepositoryMethod, KnowledgeEdgeKind.Calls),
            Edge(SqlStatementId, TableId, KnowledgeEdgeKind.Writes),
            .. includeUnresolvedTail ? new[] { new KnowledgeEdge(RepositoryMethod, null, KnowledgeEdgeKind.Calls, Confidence.Low, ResolutionStatus.Unresolved, null) } : [],
        ]);

    private static EvidenceContextPath MainPath() => new([ControllerMethod, ServiceMethod, RepositoryMethod, SqlStatementId, TableId]);

    private static BusinessProcessModel CreateOrderProcess(IReadOnlyList<EvidenceContextPath>? paths = null, string? id = null) => new(
        id ?? "process:" + ControllerMethod, "Create Order", [],
        paths ?? [MainPath()],
        Conclusion("Creates and persists an order.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode(ControllerMethod)),
        []);

    private static SystemUnderstanding.SystemUnderstanding BuildUnderstanding(
        BusinessProcessResult? businessProcesses = null, KnowledgeGraph? graph = null) =>
        SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph ?? SampleGraph()),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            businessProcesses ?? new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));

    private static Document GenerateSequence(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest? request = null) =>
        new SequenceDiagramDocumentGenerator().Generate(understanding, request ?? new DocumentGenerationRequest(Type: DocumentType.SequenceDiagram));

    // ---- Structure ----

    [Fact]
    public void DocumentType_SequenceDiagram_Exists()
    {
        Assert.True(Enum.IsDefined(DocumentType.SequenceDiagram));
    }

    [Fact]
    public void Generate_ProducesADocumentOfTypeSequenceDiagram()
    {
        var document = GenerateSequence(BuildUnderstanding());
        Assert.Equal(DocumentType.SequenceDiagram, document.DocumentType);
    }

    [Fact]
    public void Generate_Produces9SectionsInFixedOrder()
    {
        var document = GenerateSequence(BuildUnderstanding());
        var expectedIds = new[]
        {
            "sequence-diagram-overview", "participants", "interaction-sequence", "database-interactions",
            "related-use-cases", "related-business-processes", "execution-paths", "unknowns-limitations", "evidence-traceability",
        };

        Assert.Equal(expectedIds, document.Sections.OrderBy(s => s.Order).Select(s => s.Id).ToArray());
    }

    [Fact]
    public void DocumentGenerationService_Generate_AcceptsTheSequenceGeneratorExplicitly()
    {
        var result = DocumentGenerationService.Generate(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.SequenceDiagram), new SequenceDiagramDocumentGenerator());
        Assert.Equal(DocumentType.SequenceDiagram, result.Document.DocumentType);
        Assert.Empty(result.Errors);
    }

    // ---- A. Model ----

    [Fact]
    public void MainPath_ProducesExactlyOneDiagram_WithFourParticipantsAndThreeMessages()
    {
        var diagrams = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));

        var diagram = Assert.Single(diagrams);
        Assert.Equal(4, diagram.Participants.Count);
        Assert.Equal(3, diagram.Messages.Count);
    }

    [Fact]
    public void Diagram_DeterministicId_UsesProcessAndPathIndexConvention()
    {
        var diagrams = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null));
        Assert.Equal($"sequence:process:{ControllerMethod}:0", diagrams.Single().Id);
    }

    [Fact]
    public void Diagram_MapsToUseCaseAndBusinessProcess()
    {
        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null)).Single();
        Assert.Equal($"usecase:process:{ControllerMethod}", diagram.UseCaseId);
        Assert.Equal($"process:{ControllerMethod}", diagram.BusinessProcessId);
    }

    [Fact]
    public void Diagram_EvidenceIsNonEmpty_UnionOfParticipantAndMessageEvidence()
    {
        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null)).Single();
        Assert.NotEmpty(diagram.Evidence);
    }

    // ---- B. Participant discovery ----

    [Fact]
    public void Participants_UseDeclaringType_WhenOwnerIsKnown()
    {
        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null)).Single();

        Assert.Contains(diagram.Participants, p => p.Id == ControllerType && p.Label == "OrderController");
        Assert.Contains(diagram.Participants, p => p.Id == ServiceType && p.Label == "OrderService");
        Assert.Contains(diagram.Participants, p => p.Id == RepositoryType && p.Label == "OrderRepository");
    }

    [Fact]
    public void Participants_FallBackToTheMethodNode_WhenNoOwnerIsKnown()
    {
        var graph = SampleGraph(includeDeclares: false);
        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null)).Single();

        Assert.Contains(diagram.Participants, p => p.Id == ControllerMethod);
        Assert.DoesNotContain(diagram.Participants, p => p.Id == ControllerType);
    }

    [Fact]
    public void Participants_FirstAppearanceOrdering_IsPreserved()
    {
        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null)).Single();
        Assert.Equal([ControllerType, ServiceType, RepositoryType, TableId], diagram.Participants.Select(p => p.Id).ToArray());
    }

    [Fact]
    public void Participants_ExcludeParameterAndColumnNodes()
    {
        var path = new EvidenceContextPath([ControllerMethod, ParamId]);
        var diagrams = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess([path])], [], ValidationStatus.Validated, false, null));
        Assert.Empty(diagrams);
    }

    [Fact]
    public void Participants_ColumnTerminalPath_CollapsesToTheSameDiagramAsTheTableOnlyPath_ViaDeduplication()
    {
        var columnPath = new EvidenceContextPath([ControllerMethod, ServiceMethod, RepositoryMethod, SqlStatementId, TableId, ColumnId]);
        var businessProcesses = new BusinessProcessResult(null, [CreateOrderProcess([MainPath(), columnPath])], [], ValidationStatus.Validated, false, null);

        var diagrams = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), businessProcesses);
        Assert.Single(diagrams);
    }

    [Fact]
    public void Participants_DuplicateInPath_DeclaredOnce()
    {
        var selfPath = new EvidenceContextPath([ServiceMethod, ServiceMethod]);
        var graph = Graph(
            [Node(ServiceType, KnowledgeNodeKind.Class, "OrderService"), Node(ServiceMethod, KnowledgeNodeKind.Method, "CreateOrder")],
            [Edge(ServiceType, ServiceMethod, KnowledgeEdgeKind.Declares), Edge(ServiceMethod, ServiceMethod, KnowledgeEdgeKind.Calls)]);

        var diagrams = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess([selfPath])], [], ValidationStatus.Validated, false, null));

        var diagram = Assert.Single(diagrams);
        Assert.Single(diagram.Participants);
    }

    // ---- C. Message generation ----

    [Fact]
    public void Messages_LabelDerivedFromRealCalleeLabel()
    {
        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null)).Single();
        Assert.Contains(diagram.Messages, m => m.Label == "CreateOrder()");
        Assert.Contains(diagram.Messages, m => m.Label == "Insert()");
    }

    [Fact]
    public void Messages_NeverContainInventedSemanticLabels()
    {
        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null)).Single();
        Assert.DoesNotContain(diagram.Messages, m => m.Label.Contains("Validate customer") || m.Label.Contains("Process payment"));
    }

    [Fact]
    public void Messages_PreserveStrictPathOrder()
    {
        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null)).Single();
        Assert.Equal(ControllerType, diagram.Messages[0].FromParticipantId);
        Assert.Equal(ServiceType, diagram.Messages[0].ToParticipantId);
        Assert.Equal(ServiceType, diagram.Messages[1].FromParticipantId);
        Assert.Equal(RepositoryType, diagram.Messages[1].ToParticipantId);
        Assert.Equal(RepositoryType, diagram.Messages[2].FromParticipantId);
        Assert.Equal(TableId, diagram.Messages[2].ToParticipantId);
    }

    [Fact]
    public void Messages_RepeatedCallSequence_IsPreservedNotCollapsed()
    {
        var graph = Graph(
            [
                Node("A", KnowledgeNodeKind.Method, "A"), Node("B", KnowledgeNodeKind.Method, "B"), Node("C", KnowledgeNodeKind.Method, "C"),
            ],
            [Edge("A", "B", KnowledgeEdgeKind.Calls), Edge("B", "A", KnowledgeEdgeKind.Calls), Edge("A", "C", KnowledgeEdgeKind.Calls)]);
        var path = new EvidenceContextPath(["A", "B", "A", "C"]);

        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess([path])], [], ValidationStatus.Validated, false, null)).Single();

        Assert.Equal(3, diagram.Messages.Count);
        Assert.Equal(["A", "B", "A", "C"], new[] { diagram.Messages[0].FromParticipantId, diagram.Messages[0].ToParticipantId, diagram.Messages[1].ToParticipantId, diagram.Messages[2].ToParticipantId });
    }

    [Fact]
    public void Messages_SelfCall_IsPreserved()
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method, "A")],
            [Edge("A", "A", KnowledgeEdgeKind.Calls)]);
        var path = new EvidenceContextPath(["A", "A"]);

        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess([path])], [], ValidationStatus.Validated, false, null)).Single();

        Assert.Single(diagram.Participants);
        Assert.Single(diagram.Messages);
        Assert.Equal("A", diagram.Messages[0].FromParticipantId);
        Assert.Equal("A", diagram.Messages[0].ToParticipantId);
    }

    [Fact]
    public void Messages_UnresolvedCall_CreatesUnknownParticipant()
    {
        var graph = SampleGraph(includeUnresolvedTail: true);
        var shortPath = new EvidenceContextPath([ControllerMethod, ServiceMethod, RepositoryMethod]);
        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess([shortPath])], [], ValidationStatus.Validated, false, null)).Single();

        Assert.Contains(diagram.Participants, p => p.Id == "unknown" && p.NodeId is null && p.Kind is null);
        var message = Assert.Single(diagram.Messages, m => m.ToParticipantId == "unknown");
        Assert.Equal(ConclusionStatus.Unknown, message.Conclusion.Status);
        Assert.Equal("unresolved call", message.Label);
    }

    [Fact]
    public void Messages_UnresolvedCall_NeverGuessesATarget()
    {
        var graph = SampleGraph(includeUnresolvedTail: true);
        var shortPath = new EvidenceContextPath([ControllerMethod, ServiceMethod, RepositoryMethod]);
        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess([shortPath])], [], ValidationStatus.Validated, false, null)).Single();

        Assert.DoesNotContain(diagram.Participants, p => p.Label == "PaymentService");
    }

    [Fact]
    public void Messages_NoUnresolvedCall_NoUnknownParticipant()
    {
        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null)).Single();
        Assert.DoesNotContain(diagram.Participants, p => p.Id == "unknown");
    }

    // ---- D. Execution path ----

    [Fact]
    public void ExecutionPath_ExactOrderPreserved_NeverReorderedAlphabetically()
    {
        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null)).Single();
        // Alphabetical order would be OrderController, OrderRepository, OrderService, dbo.Orders — not what we expect.
        Assert.NotEqual(diagram.Participants.Select(p => p.Id).OrderBy(x => x, StringComparer.Ordinal).ToArray(), diagram.Participants.Select(p => p.Id).ToArray());
    }

    [Fact]
    public void MultiplePaths_EachDistinctPathProducesItsOwnDiagram()
    {
        var altPath = new EvidenceContextPath([ServiceMethod, RepositoryMethod, SqlStatementId, TableId]);
        var businessProcesses = new BusinessProcessResult(null, [CreateOrderProcess([MainPath(), altPath])], [], ValidationStatus.Validated, false, null);

        var diagrams = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), businessProcesses);
        Assert.Equal(2, diagrams.Count);
    }

    [Fact]
    public void TruncatedPath_StillProducesADiagram_HonoringWhatIsAvailable()
    {
        var shortPath = new EvidenceContextPath([ControllerMethod, ServiceMethod]);
        var diagrams = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess([shortPath])], [], ValidationStatus.Validated, false, null));
        Assert.Single(diagrams);
        Assert.Equal(2, diagrams[0].Participants.Count);
    }

    [Fact]
    public void PathIdentity_DifferentPathIndicesYieldDifferentIds()
    {
        var altPath = new EvidenceContextPath([ServiceMethod, RepositoryMethod, SqlStatementId, TableId]);
        var diagrams = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess([MainPath(), altPath])], [], ValidationStatus.Validated, false, null));

        Assert.Equal($"sequence:process:{ControllerMethod}:0", diagrams[0].Id);
        Assert.Equal($"sequence:process:{ControllerMethod}:1", diagrams[1].Id);
    }

    // ---- E. Database ----

    [Theory]
    [InlineData("Select dbo.Orders", "SELECT")]
    [InlineData("Insert dbo.Orders", "INSERT")]
    [InlineData("Update dbo.Orders", "UPDATE")]
    [InlineData("Delete dbo.Orders", "DELETE")]
    [InlineData("Merge dbo.Orders", "MERGE")]
    [InlineData("Execute dbo.Orders", "EXECUTE")]
    public void Database_OperationLabel_DerivedFromRealSqlStatementLabel(string sqlLabel, string expectedOperation)
    {
        var graph = Graph(
            [
                Node(RepositoryType, KnowledgeNodeKind.Class, "OrderRepository"), Node(RepositoryMethod, KnowledgeNodeKind.Method, "Insert"),
                Node(SqlStatementId, KnowledgeNodeKind.SqlStatement, sqlLabel), Node(TableId, KnowledgeNodeKind.Table, "Orders"),
            ],
            [Edge(RepositoryType, RepositoryMethod, KnowledgeEdgeKind.Declares), Edge(SqlStatementId, TableId, KnowledgeEdgeKind.Writes)]);
        var path = new EvidenceContextPath([RepositoryMethod, SqlStatementId, TableId]);

        var diagrams = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess([path])], [], ValidationStatus.Validated, false, null));

        // A single-hop [Method, SqlStatement, Table] path has exactly one participant transition
        // (Method -> Table); the preceding call into the repository method itself isn't part of this path.
        var diagram = Assert.Single(diagrams);
        Assert.Contains(diagram.Messages, m => m.Label == expectedOperation);
    }

    [Fact]
    public void Database_UnknownOperation_FallsBackToGenericLabel()
    {
        var graph = Graph(
            [
                Node(RepositoryType, KnowledgeNodeKind.Class, "OrderRepository"), Node(RepositoryMethod, KnowledgeNodeKind.Method, "Insert"),
                Node(SqlStatementId, KnowledgeNodeKind.SqlStatement, "Unknown"), Node(TableId, KnowledgeNodeKind.Table, "Orders"),
            ],
            [Edge(RepositoryType, RepositoryMethod, KnowledgeEdgeKind.Declares), Edge(SqlStatementId, TableId, KnowledgeEdgeKind.Writes)]);
        var path = new EvidenceContextPath([RepositoryMethod, SqlStatementId, TableId]);

        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess([path])], [], ValidationStatus.Validated, false, null)).Single();
        Assert.Contains(diagram.Messages, m => m.Label == "database interaction");
    }

    [Fact]
    public void Database_RealTargetTable_NeverFabricated()
    {
        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null)).Single();
        Assert.Contains(diagram.Participants, p => p.Id == TableId);
        Assert.DoesNotContain(diagram.Participants, p => p.Id == "dbo.Payments");
    }

    [Fact]
    public void Database_MissingWriteTarget_ProducesUnknownDatabaseMessage()
    {
        var graph = Graph(
            [Node(RepositoryType, KnowledgeNodeKind.Class, "OrderRepository"), Node(RepositoryMethod, KnowledgeNodeKind.Method, "Insert"), Node(SqlStatementId, KnowledgeNodeKind.SqlStatement, "Insert dbo.Orders"), Node(TableId, KnowledgeNodeKind.Table, "Orders")],
            [Edge(RepositoryType, RepositoryMethod, KnowledgeEdgeKind.Declares)]); // no Writes edge at all
        var path = new EvidenceContextPath([RepositoryMethod, SqlStatementId, TableId]);

        var diagrams = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess([path])], [], ValidationStatus.Validated, false, null));

        var diagram = Assert.Single(diagrams);
        var message = diagram.Messages.Single();
        Assert.Equal(ConclusionStatus.Unknown, message.Conclusion.Status);
    }

    [Fact]
    public void Database_DynamicSql_NoStatementNode_NoFabricatedDatabaseInteraction()
    {
        // Dynamic SQL (no resolved SqlStatement/Writes evidence at all) simply means the path never
        // reaches a database node in the first place — there is nothing to visualize, never a
        // fabricated one.
        var shortPath = new EvidenceContextPath([ControllerMethod, ServiceMethod, RepositoryMethod]);
        var diagrams = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess([shortPath])], [], ValidationStatus.Validated, false, null));

        Assert.DoesNotContain(diagrams.SelectMany(d => d.Participants), p => p.Kind is KnowledgeNodeKind.Table or KnowledgeNodeKind.View);
    }

    // ---- F. Interface call (already resolved upstream, nothing new here) ----

    [Fact]
    public void ResolvedCall_UsesTheAlreadyResolvedConcreteTarget_NoNewResolution()
    {
        // CallGraphBuilder's single-implementation interface bridging (Phase 4) already resolves an
        // interface call to its concrete implementation before this generator ever sees the edge —
        // this generator only ever consumes the already-resolved Calls edge, verified here by a plain
        // Calls edge whose target is the concrete method (never an interface method id).
        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null)).Single();
        Assert.DoesNotContain(diagram.Participants, p => p.Id.StartsWith("IOrder", StringComparison.Ordinal));
    }

    // ---- G. Status / H. Confidence ----

    [Fact]
    public void Status_ConfirmedEdge_ProducesConfirmedMessage()
    {
        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(SampleGraph()), new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null)).Single();
        Assert.All(diagram.Messages.Where(m => m.ToParticipantId != "unknown"), m => Assert.Equal(ConclusionStatus.Confirmed, m.Conclusion.Status));
    }

    [Fact]
    public void Status_UnresolvedEdge_NeverUpgradedAboveUnknown()
    {
        var graph = SampleGraph(includeUnresolvedTail: true);
        var shortPath = new EvidenceContextPath([ControllerMethod, ServiceMethod, RepositoryMethod]);
        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess([shortPath])], [], ValidationStatus.Validated, false, null)).Single();

        var unresolvedMessage = diagram.Messages.Single(m => m.ToParticipantId == "unknown");
        Assert.Equal(ConclusionStatus.Unknown, unresolvedMessage.Conclusion.Status);
        Assert.Equal(Confidence.Unknown, unresolvedMessage.Conclusion.Confidence);
    }

    [Fact]
    public void Confidence_PreservedFromTheRealEdge_NeverRecalculated()
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method, "A"), Node("B", KnowledgeNodeKind.Method, "B")],
            [new KnowledgeEdge("A", "B", KnowledgeEdgeKind.Calls, Confidence.Low, ResolutionStatus.Resolved, null)]);
        var path = new EvidenceContextPath(["A", "B"]);

        var diagram = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(StructuralDiscovery.Build(graph), new BusinessProcessResult(null, [CreateOrderProcess([path])], [], ValidationStatus.Validated, false, null)).Single();
        Assert.Equal(Confidence.Low, diagram.Messages.Single().Conclusion.Confidence);
    }

    // ---- I. Hallucination ----

    [Theory]
    [InlineData("Customer")]
    [InlineData("PaymentService")]
    [InlineData("PaymentGateway")]
    [InlineData("InventoryService")]
    [InlineData("EmailService")]
    [InlineData("ERP")]
    [InlineData("Administrator")]
    public void NoFabricatedParticipant_EverAppears(string fabricatedName)
    {
        var document = GenerateSequence(BuildUnderstanding());
        var text = DocumentFormatter.Format(document);
        Assert.DoesNotContain(fabricatedName, text, StringComparison.Ordinal);
    }

    // ---- J. Mermaid ----

    [Fact]
    public void Mermaid_ValidSequenceDiagramSyntax()
    {
        var document = GenerateSequence(BuildUnderstanding());
        var artifact = document.Sections.Single(s => s.Id == "interaction-sequence").Artifacts.Single();
        Assert.StartsWith("sequenceDiagram", artifact.Content);
        Assert.Contains("participant p0 as OrderController", artifact.Content);
        Assert.Contains("p0->>p1:", artifact.Content);
    }

    [Fact]
    public void Mermaid_DeterministicAliases_p0p1p2()
    {
        var document = GenerateSequence(BuildUnderstanding());
        var artifact = document.Sections.Single(s => s.Id == "interaction-sequence").Artifacts.Single();
        Assert.Contains("participant p0 as", artifact.Content);
        Assert.Contains("participant p1 as", artifact.Content);
        Assert.Contains("participant p2 as", artifact.Content);
        Assert.Contains("participant p3 as", artifact.Content);
    }

    [Fact]
    public void Mermaid_ArtifactId_IsDeterministic_MatchesDiagramId()
    {
        var document1 = GenerateSequence(BuildUnderstanding());
        var document2 = GenerateSequence(BuildUnderstanding());
        var id1 = document1.Sections.Single(s => s.Id == "interaction-sequence").Artifacts.Single().Id;
        var id2 = document2.Sections.Single(s => s.Id == "interaction-sequence").Artifacts.Single().Id;
        Assert.Equal(id1, id2);
        Assert.Equal($"sequence:process:{ControllerMethod}:0", id1);
    }

    [Fact]
    public void Mermaid_NoFabricatedParticipantNode()
    {
        var document = GenerateSequence(BuildUnderstanding());
        var artifact = document.Sections.Single(s => s.Id == "interaction-sequence").Artifacts.Single();
        Assert.DoesNotContain("Customer", artifact.Content);
    }

    [Fact]
    public void Mermaid_UnresolvedParticipant_ShownAsUnknown()
    {
        var graph = SampleGraph(includeUnresolvedTail: true);
        var shortPath = new EvidenceContextPath([ControllerMethod, ServiceMethod, RepositoryMethod]);
        var understanding = BuildUnderstanding(new BusinessProcessResult(null, [CreateOrderProcess([shortPath])], [], ValidationStatus.Validated, false, null), graph);
        var document = GenerateSequence(understanding);
        var artifact = document.Sections.Single(s => s.Id == "interaction-sequence").Artifacts.Single();

        Assert.Contains("Unknown", artifact.Content);
        Assert.Contains("unresolved call", artifact.Content);
    }

    [Fact]
    public void Mermaid_DatabaseParticipant_UsesRealTableLabel()
    {
        var document = GenerateSequence(BuildUnderstanding());
        var artifact = document.Sections.Single(s => s.Id == "interaction-sequence").Artifacts.Single();
        Assert.Contains("Orders", artifact.Content);
    }

    // ---- K. Document ----

    [Fact]
    public void Format_RendersAll9SectionTitles()
    {
        var document = GenerateSequence(BuildUnderstanding());
        var text = DocumentFormatter.Format(document);

        Assert.Contains("Sequence Diagram Overview", text);
        Assert.Contains("Participants", text);
        Assert.Contains("Interaction Sequence", text);
        Assert.Contains("Database Interactions", text);
        Assert.Contains("Related Use Cases", text);
        Assert.Contains("Related Business Processes", text);
        Assert.Contains("Execution Paths", text);
        Assert.Contains("Unknowns and Limitations", text);
        Assert.Contains("Evidence and Traceability", text);
    }

    [Fact]
    public void DatabaseInteractions_ShowsTheRealWriteMessage()
    {
        var document = GenerateSequence(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "database-interactions");
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("INSERT"));
    }

    // ---- L. Formatter ----

    [Fact]
    public void Json_RoundTrips_AndIsDeterministic()
    {
        var document = GenerateSequence(BuildUnderstanding());
        var json1 = DocumentSerializer.ToJson(document);
        var json2 = DocumentSerializer.ToJson(document);
        var roundTripped = DocumentSerializer.FromJson(json1);

        Assert.Equal(json1, json2);
        Assert.NotNull(roundTripped);
        Assert.Equal(9, roundTripped.Sections.Count);
    }

    // ---- M. Artifact ----

    [Fact]
    public void Artifact_KindIsMermaid()
    {
        var document = GenerateSequence(BuildUnderstanding());
        var artifact = document.Sections.Single(s => s.Id == "interaction-sequence").Artifacts.Single();
        Assert.Equal(DocumentArtifactKind.Mermaid, artifact.Kind);
    }

    [Fact]
    public void Artifact_NoCollisionWithOtherDocumentIds()
    {
        var document = GenerateSequence(BuildUnderstanding());
        Assert.Equal("document:sequence-diagrams", document.Id);
    }

    // ---- N. Validation ----

    [Fact]
    public void FabricatedMessageEvidence_IsRejectedByDocumentValidator()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding());
        var claim = new DocumentClaim("t#1", new Conclusion(
            "OrderService -> PaymentService: Charge()", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForEdge(ServiceMethod, "OrderSystem.PaymentService.Charge()", KnowledgeEdgeKind.Calls)], null, ValidationStatus.Validated, []));

        var validated = DocumentValidator.ValidateClaim(claim, context);
        Assert.NotEqual(ConclusionStatus.Confirmed, validated.Conclusion.Status);
    }

    [Fact]
    public void ValidEvidence_PassesValidation()
    {
        var result = DocumentGenerationService.Generate(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.SequenceDiagram), new SequenceDiagramDocumentGenerator());
        Assert.NotEqual(ValidationStatus.Rejected, result.Document.ValidationStatus);
    }

    // ---- O. Immutability ----

    [Fact]
    public void Generate_NeverMutatesTheKnowledgeGraphOrBusinessProcessResult()
    {
        var graph = SampleGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;
        var businessProcesses = new BusinessProcessResult(null, [CreateOrderProcess()], [], ValidationStatus.Validated, false, null);
        var pathCountBefore = businessProcesses.Processes[0].ExecutionPaths.Count;

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            businessProcesses);

        GenerateSequence(understanding);
        GenerateSequence(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(pathCountBefore, businessProcesses.Processes[0].ExecutionPaths.Count);
    }

    // ---- P. Determinism ----

    [Fact]
    public void RepeatedGeneration_ProducesIdenticalSerializedOutput()
    {
        var understanding = BuildUnderstanding();
        var document1 = GenerateSequence(understanding);
        var document2 = GenerateSequence(understanding);
        Assert.Equal(DocumentSerializer.ToJson(document1), DocumentSerializer.ToJson(document2));
    }

    // ---- Q. Truncation ----

    [Fact]
    public void ParticipantsCap_TruncatesAndReportsReason()
    {
        var document = GenerateSequence(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.SequenceDiagram, MaximumClaims: 1));
        Assert.True(document.IsTruncated);
        Assert.NotNull(document.TruncationReason);
    }

    [Fact]
    public void ArtifactsCap_LimitsDiagramCount()
    {
        var altPath = new EvidenceContextPath([ServiceMethod, RepositoryMethod, SqlStatementId, TableId]);
        var businessProcesses = new BusinessProcessResult(null, [CreateOrderProcess([MainPath(), altPath])], [], ValidationStatus.Validated, false, null);

        var document = GenerateSequence(BuildUnderstanding(businessProcesses), new DocumentGenerationRequest(Type: DocumentType.SequenceDiagram, MaximumArtifacts: 1, MaximumClaims: 200));
        Assert.Single(document.Sections.Single(s => s.Id == "interaction-sequence").Artifacts);
        Assert.True(document.IsTruncated);
    }
}
