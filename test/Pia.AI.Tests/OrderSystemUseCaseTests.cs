using Pia.AI.Documentation;
using Pia.AI.Documentation.BusinessAnalysis;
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
/// The Phase 7-4B golden fixture: Use Case Document generation run against the real
/// samples/OrderSystem pipeline via a mock AI provider that only answers richly for the real
/// "Create Order" entry point (mirroring <see cref="OrderSystemBusinessFlowTests"/>). The single
/// "Create Order" use case, its Unknown Actor, its business process mapping, and its Mermaid
/// diagram must all be present and evidence-backed; fabricated Customer/Administrator/PaymentService/
/// InventoryService/EmailService/PaymentGateway/ERP claims must never appear as Confirmed; and the
/// whole upstream pipeline must remain untouched.
/// </summary>
public class OrderSystemUseCaseTests
{
    private static readonly string SampleRoot = FindSampleRoot();

    private const string ControllerCreateOrder = "OrderSystem.OrderController.CreateOrder(int, string)";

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

    private static bool IsProcessPrompt(string systemText) =>
        systemText.Contains("business process", StringComparison.OrdinalIgnoreCase) &&
        systemText.Contains("execution-path", StringComparison.OrdinalIgnoreCase);

    private static MockAIProvider CreateOrderOnlyProvider() => new(request =>
    {
        var systemText = request.Messages[0].Content;
        if (IsProcessPrompt(systemText) && request.Messages[^1].Content.Contains(ControllerCreateOrder))
        {
            return """
                { "processes": [
                    { "name": "Create Order", "description": "Creates and persists an order.", "status": "Inferred", "confidence": "Medium",
                      "evidence": [ { "nodeId": "OrderSystem.OrderController.CreateOrder(int, string)" } ],
                      "steps": [
                        { "order": 1, "name": "Process order creation request", "status": "Inferred", "confidence": "Medium", "evidence": [ { "nodeId": "OrderSystem.OrderController.CreateOrder(int, string)" } ] },
                        { "order": 2, "name": "Persist order", "status": "Inferred", "confidence": "Medium", "evidence": [ { "nodeId": "OrderSystem.OrderRepository.Insert(int, string)" } ] }
                      ] }
                  ] }
                """;
        }

        return "{}";
    });

    private static async Task<SystemUnderstanding.SystemUnderstanding> BuildUnderstandingAsync(KnowledgeGraph graph) =>
        await new SystemUnderstandingService(CreateOrderOnlyProvider()).UnderstandAsync(graph, new ProjectOverview(SampleRoot, ["C#", "SQL"], 3, 0, 3, []));

    private static DocumentGenerationResult GenerateUseCase(SystemUnderstanding.SystemUnderstanding understanding) =>
        DocumentGenerationService.Generate(understanding, new DocumentGenerationRequest(Type: DocumentType.UseCase), new UseCaseDocumentGenerator());

    [Fact]
    public async Task GoldenUseCase_CreateOrder_IsPresent_WithEntryPointAndProcessMapping()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateUseCase(understanding);

        var claim = result.Document.Sections.Single(s => s.Id == "use-cases").Claims.Single();
        Assert.Contains("Create Order", claim.Conclusion.Statement);
        Assert.Contains($"entry point: {ControllerCreateOrder}", claim.Conclusion.Statement);
        Assert.Contains($"business process: process:{ControllerCreateOrder}", claim.Conclusion.Statement);
        Assert.Equal(ConclusionStatus.Inferred, claim.Conclusion.Status);
    }

    [Fact]
    public async Task GoldenUseCase_Actor_IsUnknown()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateUseCase(understanding);

        var claim = result.Document.Sections.Single(s => s.Id == "actors").Claims.Single();
        Assert.Contains("Unknown Actor", claim.Conclusion.Statement);
        Assert.Equal(ConclusionStatus.Unknown, claim.Conclusion.Status);
    }

    [Fact]
    public async Task GoldenUseCase_MapsToTheCorrectBusinessProcessId()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateUseCase(understanding);

        var claim = result.Document.Sections.Single(s => s.Id == "business-process-mapping").Claims.Single();
        Assert.Contains($"process:{ControllerCreateOrder}", claim.Conclusion.Statement);
        Assert.Equal(ConclusionStatus.Confirmed, claim.Conclusion.Status);
    }

    [Fact]
    public async Task GoldenUseCase_Flow_PreservesStepOrder()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateUseCase(understanding);

        var claims = result.Document.Sections.Single(s => s.Id == "usecase-flow").Claims;
        var names = claims.Select(c => c.Conclusion.Statement).ToList();

        var requestIndex = names.FindIndex(n => n.Contains("Process order creation request"));
        var persistIndex = names.FindIndex(n => n.Contains("Persist order"));

        Assert.True(requestIndex >= 0 && requestIndex < persistIndex);
    }

    [Fact]
    public async Task GoldenUseCase_DataEffects_ShowsWriteToOrders()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateUseCase(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "data-effects");
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("Writes") && c.Conclusion.Statement.Contains("dbo.Orders"));
    }

    [Fact]
    public async Task GoldenUseCase_MermaidArtifact_ShowsActorAndUseCase()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateUseCase(understanding);

        var artifact = result.Document.Sections.Single(s => s.Id == "use-cases").Artifacts.Single();
        Assert.Contains("flowchart LR", artifact.Content);
        Assert.Contains("Unknown Actor", artifact.Content);
        Assert.Contains("Create Order", artifact.Content);
        Assert.Contains(artifact.Evidence, e => e.Reference.NodeId == ControllerCreateOrder);
    }

    [Fact]
    public async Task GoldenUseCase_Relationships_HonestlyReportsNoConfirmedRelationship()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateUseCase(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "actor-usecase-relationships");
        Assert.Empty(section.Claims);
        Assert.Contains("No actor-to-use-case relationship was confirmed", section.Summary);
    }

    [Theory]
    [InlineData("OrderSystem.CustomerActor")]
    [InlineData("OrderSystem.AdministratorActor")]
    [InlineData("OrderSystem.PaymentService")]
    [InlineData("OrderSystem.PaymentRepository")]
    [InlineData("dbo.Payments")]
    [InlineData("OrderSystem.InventoryService")]
    [InlineData("OrderSystem.EmailService")]
    [InlineData("OrderSystem.PaymentGateway")]
    [InlineData("ExternalErpSystem")]
    public async Task FabricatedEntity_NeverAppearsAsConfirmed_InTheUseCaseDocument(string fabricatedId)
    {
        var graph = BuildKnowledgeGraph();
        var provider = new MockAIProvider(request =>
        {
            var systemText = request.Messages[0].Content;
            if (IsProcessPrompt(systemText) && request.Messages[^1].Content.Contains(ControllerCreateOrder))
            {
                return $$"""
                    { "processes": [
                        { "name": "Create Order", "description": "x", "status": "Confirmed", "confidence": "High",
                          "evidence": [ { "nodeId": "{{fabricatedId}}" } ], "steps": [] }
                      ] }
                    """;
            }

            return "{}";
        });

        var understanding = await new SystemUnderstandingService(provider).UnderstandAsync(graph, new ProjectOverview(SampleRoot, ["C#", "SQL"], 3, 0, 3, []));
        var result = GenerateUseCase(understanding);

        Assert.DoesNotContain(result.Document.Sections.SelectMany(s => s.Claims),
            c => c.Conclusion.Statement.Contains(fabricatedId) && c.Conclusion.Status == ConclusionStatus.Confirmed);
        Assert.DoesNotContain(result.Document.Sections.SelectMany(s => s.Artifacts).SelectMany(a => a.Content.Split('\n')),
            line => line.Contains(fabricatedId));
        Assert.DoesNotContain(graph.Nodes, n => n.Id == fabricatedId);
    }

    [Fact]
    public async Task KnowledgeGraph_SystemUnderstanding_AndBusinessProcessResult_AreNeverMutated_ByUseCaseGeneration()
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        var understanding = await BuildUnderstandingAsync(graph);
        var processCountBefore = understanding.BusinessProcesses.Processes.Count;

        GenerateUseCase(understanding);
        GenerateUseCase(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(processCountBefore, understanding.BusinessProcesses.Processes.Count);
    }

    [Fact]
    public async Task RepeatedGeneration_ProducesIdenticalSerializedOutput()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());

        var result1 = GenerateUseCase(understanding);
        var result2 = GenerateUseCase(understanding);

        Assert.Equal(DocumentSerializer.ToJson(result1.Document), DocumentSerializer.ToJson(result2.Document));
    }

    [Fact]
    public async Task TextAndJsonFormats_BothRenderTheGoldenUseCase()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateUseCase(understanding);

        var text = DocumentFormatter.Format(result.Document);
        var json = DocumentSerializer.ToJson(result.Document);

        Assert.Contains("Create Order", text);
        Assert.Contains("flowchart LR", text);
        Assert.Contains("\"UseCase\"", json);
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
