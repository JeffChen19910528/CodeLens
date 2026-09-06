using Pia.AI.Documentation;
using Pia.AI.Documentation.BusinessFlow;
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
/// The Phase 7-4A golden fixture: Business Flow Document generation run against the real
/// samples/OrderSystem pipeline via a mock AI provider that only answers richly for the real
/// "Create Order" entry point (mirroring the Phase 6-6-5/7-2/7-3 golden fixtures). The
/// Controller→Service→Repository→SQL→Table flow and its Mermaid diagram must be preserved in
/// order; fabricated PaymentService/PaymentRepository/dbo.Payments/InventoryService/EmailService/
/// PaymentGateway/ERP claims must never appear as Confirmed; and the whole upstream pipeline must
/// remain untouched.
/// </summary>
public class OrderSystemBusinessFlowTests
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
                        { "order": 2, "name": "Execute order creation logic", "status": "Inferred", "confidence": "Medium", "evidence": [ { "nodeId": "OrderSystem.OrderService.CreateOrder(int, string)" } ] },
                        { "order": 3, "name": "Persist order", "status": "Inferred", "confidence": "Medium", "evidence": [ { "nodeId": "OrderSystem.OrderRepository.Insert(int, string)" } ] }
                      ] }
                  ] }
                """;
        }

        if (IsProcessPrompt(systemText))
        {
            return "{}";
        }

        return "{}";
    });

    private static async Task<SystemUnderstanding.SystemUnderstanding> BuildUnderstandingAsync(KnowledgeGraph graph) =>
        await new SystemUnderstandingService(CreateOrderOnlyProvider()).UnderstandAsync(graph, new ProjectOverview(SampleRoot, ["C#", "SQL"], 3, 0, 3, []));

    private static DocumentGenerationResult GenerateFlow(SystemUnderstanding.SystemUnderstanding understanding) =>
        DocumentGenerationService.Generate(understanding, new DocumentGenerationRequest(Type: DocumentType.BusinessFlow), new BusinessFlowDocumentGenerator());

    [Fact]
    public async Task GoldenFlow_CreateOrder_IsPresent_WithEntryPointAndSteps()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateFlow(understanding);

        var claim = result.Document.Sections.Single(s => s.Id == "business-processes").Claims.Single();
        Assert.Contains("Create Order", claim.Conclusion.Statement);
        Assert.Contains($"entry point: {ControllerCreateOrder}", claim.Conclusion.Statement);
        Assert.Equal(ConclusionStatus.Inferred, claim.Conclusion.Status);
    }

    [Fact]
    public async Task GoldenFlow_ProcessFlow_PreservesStepOrder()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateFlow(understanding);

        var claims = result.Document.Sections.Single(s => s.Id == "process-flow").Claims;
        var names = claims.Select(c => c.Conclusion.Statement).ToList();

        var requestIndex = names.FindIndex(n => n.Contains("Process order creation request"));
        var logicIndex = names.FindIndex(n => n.Contains("Execute order creation logic"));
        var persistIndex = names.FindIndex(n => n.Contains("Persist order"));

        Assert.True(requestIndex >= 0 && requestIndex < logicIndex && logicIndex < persistIndex);
    }

    [Fact]
    public async Task GoldenFlow_SystemInteraction_ShowsControllerServiceRepositoryTableChain()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateFlow(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "system-interaction");
        Assert.Contains(section.Claims, c =>
            c.Conclusion.Statement.Contains(ControllerCreateOrder) &&
            c.Conclusion.Statement.Contains(ServiceCreateOrder) &&
            c.Conclusion.Statement.Contains(RepositoryInsert) &&
            c.Conclusion.Statement.Contains("dbo.Orders") &&
            c.Conclusion.Status == ConclusionStatus.Confirmed);
    }

    [Fact]
    public async Task GoldenFlow_MermaidArtifact_RepresentsTheSameFlow()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateFlow(understanding);

        var artifact = result.Document.Sections.Single(s => s.Id == "process-flow").Artifacts.Single();
        Assert.Contains("flowchart TD", artifact.Content);
        Assert.Contains("Orders", artifact.Content);

        var controllerIndex = artifact.Content.IndexOf("CreateOrder", StringComparison.Ordinal);
        var ordersIndex = artifact.Content.LastIndexOf("Orders", StringComparison.Ordinal);
        Assert.True(controllerIndex < ordersIndex);
    }

    [Fact]
    public async Task GoldenFlow_DataEffects_ShowsWriteToOrders()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateFlow(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "data-effects");
        Assert.Contains(section.Claims, c => c.Conclusion.Statement.Contains("Writes") && c.Conclusion.Statement.Contains("dbo.Orders"));
    }

    [Theory]
    [InlineData("OrderSystem.PaymentService")]
    [InlineData("OrderSystem.PaymentRepository")]
    [InlineData("dbo.Payments")]
    [InlineData("OrderSystem.InventoryService")]
    [InlineData("OrderSystem.EmailService")]
    [InlineData("OrderSystem.PaymentGateway")]
    [InlineData("ExternalErpSystem")]
    public async Task FabricatedEntity_NeverAppearsAsConfirmed_InTheBusinessFlowDocument(string fabricatedId)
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
        var result = GenerateFlow(understanding);

        Assert.DoesNotContain(result.Document.Sections.SelectMany(s => s.Claims),
            c => c.Conclusion.Statement.Contains(fabricatedId) && c.Conclusion.Status == ConclusionStatus.Confirmed);
        Assert.DoesNotContain(graph.Nodes, n => n.Id == fabricatedId);
    }

    [Fact]
    public async Task KnowledgeGraph_SystemUnderstanding_AndBusinessProcessResult_AreNeverMutated_ByFlowGeneration()
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        var understanding = await BuildUnderstandingAsync(graph);
        var processCountBefore = understanding.BusinessProcesses.Processes.Count;

        GenerateFlow(understanding);
        GenerateFlow(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(processCountBefore, understanding.BusinessProcesses.Processes.Count);
    }

    [Fact]
    public async Task RepeatedGeneration_ProducesIdenticalSerializedOutput()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());

        var result1 = GenerateFlow(understanding);
        var result2 = GenerateFlow(understanding);

        Assert.Equal(DocumentSerializer.ToJson(result1.Document), DocumentSerializer.ToJson(result2.Document));
    }

    [Fact]
    public async Task TextAndJsonFormats_BothRenderTheGoldenFlow()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateFlow(understanding);

        var text = DocumentFormatter.Format(result.Document);
        var json = DocumentSerializer.ToJson(result.Document);

        Assert.Contains("Create Order", text);
        Assert.Contains("flowchart TD", text);
        Assert.Contains("\"BusinessFlow\"", json);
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
