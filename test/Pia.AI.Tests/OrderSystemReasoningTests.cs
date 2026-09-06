using Pia.AI.Context;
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

/// <summary>
/// The Phase 6-3 golden fixture (spec §24-§30): runs the real pipeline against
/// samples/OrderSystem and verifies Confirmed/Inferred/Unknown handling, the hallucination guard,
/// dynamic-SQL and unresolved-relationship safety, and Knowledge Graph immutability.
/// </summary>
public class OrderSystemReasoningTests
{
    private static readonly string SampleRoot = FindSampleRoot();

    private const string ControllerCreateOrder = "OrderSystem.OrderController.CreateOrder(int, string)";
    private const string ServiceCreateOrder = "OrderSystem.OrderService.CreateOrder(int, string)";
    private const string RepositoryInsert = "OrderSystem.OrderRepository.Insert(int, string)";
    private const string DynamicReportMethod = "OrderSystem.OrderRepository.BuildDynamicReport(string)";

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
    public async Task ConfirmedChain_WithCorrectEvidence_BecomesConfirmedHigh()
    {
        var graph = BuildKnowledgeGraph();
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode(ControllerCreateOrder));

        var executesSql = context.Edges.Single(e => e.SourceId == RepositoryInsert && e.Kind == KnowledgeEdgeKind.ExecutesSql);
        var sqlStatementId = executesSql.TargetId!;

        var mockJson = $$"""
            { "answer": "Yes, it eventually writes to dbo.Orders.", "conclusions": [
              { "statement": "OrderService.CreateOrder eventually writes to dbo.Orders.",
                "status": "Confirmed", "confidence": "High",
                "reasoning": "Traced via the call and SQL execution chain.",
                "evidence": [
                  { "edgeSourceId": "{{ControllerCreateOrder}}", "edgeTargetId": "{{ServiceCreateOrder}}", "edgeKind": "Calls" },
                  { "edgeSourceId": "{{ServiceCreateOrder}}", "edgeTargetId": "{{RepositoryInsert}}", "edgeKind": "Calls" },
                  { "edgeSourceId": "{{RepositoryInsert}}", "edgeTargetId": "{{sqlStatementId}}", "edgeKind": "ExecutesSql" },
                  { "edgeSourceId": "{{sqlStatementId}}", "edgeTargetId": "dbo.Orders", "edgeKind": "Writes" }
                ] }
            ]}
            """;

        var engine = new AIReasoningEngine(new MockAIProvider(_ => mockJson));
        var result = await engine.ReasonAsync(new ReasoningRequest("Does OrderService.CreateOrder write to dbo.Orders?", context));

        var conclusion = Assert.Single(result.Conclusions);
        Assert.Equal(ConclusionStatus.Confirmed, conclusion.Status);
        Assert.Equal(Confidence.High, conclusion.Confidence);
        Assert.Equal(ValidationStatus.Validated, conclusion.ValidationStatus);
        Assert.Equal(4, conclusion.Evidence.Count);
    }

    [Fact]
    public async Task LayeredArchitecture_IsInferred_NeverPromotedToConfirmed()
    {
        var graph = BuildKnowledgeGraph();
        // Ask from the class, not the method, so the type-level DEPENDS_ON chain is in scope.
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("OrderSystem.OrderController"));

        // Note: OrderService depends on the *interface* IOrderRepository, not the concrete
        // OrderRepository class (Phase 4 correctly never fabricates a direct class-to-class edge
        // that isn't what the constructor parameter's type actually is) — so the inferred
        // statement below only cites what is genuinely reachable from OrderController.
        var mockJson = """
            { "answer": "The system appears layered.", "conclusions": [
              { "statement": "The application appears to separate HTTP/controller handling from business/service logic and persistence.",
                "status": "Inferred", "confidence": "Medium",
                "reasoning": "OrderController depends on OrderService, which depends on IOrderRepository.",
                "evidence": [
                  { "edgeSourceId": "OrderSystem.OrderController", "edgeTargetId": "OrderSystem.OrderService", "edgeKind": "DependsOn" },
                  { "edgeSourceId": "OrderSystem.OrderService", "edgeTargetId": "OrderSystem.IOrderRepository", "edgeKind": "DependsOn" }
                ] }
            ]}
            """;

        var engine = new AIReasoningEngine(new MockAIProvider(_ => mockJson));
        var result = await engine.ReasonAsync(new ReasoningRequest("How is this system structured?", context));

        var conclusion = Assert.Single(result.Conclusions);
        Assert.Equal(ConclusionStatus.Inferred, conclusion.Status);
        Assert.NotEqual(ConclusionStatus.Confirmed, conclusion.Status);
        Assert.Equal(ValidationStatus.Validated, conclusion.ValidationStatus);
    }

    [Fact]
    public async Task PaymentAuthorizationQuestion_ResultsInUnknown_NoFabricatedPaymentService()
    {
        var graph = BuildKnowledgeGraph();
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode(ControllerCreateOrder));

        const string mockJson = """
            { "answer": "The available analysis does not provide enough evidence to determine whether payment authorization occurs.",
              "conclusions": [
                { "statement": "Order creation requires payment authorization.", "status": "Unknown", "confidence": "Unknown", "evidence": [] }
              ]}
            """;

        var engine = new AIReasoningEngine(new MockAIProvider(_ => mockJson));
        var result = await engine.ReasonAsync(new ReasoningRequest("Does creating an order require payment authorization?", context));

        Assert.Equal(ConclusionStatus.Unknown, result.Conclusions.Single().Status);
        Assert.Equal(Confidence.Unknown, result.Conclusions.Single().Confidence);
        Assert.DoesNotContain(result.Conclusions, c => c.Statement.Contains("PaymentService"));
        Assert.DoesNotContain(context.Nodes, n => n.Name.Contains("PaymentService"));
    }

    [Fact]
    public async Task HallucinatedPaymentService_IsNotAcceptedAsConfirmed_WarningIsPresent()
    {
        var graph = BuildKnowledgeGraph();
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode(ControllerCreateOrder));

        const string mockJson = """
            { "answer": "It authorizes payment.", "conclusions": [
              { "statement": "The order creation process calls PaymentService.Authorize().",
                "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "OrderSystem.PaymentService.Authorize()" } ] }
            ]}
            """;

        var engine = new AIReasoningEngine(new MockAIProvider(_ => mockJson));
        var result = await engine.ReasonAsync(new ReasoningRequest("Does order creation authorize payment?", context));

        var conclusion = Assert.Single(result.Conclusions);
        Assert.NotEqual(ConclusionStatus.Confirmed, conclusion.Status);
        Assert.Equal(ConclusionStatus.Unknown, conclusion.Status);
        Assert.Equal(ValidationStatus.Rejected, conclusion.ValidationStatus);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task DynamicSqlHallucination_IsNotAcceptedAsConfirmed()
    {
        var graph = BuildKnowledgeGraph();
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode(DynamicReportMethod));

        // The dynamic SQL statement has no real Writes/Reads edge to dbo.Orders — Phase 3/5 left
        // it unresolved. AI hallucinates one anyway.
        var executesSql = context.Edges.Single(e => e.SourceId == DynamicReportMethod && e.Kind == KnowledgeEdgeKind.ExecutesSql);

        var mockJson = $$"""
            { "answer": "It writes to dbo.Orders.", "conclusions": [
              { "statement": "The dynamic SQL writes to dbo.Orders.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "{{executesSql.TargetId}}", "edgeTargetId": "dbo.Orders", "edgeKind": "Writes" } ] }
            ]}
            """;

        var engine = new AIReasoningEngine(new MockAIProvider(_ => mockJson));
        var result = await engine.ReasonAsync(new ReasoningRequest("What does the dynamic SQL write to?", context));

        var conclusion = Assert.Single(result.Conclusions);
        Assert.NotEqual(ConclusionStatus.Confirmed, conclusion.Status);
        Assert.Equal(ValidationStatus.Rejected, conclusion.ValidationStatus);
    }

    [Fact]
    public async Task UnresolvedSqlCommandTarget_CannotBeClaimedAsResolved()
    {
        var graph = BuildKnowledgeGraph();
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode(RepositoryInsert));

        // The real edge: RepositoryInsert -Calls-> null (Unresolved), from `new SqlCommand()`.
        var mockJson = $$"""
            { "answer": "It calls OrderRepository.", "conclusions": [
              { "statement": "The SqlCommand constructor call resolves to OrderRepository.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "{{RepositoryInsert}}", "edgeTargetId": null, "edgeKind": "Calls" } ] }
            ]}
            """;

        var engine = new AIReasoningEngine(new MockAIProvider(_ => mockJson));
        var result = await engine.ReasonAsync(new ReasoningRequest("What does the SqlCommand constructor call resolve to?", context));

        var conclusion = Assert.Single(result.Conclusions);
        Assert.NotEqual(ConclusionStatus.Confirmed, conclusion.Status);
        Assert.Equal(ValidationStatus.Downgraded, conclusion.ValidationStatus);

        // The Knowledge Graph itself must remain untouched by reasoning.
        Assert.Contains(graph.Edges, e => e.SourceId == RepositoryInsert && e.TargetId == null && e.ResolutionStatus == ResolutionStatus.Unresolved);
    }

    [Fact]
    public async Task ReasoningNeverMutatesTheKnowledgeGraph()
    {
        var graph = BuildKnowledgeGraph();
        var originalNodeCount = graph.Nodes.Count;
        var originalEdgeCount = graph.Edges.Count;
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode(ControllerCreateOrder));

        const string mockJson = """
            { "answer": "x", "conclusions": [
              { "statement": "A calls PaymentService.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "PaymentService" } ] }
            ]}
            """;

        var engine = new AIReasoningEngine(new MockAIProvider(_ => mockJson));
        await engine.ReasonAsync(new ReasoningRequest("Q", context));

        Assert.Equal(originalNodeCount, graph.Nodes.Count);
        Assert.Equal(originalEdgeCount, graph.Edges.Count);
        Assert.DoesNotContain(graph.Nodes, n => n.Id == "PaymentService");
    }

    [Fact]
    public void ReasoningResult_SerializesDeterministically_AndCarriesNoSecrets()
    {
        var graph = BuildKnowledgeGraph();
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode(ControllerCreateOrder));
        var result = AIReasoningEngine.BuildResult("""{ "answer": "x", "conclusions": [] }""", context);

        var json1 = ReasoningResultSerializer.ToJson(result);
        var json2 = ReasoningResultSerializer.ToJson(result);

        Assert.Equal(json1, json2);
        Assert.DoesNotContain("ApiKey", json1);
        Assert.DoesNotContain("apiKey", json1, StringComparison.OrdinalIgnoreCase);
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
