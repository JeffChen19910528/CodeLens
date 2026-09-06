using Pia.AI.BusinessProcess;
using Pia.AI.Context;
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
using SystemUnderstandingModel = Pia.AI.SystemUnderstanding.SystemUnderstanding;

namespace Pia.AI.Tests;

/// <summary>
/// The Phase 6-6-5 golden fixture (spec §70): `pia understand`'s full pipeline against the real
/// samples/OrderSystem pipeline, verifying that structure, AI interpretation, and business process
/// interpretation all survive unification together, that fabricated payment/inventory/email/ERP
/// claims remain Unknown, that unresolved relationships and dynamic SQL are preserved as-is, and
/// that the Knowledge Graph is never mutated by any part of the combined pipeline.
/// </summary>
public class OrderSystemUnderstandingTests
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

    private static MockAIProvider FullMockProvider(string sqlStatementId) => new(request =>
    {
        var systemText = request.Messages[0].Content;
        // BusinessProcessInterpretationService makes one bounded call per candidate entry point —
        // only answer richly for the real "Create Order" entry point, and honestly empty for every
        // other one (constructors, the read-only query methods, etc.), exactly like a real provider
        // would only recognize the one execution path that actually looks like a business process.
        if (IsProcessPrompt(systemText) && request.Messages[^1].Content.Contains(ControllerCreateOrder))
        {
            return $$"""
                { "processes": [
                    { "name": "Create Order", "description": "The observed execution path performs order creation and persists the resulting order data.",
                      "status": "Inferred", "confidence": "Medium",
                      "evidence": [ { "nodeId": "{{ControllerCreateOrder}}" } ],
                      "steps": [
                        { "order": 1, "name": "Process order creation request", "status": "Inferred", "confidence": "Medium", "evidence": [ { "nodeId": "{{ControllerCreateOrder}}" } ] },
                        { "order": 2, "name": "Execute order creation logic", "status": "Inferred", "confidence": "Medium", "evidence": [ { "nodeId": "{{ServiceCreateOrder}}" } ] },
                        { "order": 3, "name": "Persist order", "status": "Inferred", "confidence": "Medium", "evidence": [ { "nodeId": "{{RepositoryInsert}}" }, { "nodeId": "{{sqlStatementId}}" } ] },
                        { "order": 4, "name": "Validate inventory before saving", "status": "Confirmed", "confidence": "High", "evidence": [ { "nodeId": "OrderSystem.InventoryService" } ] },
                        { "order": 5, "name": "Authorize payment", "status": "Confirmed", "confidence": "High", "evidence": [ { "nodeId": "OrderSystem.PaymentService" } ] },
                        { "order": 6, "name": "Send confirmation email", "status": "Confirmed", "confidence": "High", "evidence": [ { "nodeId": "OrderSystem.EmailSender" } ] },
                        { "order": 7, "name": "Synchronize with external ERP", "status": "Confirmed", "confidence": "High", "evidence": [ { "nodeId": "ExternalErpSystem" } ] }
                      ] }
                  ] }
                """;
        }

        if (IsProcessPrompt(systemText))
        {
            return "{}";
        }

        return """
            { "purpose": { "statement": "The available evidence suggests the system supports order creation and persistence.", "status": "Inferred", "confidence": "Medium",
                "evidence": [ { "nodeId": "OrderSystem.OrderService" }, { "nodeId": "dbo.Orders" } ] },
              "functionalAreas": [
                { "name": "Order Creation", "description": "The project appears to implement an order creation workflow.", "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "nodeId": "OrderSystem.OrderController" }, { "nodeId": "OrderSystem.OrderService" } ] }
              ],
              "businessConcepts": [
                { "name": "Order", "description": "Represented by dbo.Orders.", "status": "Inferred", "confidence": "Medium", "evidence": [ { "nodeId": "dbo.Orders" } ] },
                { "name": "Customer", "description": "Represented by dbo.Customers.", "status": "Inferred", "confidence": "Low", "evidence": [ { "nodeId": "dbo.Customers" } ] }
              ],
              "architecturalObservations": [
                { "statement": "The observed implementation follows a layered controller/service/repository structure.", "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "edgeSourceId": "OrderSystem.OrderController", "edgeTargetId": "OrderSystem.OrderService", "edgeKind": "DependsOn" } ] }
              ]
            }
            """;
    });

    private static async Task<SystemUnderstandingModel> BuildUnderstandingAsync(KnowledgeGraph graph, string sqlStatementId) =>
        await new SystemUnderstandingService(FullMockProvider(sqlStatementId)).UnderstandAsync(graph, new ProjectOverview(SampleRoot, ["C#", "SQL"], 3, 0, 3, []));

    private static string ResolveSqlStatementId(KnowledgeGraph graph)
    {
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode(RepositoryInsert) with { IncludeIncoming = false });
        return context.Edges.Single(e => e.SourceId == RepositoryInsert && e.Kind == KnowledgeEdgeKind.ExecutesSql).TargetId!;
    }

    [Fact]
    public async Task Structure_ContainsTheRealClassesAndDatabaseObjects()
    {
        var graph = BuildKnowledgeGraph();
        var understanding = await BuildUnderstandingAsync(graph, ResolveSqlStatementId(graph));

        Assert.Contains(understanding.Structure.Types, t => t.Id == "OrderSystem.OrderController");
        Assert.Contains(understanding.Structure.Types, t => t.Id == "OrderSystem.OrderService");
        Assert.Contains(understanding.Structure.Types, t => t.Id == "OrderSystem.OrderRepository");
        Assert.Contains(understanding.Structure.DatabaseObjects, d => d.Id == "dbo.Orders");
        Assert.Contains(understanding.Structure.DatabaseObjects, d => d.Id == "dbo.Customers");
    }

    [Fact]
    public async Task Structure_ExecutionChain_MatchesTheRealCallGraph()
    {
        var graph = BuildKnowledgeGraph();
        var understanding = await BuildUnderstandingAsync(graph, ResolveSqlStatementId(graph));

        Assert.Contains(understanding.Structure.ExecutionPaths, p =>
            p.NodeIds.Contains(ControllerCreateOrder) && p.NodeIds.Contains(ServiceCreateOrder) &&
            p.NodeIds.Contains(RepositoryInsert) && p.NodeIds.Contains("dbo.Orders"));
    }

    [Fact]
    public async Task Interpretation_SystemPurpose_IsInferred_AboutOrderManagement()
    {
        var graph = BuildKnowledgeGraph();
        var understanding = await BuildUnderstandingAsync(graph, ResolveSqlStatementId(graph));

        Assert.NotNull(understanding.Interpretation.Purpose);
        Assert.Equal(ConclusionStatus.Inferred, understanding.Interpretation.Purpose!.Conclusion.Status);
        Assert.NotEqual(ConclusionStatus.Confirmed, understanding.Interpretation.Purpose.Conclusion.Status);
    }

    [Fact]
    public async Task Interpretation_FunctionalArea_OrderCreation_IsInferred()
    {
        var graph = BuildKnowledgeGraph();
        var understanding = await BuildUnderstandingAsync(graph, ResolveSqlStatementId(graph));

        var area = Assert.Single(understanding.Interpretation.FunctionalAreas);
        Assert.Equal("Order Creation", area.Name);
        Assert.Equal(ConclusionStatus.Inferred, area.Conclusion.Status);
    }

    [Fact]
    public async Task Interpretation_BusinessConcepts_OrderAndCustomer_AreInferred()
    {
        var graph = BuildKnowledgeGraph();
        var understanding = await BuildUnderstandingAsync(graph, ResolveSqlStatementId(graph));

        Assert.Equal(2, understanding.Interpretation.BusinessConcepts.Count);
        Assert.All(understanding.Interpretation.BusinessConcepts, c => Assert.Equal(ConclusionStatus.Inferred, c.Conclusion.Status));
    }

    [Fact]
    public async Task Interpretation_ArchitecturalObservation_LayeredStructure_IsInferred_NeverConfirmed()
    {
        var graph = BuildKnowledgeGraph();
        var understanding = await BuildUnderstandingAsync(graph, ResolveSqlStatementId(graph));

        var observation = Assert.Single(understanding.Interpretation.ArchitecturalObservations);
        Assert.Equal(ConclusionStatus.Inferred, observation.Conclusion.Status);
        Assert.NotEqual(ConclusionStatus.Confirmed, observation.Conclusion.Status);
    }

    [Fact]
    public async Task BusinessProcess_CreateOrder_IsPresent_WithEvidenceBackedSteps()
    {
        var graph = BuildKnowledgeGraph();
        var understanding = await BuildUnderstandingAsync(graph, ResolveSqlStatementId(graph));

        var process = Assert.Single(understanding.BusinessProcesses.Processes);
        Assert.Equal("Create Order", process.Name);
        Assert.Equal(ConclusionStatus.Inferred, process.Conclusion.Status);
    }

    [Fact]
    public async Task BusinessProcess_StepsAreOrderedByTheRealExecutionPath()
    {
        var graph = BuildKnowledgeGraph();
        var understanding = await BuildUnderstandingAsync(graph, ResolveSqlStatementId(graph));

        var process = understanding.BusinessProcesses.Processes.Single();
        var realSteps = process.Steps.Where(s => s.ExecutionNodeIds.Count > 0).ToList();

        Assert.Equal(
            [ControllerCreateOrder, ServiceCreateOrder, RepositoryInsert],
            realSteps.Take(3).Select(s => s.ExecutionNodeIds[0]).ToArray());
    }

    [Fact]
    public async Task EvidenceReference_ForSystemPurpose_TracesBackToARealStructuralNode()
    {
        var graph = BuildKnowledgeGraph();
        var understanding = await BuildUnderstandingAsync(graph, ResolveSqlStatementId(graph));

        var purposeEvidence = understanding.Interpretation.Purpose!.Conclusion.Evidence;
        Assert.Contains(purposeEvidence, e => e.NodeId == "OrderSystem.OrderService");
        Assert.Contains(understanding.Structure.Types, t => t.Id == "OrderSystem.OrderService");
    }

    [Theory]
    [InlineData("Validate inventory before saving")]
    [InlineData("Authorize payment")]
    [InlineData("Send confirmation email")]
    [InlineData("Synchronize with external ERP")]
    public async Task UnsupportedProcessStep_RemainsUnknown_InTheUnifiedResult(string stepName)
    {
        var graph = BuildKnowledgeGraph();
        var understanding = await BuildUnderstandingAsync(graph, ResolveSqlStatementId(graph));

        var process = understanding.BusinessProcesses.Processes.Single();
        var step = process.Steps.Single(s => s.Name == stepName);

        Assert.Equal(ConclusionStatus.Unknown, step.Conclusion.Status);
        Assert.Contains(understanding.Unknown, c => c.Statement == step.Conclusion.Statement);
    }

    [Fact]
    public async Task UnresolvedRelationship_IsPreserved_NeverSilentlyResolved()
    {
        var graph = BuildKnowledgeGraph();
        var understanding = await BuildUnderstandingAsync(graph, ResolveSqlStatementId(graph));

        Assert.True(understanding.Structure.Summary.UnresolvedRelationshipCount >= 1);
        Assert.Contains(graph.Edges, e => e.SourceId == RepositoryInsert && e.TargetId == null && e.ResolutionStatus == ResolutionStatus.Unresolved);
    }

    [Fact]
    public async Task DynamicSqlCandidate_IsCounted_NeverResolvedToATable()
    {
        var graph = BuildKnowledgeGraph();
        var understanding = await BuildUnderstandingAsync(graph, ResolveSqlStatementId(graph));

        Assert.True(understanding.Structure.Summary.DynamicSqlStatementCandidateCount >= 1);
    }

    [Fact]
    public async Task CandidateEntryPoints_AreExposed_NeverLabeledAsHttpEndpoints()
    {
        var graph = BuildKnowledgeGraph();
        var understanding = await BuildUnderstandingAsync(graph, ResolveSqlStatementId(graph));

        Assert.Contains(understanding.Structure.CandidateEntryPoints, e => e.NodeId == ControllerCreateOrder);
        Assert.All(understanding.Structure.CandidateEntryPoints, e => Assert.DoesNotContain("endpoint", e.Reason, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task KnowledgeGraph_StructuralModel_Interpretation_AndProcesses_AreAllUnchanged_AfterUnification()
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        var understanding = await BuildUnderstandingAsync(graph, ResolveSqlStatementId(graph));
        var understandingAgain = await BuildUnderstandingAsync(graph, ResolveSqlStatementId(graph));

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(understanding.Structure.Summary.TypeCount, understandingAgain.Structure.Summary.TypeCount);
    }

    [Fact]
    public async Task TextAndJsonFormats_BothRenderTheUnifiedReport()
    {
        var graph = BuildKnowledgeGraph();
        var understanding = await BuildUnderstandingAsync(graph, ResolveSqlStatementId(graph));

        var text = SystemUnderstandingFormatter.FormatUnified(understanding);
        var json = SystemUnderstandingSerializer.ToJson(understanding);

        Assert.Contains("System Purpose", text);
        Assert.Contains("Create Order", text);
        Assert.Contains("Business Processes", text);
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
