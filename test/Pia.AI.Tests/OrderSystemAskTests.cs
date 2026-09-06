using Pia.AI.Ask;
using Pia.AI.Explanation;
using Pia.AI.Providers;
using Pia.AI.Reasoning;
using Pia.Analyzers.CSharp;
using Pia.Analysis.Knowledge;
using Pia.Core.Configuration;
using Pia.Core.Models;
using Pia.Scanner;
using Xunit;
using SqlAnalyzer = Pia.Analyzers.Sql.SqlAnalyzer;

namespace Pia.AI.Tests;

/// <summary>The Phase 6-5 golden fixture (spec §38-§45): `pia ask`'s full pipeline against samples/OrderSystem.</summary>
public class OrderSystemAskTests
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

    [Fact]
    public async Task OrderCreationFlowQuestion_ContainsTheCompleteChain()
    {
        var graph = BuildKnowledgeGraph();

        // "訂單建立流程是什麼？" has no Latin identifier — the AI-assisted discovery step is
        // exercised here, suggesting the real entry point from the (bounded) candidate label list.
        var mock = new MockAIProvider(request =>
            request.Messages[0].Content.Contains("helping identify")
                ? """{ "entities": ["OrderController"] }"""
                : BuildConfirmedChainJson(graph));

        var service = new SoftwareAskService(mock);
        var result = await service.AskAsync(graph, "訂單建立流程是什麼？");

        Assert.Equal(TargetResolutionKind.Resolved, result.ResolutionStatus);
        Assert.Contains(result.ExecutionPaths, p => p.NodeIds.Contains(ControllerCreateOrder) && p.NodeIds.Contains("dbo.Orders"));
        Assert.Single(result.Confirmed);
        Assert.Equal(ValidationStatus.Validated, result.ValidationStatus);
    }

    [Fact]
    public async Task DatabaseImpactQuestion_IdentifiesActualWriter_NoFabrication()
    {
        var graph = BuildKnowledgeGraph();
        var mock = new MockAIProvider(_ => """
            { "answer": "OrderRepository.Insert writes to it.", "conclusions": [
              { "statement": "OrderRepository.Insert writes to dbo.Orders.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "OrderSystem.OrderRepository.Insert(int, string)", "edgeTargetId": "OrderRepository.cs#0", "edgeKind": "ExecutesSql" } ] }
            ]}
            """);

        var service = new SoftwareAskService(mock);
        var result = await service.AskAsync(graph, "哪些程式會修改 dbo.Orders？");

        Assert.Equal(TargetResolutionKind.Resolved, result.ResolutionStatus);
        Assert.Single(result.Confirmed);
        Assert.Contains(result.DatabaseAccess, d => d.Table == "dbo.Orders" && d.AccessKind == TableAccessKind.Write);
        Assert.DoesNotContain(result.Confirmed, c => c.Statement.Contains("PaymentService"));
    }

    [Fact]
    public async Task SystemOverviewQuestion_DoesNotDumpFullGraph_AndDoesNotInventADomain()
    {
        var graph = BuildKnowledgeGraph();
        const string mockJson = """
            { "answer": "The analyzed project appears to implement order-related application functionality.",
              "conclusions": [
                { "statement": "The analyzed project appears to implement order-related application functionality.",
                  "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "nodeId": "dbo.Orders" }, { "nodeId": "OrderSystem.OrderService" } ] }
              ]}
            """;
        var mock = new MockAIProvider(_ => mockJson);

        var service = new SoftwareAskService(mock);
        var result = await service.AskAsync(graph, "這個系統是做什麼的？");

        Assert.Equal(TargetResolutionKind.Resolved, result.ResolutionStatus);
        Assert.Empty(result.Confirmed);
        Assert.Single(result.Inferred);
        Assert.NotEqual(ConclusionStatus.Confirmed, result.Inferred[0].Status);
    }

    [Fact]
    public async Task PaymentAuthorizationQuestion_IsUnknown_NoPaymentComponentsInvented()
    {
        var graph = BuildKnowledgeGraph();
        const string mockJson = """
            { "answer": "There is insufficient evidence to determine whether payment authorization occurs.",
              "conclusions": [
                { "statement": "The system has a payment authorization process before order creation.", "status": "Unknown", "confidence": "Unknown", "evidence": [] }
              ]}
            """;
        var mock = new MockAIProvider(_ => mockJson);

        var service = new SoftwareAskService(mock);
        var result = await service.AskAsync(graph, "這個系統有沒有付款授權流程？");

        Assert.Single(result.Unknown);
        Assert.DoesNotContain(result.Targets, t => t.Label.Contains("Payment"));
        Assert.DoesNotContain(result.Confirmed, c => c.Statement.Contains("Payment"));
    }

    [Fact]
    public async Task HallucinatedPaymentServiceCall_IsRejected()
    {
        var graph = BuildKnowledgeGraph();
        const string mockJson = """
            { "answer": "It calls PaymentService.", "conclusions": [
              { "statement": "OrderController calls PaymentService.Authorize().", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "OrderSystem.PaymentService.Authorize()" } ] }
            ]}
            """;
        var mock = new MockAIProvider(_ => mockJson);

        var service = new SoftwareAskService(mock);
        var result = await service.AskAsync(graph, "OrderController 負責什麼？");

        Assert.Empty(result.Confirmed);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task DynamicSqlQuestion_NeverFabricatesATable()
    {
        var graph = BuildKnowledgeGraph();
        const string dynamicReportMethod = "OrderSystem.OrderRepository.BuildDynamicReport(string)";

        var context = Context.KnowledgeGraphContextBuilder.Build(graph, Context.ContextRequest.ForNode(dynamicReportMethod));
        var executesSql = context.Edges.Single(e => e.SourceId == dynamicReportMethod && e.Kind == KnowledgeEdgeKind.ExecutesSql);

        var mockJson = $$"""
            { "answer": "It updates dbo.Orders.", "conclusions": [
              { "statement": "The dynamic SQL updates dbo.Orders.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "{{executesSql.TargetId}}", "edgeTargetId": "dbo.Orders", "edgeKind": "Writes" } ] }
            ]}
            """;
        var mock = new MockAIProvider(_ => mockJson);

        var service = new SoftwareAskService(mock);
        var result = await service.AskAsync(graph, "BuildDynamicReport 負責什麼？");

        Assert.Empty(result.Confirmed);
        Assert.DoesNotContain(result.DatabaseAccess, d => d.Table == "dbo.Orders");
    }

    [Fact]
    public async Task UnresolvedSqlCommandCall_RemainsUnresolved()
    {
        var graph = BuildKnowledgeGraph();
        var mockJson = $$"""
            { "answer": "It calls OrderRepository.", "conclusions": [
              { "statement": "The SqlCommand constructor call resolves to OrderRepository.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "{{RepositoryInsert}}", "edgeTargetId": null, "edgeKind": "Calls" } ] }
            ]}
            """;
        var mock = new MockAIProvider(_ => mockJson);

        var service = new SoftwareAskService(mock);
        var result = await service.AskAsync(graph, "OrderRepository.Insert 負責什麼？");

        Assert.Empty(result.Confirmed);
        Assert.Contains(graph.Edges, e => e.SourceId == RepositoryInsert && e.TargetId == null && e.ResolutionStatus == ResolutionStatus.Unresolved);
    }

    [Fact]
    public async Task KnowledgeGraph_IsNeverMutated_ByAsk()
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        const string mockJson = """
            { "answer": "x", "conclusions": [
              { "statement": "OrderController calls PaymentService.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "PaymentService" } ] }
            ]}
            """;
        var mock = new MockAIProvider(_ => mockJson);

        var service = new SoftwareAskService(mock);
        await service.AskAsync(graph, "OrderController 負責什麼？");
        await service.AskAsync(graph, "這個系統是做什麼的？");

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.DoesNotContain(graph.Nodes, n => n.Id == "PaymentService");
    }

    [Fact]
    public async Task SystemOverviewContext_IsBounded_NotTheFullGraph()
    {
        var graph = BuildKnowledgeGraph();

        var context = Ask.SystemOverviewContextBuilder.Build(graph, maxNodes: 10, maxEdges: 10);

        Assert.True(context.Nodes.Count <= 10);
        Assert.True(context.Edges.Count <= 10);
        Assert.True(context.Nodes.Count < graph.Nodes.Count);
    }

    [Fact]
    public async Task TextAndJsonFormats_BothRenderTheAnswer()
    {
        var graph = BuildKnowledgeGraph();
        var mock = new MockAIProvider(request =>
            request.Messages[0].Content.Contains("helping identify")
                ? """{ "entities": ["OrderController"] }"""
                : BuildConfirmedChainJson(graph));

        var service = new SoftwareAskService(mock);
        var result = await service.AskAsync(graph, "訂單建立流程是什麼？");

        var text = AskFormatter.Format(result);
        var json = AskResultSerializer.ToJson(result);

        Assert.Contains("dbo.Orders", text);
        Assert.Contains("Confirmed Findings", text);
        Assert.Contains("dbo.Orders", json);
        Assert.Contains("\"Confirmed\"", json);
    }

    private static string BuildConfirmedChainJson(KnowledgeGraph graph)
    {
        var context = Context.KnowledgeGraphContextBuilder.Build(graph, Context.ContextRequest.ForNode(ControllerCreateOrder));
        var sqlStatementId = context.Edges.Single(e => e.SourceId == RepositoryInsert && e.Kind == KnowledgeEdgeKind.ExecutesSql).TargetId!;

        return $$"""
            { "answer": "OrderController.CreateOrder eventually writes to dbo.Orders.", "conclusions": [
              { "statement": "OrderController.CreateOrder eventually writes to dbo.Orders.", "status": "Confirmed", "confidence": "High",
                "evidence": [
                  { "edgeSourceId": "{{ControllerCreateOrder}}", "edgeTargetId": "{{ServiceCreateOrder}}", "edgeKind": "Calls" },
                  { "edgeSourceId": "{{ServiceCreateOrder}}", "edgeTargetId": "{{RepositoryInsert}}", "edgeKind": "Calls" },
                  { "edgeSourceId": "{{RepositoryInsert}}", "edgeTargetId": "{{sqlStatementId}}", "edgeKind": "ExecutesSql" },
                  { "edgeSourceId": "{{sqlStatementId}}", "edgeTargetId": "dbo.Orders", "edgeKind": "Writes" }
                ] }
            ]}
            """;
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
