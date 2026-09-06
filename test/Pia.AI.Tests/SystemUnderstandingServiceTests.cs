using Pia.AI.BusinessProcess;
using Pia.AI.Context;
using Pia.AI.Providers;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;

namespace Pia.AI.Tests;

/// <summary>
/// Phase 6-6-5 integration tests (spec §69): <see cref="SystemUnderstandingService"/> runs the
/// existing, unmodified interpretation/process services once each and composes their results —
/// covering the no-provider case, a full mock-AI end-to-end pass, partial sub-service failure, and
/// Knowledge Graph immutability across the whole combined pipeline.
/// </summary>
public class SystemUnderstandingServiceTests
{
    private const string A = "OrderSystem.OrderController.CreateOrder()";
    private const string B = "OrderSystem.OrderService.CreateOrder()";
    private const string C = "OrderSystem.OrderRepository.Insert()";
    private const string D = "dbo.Orders";

    private static KnowledgeGraph LinearChainGraph() => Graph(
        [
            Node(A, KnowledgeNodeKind.Method),
            Node(B, KnowledgeNodeKind.Method),
            Node(C, KnowledgeNodeKind.Method),
            Node(D, KnowledgeNodeKind.Table),
        ],
        [
            Edge(A, B, KnowledgeEdgeKind.Calls),
            Edge(B, C, KnowledgeEdgeKind.Calls),
            Edge(C, D, KnowledgeEdgeKind.Writes),
        ]);

    [Fact]
    public async Task NoRealProvider_StructuralDataAvailable_SemanticLayersHonestlyEmpty()
    {
        var provider = new MockAIProvider(_ => "{}");
        var service = new SystemUnderstandingService(provider);

        var understanding = await service.UnderstandAsync(LinearChainGraph(), new ProjectOverview("OrderSystem", ["C#"], 1, 0, 1, []));

        Assert.NotEmpty(understanding.Structure.Methods);
        Assert.Null(understanding.Interpretation.Purpose);
        Assert.Empty(understanding.BusinessProcesses.Processes);
        Assert.Contains(understanding.Warnings, w => w.Contains("System interpretation produced no validated"));
        Assert.Contains(understanding.Warnings, w => w.Contains("Business process interpretation produced no validated"));
    }

    [Fact]
    public async Task MockProviderEndToEnd_AllThreeLayersSurviveIntegration()
    {
        var provider = new MockAIProvider(request =>
        {
            var systemText = request.Messages[0].Content;
            return systemText.Contains("business process", StringComparison.OrdinalIgnoreCase) &&
                   systemText.Contains("execution-path", StringComparison.OrdinalIgnoreCase)
                ? $$"""
                    { "processes": [
                        { "name": "Create Order", "description": "x", "status": "Inferred", "confidence": "Medium",
                          "evidence": [ { "nodeId": "{{A}}" } ],
                          "steps": [ { "order": 1, "name": "Persist order", "status": "Inferred", "confidence": "Medium", "evidence": [ { "nodeId": "{{C}}" } ] } ] }
                      ] }
                    """
                : $$"""
                    { "purpose": { "statement": "The system supports order creation.", "status": "Inferred", "confidence": "Medium",
                        "evidence": [ { "nodeId": "{{A}}" } ] },
                      "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }
                    """;
        });

        var service = new SystemUnderstandingService(provider);
        var understanding = await service.UnderstandAsync(LinearChainGraph(), new ProjectOverview("OrderSystem", ["C#"], 1, 0, 1, []));

        Assert.NotEmpty(understanding.Structure.Methods);
        Assert.NotNull(understanding.Interpretation.Purpose);
        Assert.Equal(ConclusionStatus.Inferred, understanding.Interpretation.Purpose!.Conclusion.Status);
        Assert.Single(understanding.BusinessProcesses.Processes);
        Assert.Contains(understanding.Inferred, c => c.Statement.Contains("order creation"));
    }

    [Fact]
    public async Task PartialFailure_InterpretationThrows_ProcessesAndStructureStillSurvive()
    {
        var provider = new ThrowOnInterpretationOnlyProvider();
        var service = new SystemUnderstandingService(provider);

        var understanding = await service.UnderstandAsync(LinearChainGraph(), new ProjectOverview("OrderSystem", ["C#"], 1, 0, 1, []));

        Assert.NotEmpty(understanding.Structure.Methods);
        Assert.Null(understanding.Interpretation.Purpose);
        Assert.Contains(understanding.Interpretation.Warnings, w => w.Contains("AI provider call failed"));
        // The business-process call still went through even though interpretation's provider call failed.
        Assert.NotNull(understanding.BusinessProcesses);
    }

    [Fact]
    public async Task KnowledgeGraph_IsNeverMutated_ByUnifiedUnderstanding()
    {
        var graph = LinearChainGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        var provider = new MockAIProvider(_ => """
            { "purpose": { "statement": "x", "status": "Confirmed", "confidence": "High", "evidence": [ { "nodeId": "OrderSystem.PaymentService" } ] },
              "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [],
              "processes": [ { "name": "y", "description": "z", "status": "Confirmed", "confidence": "High", "evidence": [ { "nodeId": "OrderSystem.PaymentService" } ], "steps": [] } ] }
            """);
        var service = new SystemUnderstandingService(provider);

        await service.UnderstandAsync(graph, new ProjectOverview("OrderSystem", ["C#"], 1, 0, 1, []));

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.DoesNotContain(graph.Nodes, n => n.Id == "OrderSystem.PaymentService");
    }

    [Fact]
    public async Task FabricatedPaymentServicePurpose_RemainsUnknown_InTheUnifiedResult()
    {
        var provider = new MockAIProvider(_ => """
            { "purpose": { "statement": "The system supports payment processing through PaymentService.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "OrderSystem.PaymentService" } ] },
              "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }
            """);
        var service = new SystemUnderstandingService(provider);

        var understanding = await service.UnderstandAsync(LinearChainGraph());

        Assert.Equal(ConclusionStatus.Unknown, understanding.Interpretation.Purpose!.Conclusion.Status);
        Assert.Contains(understanding.Unknown, c => c.Statement.Contains("PaymentService"));
        Assert.DoesNotContain(understanding.Confirmed, c => c.Statement.Contains("PaymentService"));
    }

    [Fact]
    public async Task PartialBusinessProcessHallucination_OnlyUnsupportedStepIsUnknown()
    {
        var provider = new MockAIProvider(request =>
        {
            var systemText = request.Messages[0].Content;
            if (systemText.Contains("business process", StringComparison.OrdinalIgnoreCase) &&
                systemText.Contains("execution-path", StringComparison.OrdinalIgnoreCase))
            {
                return $$"""
                    { "processes": [
                        { "name": "Create Order", "description": "x", "status": "Inferred", "confidence": "Medium", "evidence": [ { "nodeId": "{{A}}" } ],
                          "steps": [
                            { "order": 1, "name": "Validate inventory", "status": "Confirmed", "confidence": "High", "evidence": [ { "nodeId": "OrderSystem.InventoryService" } ] },
                            { "order": 2, "name": "Authorize payment", "status": "Confirmed", "confidence": "High", "evidence": [ { "nodeId": "OrderSystem.PaymentService" } ] },
                            { "order": 3, "name": "Persist order", "status": "Inferred", "confidence": "Medium", "evidence": [ { "nodeId": "{{C}}" } ] }
                          ] }
                      ] }
                    """;
            }

            return "{}";
        });

        var service = new SystemUnderstandingService(provider);
        var understanding = await service.UnderstandAsync(LinearChainGraph());

        var process = Assert.Single(understanding.BusinessProcesses.Processes);
        Assert.Equal(ConclusionStatus.Unknown, process.Steps.Single(s => s.Name == "Validate inventory").Conclusion.Status);
        Assert.Equal(ConclusionStatus.Unknown, process.Steps.Single(s => s.Name == "Authorize payment").Conclusion.Status);
        Assert.Equal(ConclusionStatus.Inferred, process.Steps.Single(s => s.Name == "Persist order").Conclusion.Status);

        Assert.Contains(understanding.Unknown, c => c.Statement.Contains("Validate inventory") || c.Statement == "Authorize payment" || c.Statement.Contains("inventory") || c.Statement.Contains("payment"));
        Assert.Contains(understanding.Inferred, c => c.Statement.Contains("Persist order"));
    }

    [Fact]
    public async Task SameGraphAndResponses_ProduceIdenticalSerializedOutput_Twice()
    {
        string Responder(AIRequest request) => "{}";

        var understanding1 = await new SystemUnderstandingService(new MockAIProvider(Responder)).UnderstandAsync(LinearChainGraph());
        var understanding2 = await new SystemUnderstandingService(new MockAIProvider(Responder)).UnderstandAsync(LinearChainGraph());

        Assert.Equal(SystemUnderstandingSerializer.ToJson(understanding1), SystemUnderstandingSerializer.ToJson(understanding2));
    }

    private sealed class ThrowOnInterpretationOnlyProvider : IAIProvider
    {
        public string Name => "PartialThrow";

        public Task<AIResponse> CompleteAsync(AIRequest request, CancellationToken cancellationToken = default)
        {
            var systemText = request.Messages[0].Content;
            if (!(systemText.Contains("business process", StringComparison.OrdinalIgnoreCase) &&
                  systemText.Contains("execution-path", StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("simulated system-interpretation provider failure");
            }

            return Task.FromResult(new AIResponse("{}", request.Model, Name, Usage: null, FinishReason: "stop"));
        }
    }
}
