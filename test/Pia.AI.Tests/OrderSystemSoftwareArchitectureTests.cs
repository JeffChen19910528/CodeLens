using Pia.AI.Documentation;
using Pia.AI.Documentation.SoftwareArchitecture;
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
/// The Phase 7-2 golden fixture (spec "ORDER SYSTEM GOLDEN TEST"/"N"): Software Architecture
/// Document generation run against the real samples/OrderSystem pipeline. The
/// Controller→Service→Repository→SQL→Table chain and the Customer foreign key must survive as
/// Confirmed claims; fabricated PaymentService/dbo.Payments/ERP/EmailService/Inventory/Payment
/// Gateway claims must never appear as Confirmed; and the whole upstream pipeline
/// (KnowledgeGraph/StructuralSystemModel/SystemInterpretation/BusinessProcessResult/
/// SystemUnderstanding) must remain untouched.
/// </summary>
public class OrderSystemSoftwareArchitectureTests
{
    private static readonly string SampleRoot = FindSampleRoot();

    private const string ControllerCreateOrder = "OrderSystem.OrderController.CreateOrder(int, string)";
    private const string ServiceCreateOrder = "OrderSystem.OrderService.CreateOrder(int, string)";
    private const string RepositoryInsert = "OrderSystem.OrderRepository.Insert(int, string)";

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

    private static SystemUnderstanding.SystemUnderstanding StructuralOnlyUnderstanding(KnowledgeGraph graph) =>
        SystemUnderstanding.SystemUnderstanding.FromKnowledgeGraph(graph, new ProjectOverview(SampleRoot, ["C#", "SQL"], 3, 0, 3, []));

    private static DocumentGenerationResult GenerateSa(SystemUnderstanding.SystemUnderstanding understanding) =>
        DocumentGenerationService.Generate(understanding, new DocumentGenerationRequest(Type: DocumentType.SoftwareArchitecture), new SoftwareArchitectureDocumentGenerator());

    [Fact]
    public void GoldenChain_ControllerServiceRepositorySql_IsConfirmed_NoAIRequired()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());
        var result = GenerateSa(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "execution-architecture");
        var chain = section.Claims.First(c =>
            c.Conclusion.Statement.Contains(ControllerCreateOrder) &&
            c.Conclusion.Statement.Contains(ServiceCreateOrder) &&
            c.Conclusion.Statement.Contains(RepositoryInsert) &&
            c.Conclusion.Statement.Contains("dbo.Orders"));

        Assert.Equal(ConclusionStatus.Confirmed, chain.Conclusion.Status);
        Assert.Equal(ValidationStatus.Validated, chain.Conclusion.ValidationStatus);
    }

    [Fact]
    public void GoldenChain_DependencyArchitecture_ShowsRealControllerServiceEdge()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());
        var result = GenerateSa(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "dependency-architecture");
        Assert.Contains(section.Claims, c =>
            c.Conclusion.Statement.Contains("OrderSystem.OrderController") &&
            c.Conclusion.Statement.Contains("OrderSystem.OrderService") &&
            c.Conclusion.Status == ConclusionStatus.Confirmed);
    }

    [Fact]
    public void GoldenChain_DataArchitecture_PreservesOrdersTableAndCustomerForeignKey()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());
        var result = GenerateSa(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "data-architecture");
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("dbo.Orders") && c.Conclusion.Status == ConclusionStatus.Confirmed);
        Assert.Contains(section.Claims, c =>
            c.Conclusion.Statement.Contains("dbo.Orders.CustomerId") &&
            c.Conclusion.Statement.Contains("dbo.Customers.CustomerId") &&
            c.Conclusion.Statement.Contains("ForeignKey") &&
            c.Conclusion.Status == ConclusionStatus.Confirmed);
    }

    [Fact]
    public void Components_ListOrderControllerServiceRepository()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());
        var result = GenerateSa(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "components");
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("OrderController"));
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("OrderService"));
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("OrderRepository"));
    }

    [Theory]
    [InlineData("PaymentService")]
    [InlineData("dbo.Payments")]
    [InlineData("ExternalErpSystem")]
    [InlineData("EmailService")]
    [InlineData("InventoryService")]
    [InlineData("PaymentGateway")]
    public async Task FabricatedEntity_NeverAppearsAsConfirmed_InTheSoftwareArchitectureDocument(string fabricatedId)
    {
        var graph = BuildKnowledgeGraph();
        var provider = new MockAIProvider(_ => $$"""
            { "purpose": { "statement": "The system integrates with {{fabricatedId}}.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "{{fabricatedId}}" } ] },
              "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }
            """);
        var understanding = await new SystemUnderstandingService(provider).UnderstandAsync(graph);

        var result = GenerateSa(understanding);

        Assert.DoesNotContain(result.Document.Sections.SelectMany(s => s.Claims),
            c => c.Conclusion.Statement.Contains(fabricatedId) && c.Conclusion.Status == ConclusionStatus.Confirmed);
        Assert.DoesNotContain(graph.Nodes, n => n.Id == fabricatedId);
    }

    [Fact]
    public void ExternalInteractions_HonestlyReportsNothingConfirmed_ForOrderSystem()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());
        var result = GenerateSa(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "external-interactions");
        Assert.Empty(section.Claims);
        Assert.Contains("not confirmed", section.Summary!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UnresolvedSqlCommandRelationship_CannotBeCitedAsAConfirmedClaim()
    {
        var graph = BuildKnowledgeGraph();
        Assert.Contains(graph.Edges, e => e.SourceId == RepositoryInsert && e.TargetId == null && e.ResolutionStatus == ResolutionStatus.Unresolved);

        var understanding = StructuralOnlyUnderstanding(graph);
        var context = DocumentValidationContext.From(understanding);
        var claim = new DocumentClaim("test#1", new Conclusion(
            "The SqlCommand constructor call resolves to OrderRepository.", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForEdge(RepositoryInsert, null, KnowledgeEdgeKind.Calls)], null, ValidationStatus.Validated, []));

        var validated = DocumentValidator.ValidateClaim(claim, context);

        Assert.NotEqual(ConclusionStatus.Confirmed, validated.Conclusion.Status);
    }

    [Fact]
    public void KnowledgeGraph_StructuralModel_AndSystemUnderstanding_AreNeverMutated_BySaGeneration()
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        var understanding = StructuralOnlyUnderstanding(graph);
        var typeCountBefore = understanding.Structure.Types.Count;
        var confirmedCountBefore = understanding.Confirmed.Count;

        GenerateSa(understanding);
        GenerateSa(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(typeCountBefore, understanding.Structure.Types.Count);
        Assert.Equal(confirmedCountBefore, understanding.Confirmed.Count);
    }

    [Fact]
    public void RepeatedGeneration_ProducesIdenticalSerializedOutput()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());

        var result1 = GenerateSa(understanding);
        var result2 = GenerateSa(understanding);

        Assert.Equal(DocumentSerializer.ToJson(result1.Document), DocumentSerializer.ToJson(result2.Document));
    }

    [Fact]
    public void TextAndJsonFormats_BothRenderTheGoldenChain()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());
        var result = GenerateSa(understanding);

        var text = DocumentFormatter.Format(result.Document);
        var json = DocumentSerializer.ToJson(result.Document);

        Assert.Contains("dbo.Orders", text);
        Assert.Contains("Software Architecture Document", text);
        Assert.Contains("dbo.Orders", json);
        Assert.Contains("\"SoftwareArchitecture\"", json);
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
