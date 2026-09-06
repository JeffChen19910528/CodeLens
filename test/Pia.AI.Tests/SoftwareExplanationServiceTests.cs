using Pia.AI.Explanation;
using Pia.AI.Providers;
using Pia.AI.Reasoning;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;

namespace Pia.AI.Tests;

/// <summary>Covers Phase 6-4 §11, §24: orchestration through <see cref="SoftwareExplanationService"/> with a mock provider.</summary>
public class SoftwareExplanationServiceTests
{
    private static Core.Models.KnowledgeGraph SampleGraph() => Graph(
        [Node("A", KnowledgeNodeKind.Method), Node("B", KnowledgeNodeKind.Method)],
        [Edge("A", "B", KnowledgeEdgeKind.Calls)]);

    private static SoftwareExplanationService ServiceWith(string mockJson) =>
        new(new AIReasoningEngine(new MockAIProvider(_ => mockJson)));

    [Fact]
    public void BuildRequest_UsesResolvedNodeIdentity_AndCentralizedQuestion()
    {
        var node = new KnowledgeNode("A", KnowledgeNodeKind.Method, "Foo", null);

        var request = SoftwareExplanationService.BuildRequest(node);

        Assert.Equal("A", request.TargetNodeId);
        Assert.Equal("Foo", request.TargetName);
        Assert.Equal(Prompts.SoftwareExplanationQuestion.Text, request.Question);
        Assert.Equal("A", request.ContextOptions.TargetNodeId);
    }

    [Fact]
    public async Task NotFoundTarget_ReturnsNotFoundResult_NoReasoningAttempted()
    {
        var service = ServiceWith("""{ "answer": "x", "conclusions": [] }""");

        var result = await service.ExplainAsync(SampleGraph(), "DoesNotExist");

        Assert.Equal(TargetResolutionKind.NotFound, result.ResolutionStatus);
        Assert.Null(result.TargetNodeId);
        Assert.Empty(result.Confirmed);
    }

    [Fact]
    public async Task AmbiguousTarget_ReturnsCandidates_NoReasoningAttempted()
    {
        var graph = Graph(
            [Node("A", KnowledgeNodeKind.Method, "Foo"), Node("B", KnowledgeNodeKind.Method, "Foo")], []);
        var service = ServiceWith("""{ "answer": "x", "conclusions": [] }""");

        var result = await service.ExplainAsync(graph, "Foo");

        Assert.Equal(TargetResolutionKind.Ambiguous, result.ResolutionStatus);
        Assert.Equal(2, result.Candidates.Count);
    }

    [Fact]
    public async Task ResolvedTarget_ProducesConfirmedConclusion_WhenEvidenceSupportsIt()
    {
        var service = ServiceWith("""
            { "answer": "A calls B.", "conclusions": [
              { "statement": "A calls B.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "A", "edgeTargetId": "B", "edgeKind": "Calls" } ] }
            ]}
            """);

        var result = await service.ExplainAsync(SampleGraph(), "A");

        Assert.Equal(TargetResolutionKind.Resolved, result.ResolutionStatus);
        Assert.Equal("A", result.TargetNodeId);
        var conclusion = Assert.Single(result.Confirmed);
        Assert.Equal(ValidationStatus.Validated, conclusion.ValidationStatus);
        Assert.Equal("A calls B.", result.Summary);
    }

    [Fact]
    public async Task MixedConfirmedInferredUnknown_ArePartitionedCorrectly()
    {
        var service = ServiceWith("""
            { "answer": "Mixed.", "conclusions": [
              { "statement": "A calls B.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "A", "edgeTargetId": "B", "edgeKind": "Calls" } ] },
              { "statement": "Layered design.", "status": "Inferred", "confidence": "Medium",
                "evidence": [ { "nodeId": "A" } ] },
              { "statement": "Unclear if X happens.", "status": "Unknown", "confidence": "Unknown", "evidence": [] }
            ]}
            """);

        var result = await service.ExplainAsync(SampleGraph(), "A");

        Assert.Single(result.Confirmed);
        Assert.Single(result.Inferred);
        Assert.Single(result.Unknown);
    }

    [Fact]
    public async Task HallucinatedConclusion_IsNotConfirmed_SummaryFallsBackAndWarns()
    {
        var service = ServiceWith("""
            { "answer": "A calls PaymentService, so payments are authorized here.", "conclusions": [
              { "statement": "A calls PaymentService.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "PaymentService" } ] }
            ]}
            """);

        var result = await service.ExplainAsync(SampleGraph(), "A");

        Assert.Empty(result.Confirmed);
        Assert.Single(result.Unknown);
        Assert.NotEmpty(result.Warnings);
        Assert.NotEqual(ValidationStatus.Validated, result.ValidationStatus);
        // The unvalidated AI answer must not be presented verbatim as the summary.
        Assert.DoesNotContain("payments are authorized", result.Summary);
    }

    [Fact]
    public async Task InvalidTargetEvidence_ProviderFailure_DoesNotThrow()
    {
        var service = new SoftwareExplanationService(new AIReasoningEngine(new ThrowingProvider()));

        var result = await service.ExplainAsync(SampleGraph(), "A");

        Assert.Equal(TargetResolutionKind.Resolved, result.ResolutionStatus);
        Assert.Empty(result.Confirmed);
        Assert.NotEmpty(result.Warnings);
        Assert.Equal(ValidationStatus.Rejected, result.ValidationStatus);
    }

    [Fact]
    public async Task MalformedAiJson_DoesNotThrow_ProducesWarning()
    {
        var service = ServiceWith("not valid json");

        var result = await service.ExplainAsync(SampleGraph(), "A");

        Assert.Empty(result.Confirmed);
        Assert.NotEmpty(result.Warnings);
    }

    private sealed class ThrowingProvider : IAIProvider
    {
        public string Name => "Throwing";
        public Task<AIResponse> CompleteAsync(AIRequest request, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("simulated failure");
    }
}
