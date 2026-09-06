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

/// <summary>The Phase 6-4 golden fixture (spec §26-§33): `pia explain`'s full pipeline against samples/OrderSystem.</summary>
public class OrderSystemExplanationTests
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
    public async Task TargetResolves_ToTheExpectedMethodNode()
    {
        var graph = BuildKnowledgeGraph();
        var service = new SoftwareExplanationService(new AIReasoningEngine(new MockAIProvider(_ => """{ "answer": "x", "conclusions": [] }""")));

        var result = await service.ExplainAsync(graph, ControllerCreateOrder);

        Assert.Equal(TargetResolutionKind.Resolved, result.ResolutionStatus);
        Assert.Equal(ControllerCreateOrder, result.TargetNodeId);
        Assert.Equal(KnowledgeNodeKind.Method, result.TargetKind);
    }

    [Fact]
    public async Task ConfirmedChain_IsPreserved_HighConfidence_Validated()
    {
        var graph = BuildKnowledgeGraph();

        // Discover the real SQL statement id first (never fabricated in the mock response).
        var context = Pia.AI.Context.KnowledgeGraphContextBuilder.Build(graph, Pia.AI.Context.ContextRequest.ForNode(ControllerCreateOrder));
        var sqlStatementId = context.Edges.Single(e => e.SourceId == RepositoryInsert && e.Kind == KnowledgeEdgeKind.ExecutesSql).TargetId!;

        var mockJson = $$"""
            { "answer": "OrderService.CreateOrder eventually writes to dbo.Orders.", "conclusions": [
              { "statement": "OrderService.CreateOrder eventually writes to dbo.Orders.", "status": "Confirmed", "confidence": "High",
                "evidence": [
                  { "edgeSourceId": "{{ControllerCreateOrder}}", "edgeTargetId": "{{ServiceCreateOrder}}", "edgeKind": "Calls" },
                  { "edgeSourceId": "{{ServiceCreateOrder}}", "edgeTargetId": "{{RepositoryInsert}}", "edgeKind": "Calls" },
                  { "edgeSourceId": "{{RepositoryInsert}}", "edgeTargetId": "{{sqlStatementId}}", "edgeKind": "ExecutesSql" },
                  { "edgeSourceId": "{{sqlStatementId}}", "edgeTargetId": "dbo.Orders", "edgeKind": "Writes" }
                ] }
            ]}
            """;

        var service = new SoftwareExplanationService(new AIReasoningEngine(new MockAIProvider(_ => mockJson)));
        var result = await service.ExplainAsync(graph, ControllerCreateOrder);

        var conclusion = Assert.Single(result.Confirmed);
        Assert.Equal(Confidence.High, conclusion.Confidence);
        Assert.Equal(ValidationStatus.Validated, conclusion.ValidationStatus);
        Assert.Equal(ValidationStatus.Validated, result.ValidationStatus);
        Assert.Contains("dbo.Orders", result.DatabaseAccess.Select(d => d.Table));
        Assert.Contains(result.ExecutionPaths, p => p.NodeIds.Contains("dbo.Orders"));
    }

    [Fact]
    public async Task InferredArchitecture_IsInferred_NeverConfirmed()
    {
        var graph = BuildKnowledgeGraph();
        const string mockJson = """
            { "answer": "Layered.", "conclusions": [
              { "statement": "The application appears to separate controller, service, and persistence responsibilities.",
                "status": "Inferred", "confidence": "Medium",
                "evidence": [
                  { "edgeSourceId": "OrderSystem.OrderController", "edgeTargetId": "OrderSystem.OrderService", "edgeKind": "DependsOn" },
                  { "edgeSourceId": "OrderSystem.OrderService", "edgeTargetId": "OrderSystem.IOrderRepository", "edgeKind": "DependsOn" }
                ] }
            ]}
            """;

        var service = new SoftwareExplanationService(new AIReasoningEngine(new MockAIProvider(_ => mockJson)));
        var result = await service.ExplainAsync(graph, "OrderSystem.OrderController");

        var conclusion = Assert.Single(result.Inferred);
        Assert.Equal(Confidence.Medium, conclusion.Confidence);
        Assert.Empty(result.Confirmed);
    }

    [Fact]
    public async Task PaymentAuthorizationQuestion_IsUnknown_NoPaymentServiceFabricated()
    {
        var graph = BuildKnowledgeGraph();
        const string mockJson = """
            { "answer": "There is insufficient evidence to determine whether payment authorization is required.",
              "conclusions": [
                { "statement": "Payment authorization is required before order creation.", "status": "Unknown", "confidence": "Unknown", "evidence": [] }
              ]}
            """;

        var service = new SoftwareExplanationService(new AIReasoningEngine(new MockAIProvider(_ => mockJson)));
        var result = await service.ExplainAsync(graph, ControllerCreateOrder);

        var conclusion = Assert.Single(result.Unknown);
        Assert.Equal(Confidence.Unknown, conclusion.Confidence);
        Assert.DoesNotContain(result.Dependencies, d => d.Contains("PaymentService"));
        Assert.DoesNotContain(result.Confirmed, c => c.Statement.Contains("PaymentService"));
    }

    [Fact]
    public async Task HallucinatedCallToPaymentService_IsRejected_WarningPresent()
    {
        var graph = BuildKnowledgeGraph();
        const string mockJson = """
            { "answer": "It authorizes payment via PaymentService.", "conclusions": [
              { "statement": "OrderController calls PaymentService.Authorize().", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "OrderSystem.PaymentService.Authorize()" } ] }
            ]}
            """;

        var service = new SoftwareExplanationService(new AIReasoningEngine(new MockAIProvider(_ => mockJson)));
        var result = await service.ExplainAsync(graph, ControllerCreateOrder);

        Assert.Empty(result.Confirmed);
        Assert.Single(result.Unknown);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task DynamicSqlClaim_IsNotConfirmed_NoFabricatedTableEdge()
    {
        var graph = BuildKnowledgeGraph();
        const string dynamicReportMethod = "OrderSystem.OrderRepository.BuildDynamicReport(string)";

        var context = Pia.AI.Context.KnowledgeGraphContextBuilder.Build(graph, Pia.AI.Context.ContextRequest.ForNode(dynamicReportMethod));
        var executesSql = context.Edges.Single(e => e.SourceId == dynamicReportMethod && e.Kind == KnowledgeEdgeKind.ExecutesSql);

        var mockJson = $$"""
            { "answer": "It updates dbo.Orders.", "conclusions": [
              { "statement": "The dynamic SQL updates dbo.Orders.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "{{executesSql.TargetId}}", "edgeTargetId": "dbo.Orders", "edgeKind": "Writes" } ] }
            ]}
            """;

        var service = new SoftwareExplanationService(new AIReasoningEngine(new MockAIProvider(_ => mockJson)));
        var result = await service.ExplainAsync(graph, dynamicReportMethod);

        Assert.Empty(result.Confirmed);
        Assert.DoesNotContain(result.DatabaseAccess, d => d.Table == "dbo.Orders");
    }

    [Fact]
    public async Task UnresolvedSqlCommandCall_RemainsUnresolved_NoGuessedTarget()
    {
        var graph = BuildKnowledgeGraph();
        var mockJson = $$"""
            { "answer": "It calls OrderRepository.", "conclusions": [
              { "statement": "The SqlCommand constructor call resolves to OrderRepository.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "{{RepositoryInsert}}", "edgeTargetId": null, "edgeKind": "Calls" } ] }
            ]}
            """;

        var service = new SoftwareExplanationService(new AIReasoningEngine(new MockAIProvider(_ => mockJson)));
        var result = await service.ExplainAsync(graph, RepositoryInsert);

        Assert.Empty(result.Confirmed);
        Assert.Contains(graph.Edges, e => e.SourceId == RepositoryInsert && e.TargetId == null && e.ResolutionStatus == ResolutionStatus.Unresolved);
    }

    [Fact]
    public async Task KnowledgeGraph_IsNeverMutated_ByExplanation()
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        const string mockJson = """
            { "answer": "x", "conclusions": [
              { "statement": "A calls PaymentService.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "PaymentService" } ] }
            ]}
            """;

        var service = new SoftwareExplanationService(new AIReasoningEngine(new MockAIProvider(_ => mockJson)));
        await service.ExplainAsync(graph, ControllerCreateOrder);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.DoesNotContain(graph.Nodes, n => n.Id == "PaymentService");
    }

    [Fact]
    public async Task TextAndJsonFormats_BothRenderTheConfirmedChain()
    {
        var graph = BuildKnowledgeGraph();
        var context = Pia.AI.Context.KnowledgeGraphContextBuilder.Build(graph, Pia.AI.Context.ContextRequest.ForNode(ControllerCreateOrder));
        var sqlStatementId = context.Edges.Single(e => e.SourceId == RepositoryInsert && e.Kind == KnowledgeEdgeKind.ExecutesSql).TargetId!;

        var mockJson = $$"""
            { "answer": "Writes to dbo.Orders.", "conclusions": [
              { "statement": "OrderService.CreateOrder eventually writes to dbo.Orders.", "status": "Confirmed", "confidence": "High",
                "evidence": [
                  { "edgeSourceId": "{{ServiceCreateOrder}}", "edgeTargetId": "{{RepositoryInsert}}", "edgeKind": "Calls" },
                  { "edgeSourceId": "{{RepositoryInsert}}", "edgeTargetId": "{{sqlStatementId}}", "edgeKind": "ExecutesSql" },
                  { "edgeSourceId": "{{sqlStatementId}}", "edgeTargetId": "dbo.Orders", "edgeKind": "Writes" }
                ] }
            ]}
            """;

        var service = new SoftwareExplanationService(new AIReasoningEngine(new MockAIProvider(_ => mockJson)));
        var result = await service.ExplainAsync(graph, ControllerCreateOrder);

        var text = ExplanationFormatter.Format(result);
        var json = ExplanationResultSerializer.ToJson(result);

        Assert.Contains("dbo.Orders", text);
        Assert.Contains("Confirmed Findings", text);
        Assert.Contains("dbo.Orders", json);
        Assert.Contains("\"Confirmed\"", json);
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
