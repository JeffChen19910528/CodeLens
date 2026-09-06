using Pia.AI.BusinessProcess;
using Pia.AI.Documentation;
using Pia.AI.Interpretation;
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
/// The Phase 7-1 golden fixture (spec §18, §19-F): document generation run against the real
/// samples/OrderSystem pipeline. The Controller→Service→Repository→SQL→Table chain must survive as
/// Confirmed claims, a fabricated PaymentService/dbo.Payments/ERP/email/REST-API/actor/business-rule
/// claim must never appear as Confirmed, and the Knowledge Graph/SystemUnderstanding must remain
/// untouched by the whole document pipeline.
/// </summary>
public class OrderSystemDocumentTests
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

    [Fact]
    public void GoldenChain_ControllerServiceRepositorySql_IsConfirmed_NoAIRequired()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());
        var result = DocumentGenerationService.Generate(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "execution-paths");
        var chain = section.Claims.First(c =>
            c.Conclusion.Statement.Contains(ControllerCreateOrder) &&
            c.Conclusion.Statement.Contains(ServiceCreateOrder) &&
            c.Conclusion.Statement.Contains(RepositoryInsert) &&
            c.Conclusion.Statement.Contains("dbo.Orders"));

        Assert.Equal(ConclusionStatus.Confirmed, chain.Conclusion.Status);
        Assert.Equal(ValidationStatus.Validated, chain.Conclusion.ValidationStatus);
    }

    [Fact]
    public void GoldenChain_DependenciesSection_ShowsRealControllerServiceEdge()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());
        var result = DocumentGenerationService.Generate(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "dependencies");
        Assert.Contains(section.Claims, c =>
            c.Conclusion.Statement.Contains("OrderSystem.OrderController") &&
            c.Conclusion.Statement.Contains("OrderSystem.OrderService") &&
            c.Conclusion.Status == ConclusionStatus.Confirmed);
    }

    [Fact]
    public async Task FabricatedPaymentServicePurpose_NeverAppearsAsConfirmed()
    {
        var graph = BuildKnowledgeGraph();
        var provider = new MockAIProvider(_ => """
            { "purpose": { "statement": "The system supports payment processing through PaymentService.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "OrderSystem.PaymentService" } ] },
              "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }
            """);
        var understanding = await new SystemUnderstandingService(provider).UnderstandAsync(graph);

        var result = DocumentGenerationService.Generate(understanding);

        Assert.DoesNotContain(result.Document.Sections.SelectMany(s => s.Claims),
            c => c.Conclusion.Statement.Contains("PaymentService") && c.Conclusion.Status == ConclusionStatus.Confirmed);
    }

    [Fact]
    public void FabricatedDbPaymentsTable_NeverAppearsInTheDocument()
    {
        var graph = BuildKnowledgeGraph();
        var result = DocumentGenerationService.Generate(StructuralOnlyUnderstanding(graph));

        Assert.DoesNotContain(result.Document.Sections.SelectMany(s => s.Claims), c => c.Conclusion.Statement.Contains("dbo.Payments"));
        Assert.DoesNotContain(graph.Nodes, n => n.Id == "dbo.Payments");
    }

    [Theory]
    [InlineData("PaymentService")]
    [InlineData("ExternalErpSystem")]
    [InlineData("EmailSender")]
    [InlineData("OrderSystem.CustomerActor")]
    public async Task FabricatedBusinessProcessStepEvidence_NeverSurvivesAsConfirmed(string fabricatedNodeId)
    {
        var graph = BuildKnowledgeGraph();
        var provider = new MockAIProvider(request =>
        {
            var systemText = request.Messages[0].Content;
            if (systemText.Contains("business process", StringComparison.OrdinalIgnoreCase) &&
                systemText.Contains("execution-path", StringComparison.OrdinalIgnoreCase) &&
                request.Messages[^1].Content.Contains(ControllerCreateOrder))
            {
                return $$"""
                    { "processes": [
                        { "name": "Create Order", "description": "x", "status": "Confirmed", "confidence": "High",
                          "evidence": [ { "nodeId": "{{fabricatedNodeId}}" } ], "steps": [] }
                      ] }
                    """;
            }

            return "{}";
        });

        var understanding = await new SystemUnderstandingService(provider).UnderstandAsync(graph);
        var result = DocumentGenerationService.Generate(understanding);

        Assert.DoesNotContain(result.Document.Sections.SelectMany(s => s.Claims),
            c => c.Conclusion.Statement.Contains(fabricatedNodeId) && c.Conclusion.Status == ConclusionStatus.Confirmed);
    }

    [Fact]
    public void KnowledgeGraph_StructuralModel_AndSystemUnderstanding_AreNeverMutated_ByDocumentGeneration()
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        var understanding = StructuralOnlyUnderstanding(graph);
        var typeCountBefore = understanding.Structure.Types.Count;
        var confirmedCountBefore = understanding.Confirmed.Count;

        DocumentGenerationService.Generate(understanding);
        DocumentGenerationService.Generate(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(typeCountBefore, understanding.Structure.Types.Count);
        Assert.Equal(confirmedCountBefore, understanding.Confirmed.Count);
    }

    [Fact]
    public void RepeatedGeneration_ProducesIdenticalSerializedOutput()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());

        var result1 = DocumentGenerationService.Generate(understanding);
        var result2 = DocumentGenerationService.Generate(understanding);

        Assert.Equal(DocumentSerializer.ToJson(result1.Document), DocumentSerializer.ToJson(result2.Document));
    }

    [Fact]
    public void TextAndJsonFormats_BothRenderTheGoldenChain()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());
        var result = DocumentGenerationService.Generate(understanding);

        var text = DocumentFormatter.Format(result.Document);
        var json = DocumentSerializer.ToJson(result.Document);

        Assert.Contains("dbo.Orders", text);
        Assert.Contains("Confirmed", text);
        Assert.Contains("dbo.Orders", json);
        Assert.Contains("\"Confirmed\"", json);
    }

    [Fact]
    public void UnresolvedSqlCommandRelationship_CannotBeCitedAsAConfirmedDocumentClaim()
    {
        // samples/OrderSystem's real, known unresolved fact: `new SqlCommand()` inside
        // OrderRepository.Insert leaves a Calls edge with a null target (Phase 4/5's own golden
        // fixture for this). A hand-built claim citing it must be downgraded exactly like any other
        // unresolved-edge citation, proving DocumentValidationContext correctly recognizes real
        // unresolved facts pulled from an actual analyzed project, not just a hand-built test graph.
        var graph = BuildKnowledgeGraph();
        Assert.Contains(graph.Edges, e => e.SourceId == RepositoryInsert && e.TargetId == null && e.ResolutionStatus == ResolutionStatus.Unresolved);

        var understanding = StructuralOnlyUnderstanding(graph);
        var context = DocumentValidationContext.From(understanding);
        var claim = new DocumentClaim("test#1", new Conclusion(
            "The SqlCommand constructor call resolves to OrderRepository.", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForEdge(RepositoryInsert, null, KnowledgeEdgeKind.Calls)], null, ValidationStatus.Validated, []));

        var validated = DocumentValidator.ValidateClaim(claim, context);

        Assert.NotEqual(ConclusionStatus.Confirmed, validated.Conclusion.Status);
        Assert.Equal(ValidationStatus.Downgraded, validated.Conclusion.ValidationStatus);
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
