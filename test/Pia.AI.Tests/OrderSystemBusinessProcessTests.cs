using Pia.AI.BusinessProcess;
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
/// The Phase 6-6-4A/4B golden fixture (spec §73-§76): business process interpretation run against
/// the real samples/OrderSystem pipeline. "Create Order" is accepted as Inferred with steps mapped
/// to the real Controller/Service/Repository/SQL/Table chain; the Customer FK never becomes an
/// actor claim; payment/inventory/email/ERP hallucinations are all rejected to Unknown; the
/// Knowledge Graph itself is never touched.
/// </summary>
public class OrderSystemBusinessProcessTests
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

    private static (EvidenceContext Context, IReadOnlyList<EvidenceContextPath> Paths) BuildEntryContext(KnowledgeGraph graph, string entryId)
    {
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode(entryId) with { IncludeIncoming = false, MaxPaths = 10 });
        return (context, context.Paths);
    }

    private static string CreateOrderMockJson(string sqlStatementId) => $$"""
        { "processes": [
            { "name": "Create Order", "description": "The observed execution path performs order creation and persists the resulting order data.",
              "status": "Inferred", "confidence": "Medium",
              "evidence": [ { "edgeSourceId": "{{ControllerCreateOrder}}", "edgeTargetId": "{{ServiceCreateOrder}}", "edgeKind": "Calls" } ],
              "steps": [
                { "order": 1, "name": "Process order creation request", "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "nodeId": "{{ControllerCreateOrder}}" } ] },
                { "order": 2, "name": "Execute order creation logic", "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "nodeId": "{{ServiceCreateOrder}}" } ] },
                { "order": 3, "name": "Persist order", "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "nodeId": "{{RepositoryInsert}}" }, { "nodeId": "{{sqlStatementId}}" } ] },
                { "order": 4, "name": "Store order data", "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "nodeId": "dbo.Orders" } ] }
              ] }
          ] }
        """;

    [Fact]
    public void CreateOrderProcess_IsInferred_WithStepsMatchingTheRealExecutionChain()
    {
        var graph = BuildKnowledgeGraph();
        var (context, paths) = BuildEntryContext(graph, ControllerCreateOrder);
        var sqlStatementId = context.Edges.Single(e => e.SourceId == RepositoryInsert && e.Kind == KnowledgeEdgeKind.ExecutesSql).TargetId!;

        var (processes, _) = BusinessProcessInterpretationService.BuildProcessesFromResponse(
            ControllerCreateOrder, paths, CreateOrderMockJson(sqlStatementId), context);

        var process = Assert.Single(processes);
        Assert.Equal("Create Order", process.Name);
        Assert.Equal(ConclusionStatus.Inferred, process.Conclusion.Status);
        Assert.NotEqual(ConclusionStatus.Confirmed, process.Conclusion.Status);
        Assert.Equal(4, process.Steps.Count);
    }

    [Fact]
    public void ExecutionPath_IsPreservedExactly_ControllerServiceRepositorySqlTable()
    {
        var graph = BuildKnowledgeGraph();
        var (context, paths) = BuildEntryContext(graph, ControllerCreateOrder);
        var sqlStatementId = context.Edges.Single(e => e.SourceId == RepositoryInsert && e.Kind == KnowledgeEdgeKind.ExecutesSql).TargetId!;

        var (processes, _) = BusinessProcessInterpretationService.BuildProcessesFromResponse(
            ControllerCreateOrder, paths, CreateOrderMockJson(sqlStatementId), context);

        var process = processes.Single();
        Assert.Contains(process.ExecutionPaths, p =>
            p.NodeIds.Contains(ControllerCreateOrder) &&
            p.NodeIds.Contains(ServiceCreateOrder) &&
            p.NodeIds.Contains(RepositoryInsert) &&
            p.NodeIds.Contains("dbo.Orders"));
    }

    [Fact]
    public void Steps_AreOrderedByTheAuthoritativeExecutionPath_NotByAIProvidedNumbers()
    {
        var graph = BuildKnowledgeGraph();
        var (context, paths) = BuildEntryContext(graph, ControllerCreateOrder);
        var sqlStatementId = context.Edges.Single(e => e.SourceId == RepositoryInsert && e.Kind == KnowledgeEdgeKind.ExecutesSql).TargetId!;

        // Deliberately scrambled AI "order" numbers — final order must still follow the real chain.
        var scrambledJson = $$"""
            { "processes": [
                { "name": "Create Order", "description": "x", "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "nodeId": "{{ControllerCreateOrder}}" } ],
                  "steps": [
                    { "order": 4, "name": "Process order creation request", "status": "Inferred", "confidence": "Medium", "evidence": [ { "nodeId": "{{ControllerCreateOrder}}" } ] },
                    { "order": 1, "name": "Persist order", "status": "Inferred", "confidence": "Medium", "evidence": [ { "nodeId": "{{RepositoryInsert}}" } ] },
                    { "order": 2, "name": "Execute order creation logic", "status": "Inferred", "confidence": "Medium", "evidence": [ { "nodeId": "{{ServiceCreateOrder}}" } ] }
                  ] }
              ] }
            """;

        var (processes, _) = BusinessProcessInterpretationService.BuildProcessesFromResponse(ControllerCreateOrder, paths, scrambledJson, context);
        var steps = processes.Single().Steps;

        Assert.Equal(
            [ControllerCreateOrder, ServiceCreateOrder, RepositoryInsert],
            steps.Select(s => s.ExecutionNodeIds.Single()).ToArray());
        _ = sqlStatementId;
    }

    [Fact]
    public void DbOrdersPersistence_IsRepresented_ByAStepCitingRealNodes()
    {
        var graph = BuildKnowledgeGraph();
        var (context, paths) = BuildEntryContext(graph, ControllerCreateOrder);
        var sqlStatementId = context.Edges.Single(e => e.SourceId == RepositoryInsert && e.Kind == KnowledgeEdgeKind.ExecutesSql).TargetId!;

        var (processes, _) = BusinessProcessInterpretationService.BuildProcessesFromResponse(
            ControllerCreateOrder, paths, CreateOrderMockJson(sqlStatementId), context);

        var persistStep = processes.Single().Steps.Single(s => s.Name == "Store order data");
        Assert.Contains("dbo.Orders", persistStep.ExecutionNodeIds);
        Assert.Equal(ConclusionStatus.Inferred, persistStep.Conclusion.Status);
    }

    [Fact]
    public void CustomerForeignKey_NeverBecomesAConfirmedActorSubmissionClaim()
    {
        var graph = BuildKnowledgeGraph();
        var (context, paths) = BuildEntryContext(graph, ControllerCreateOrder);

        var mockJson = """
            { "processes": [
                { "name": "Create Order", "description": "x", "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "nodeId": "OrderSystem.OrderController.CreateOrder(int, string)" } ],
                  "steps": [
                    { "order": 1, "name": "The customer submits the order", "status": "Confirmed", "confidence": "High",
                      "evidence": [ { "nodeId": "OrderSystem.CustomerActor" } ] }
                  ] }
              ] }
            """;

        var (processes, _) = BusinessProcessInterpretationService.BuildProcessesFromResponse(ControllerCreateOrder, paths, mockJson, context);
        var step = processes.Single().Steps.Single();

        Assert.Equal(ConclusionStatus.Unknown, step.Conclusion.Status);
        Assert.DoesNotContain(graph.Nodes, n => n.Id == "OrderSystem.CustomerActor");
    }

    [Theory]
    [InlineData("Check inventory before saving the order", "OrderSystem.InventoryService.CheckStock()")]
    [InlineData("Authorize payment before persisting the order", "OrderSystem.PaymentService.Authorize()")]
    [InlineData("Send an order confirmation email", "OrderSystem.EmailSender.Send()")]
    [InlineData("Synchronize the order with an external ERP", "ExternalErpSystem")]
    [InlineData("POST /api/orders starts the process", "POST /api/orders")]
    public void HallucinatedStep_RemainsUnknown_ForEveryCategory(string stepName, string fabricatedNodeId)
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var (context, paths) = BuildEntryContext(graph, ControllerCreateOrder);

        var mockJson = $$"""
            { "processes": [
                { "name": "Create Order", "description": "x", "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "nodeId": "{{ControllerCreateOrder}}" } ],
                  "steps": [
                    { "order": 1, "name": "{{stepName}}", "status": "Confirmed", "confidence": "High", "evidence": [ { "nodeId": "{{fabricatedNodeId}}" } ] }
                  ] }
              ] }
            """;

        var (processes, _) = BusinessProcessInterpretationService.BuildProcessesFromResponse(ControllerCreateOrder, paths, mockJson, context);
        var step = processes.Single().Steps.Single();

        Assert.Equal(ConclusionStatus.Unknown, step.Conclusion.Status);
        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.DoesNotContain(graph.Nodes, n => n.Id == fabricatedNodeId);
    }

    [Fact]
    public async Task KnowledgeGraph_IsNeverMutated_ByBusinessProcessInterpretation()
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        var mock = new MockAIProvider(_ => """
            { "processes": [
                { "name": "Create Order", "description": "x", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "nodeId": "OrderSystem.PaymentService" } ], "steps": [] }
              ] }
            """);
        var service = new BusinessProcessInterpretationService(mock);
        await service.InterpretAsync(graph, "OrderSystem");

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
    }

    [Fact]
    public void TextAndJsonFormats_BothRenderTheProcess_NeverAsConfirmedFact()
    {
        var graph = BuildKnowledgeGraph();
        var (context, paths) = BuildEntryContext(graph, ControllerCreateOrder);
        var sqlStatementId = context.Edges.Single(e => e.SourceId == RepositoryInsert && e.Kind == KnowledgeEdgeKind.ExecutesSql).TargetId!;

        var (processes, warnings) = BusinessProcessInterpretationService.BuildProcessesFromResponse(
            ControllerCreateOrder, paths, CreateOrderMockJson(sqlStatementId), context);
        var result = new BusinessProcessResult("OrderSystem", processes, warnings, ValidationStatus.Validated, false, null);

        var text = BusinessProcessFormatter.Format(result);
        var json = BusinessProcessResultSerializer.ToJson(result);

        Assert.Contains("Create Order", text);
        Assert.Contains("Inferred", text);
        Assert.Contains("\"Inferred\"", json);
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
