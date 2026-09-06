using Pia.AI.Documentation;
using Pia.AI.Documentation.Diagrams;
using Pia.AI.Providers;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Analyzers.CSharp;
using Pia.Analysis.Knowledge;
using Pia.Core.Configuration;
using Pia.Core.Models;
using Pia.Scanner;
using Xunit;
using SqlAnalyzer = Pia.Analyzers.Sql.SqlAnalyzer;

namespace Pia.AI.Tests;

/// <summary>
/// The Phase 7-4D-2 golden fixture: Entity Relationship Diagram Document generation run against the
/// real samples/OrderSystem pipeline. Unlike every other Documentation-phase golden test, this one
/// needs no AI provider at all — the ERD is derived purely from database evidence
/// (DatabaseObjects/ForeignKeys), which exists regardless of BusinessProcessResult. OrderSystem's real
/// dbo.Orders/dbo.Customers tables and their real FK relationship
/// (dbo.Orders.CustomerId -> dbo.Customers.CustomerId) must survive intact; no fabricated
/// Payment/PaymentService/Inventory/ERP/Email/CustomerAccount entity may ever appear.
/// </summary>
public class OrderSystemErdTests
{
    private static readonly string SampleRoot = FindSampleRoot();

    private static KnowledgeGraph BuildKnowledgeGraph()
    {
        var overview = new ProjectScanner().Scan(SampleRoot, new ScanOptions());
        var csharpFiles = overview.Files.Where(f => f.Language == "C#").Select(f => f.RelativePath).ToList();
        var sqlFiles = overview.Files.Where(f => f.Language == "SQL").Select(f => f.RelativePath).ToList();

        var csharpResult = new CSharpAnalyzer().Analyze(SampleRoot, csharpFiles);
        var sqlResult = new SqlAnalyzer().Analyze(SampleRoot, sqlFiles, csharpFiles);
        var graphResult = Analysis.Graph.GraphBuilder.Build(csharpResult, sqlResult);

        return KnowledgeGraphBuilder.Build(overview, csharpResult, sqlResult, graphResult);
    }

    private static async Task<SystemUnderstanding.SystemUnderstanding> BuildUnderstandingAsync(KnowledgeGraph graph) =>
        await new SystemUnderstandingService(new MockAIProvider(_ => "{}")).UnderstandAsync(graph, new ProjectOverview(SampleRoot, ["C#", "SQL"], 3, 0, 3, []));

    private static DocumentGenerationResult GenerateErd(SystemUnderstanding.SystemUnderstanding understanding) =>
        DocumentGenerationService.Generate(understanding, new DocumentGenerationRequest(Type: DocumentType.EntityRelationshipDiagram), new ErdDocumentGenerator());

    [Fact]
    public async Task GoldenErd_RealTables_BecomeEntities()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var (entities, _) = ErdDocumentGenerator.ProjectErd(understanding.Structure);

        Assert.Contains(entities, e => e.Id == "dbo.Orders");
        Assert.Contains(entities, e => e.Id == "dbo.Customers");
    }

    [Fact]
    public async Task GoldenErd_RealForeignKey_ProducesOneConfirmedRelationship_DirectionPreserved()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var (_, relationships) = ErdDocumentGenerator.ProjectErd(understanding.Structure);

        var relationship = Assert.Single(relationships);
        Assert.Equal("dbo.Orders", relationship.SourceEntityId);
        Assert.Equal("dbo.Customers", relationship.TargetEntityId);
        Assert.Equal(ConclusionStatus.Confirmed, relationship.Conclusion.Status);
    }

    [Fact]
    public async Task GoldenErd_CustomerIdAttribute_MarkedAsForeignKey_OnOrdersOnly()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var (entities, _) = ErdDocumentGenerator.ProjectErd(understanding.Structure);

        var orders = entities.Single(e => e.Id == "dbo.Orders");
        var customersEntity = entities.Single(e => e.Id == "dbo.Customers");

        Assert.True(orders.Attributes.Single(a => a.Id == "dbo.Orders.CustomerId").IsForeignKey);
        Assert.False(customersEntity.Attributes.Single(a => a.Id == "dbo.Customers.CustomerId").IsForeignKey);
    }

    [Fact]
    public async Task GoldenErd_CardinalityIsUnknown_NeverGuessed()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var (_, relationships) = ErdDocumentGenerator.ProjectErd(understanding.Structure);
        Assert.Null(relationships.Single().Cardinality);
    }

    [Fact]
    public async Task GoldenErd_NoPrimaryKeyIsFabricated()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var (entities, _) = ErdDocumentGenerator.ProjectErd(understanding.Structure);
        Assert.All(entities.SelectMany(e => e.Attributes), a => Assert.Null(a.IsPrimaryKey));
    }

    [Fact]
    public async Task GoldenErd_MermaidDiagram_ShowsBothEntitiesAndTheRelationship()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateErd(understanding);

        var artifact = result.Document.Sections.Single(s => s.Id == "relationships").Artifacts.Single();
        Assert.StartsWith("erDiagram", artifact.Content);
        Assert.Contains("CustomerId FK", artifact.Content);
        Assert.Contains("}--", artifact.Content);
        Assert.DoesNotContain("||--o{", artifact.Content);
    }

    [Theory]
    [InlineData("Payment")]
    [InlineData("PaymentService")]
    [InlineData("Inventory")]
    [InlineData("ERP")]
    [InlineData("Email")]
    [InlineData("CustomerAccount")]
    public async Task FabricatedEntity_NeverAppearsInTheErdDocument(string fabricatedName)
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateErd(understanding);
        var text = DocumentFormatter.Format(result.Document);

        Assert.DoesNotContain(fabricatedName, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task KnowledgeGraph_AndSystemUnderstanding_AreNeverMutated_ByErdGeneration()
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        var understanding = await BuildUnderstandingAsync(graph);
        GenerateErd(understanding);
        GenerateErd(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
    }

    [Fact]
    public async Task RepeatedGeneration_ProducesIdenticalSerializedOutput()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());

        var result1 = GenerateErd(understanding);
        var result2 = GenerateErd(understanding);

        Assert.Equal(DocumentSerializer.ToJson(result1.Document), DocumentSerializer.ToJson(result2.Document));
    }

    [Fact]
    public async Task TextAndJsonFormats_BothRenderTheGoldenErd()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateErd(understanding);

        var text = DocumentFormatter.Format(result.Document);
        var json = DocumentSerializer.ToJson(result.Document);

        Assert.Contains("erDiagram", text);
        Assert.Contains("\"EntityRelationshipDiagram\"", json);
    }

    private static string FindSampleRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "samples", "OrderSystem");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate samples/OrderSystem relative to the test run directory.");
    }
}
