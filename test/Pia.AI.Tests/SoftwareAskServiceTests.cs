using Pia.AI.Ask;
using Pia.AI.Explanation;
using Pia.AI.Providers;
using Pia.AI.Question;
using Pia.AI.Reasoning;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;

namespace Pia.AI.Tests;

/// <summary>Covers Phase 6-5 §19-§32: orchestration through <see cref="SoftwareAskService"/> with a mock provider.</summary>
public class SoftwareAskServiceTests
{
    private static Core.Models.KnowledgeGraph SampleGraph() => Graph(
        [
            Node("Sample.OrderService", KnowledgeNodeKind.Class, "OrderService"),
            Node("Sample.OrderRepository", KnowledgeNodeKind.Class, "OrderRepository"),
            Node("Sample.OrderService.CreateOrder()", KnowledgeNodeKind.Method, "CreateOrder"),
            Node("Sample.OrderRepository.Insert()", KnowledgeNodeKind.Method, "Insert"),
            Node("dbo.Orders", KnowledgeNodeKind.Table, "Orders"),
        ],
        [
            Edge("Sample.OrderService", "Sample.OrderRepository", KnowledgeEdgeKind.DependsOn),
            Edge("Sample.OrderService.CreateOrder()", "Sample.OrderRepository.Insert()", KnowledgeEdgeKind.Calls),
            Edge("Sample.OrderRepository.Insert()", "dbo.Orders", KnowledgeEdgeKind.Writes),
        ]);

    [Fact]
    public async Task InvalidQuestion_EmptyOrWhitespace_ReturnsControlledResult_NoException()
    {
        var service = new SoftwareAskService(new MockAIProvider());

        var result = await service.AskAsync(SampleGraph(), "   ");

        Assert.Equal(TargetResolutionKind.NotFound, result.ResolutionStatus);
        Assert.Contains("empty", result.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task SystemOverviewQuestion_ProducesResult_WithNoSpecificTargets()
    {
        var mock = new MockAIProvider(_ => """{ "answer": "Order-related system.", "conclusions": [] }""");
        var service = new SoftwareAskService(mock);

        var result = await service.AskAsync(SampleGraph(), "這個系統是做什麼的？");

        Assert.Equal(TargetResolutionKind.Resolved, result.ResolutionStatus);
        Assert.Empty(result.Targets);
    }

    [Fact]
    public async Task ComponentExplanationQuestion_ResolvesTarget_AndProducesConfirmedConclusion()
    {
        var mock = new MockAIProvider(_ => """
            { "answer": "It depends on OrderRepository.", "conclusions": [
              { "statement": "OrderService depends on OrderRepository.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "Sample.OrderService", "edgeTargetId": "Sample.OrderRepository", "edgeKind": "DependsOn" } ] }
            ]}
            """);
        var service = new SoftwareAskService(mock);

        var result = await service.AskAsync(SampleGraph(), "OrderService 負責什麼？");

        Assert.Contains(result.Targets, t => t.Id == "Sample.OrderService");
        Assert.Single(result.Confirmed);
    }

    [Fact]
    public async Task AmbiguousEntity_ReturnsAmbiguousResult_NoReasoningCalled()
    {
        var graph = Graph(
            [Node("A.CreateOrder()", KnowledgeNodeKind.Method, "CreateOrder"), Node("B.CreateOrder()", KnowledgeNodeKind.Method, "CreateOrder")], []);
        var mock = new MockAIProvider(_ => """{ "answer": "x", "conclusions": [] }""");
        var service = new SoftwareAskService(mock);

        var result = await service.AskAsync(graph, "CreateOrder 負責什麼？");

        Assert.Equal(TargetResolutionKind.Ambiguous, result.ResolutionStatus);
        Assert.Equal(2, result.Candidates.Count);
        Assert.Empty(mock.ReceivedRequests);
    }

    [Fact]
    public async Task UnknownEntity_SpecificIntent_ReturnsNotFound_NoFabrication()
    {
        var mock = new MockAIProvider(_ => """{ "answer": "x", "conclusions": [] }""");
        var service = new SoftwareAskService(mock);

        var result = await service.AskAsync(SampleGraph(), "PaymentService 負責什麼？");

        Assert.Equal(TargetResolutionKind.NotFound, result.ResolutionStatus);
    }

    [Fact]
    public async Task DatabaseImpactQuestion_OnTableTarget_UsesIncomingWrites()
    {
        var mock = new MockAIProvider(_ => """
            { "answer": "OrderRepository writes to it.", "conclusions": [
              { "statement": "OrderRepository.Insert writes to dbo.Orders.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "Sample.OrderRepository.Insert()", "edgeTargetId": "dbo.Orders", "edgeKind": "Writes" } ] }
            ]}
            """);
        var service = new SoftwareAskService(mock);

        var result = await service.AskAsync(SampleGraph(), "哪些程式會修改 dbo.Orders？");

        Assert.Single(result.Confirmed);
        Assert.Contains(result.DatabaseAccess, d => d.Table == "dbo.Orders" && d.AccessKind == TableAccessKind.Write);
    }

    [Fact]
    public async Task DependencyQuestion_OutgoingByDefault()
    {
        var mock = new MockAIProvider(_ => """
            { "answer": "It depends on OrderRepository.", "conclusions": [
              { "statement": "OrderService depends on OrderRepository.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "Sample.OrderService", "edgeTargetId": "Sample.OrderRepository", "edgeKind": "DependsOn" } ] }
            ]}
            """);
        var service = new SoftwareAskService(mock);

        var result = await service.AskAsync(SampleGraph(), "OrderService 依賴什麼？");

        Assert.Contains(result.Dependencies, d => d == "Sample.OrderRepository");
    }

    [Fact]
    public async Task HallucinatedEntity_IsNotConfirmed_WarningPresent()
    {
        var mock = new MockAIProvider(_ => """
            { "answer": "It calls PaymentService.", "conclusions": [
              { "statement": "OrderService calls PaymentService.Authorize().", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "Sample.PaymentService.Authorize()" } ] }
            ]}
            """);
        var service = new SoftwareAskService(mock);

        var result = await service.AskAsync(SampleGraph(), "OrderService 負責什麼？");

        Assert.Empty(result.Confirmed);
        Assert.Single(result.Unknown);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public async Task UnresolvedRelationship_IsNeverGuessed()
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method, "Foo")],
            [Edge("A", null, KnowledgeEdgeKind.Calls, status: ResolutionStatus.Unresolved)]);
        var mock = new MockAIProvider(_ => """
            { "answer": "It calls something.", "conclusions": [
              { "statement": "Foo calls Bar.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "A", "edgeTargetId": null, "edgeKind": "Calls" } ] }
            ]}
            """);
        var service = new SoftwareAskService(mock);

        var result = await service.AskAsync(graph, "Foo 負責什麼？");

        Assert.Empty(result.Confirmed);
    }

    [Fact]
    public async Task KnowledgeGraphIsNeverMutated()
    {
        var graph = SampleGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;
        var mock = new MockAIProvider(_ => """
            { "answer": "x", "conclusions": [
              { "statement": "OrderService calls PaymentService.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "PaymentService" } ] }
            ]}
            """);
        var service = new SoftwareAskService(mock);

        await service.AskAsync(graph, "OrderService 負責什麼？");

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.DoesNotContain(graph.Nodes, n => n.Id == "PaymentService");
    }

    [Fact]
    public async Task AiAssistedEntityDiscovery_ValidatesSuggestionsAgainstGraph()
    {
        // No Latin identifier at all in the question — deterministic extraction finds nothing.
        var mock = new MockAIProvider(request =>
            request.Messages[0].Content.Contains("helping identify")
                ? """{ "entities": ["OrderService", "NotARealThing"] }"""
                : """
                  { "answer": "It depends on OrderRepository.", "conclusions": [
                    { "statement": "OrderService depends on OrderRepository.", "status": "Confirmed", "confidence": "High",
                      "evidence": [ { "edgeSourceId": "Sample.OrderService", "edgeTargetId": "Sample.OrderRepository", "edgeKind": "DependsOn" } ] }
                  ]}
                  """);
        var service = new SoftwareAskService(mock);

        var result = await service.AskAsync(SampleGraph(), "訂單服務負責什麼功能");

        Assert.Contains(result.Targets, t => t.Id == "Sample.OrderService");
        Assert.DoesNotContain(result.Targets, t => t.Label == "NotARealThing");
    }

    [Fact]
    public void JsonSerialization_RoundTrips()
    {
        var original = new AskResult(
            "Q?", QuestionIntent.ComponentExplanation, TargetResolutionKind.Resolved,
            [new KnowledgeNode("A", KnowledgeNodeKind.Method, "Foo", null)],
            "Summary text",
            [new Conclusion("A calls B.", ConclusionStatus.Confirmed, Confidence.High, [EvidenceReference.ForEdge("A", "B", KnowledgeEdgeKind.Calls)], null, ValidationStatus.Validated, [])],
            [], [],
            [], [], [], [], [], [], ValidationStatus.Validated);

        var json = AskResultSerializer.ToJson(original);
        var roundTripped = AskResultSerializer.FromJson(json);

        Assert.NotNull(roundTripped);
        Assert.Equal(original.Question, roundTripped!.Question);
        Assert.Equal(original.Confirmed[0].Statement, roundTripped.Confirmed[0].Statement);
        Assert.DoesNotContain("ApiKey", json);
    }
}
