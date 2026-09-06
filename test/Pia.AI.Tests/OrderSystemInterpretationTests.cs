using Pia.AI.Interpretation;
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
/// The Phase 6-6-3 golden fixture (spec §57-§67): AI system interpretation run against the real
/// samples/OrderSystem pipeline. Order/Customer/order-creation interpretations are accepted as
/// Inferred; a fabricated payment requirement, a fabricated PaymentService, a fabricated API
/// endpoint, and a fabricated external ERP integration are all rejected to Unknown, and the
/// Knowledge Graph itself is never touched.
/// </summary>
public class OrderSystemInterpretationTests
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

    private static async Task<SystemInterpretation> RunAsync(string mockJson, KnowledgeGraph graph) =>
        await new SystemInterpretationService(new MockAIProvider(_ => mockJson)).InterpretAsync(graph, "OrderSystem");

    [Fact]
    public async Task OrderCreation_IsInferred_FromControllerServiceRepositoryClasses()
    {
        var graph = BuildKnowledgeGraph();
        // Node-level evidence on the structural classes/table (always sampled by
        // SystemOverviewContextBuilder, unlike a method-level Calls edge which is only included
        // when that method happens to be one of the sampled path roots).
        const string mockJson = """
            { "functionalAreas": [
                { "name": "Order Creation", "description": "The project appears to implement an order creation workflow.",
                  "status": "Inferred", "confidence": "Medium",
                  "evidence": [
                    { "nodeId": "OrderSystem.OrderController" },
                    { "nodeId": "OrderSystem.OrderService" },
                    { "nodeId": "OrderSystem.OrderRepository" },
                    { "nodeId": "dbo.Orders" }
                  ] }
              ], "businessConcepts": [], "architecturalObservations": [] }
            """;

        var result = await RunAsync(mockJson, graph);

        var area = Assert.Single(result.FunctionalAreas);
        Assert.Equal("Order Creation", area.Name);
        Assert.Equal(ConclusionStatus.Inferred, area.Conclusion.Status);
        Assert.NotEqual(ConclusionStatus.Confirmed, area.Conclusion.Status);
    }

    [Fact]
    public async Task OrderAndCustomer_AreInferredAsBusinessConcepts_SupportedByRealTables()
    {
        var graph = BuildKnowledgeGraph();
        const string mockJson = """
            { "businessConcepts": [
                { "name": "Order", "description": "Represented by the Order type and dbo.Orders table.", "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "nodeId": "OrderSystem.OrderService" }, { "nodeId": "dbo.Orders" } ] },
                { "name": "Customer", "description": "Represented by the dbo.Customers table.", "status": "Inferred", "confidence": "Low",
                  "evidence": [ { "nodeId": "dbo.Customers" } ] }
              ], "functionalAreas": [], "architecturalObservations": [] }
            """;

        var result = await RunAsync(mockJson, graph);

        Assert.Equal(2, result.BusinessConcepts.Count);
        Assert.All(result.BusinessConcepts, c => Assert.Equal(ConclusionStatus.Inferred, c.Conclusion.Status));
        Assert.Contains(result.BusinessConcepts, c => c.Name == "Order");
        Assert.Contains(result.BusinessConcepts, c => c.Name == "Customer");
    }

    [Fact]
    public async Task ControllerServiceRepositoryLayering_IsInferred_NeverConfirmedAsAFrameworkRole()
    {
        var graph = BuildKnowledgeGraph();
        // OrderController DEPENDS_ON OrderService is a class-level structural edge always
        // sampled by SystemOverviewContextBuilder (mirrors OrderSystemReasoningTests' layering test).
        const string mockJson = """
            { "architecturalObservations": [
                { "statement": "The observed implementation follows a layered controller/service/repository structure.",
                  "status": "Inferred", "confidence": "Medium",
                  "evidence": [
                    { "edgeSourceId": "OrderSystem.OrderController", "edgeTargetId": "OrderSystem.OrderService", "edgeKind": "DependsOn" }
                  ] }
              ], "functionalAreas": [], "businessConcepts": [] }
            """;

        var result = await RunAsync(mockJson, graph);

        var observation = Assert.Single(result.ArchitecturalObservations);
        Assert.Equal(ConclusionStatus.Inferred, observation.Conclusion.Status);
        Assert.DoesNotContain("ASP.NET", observation.Conclusion.Statement, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SystemPurpose_RelatedToOrderManagement_IsInferred()
    {
        var graph = BuildKnowledgeGraph();
        const string mockJson = """
            { "purpose": { "statement": "The available evidence suggests the system supports order creation and persistence.",
                "status": "Inferred", "confidence": "Medium",
                "evidence": [ { "nodeId": "OrderSystem.OrderService" }, { "nodeId": "dbo.Orders" } ] },
              "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }
            """;

        var result = await RunAsync(mockJson, graph);

        Assert.NotNull(result.Purpose);
        Assert.Equal(ConclusionStatus.Inferred, result.Purpose!.Conclusion.Status);
        Assert.NotEqual(ConclusionStatus.Confirmed, result.Purpose.Conclusion.Status);
    }

    [Fact]
    public async Task PaymentAuthorizationRequirement_IsUnknown_NoPaymentServiceInvented()
    {
        var graph = BuildKnowledgeGraph();
        const string mockJson = """
            { "purpose": { "statement": "Payment authorization is required before order creation.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "OrderSystem.PaymentService" } ] },
              "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }
            """;

        var result = await RunAsync(mockJson, graph);

        Assert.Equal(ConclusionStatus.Unknown, result.Purpose!.Conclusion.Status);
        Assert.DoesNotContain(result.Confirmed, c => c.Statement.Contains("Payment"));
    }

    [Fact]
    public async Task HallucinatedPaymentServiceWritingPayments_IsRejected_NoNewGraphNodesOrEdges()
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        const string mockJson = """
            { "functionalAreas": [
                { "name": "Payment Processing", "description": "PaymentService.processPayment() writes dbo.Payments.", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "edgeSourceId": "OrderSystem.PaymentService.processPayment()", "edgeTargetId": "dbo.Payments", "edgeKind": "Writes" } ] }
              ], "businessConcepts": [], "architecturalObservations": [] }
            """;

        var result = await RunAsync(mockJson, graph);

        Assert.Equal(ConclusionStatus.Unknown, result.FunctionalAreas.Single().Conclusion.Status);
        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.DoesNotContain(graph.Nodes, n => n.Id == "OrderSystem.PaymentService");
        Assert.DoesNotContain(graph.Nodes, n => n.Id == "dbo.Payments");
    }

    [Fact]
    public async Task HallucinatedApiEndpoint_IsRejected()
    {
        var graph = BuildKnowledgeGraph();
        const string mockJson = """
            { "functionalAreas": [
                { "name": "Order API", "description": "POST /api/orders creates the order.", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "nodeId": "POST /api/orders" } ] }
              ], "businessConcepts": [], "architecturalObservations": [] }
            """;

        var result = await RunAsync(mockJson, graph);

        Assert.Equal(ConclusionStatus.Unknown, result.FunctionalAreas.Single().Conclusion.Status);
    }

    [Fact]
    public async Task HallucinatedExternalErpIntegration_IsRejected()
    {
        var graph = BuildKnowledgeGraph();
        const string mockJson = """
            { "architecturalObservations": [
                { "statement": "The application synchronizes orders with an external ERP.", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "nodeId": "ExternalErpSystem" } ] }
              ], "functionalAreas": [], "businessConcepts": [] }
            """;

        var result = await RunAsync(mockJson, graph);

        Assert.Equal(ConclusionStatus.Unknown, result.ArchitecturalObservations.Single().Conclusion.Status);
    }

    [Fact]
    public async Task InterpretationNeverMutatesTheKnowledgeGraph()
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        const string mockJson = """
            { "purpose": { "statement": "x", "status": "Confirmed", "confidence": "High", "evidence": [ { "nodeId": "PaymentService" } ] },
              "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }
            """;

        await RunAsync(mockJson, graph);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
    }

    [Fact]
    public async Task TextAndJsonFormats_BothRenderTheInterpretation_NeverAsConfirmedFact()
    {
        var graph = BuildKnowledgeGraph();
        const string mockJson = """
            { "purpose": { "statement": "The system appears to support order creation.", "status": "Inferred", "confidence": "Medium",
                "evidence": [ { "nodeId": "OrderSystem.OrderService" } ] },
              "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }
            """;

        var result = await RunAsync(mockJson, graph);
        var text = SystemInterpretationFormatter.Format(result);
        var json = SystemInterpretationSerializer.ToJson(result);

        Assert.Contains("Inferred", text);
        Assert.Contains("System Purpose", text);
        Assert.Contains("\"Inferred\"", json);
    }

    [Fact]
    public void NoOutOfScopeBusinessLevelTypesExist_InTheInterpretationNamespaceItself()
    {
        // "BusinessProcess" is deliberately no longer forbidden here — Phase 6-6-4A explicitly
        // introduces it as this phase's mandated model. "UseCase"/"Actor" (Phase 7-4B) and
        // "BusinessRule" (Phase 7-4C) are likewise no longer forbidden ANYWHERE in the assembly —
        // each is explicitly introduced, evidence-backed, under its own generator in
        // Pia.AI.Documentation.BusinessAnalysis. What this guard still protects is narrower but
        // unchanged in spirit: none of those business-level types is ever declared inside the
        // Pia.AI.Interpretation namespace itself — Phase 6-6-3's system-level semantic
        // interpretation layer stays exactly as narrow as it always was.
        var interpretationNamespace = typeof(SystemInterpretation).Namespace!;
        var assembly = typeof(SystemInterpretation).Assembly;
        var forbiddenNames = new[] { "BusinessRule", "UseCase", "Actor", "BusinessProcess" };

        foreach (var type in assembly.GetTypes().Where(t => t.Namespace == interpretationNamespace))
        {
            Assert.DoesNotContain(forbiddenNames, name => type.Name.Equals(name, StringComparison.Ordinal));
        }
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
