using Pia.AI.Context;
using Pia.AI.Interpretation;
using Pia.AI.Providers;
using Pia.AI.Reasoning;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;

namespace Pia.AI.Tests;

/// <summary>
/// Phase 6-6-3 pipeline tests (spec §39, §55, §56) against a small hand-built graph: valid
/// responses per category, hallucination rejection, provider/parse failure handling, truncation,
/// determinism, and Knowledge Graph immutability.
/// </summary>
public class SystemInterpretationServiceTests
{
    private static KnowledgeGraph SmallGraph() => Graph(
        [
            Node("OrderSystem.OrderController", KnowledgeNodeKind.Class),
            Node("OrderSystem.OrderController.CreateOrder()", KnowledgeNodeKind.Method),
            Node("OrderSystem.OrderService", KnowledgeNodeKind.Class),
            Node("OrderSystem.OrderService.CreateOrder()", KnowledgeNodeKind.Method),
            Node("dbo.Orders", KnowledgeNodeKind.Table),
        ],
        [
            Edge("OrderSystem.OrderController.CreateOrder()", "OrderSystem.OrderService.CreateOrder()", KnowledgeEdgeKind.Calls),
            Edge("OrderSystem.OrderService.CreateOrder()", "dbo.Orders", KnowledgeEdgeKind.Writes),
        ]);

    private static async Task<SystemInterpretation> RunAsync(string mockJson, KnowledgeGraph? graph = null)
    {
        var service = new SystemInterpretationService(new MockAIProvider(_ => mockJson));
        return await service.InterpretAsync(graph ?? SmallGraph(), "OrderSystem");
    }

    [Fact]
    public async Task ValidSystemPurpose_WithRealEvidence_IsInferred()
    {
        var result = await RunAsync("""
            { "purpose": { "statement": "The system supports order creation.", "status": "Inferred", "confidence": "Medium",
                "evidence": [ { "nodeId": "OrderSystem.OrderService" } ] },
              "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }
            """);

        Assert.NotNull(result.Purpose);
        Assert.Equal(ConclusionStatus.Inferred, result.Purpose!.Conclusion.Status);
        Assert.Equal(ValidationStatus.Validated, result.Purpose.Conclusion.ValidationStatus);
        Assert.Single(result.Inferred);
    }

    [Fact]
    public async Task ValidFunctionalArea_WithRealEvidence_IsInferred()
    {
        var result = await RunAsync("""
            { "functionalAreas": [
                { "name": "Order Creation", "description": "Creates orders end to end.", "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "edgeSourceId": "OrderSystem.OrderController.CreateOrder()", "edgeTargetId": "OrderSystem.OrderService.CreateOrder()", "edgeKind": "Calls" } ] }
              ], "businessConcepts": [], "architecturalObservations": [] }
            """);

        var area = Assert.Single(result.FunctionalAreas);
        Assert.Equal("Order Creation", area.Name);
        Assert.Equal(ConclusionStatus.Inferred, area.Conclusion.Status);
        Assert.Contains(result.Inferred, c => c.Statement == area.Conclusion.Statement);
    }

    [Fact]
    public async Task ValidBusinessConcept_WithRealEvidence_IsInferred_NeverConfirmedMerelyForExisting()
    {
        var result = await RunAsync("""
            { "businessConcepts": [
                { "name": "Order", "description": "Represented by dbo.Orders.", "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "nodeId": "dbo.Orders" } ] }
              ], "functionalAreas": [], "architecturalObservations": [] }
            """);

        var concept = Assert.Single(result.BusinessConcepts);
        Assert.Equal("Order", concept.Name);
        Assert.Equal(ConclusionStatus.Inferred, concept.Conclusion.Status);
    }

    [Fact]
    public async Task ValidArchitecturalObservation_WithRealEvidence_IsInferred_NeverConfirmed()
    {
        var result = await RunAsync("""
            { "architecturalObservations": [
                { "statement": "The observed chain follows a controller-service-repository style.", "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "edgeSourceId": "OrderSystem.OrderController.CreateOrder()", "edgeTargetId": "OrderSystem.OrderService.CreateOrder()", "edgeKind": "Calls" } ] }
              ], "functionalAreas": [], "businessConcepts": [] }
            """);

        var observation = Assert.Single(result.ArchitecturalObservations);
        Assert.Equal(ConclusionStatus.Inferred, observation.Conclusion.Status);
        Assert.NotEqual(ConclusionStatus.Confirmed, observation.Conclusion.Status);
    }

    [Fact]
    public async Task ConfirmedStructuralFact_IsAccepted_WhenDirectlySupported()
    {
        var result = await RunAsync("""
            { "architecturalObservations": [
                { "statement": "dbo.Orders is a database table written by OrderService.CreateOrder.", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "edgeSourceId": "OrderSystem.OrderService.CreateOrder()", "edgeTargetId": "dbo.Orders", "edgeKind": "Writes" } ] }
              ], "functionalAreas": [], "businessConcepts": [] }
            """);

        Assert.Single(result.Confirmed);
    }

    [Fact]
    public async Task UnknownPurpose_IsAccepted_NotTreatedAsAnError()
    {
        var result = await RunAsync("""
            { "purpose": { "statement": "The system's purpose could not be determined confidently.", "status": "Unknown", "confidence": "Unknown", "evidence": [] },
              "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }
            """);

        Assert.Equal(ConclusionStatus.Unknown, result.Purpose!.Conclusion.Status);
        Assert.Single(result.Unknown);
    }

    [Fact]
    public async Task ProviderFailure_ProducesAnHonestUnavailableResult_DoesNotThrow()
    {
        var service = new SystemInterpretationService(new ThrowingProvider());
        var result = await service.InterpretAsync(SmallGraph(), "OrderSystem");

        Assert.Null(result.Purpose);
        Assert.Equal(ValidationStatus.Rejected, result.ValidationStatus);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task InvalidJson_DoesNotThrow_ProducesControlledValidationFailure()
    {
        var result = await RunAsync("this is not valid json at all {{{");

        Assert.Null(result.Purpose);
        Assert.Empty(result.FunctionalAreas);
        Assert.Equal(ValidationStatus.Rejected, result.ValidationStatus);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task EmptyResponse_IsALegitimateResult_NotAnError()
    {
        var result = await RunAsync("""{ "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }""");

        Assert.Null(result.Purpose);
        Assert.Empty(result.FunctionalAreas);
        Assert.Equal(ValidationStatus.Validated, result.ValidationStatus);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public async Task FabricatedEvidenceId_IsRejected_DowngradedToUnknown()
    {
        var result = await RunAsync("""
            { "purpose": { "statement": "The system processes payments.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "OrderSystem.PaymentService" } ] },
              "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }
            """);

        Assert.Equal(ConclusionStatus.Unknown, result.Purpose!.Conclusion.Status);
        Assert.Equal(ValidationStatus.Rejected, result.Purpose.Conclusion.ValidationStatus);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task FabricatedEntity_PaymentService_IsRejected_NoGraphContamination()
    {
        var graph = SmallGraph();
        var nodeCountBefore = graph.Nodes.Count;

        var result = await RunAsync("""
            { "businessConcepts": [
                { "name": "PaymentService", "description": "Handles payment authorization.", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "nodeId": "OrderSystem.PaymentService" } ] }
              ], "functionalAreas": [], "architecturalObservations": [] }
            """, graph);

        Assert.Equal(ConclusionStatus.Unknown, result.BusinessConcepts.Single().Conclusion.Status);
        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.DoesNotContain(graph.Nodes, n => n.Id == "OrderSystem.PaymentService");
    }

    [Fact]
    public async Task FabricatedApiEndpoint_IsRejected()
    {
        var result = await RunAsync("""
            { "functionalAreas": [
                { "name": "Order API", "description": "POST /api/orders creates the order.", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "nodeId": "POST /api/orders" } ] }
              ], "businessConcepts": [], "architecturalObservations": [] }
            """);

        Assert.Equal(ConclusionStatus.Unknown, result.FunctionalAreas.Single().Conclusion.Status);
    }

    [Fact]
    public async Task FabricatedExternalSystem_IsRejected()
    {
        var result = await RunAsync("""
            { "architecturalObservations": [
                { "statement": "The application synchronizes orders with an external ERP.", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "nodeId": "ExternalErpSystem" } ] }
              ], "functionalAreas": [], "businessConcepts": [] }
            """);

        Assert.Equal(ConclusionStatus.Unknown, result.ArchitecturalObservations.Single().Conclusion.Status);
    }

    [Fact]
    public async Task FabricatedBusinessRule_IsRejected()
    {
        var result = await RunAsync("""
            { "purpose": { "statement": "An order cannot be created unless payment is authorized.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "PaymentAuthorizationRule" } ] },
              "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }
            """);

        Assert.Equal(ConclusionStatus.Unknown, result.Purpose!.Conclusion.Status);
    }

    [Fact]
    public async Task PartialHallucination_OnlyTheUnsupportedPortionIsDowngraded()
    {
        // "Orders" evidence is real; "Payments" is not. Two separate candidates, not one merged claim.
        var result = await RunAsync("""
            { "functionalAreas": [
                { "name": "Order Management", "description": "Manages orders.", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "nodeId": "dbo.Orders" } ] },
                { "name": "Payment Management", "description": "Manages payments.", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "nodeId": "dbo.Payments" } ] }
              ], "businessConcepts": [], "architecturalObservations": [] }
            """);

        var orderArea = result.FunctionalAreas.Single(a => a.Name == "Order Management");
        var paymentArea = result.FunctionalAreas.Single(a => a.Name == "Payment Management");

        Assert.Equal(ConclusionStatus.Confirmed, orderArea.Conclusion.Status);
        Assert.Equal(ConclusionStatus.Unknown, paymentArea.Conclusion.Status);
        Assert.Contains(orderArea.Conclusion, result.Confirmed);
        Assert.Contains(paymentArea.Conclusion, result.Unknown);
        Assert.Equal(ValidationStatus.Downgraded, result.ValidationStatus);
    }

    [Fact]
    public async Task TruncatedContext_TellsTheModelAbsenceIsNotProof_AndIsReportedOnTheResult()
    {
        var manyNodes = Enumerable.Range(0, 100).Select(i => Node($"Type{i}", KnowledgeNodeKind.Class)).ToList();
        var bigGraph = Graph(manyNodes, []);

        var provider = new MockAIProvider(_ => """{ "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }""");
        var service = new SystemInterpretationService(provider);
        var result = await service.InterpretAsync(bigGraph, "Big", new SystemInterpretationRequest(MaxNodes: 5, MaxEdges: 5));

        Assert.True(result.IsTruncated);
        Assert.NotNull(result.TruncationReason);
        var systemMessage = provider.ReceivedRequests.Single().Messages[0].Content;
        Assert.Contains("does not prove", systemMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task KnowledgeGraph_IsNeverMutated_ByInterpretation()
    {
        var graph = SmallGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        await RunAsync("""
            { "purpose": { "statement": "x", "status": "Confirmed", "confidence": "High", "evidence": [ { "nodeId": "PaymentService" } ] },
              "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }
            """, graph);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
    }

    [Fact]
    public async Task SameGraphAndResponse_ProducesIdenticalSerializedOutput_Twice()
    {
        const string mockJson = """
            { "purpose": { "statement": "Order management.", "status": "Inferred", "confidence": "Medium",
                "evidence": [ { "nodeId": "dbo.Orders" } ] },
              "functionalAreas": [
                { "name": "Order Creation", "description": "Creates orders.", "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "nodeId": "dbo.Orders" } ] }
              ], "businessConcepts": [], "architecturalObservations": [] }
            """;

        var result1 = await RunAsync(mockJson);
        var result2 = await RunAsync(mockJson);

        Assert.Equal(SystemInterpretationSerializer.ToJson(result1), SystemInterpretationSerializer.ToJson(result2));
    }

    // ---- Phase 8-4: project/module architectural interpretation ----

    private static KnowledgeGraph MultiProjectGraph() => Graph(
        [
            Node("module:Web/Web.csproj", KnowledgeNodeKind.Module, "Web"),
            Node("module:Application/Application.csproj", KnowledgeNodeKind.Module, "Application"),
            Node("module:Infrastructure/Infrastructure.csproj", KnowledgeNodeKind.Module, "Infrastructure"),
        ],
        [
            Edge("module:Web/Web.csproj", "module:Application/Application.csproj", KnowledgeEdgeKind.DependsOn),
            Edge("module:Application/Application.csproj", "module:Infrastructure/Infrastructure.csproj", KnowledgeEdgeKind.DependsOn),
        ]);

    [Fact]
    public async Task DirectProjectDependency_CitingARealDependsOnEdge_IsConfirmed()
    {
        var result = await RunAsync("""
            { "architecturalObservations": [
                { "statement": "The Web project depends on the Application project.", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "edgeSourceId": "module:Web/Web.csproj", "edgeTargetId": "module:Application/Application.csproj", "edgeKind": "DependsOn" } ] }
              ], "functionalAreas": [], "businessConcepts": [] }
            """, MultiProjectGraph());

        var observation = Assert.Single(result.ArchitecturalObservations);
        Assert.Equal(ConclusionStatus.Confirmed, observation.Conclusion.Status);
        Assert.Contains(result.Confirmed, c => c == observation.Conclusion);
    }

    [Fact]
    public async Task LayeredArchitectureLabel_OnTopOfRealDependencies_IsInferred_NeverConfirmed()
    {
        var result = await RunAsync("""
            { "architecturalObservations": [
                { "statement": "The dependency chain Web -> Application -> Infrastructure is consistent with a layered architecture.", "status": "Inferred", "confidence": "Medium",
                  "evidence": [
                    { "edgeSourceId": "module:Web/Web.csproj", "edgeTargetId": "module:Application/Application.csproj", "edgeKind": "DependsOn" },
                    { "edgeSourceId": "module:Application/Application.csproj", "edgeTargetId": "module:Infrastructure/Infrastructure.csproj", "edgeKind": "DependsOn" }
                  ] }
              ], "functionalAreas": [], "businessConcepts": [] }
            """, MultiProjectGraph());

        var observation = Assert.Single(result.ArchitecturalObservations);
        Assert.Equal(ConclusionStatus.Inferred, observation.Conclusion.Status);
        Assert.NotEqual(ConclusionStatus.Confirmed, observation.Conclusion.Status);
        Assert.Equal(2, observation.Conclusion.Evidence.Count);
    }

    [Fact]
    public async Task InsufficientProjectEvidence_IsReportedAsUnknown_NotGuessed()
    {
        var result = await RunAsync("""
            { "architecturalObservations": [
                { "statement": "It cannot be determined whether the observed project structure represents a specific named architectural style.", "status": "Unknown", "confidence": "Unknown",
                  "evidence": [ { "nodeId": "module:Web/Web.csproj" } ] }
              ], "functionalAreas": [], "businessConcepts": [] }
            """, MultiProjectGraph());

        var observation = Assert.Single(result.ArchitecturalObservations);
        Assert.Equal(ConclusionStatus.Unknown, observation.Conclusion.Status);
        Assert.Contains(result.Unknown, c => c == observation.Conclusion);
    }

    [Fact]
    public async Task HallucinatedProjectDependency_ToANonexistentModule_IsRejected_DowngradedToUnknown()
    {
        var result = await RunAsync("""
            { "architecturalObservations": [
                { "statement": "Web depends on a Payments project.", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "edgeSourceId": "module:Web/Web.csproj", "edgeTargetId": "module:Payments/Payments.csproj", "edgeKind": "DependsOn" } ] }
              ], "functionalAreas": [], "businessConcepts": [] }
            """, MultiProjectGraph());

        var observation = Assert.Single(result.ArchitecturalObservations);
        Assert.Equal(ConclusionStatus.Unknown, observation.Conclusion.Status);
        Assert.Equal(ValidationStatus.Rejected, observation.Conclusion.ValidationStatus);
        Assert.DoesNotContain("module:Payments", string.Join(",", result.Confirmed.Select(c => c.Statement)));
    }

    [Fact]
    public async Task UnresolvedProjectReference_CitedAsConfirmed_IsDowngraded()
    {
        var graph = Graph(
            [Node("module:Web/Web.csproj", KnowledgeNodeKind.Module, "Web")],
            [Edge("module:Web/Web.csproj", null, KnowledgeEdgeKind.DependsOn, status: ResolutionStatus.Unresolved)]);

        var result = await RunAsync("""
            { "architecturalObservations": [
                { "statement": "Web has a confirmed dependency.", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "edgeSourceId": "module:Web/Web.csproj", "edgeTargetId": null, "edgeKind": "DependsOn" } ] }
              ], "functionalAreas": [], "businessConcepts": [] }
            """, graph);

        var observation = Assert.Single(result.ArchitecturalObservations);
        Assert.NotEqual(ConclusionStatus.Confirmed, observation.Conclusion.Status);
    }

    [Fact]
    public async Task SingleProjectGraph_WithNoModules_ProducesNoModuleRelatedObservation_NeverFabricatesOne()
    {
        var result = await RunAsync("""{ "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }""", SmallGraph());

        Assert.Empty(result.ArchitecturalObservations);
        Assert.DoesNotContain(SmallGraph().Nodes, n => n.Kind == KnowledgeNodeKind.Module);
    }

    [Fact]
    public async Task MultiProjectInterpretation_IsDeterministic_AcrossRepeatedCalls()
    {
        const string mockJson = """
            { "architecturalObservations": [
                { "statement": "The Web project depends on the Application project.", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "edgeSourceId": "module:Web/Web.csproj", "edgeTargetId": "module:Application/Application.csproj", "edgeKind": "DependsOn" } ] }
              ], "functionalAreas": [], "businessConcepts": [] }
            """;

        var result1 = await RunAsync(mockJson, MultiProjectGraph());
        var result2 = await RunAsync(mockJson, MultiProjectGraph());

        Assert.Equal(SystemInterpretationSerializer.ToJson(result1), SystemInterpretationSerializer.ToJson(result2));
    }

    private sealed class ThrowingProvider : IAIProvider
    {
        public string Name => "Throwing";
        public Task<AIResponse> CompleteAsync(AIRequest request, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("simulated provider failure");
    }
}
