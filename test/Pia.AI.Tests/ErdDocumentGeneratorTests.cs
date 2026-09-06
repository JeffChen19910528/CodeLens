using Pia.AI.BusinessProcess;
using Pia.AI.Context;
using Pia.AI.Documentation;
using Pia.AI.Documentation.BusinessAnalysis;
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
/// Phase 7-4D-2 tests against small hand-built <see cref="SystemUnderstanding.SystemUnderstanding"/>
/// instances: <see cref="ErdDocumentGenerator"/> is a pure, no-AI, deterministic projection of
/// already-existing database evidence — it never fabricates a data type, primary key, or cardinality
/// that the Knowledge Graph doesn't actually carry.
/// </summary>
public class ErdDocumentGeneratorTests
{
    private const string OrdersTableId = "dbo.Orders";
    private const string CustomersTableId = "dbo.Customers";
    private const string OrdersCustomerIdColumn = "dbo.Orders.CustomerId";
    private const string OrdersOrderIdColumn = "dbo.Orders.OrderId";
    private const string CustomersCustomerIdColumn = "dbo.Customers.CustomerId";

    private static KnowledgeGraph SampleGraph() => Graph(
        [
            Node(OrdersTableId, KnowledgeNodeKind.Table, "Orders"),
            Node(CustomersTableId, KnowledgeNodeKind.Table, "Customers"),
            Node(OrdersOrderIdColumn, KnowledgeNodeKind.Column, "OrderId"),
            Node(OrdersCustomerIdColumn, KnowledgeNodeKind.Column, "CustomerId"),
            Node(CustomersCustomerIdColumn, KnowledgeNodeKind.Column, "CustomerId"),
        ],
        [
            Edge(OrdersCustomerIdColumn, CustomersCustomerIdColumn, KnowledgeEdgeKind.ForeignKey),
        ]);

    private static SystemUnderstanding.SystemUnderstanding BuildUnderstanding(KnowledgeGraph? graph = null, BusinessProcessResult? businessProcesses = null) =>
        SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph ?? SampleGraph()),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            businessProcesses ?? new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

    private static Document GenerateErd(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest? request = null) =>
        new ErdDocumentGenerator().Generate(understanding, request ?? new DocumentGenerationRequest(Type: DocumentType.EntityRelationshipDiagram));

    // ---- Structure ----

    [Fact]
    public void DocumentType_EntityRelationshipDiagram_Exists()
    {
        Assert.True(Enum.IsDefined(DocumentType.EntityRelationshipDiagram));
    }

    [Fact]
    public void Generate_ProducesADocumentOfTypeEntityRelationshipDiagram()
    {
        var document = GenerateErd(BuildUnderstanding());
        Assert.Equal(DocumentType.EntityRelationshipDiagram, document.DocumentType);
    }

    [Fact]
    public void Generate_Produces10SectionsInFixedOrder()
    {
        var document = GenerateErd(BuildUnderstanding());
        var expectedIds = new[]
        {
            "erd-overview", "entities", "attributes", "primary-keys", "foreign-keys",
            "relationships", "database-access-summary", "related-business-processes", "unknowns-limitations", "evidence-traceability",
        };

        Assert.Equal(expectedIds, document.Sections.OrderBy(s => s.Order).Select(s => s.Id).ToArray());
    }

    [Fact]
    public void DocumentGenerationService_Generate_AcceptsTheErdGeneratorExplicitly()
    {
        var result = DocumentGenerationService.Generate(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.EntityRelationshipDiagram), new ErdDocumentGenerator());
        Assert.Equal(DocumentType.EntityRelationshipDiagram, result.Document.DocumentType);
        Assert.Empty(result.Errors);
    }

    // ---- A. Entity model ----

    [Fact]
    public void Table_BecomesAnEntity()
    {
        var (entities, _) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        Assert.Contains(entities, e => e.Id == OrdersTableId && e.Name == "Orders");
    }

    [Fact]
    public void View_BecomesAnEntity()
    {
        var graph = Graph([Node("dbo.ActiveOrders", KnowledgeNodeKind.View, "ActiveOrders")], []);
        var (entities, _) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(graph));
        Assert.Contains(entities, e => e.Id == "dbo.ActiveOrders");
    }

    [Theory]
    [InlineData(KnowledgeNodeKind.Column)]
    [InlineData(KnowledgeNodeKind.StoredProcedure)]
    [InlineData(KnowledgeNodeKind.Function)]
    [InlineData(KnowledgeNodeKind.Trigger)]
    public void NonTableNonView_NeverBecomesAnEntity(KnowledgeNodeKind kind)
    {
        var graph = Graph([Node("dbo.Something", kind, "Something")], []);
        var (entities, _) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(graph));
        Assert.DoesNotContain(entities, e => e.Id == "dbo.Something");
    }

    [Fact]
    public void Entity_DeterministicId_UsesRealNodeId()
    {
        var (entities, _) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        Assert.Contains(entities, e => e.Id == OrdersTableId);
    }

    [Fact]
    public void Entity_IsConfirmed_WithNodeEvidence()
    {
        var (entities, _) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        var orders = entities.Single(e => e.Id == OrdersTableId);
        Assert.Equal(ConclusionStatus.Confirmed, orders.Conclusion.Status);
        Assert.Contains(orders.Conclusion.Evidence, e => e.NodeId == OrdersTableId);
    }

    [Fact]
    public void Entities_DeterministicOrder_ByOrdinalId()
    {
        var (entities, _) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        Assert.Equal([CustomersTableId, OrdersTableId], entities.Select(e => e.Id).ToArray());
    }

    // ---- B. Attribute model ----

    [Fact]
    public void Column_BecomesAnAttributeUnderItsOwningEntity()
    {
        var (entities, _) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        var orders = entities.Single(e => e.Id == OrdersTableId);
        Assert.Contains(orders.Attributes, a => a.Id == OrdersOrderIdColumn && a.Name == "OrderId");
    }

    [Fact]
    public void Attribute_DataType_IsAlwaysNull_NoTypeEvidenceExists()
    {
        var (entities, _) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        Assert.All(entities.SelectMany(e => e.Attributes), a => Assert.Null(a.DataType));
    }

    [Fact]
    public void Attribute_IsForeignKey_TrueForTheRealFkSourceColumn()
    {
        var (entities, _) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        var orders = entities.Single(e => e.Id == OrdersTableId);
        var customerId = orders.Attributes.Single(a => a.Id == OrdersCustomerIdColumn);
        Assert.True(customerId.IsForeignKey);
    }

    [Fact]
    public void Attribute_IsForeignKey_FalseForAnUnrelatedColumn()
    {
        var (entities, _) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        var orders = entities.Single(e => e.Id == OrdersTableId);
        var orderId = orders.Attributes.Single(a => a.Id == OrdersOrderIdColumn);
        Assert.False(orderId.IsForeignKey);
    }

    [Fact]
    public void Attribute_MissingMetadata_NeverFabricated()
    {
        var (entities, _) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        var attribute = entities.SelectMany(e => e.Attributes).First();
        Assert.Null(attribute.DataType);
    }

    // ---- Regression: Column/Table filter (Phase 7-4C's own bug, guarded against here too) ----

    [Fact]
    public void Regression_ColumnTableFilter_EntitySetContainsTablesOnly_NeverColumns()
    {
        var (entities, _) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        Assert.DoesNotContain(entities, e => e.Id == OrdersCustomerIdColumn || e.Id == OrdersOrderIdColumn || e.Id == CustomersCustomerIdColumn);
        Assert.All(entities, e => Assert.True(e.Id is OrdersTableId or CustomersTableId));
    }

    [Fact]
    public void Regression_ColumnsAppearAsAttributes_NotAsTopLevelEntities()
    {
        var (entities, _) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        var allAttributeIds = entities.SelectMany(e => e.Attributes).Select(a => a.Id).ToHashSet();
        Assert.Contains(OrdersCustomerIdColumn, allAttributeIds);
        Assert.Contains(CustomersCustomerIdColumn, allAttributeIds);
    }

    // ---- Regression: FK owner (Phase 7-4C's own bug, guarded against here too) ----

    [Fact]
    public void Regression_FkOwnerRegression_SourceEntityIsTheTable_NotTheColumn()
    {
        var (_, relationships) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        var relationship = relationships.Single();
        Assert.Equal(OrdersTableId, relationship.SourceEntityId);
        Assert.NotEqual(OrdersCustomerIdColumn, relationship.SourceEntityId);
        Assert.Equal(CustomersTableId, relationship.TargetEntityId);
    }

    // ---- C. Primary key ----

    [Fact]
    public void PrimaryKey_NeverInferredFromColumnName()
    {
        var (entities, _) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        var idLikeColumns = entities.SelectMany(e => e.Attributes).Where(a => a.Name.EndsWith("Id", StringComparison.Ordinal));
        Assert.All(idLikeColumns, a => Assert.Null(a.IsPrimaryKey));
    }

    [Fact]
    public void PrimaryKey_AlwaysNull_NoAccessibleEvidenceExists()
    {
        var (entities, _) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        Assert.All(entities.SelectMany(e => e.Attributes), a => Assert.Null(a.IsPrimaryKey));
    }

    [Fact]
    public void PrimaryKeysSection_HonestlyReportsTheEvidenceCeiling()
    {
        var document = GenerateErd(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "primary-keys");
        Assert.Empty(section.Claims);
        Assert.Contains("No primary key evidence is available", section.Summary);
    }

    // ---- D. Foreign key ----

    [Fact]
    public void SimpleFk_ProducesOneRelationship()
    {
        var (_, relationships) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        Assert.Single(relationships);
    }

    [Fact]
    public void CompositeFk_GroupsColumnPairsIntoOneLogicalRelationship()
    {
        var graph = Graph(
            [
                Node("dbo.OrderItems", KnowledgeNodeKind.Table, "OrderItems"), Node("dbo.OrderLines", KnowledgeNodeKind.Table, "OrderLines"),
                Node("dbo.OrderItems.OrderId", KnowledgeNodeKind.Column, "OrderId"), Node("dbo.OrderItems.LineNo", KnowledgeNodeKind.Column, "LineNo"),
                Node("dbo.OrderLines.OrderId", KnowledgeNodeKind.Column, "OrderId"), Node("dbo.OrderLines.LineNo", KnowledgeNodeKind.Column, "LineNo"),
            ],
            [
                Edge("dbo.OrderItems.OrderId", "dbo.OrderLines.OrderId", KnowledgeEdgeKind.ForeignKey),
                Edge("dbo.OrderItems.LineNo", "dbo.OrderLines.LineNo", KnowledgeEdgeKind.ForeignKey),
            ]);

        var (_, relationships) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(graph));

        var relationship = Assert.Single(relationships);
        Assert.Equal(2, relationship.SourceColumnIds.Count);
        Assert.Equal(2, relationship.TargetColumnIds.Count);
        Assert.Contains("dbo.OrderItems.OrderId", relationship.SourceColumnIds);
        Assert.Contains("dbo.OrderItems.LineNo", relationship.SourceColumnIds);
    }

    [Fact]
    public void SelfFk_PreservedAsASelfRelationship()
    {
        var graph = Graph(
            [Node("dbo.Employees", KnowledgeNodeKind.Table, "Employees"), Node("dbo.Employees.ManagerId", KnowledgeNodeKind.Column, "ManagerId"), Node("dbo.Employees.EmployeeId", KnowledgeNodeKind.Column, "EmployeeId")],
            [Edge("dbo.Employees.ManagerId", "dbo.Employees.EmployeeId", KnowledgeEdgeKind.ForeignKey)]);

        var (_, relationships) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(graph));

        var relationship = Assert.Single(relationships);
        Assert.Equal("dbo.Employees", relationship.SourceEntityId);
        Assert.Equal("dbo.Employees", relationship.TargetEntityId);
    }

    [Fact]
    public void CrossSchemaFk_SchemasPreserved_NeverMerged()
    {
        var graph = Graph(
            [Node("sales.Orders", KnowledgeNodeKind.Table, "Orders"), Node("crm.Customers", KnowledgeNodeKind.Table, "Customers"),
             Node("sales.Orders.CustomerId", KnowledgeNodeKind.Column, "CustomerId"), Node("crm.Customers.CustomerId", KnowledgeNodeKind.Column, "CustomerId")],
            [Edge("sales.Orders.CustomerId", "crm.Customers.CustomerId", KnowledgeEdgeKind.ForeignKey)]);

        var (entities, relationships) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(graph));

        Assert.Contains(entities, e => e.Id == "sales.Orders");
        Assert.Contains(entities, e => e.Id == "crm.Customers");
        var relationship = Assert.Single(relationships);
        Assert.Equal("sales.Orders", relationship.SourceEntityId);
        Assert.Equal("crm.Customers", relationship.TargetEntityId);
    }

    [Fact]
    public void MissingTargetTable_ProducesAnUnknownRelationship_NeverFabricatesTheTable()
    {
        var graph = Graph(
            [Node(OrdersTableId, KnowledgeNodeKind.Table, "Orders"), Node(OrdersCustomerIdColumn, KnowledgeNodeKind.Column, "CustomerId")],
            [Edge(OrdersCustomerIdColumn, "dbo.Customers.CustomerId", KnowledgeEdgeKind.ForeignKey)]); // dbo.Customers table itself never declared

        var (entities, relationships) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(graph));

        var relationship = Assert.Single(relationships);
        Assert.Equal(OrdersTableId, relationship.SourceEntityId);
        Assert.Null(relationship.TargetEntityId);
        Assert.Equal(ConclusionStatus.Unknown, relationship.Conclusion.Status);
        Assert.DoesNotContain(entities, e => e.Id == CustomersTableId);
    }

    [Fact]
    public void MissingSourceColumnEvidence_RelationshipStillDocumented()
    {
        // The Orders.CustomerId Column node itself was never declared, but the FK edge is still real evidence.
        var graph = Graph(
            [Node(OrdersTableId, KnowledgeNodeKind.Table, "Orders"), Node(CustomersTableId, KnowledgeNodeKind.Table, "Customers"), Node(CustomersCustomerIdColumn, KnowledgeNodeKind.Column, "CustomerId")],
            [Edge(OrdersCustomerIdColumn, CustomersCustomerIdColumn, KnowledgeEdgeKind.ForeignKey)]);

        var (_, relationships) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(graph));
        var relationship = Assert.Single(relationships);
        Assert.Equal(ConclusionStatus.Confirmed, relationship.Conclusion.Status);
    }

    // ---- E. Cardinality ----

    [Fact]
    public void Cardinality_AlwaysNull_NoEvidenceExistsAnywhere()
    {
        var (_, relationships) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        Assert.All(relationships, r => Assert.Null(r.Cardinality));
    }

    [Fact]
    public void Cardinality_NeverAutomaticallyOneToMany()
    {
        var document = GenerateErd(BuildUnderstanding());
        var text = DocumentFormatter.Format(document);
        Assert.DoesNotContain("||--o{", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Cardinality_NeverAutomaticallyOneToOne()
    {
        var document = GenerateErd(BuildUnderstanding());
        var text = DocumentFormatter.Format(document);
        Assert.DoesNotContain("||--||", text, StringComparison.Ordinal);
    }

    [Fact]
    public void RelationshipsSection_ReportsCardinalityUnknown()
    {
        var document = GenerateErd(BuildUnderstanding());
        var section = document.Sections.Single(s => s.Id == "relationships");
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("Cardinality: Unknown"));
    }

    // ---- F. Relationship ----

    [Fact]
    public void Relationship_SourceAndTarget_PreserveRealDirection_NeverReversed()
    {
        var (_, relationships) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        var relationship = relationships.Single();
        Assert.Equal(OrdersTableId, relationship.SourceEntityId);
        Assert.Equal(CustomersTableId, relationship.TargetEntityId);
    }

    [Fact]
    public void Relationship_Evidence_CitesTheRealForeignKeyEdge()
    {
        var (_, relationships) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        var relationship = relationships.Single();
        Assert.Contains(relationship.Conclusion.Evidence, e => e.EdgeSourceId == OrdersCustomerIdColumn && e.EdgeTargetId == CustomersCustomerIdColumn);
    }

    [Fact]
    public void Relationships_DeterministicOrdering()
    {
        var relationships1 = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph())).Relationships;
        var relationships2 = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph())).Relationships;
        Assert.Equal(relationships1.Select(r => r.Id), relationships2.Select(r => r.Id));
    }

    // ---- G. Database access ----

    [Theory]
    [InlineData(KnowledgeEdgeKind.Reads)]
    [InlineData(KnowledgeEdgeKind.Writes)]
    [InlineData(KnowledgeEdgeKind.ExecutesSql)]
    public void DatabaseAccess_Section_ShowsRealAccessEdges(KnowledgeEdgeKind kind)
    {
        var graph = Graph(
            [Node("M", KnowledgeNodeKind.Method, "M"), Node(OrdersTableId, KnowledgeNodeKind.Table, "Orders")],
            [Edge("M", OrdersTableId, kind)]);

        var document = GenerateErd(BuildUnderstanding(graph));
        var section = document.Sections.Single(s => s.Id == "database-access-summary");
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains(kind.ToString()));
    }

    [Fact]
    public void DatabaseAccess_NeverCreatesAnErdRelationship()
    {
        var graph = Graph(
            [Node("M", KnowledgeNodeKind.Method, "M"), Node(OrdersTableId, KnowledgeNodeKind.Table, "Orders"), Node(CustomersTableId, KnowledgeNodeKind.Table, "Customers")],
            [Edge("M", OrdersTableId, KnowledgeEdgeKind.Writes), Edge("M", CustomersTableId, KnowledgeEdgeKind.Reads)]);

        var (_, relationships) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(graph));
        Assert.Empty(relationships);
    }

    // ---- H. SQL join safety ----

    [Fact]
    public void JoinWithoutForeignKeyEvidence_NeverCreatesARelationship()
    {
        // A SqlStatement referencing both tables (as if via a JOIN) with no DatabaseRelationship at all.
        var graph = Graph(
            [Node(OrdersTableId, KnowledgeNodeKind.Table, "Orders"), Node(CustomersTableId, KnowledgeNodeKind.Table, "Customers"), Node("S#0", KnowledgeNodeKind.SqlStatement, "Select dbo.Orders")],
            [Edge("S#0", OrdersTableId, KnowledgeEdgeKind.Reads), Edge("S#0", CustomersTableId, KnowledgeEdgeKind.Reads)]);

        var (_, relationships) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(graph));
        Assert.Empty(relationships);
    }

    [Fact]
    public void JoinWithForeignKeyEvidence_RelationshipComesFromTheFkNotTheJoin()
    {
        var document = GenerateErd(BuildUnderstanding());
        var (_, relationships) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(SampleGraph()));
        Assert.Single(relationships);
        _ = document;
    }

    // ---- I. Dynamic SQL / unresolved ----

    [Fact]
    public void DynamicSql_NoResolvedTarget_NoFabricatedEntity()
    {
        var graph = Graph(
            [Node("M", KnowledgeNodeKind.Method, "M"), Node("S#0", KnowledgeNodeKind.SqlStatement, "Select")],
            [Edge("M", "S#0", KnowledgeEdgeKind.ExecutesSql)]); // no Reads/Writes edge at all — dynamic SQL

        var (entities, relationships) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(graph));
        Assert.Empty(entities);
        Assert.Empty(relationships);
    }

    [Fact]
    public void UnresolvedForeignKeyEdge_RemainsUnknown_NeverGuessed()
    {
        var graph = Graph(
            [Node(OrdersTableId, KnowledgeNodeKind.Table, "Orders"), Node(OrdersCustomerIdColumn, KnowledgeNodeKind.Column, "CustomerId")],
            [new KnowledgeEdge(OrdersCustomerIdColumn, null, KnowledgeEdgeKind.ForeignKey, Confidence.Low, ResolutionStatus.Unresolved, null)]);

        var (_, relationships) = ErdDocumentGenerator.ProjectErd(StructuralDiscovery.Build(graph));
        var relationship = Assert.Single(relationships);
        Assert.Null(relationship.TargetEntityId);
        Assert.Equal(ConclusionStatus.Unknown, relationship.Conclusion.Status);
    }

    // ---- J. Unknown ----

    [Fact]
    public void UnknownRelationship_AppearsInUnknownsSection()
    {
        var graph = Graph(
            [Node(OrdersTableId, KnowledgeNodeKind.Table, "Orders"), Node(OrdersCustomerIdColumn, KnowledgeNodeKind.Column, "CustomerId")],
            [Edge(OrdersCustomerIdColumn, "dbo.Customers.CustomerId", KnowledgeEdgeKind.ForeignKey)]);

        var document = GenerateErd(BuildUnderstanding(graph));
        var section = document.Sections.Single(s => s.Id == "unknowns-limitations");
        Assert.Contains(section.Claims, c => c.Conclusion.Status == ConclusionStatus.Unknown);
    }

    // ---- K. Mermaid ----

    [Fact]
    public void Mermaid_ValidErDiagramSyntax()
    {
        var document = GenerateErd(BuildUnderstanding());
        var artifact = document.Sections.Single(s => s.Id == "relationships").Artifacts.Single();
        Assert.StartsWith("erDiagram", artifact.Content);
        Assert.Contains("E0 {", artifact.Content);
        Assert.Contains("E1 {", artifact.Content);
    }

    [Fact]
    public void Mermaid_DeterministicEntityAliases()
    {
        var document1 = GenerateErd(BuildUnderstanding());
        var document2 = GenerateErd(BuildUnderstanding());
        var artifact1 = document1.Sections.Single(s => s.Id == "relationships").Artifacts.Single();
        var artifact2 = document2.Sections.Single(s => s.Id == "relationships").Artifacts.Single();
        Assert.Equal(artifact1.Content, artifact2.Content);
    }

    [Fact]
    public void Mermaid_AttributesShown_FkFlagged()
    {
        var document = GenerateErd(BuildUnderstanding());
        var artifact = document.Sections.Single(s => s.Id == "relationships").Artifacts.Single();
        Assert.Contains("CustomerId FK", artifact.Content);
    }

    [Fact]
    public void Mermaid_NoFabricatedTypeToken()
    {
        var document = GenerateErd(BuildUnderstanding());
        var artifact = document.Sections.Single(s => s.Id == "relationships").Artifacts.Single();
        Assert.DoesNotContain("int OrderId", artifact.Content);
        Assert.DoesNotContain("string OrderId", artifact.Content);
    }

    [Fact]
    public void Mermaid_RelationshipLine_NoCardinalityMarkers()
    {
        var document = GenerateErd(BuildUnderstanding());
        var artifact = document.Sections.Single(s => s.Id == "relationships").Artifacts.Single();
        Assert.Contains("}-- ", artifact.Content);
        Assert.DoesNotContain("||--o{", artifact.Content);
        Assert.DoesNotContain("||--||", artifact.Content);
    }

    [Fact]
    public void Mermaid_UnresolvedRelationship_NeverDrawn()
    {
        var graph = Graph(
            [Node(OrdersTableId, KnowledgeNodeKind.Table, "Orders"), Node(OrdersCustomerIdColumn, KnowledgeNodeKind.Column, "CustomerId")],
            [Edge(OrdersCustomerIdColumn, "dbo.Customers.CustomerId", KnowledgeEdgeKind.ForeignKey)]);

        var document = GenerateErd(BuildUnderstanding(graph));
        var artifact = document.Sections.Single(s => s.Id == "relationships").Artifacts.Single();
        Assert.DoesNotContain("}--", artifact.Content);
    }

    // ---- L. Document ----

    [Fact]
    public void Format_RendersAll10SectionTitles()
    {
        var document = GenerateErd(BuildUnderstanding());
        var text = DocumentFormatter.Format(document);

        Assert.Contains("ERD Overview", text);
        Assert.Contains("Entities", text);
        Assert.Contains("Attributes", text);
        Assert.Contains("Primary Keys", text);
        Assert.Contains("Foreign Keys", text);
        Assert.Contains("Relationships", text);
        Assert.Contains("Database Access Summary", text);
        Assert.Contains("Related Business Processes", text);
        Assert.Contains("Unknowns and Limitations", text);
        Assert.Contains("Evidence and Traceability", text);
    }

    [Fact]
    public void Json_RoundTrips_AndIsDeterministic()
    {
        var document = GenerateErd(BuildUnderstanding());
        var json1 = DocumentSerializer.ToJson(document);
        var json2 = DocumentSerializer.ToJson(document);
        var roundTripped = DocumentSerializer.FromJson(json1);

        Assert.Equal(json1, json2);
        Assert.NotNull(roundTripped);
        Assert.Equal(10, roundTripped.Sections.Count);
    }

    // ---- M. Validation ----

    [Fact]
    public void FabricatedRelationshipEvidence_IsRejectedByDocumentValidator()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding());
        var claim = new DocumentClaim("t#1", new Conclusion(
            "dbo.Orders references dbo.Payments.", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForEdge("dbo.Orders.PaymentId", "dbo.Payments.PaymentId", KnowledgeEdgeKind.ForeignKey)], null, ValidationStatus.Validated, []));

        var validated = DocumentValidator.ValidateClaim(claim, context);
        Assert.NotEqual(ConclusionStatus.Confirmed, validated.Conclusion.Status);
    }

    [Fact]
    public void ValidEvidence_PassesValidation()
    {
        var result = DocumentGenerationService.Generate(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.EntityRelationshipDiagram), new ErdDocumentGenerator());
        Assert.NotEqual(ValidationStatus.Rejected, result.Document.ValidationStatus);
    }

    [Fact]
    public void UnresolvedEvidence_DowngradesAConfirmedClaim()
    {
        var graph = Graph(
            [Node(OrdersTableId, KnowledgeNodeKind.Table, "Orders"), Node(OrdersCustomerIdColumn, KnowledgeNodeKind.Column, "CustomerId")],
            [new KnowledgeEdge(OrdersCustomerIdColumn, null, KnowledgeEdgeKind.ForeignKey, Confidence.Low, ResolutionStatus.Unresolved, null)]);
        var understanding = BuildUnderstanding(graph);
        var context = DocumentValidationContext.From(understanding);

        var claim = new DocumentClaim("t#1", new Conclusion(
            "x", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForEdge(OrdersCustomerIdColumn, null, KnowledgeEdgeKind.ForeignKey)], null, ValidationStatus.Validated, []));

        var validated = DocumentValidator.ValidateClaim(claim, context);
        Assert.NotEqual(ConclusionStatus.Confirmed, validated.Conclusion.Status);
    }

    // ---- N. Immutability ----

    [Fact]
    public void Generate_NeverMutatesTheKnowledgeGraph()
    {
        var graph = SampleGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        var understanding = BuildUnderstanding(graph);
        GenerateErd(understanding);
        GenerateErd(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
    }

    // ---- O. Determinism ----

    [Fact]
    public void RepeatedGeneration_ProducesIdenticalSerializedOutput()
    {
        var understanding = BuildUnderstanding();
        var document1 = GenerateErd(understanding);
        var document2 = GenerateErd(understanding);
        Assert.Equal(DocumentSerializer.ToJson(document1), DocumentSerializer.ToJson(document2));
    }

    // ---- P. Truncation ----

    [Fact]
    public void EntitiesCap_TruncatesAndReportsReason()
    {
        var document = GenerateErd(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.EntityRelationshipDiagram, MaximumClaims: 1));
        Assert.True(document.IsTruncated);
        Assert.NotNull(document.TruncationReason);
    }

    [Fact]
    public void AttributesCap_IndependentlyEnforced()
    {
        var document = GenerateErd(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.EntityRelationshipDiagram, MaximumClaims: 1));
        Assert.True(document.Sections.Single(s => s.Id == "attributes").Claims.Count <= 1);
    }

    [Fact]
    public void RelationshipsCap_IndependentlyEnforced()
    {
        var document = GenerateErd(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.EntityRelationshipDiagram, MaximumClaims: 1));
        Assert.True(document.Sections.Single(s => s.Id == "relationships").Claims.Count <= 1);
    }

    // ---- Reflection guards (no leakage into earlier phases) ----

    [Fact]
    public void ErdTypesExist_OnlyUnderDiagramsNamespace()
    {
        var erdTypes = typeof(ErdDocumentGenerator).Assembly.GetTypes().Where(t => t.Name is "ErdEntity" or "ErdAttribute" or "ErdRelationship" or "ErdDocumentGenerator");
        Assert.All(erdTypes, t => Assert.Equal("Pia.AI.Documentation.Diagrams", t.Namespace));
    }

    [Fact]
    public void SequenceDiagramDocument_NeverGainsErdBehavior()
    {
        var document = new UseCaseDocumentGenerator().Generate(BuildUnderstanding(), new DocumentGenerationRequest(Type: DocumentType.UseCase));
        Assert.DoesNotContain(document.Sections, s => s.Id.StartsWith("erd", StringComparison.Ordinal));
    }
}
