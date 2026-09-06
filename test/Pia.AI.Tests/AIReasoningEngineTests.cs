using Pia.AI.Context;
using Pia.AI.Providers;
using Pia.AI.Reasoning;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;

namespace Pia.AI.Tests;

/// <summary>Covers Phase 6-3 §22 mock-AI scenarios end to end through <see cref="AIReasoningEngine"/>.</summary>
public class AIReasoningEngineTests
{
    private static EvidenceContext SimpleContext() => KnowledgeGraphContextBuilder.Build(
        Graph(
            [Node("A", KnowledgeNodeKind.Method), Node("B", KnowledgeNodeKind.Method)],
            [Edge("A", "B", KnowledgeEdgeKind.Calls)]),
        ContextRequest.ForNode("A"));

    private static async Task<ReasoningResult> RunAsync(string mockJson)
    {
        var engine = new AIReasoningEngine(new MockAIProvider(_ => mockJson));
        return await engine.ReasonAsync(new ReasoningRequest("Does A call B?", SimpleContext()));
    }

    [Fact]
    public async Task ValidConfirmedConclusion_IsValidated()
    {
        var result = await RunAsync("""
            { "answer": "Yes.", "conclusions": [
              { "statement": "A calls B.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "A", "edgeTargetId": "B", "edgeKind": "Calls" } ] }
            ]}
            """);

        var conclusion = Assert.Single(result.Conclusions);
        Assert.Equal(ConclusionStatus.Confirmed, conclusion.Status);
        Assert.Equal(ValidationStatus.Validated, conclusion.ValidationStatus);
        Assert.Equal(ValidationStatus.Validated, result.ValidationStatus);
    }

    [Fact]
    public async Task ValidInferredConclusion_IsValidated()
    {
        var result = await RunAsync("""
            { "answer": "Likely layered.", "conclusions": [
              { "statement": "Layered architecture.", "status": "Inferred", "confidence": "Medium",
                "evidence": [ { "edgeSourceId": "A", "edgeTargetId": "B", "edgeKind": "Calls" } ] }
            ]}
            """);

        Assert.Equal(ConclusionStatus.Inferred, result.Conclusions.Single().Status);
    }

    [Fact]
    public async Task ValidUnknownConclusion_IsAccepted_NotTreatedAsError()
    {
        var result = await RunAsync("""
            { "answer": "Cannot determine.", "conclusions": [
              { "statement": "Payment authorization occurs.", "status": "Unknown", "confidence": "Unknown", "evidence": [] }
            ]}
            """);

        Assert.Equal(ConclusionStatus.Unknown, result.Conclusions.Single().Status);
        Assert.Equal(ValidationStatus.Rejected, result.Conclusions.Single().ValidationStatus);
    }

    [Fact]
    public async Task UnsupportedConfirmedConclusion_IsDowngraded()
    {
        var result = await RunAsync("""
            { "answer": "A pays vendors.", "conclusions": [
              { "statement": "A pays vendors.", "status": "Confirmed", "confidence": "High", "evidence": [] }
            ]}
            """);

        var conclusion = result.Conclusions.Single();
        Assert.Equal(ConclusionStatus.Unknown, conclusion.Status);
        Assert.NotEmpty(conclusion.Warnings);
    }

    [Fact]
    public async Task NonexistentNodeEvidence_IsRejected()
    {
        var result = await RunAsync("""
            { "answer": "x", "conclusions": [
              { "statement": "A depends on PaymentService.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "PaymentService" } ] }
            ]}
            """);

        Assert.Equal(ConclusionStatus.Unknown, result.Conclusions.Single().Status);
        Assert.Equal(ValidationStatus.Rejected, result.ValidationStatus);
    }

    [Fact]
    public async Task NonexistentEdgeEvidence_IsRejected()
    {
        var result = await RunAsync("""
            { "answer": "x", "conclusions": [
              { "statement": "A writes to dbo.Payments.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "A", "edgeTargetId": "dbo.Payments", "edgeKind": "Writes" } ] }
            ]}
            """);

        Assert.Equal(ConclusionStatus.Unknown, result.Conclusions.Single().Status);
    }

    [Fact]
    public async Task MalformedJson_DoesNotThrow_AndReportsAWarning()
    {
        var result = await RunAsync("this is not { valid json at all");

        Assert.Empty(result.Conclusions);
        Assert.NotEmpty(result.Warnings);
        Assert.Equal(ValidationStatus.Rejected, result.ValidationStatus);
    }

    [Fact]
    public async Task MissingRequiredFields_SkipsThatConclusion_WithWarning()
    {
        var result = await RunAsync("""
            { "answer": "x", "conclusions": [
              { "status": "Confirmed", "confidence": "High", "evidence": [] }
            ]}
            """);

        Assert.Empty(result.Conclusions);
        Assert.Contains(result.Warnings, w => w.Contains("statement"));
    }

    [Fact]
    public async Task EmptyConclusions_IsAValidResult_NotAnError()
    {
        var result = await RunAsync("""{ "answer": "Nothing to conclude.", "conclusions": [] }""");

        Assert.Empty(result.Conclusions);
        Assert.Empty(result.Warnings);
        Assert.Equal(ValidationStatus.Validated, result.ValidationStatus);
    }

    [Fact]
    public async Task MultipleConclusions_AreAllProcessed()
    {
        var result = await RunAsync("""
            { "answer": "x", "conclusions": [
              { "statement": "A calls B.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "A", "edgeTargetId": "B", "edgeKind": "Calls" } ] },
              { "statement": "B is a leaf.", "status": "Inferred", "confidence": "Low",
                "evidence": [ { "nodeId": "B" } ] }
            ]}
            """);

        Assert.Equal(2, result.Conclusions.Count);
    }

    [Fact]
    public async Task MixedValidAndInvalidConclusions_ProcessedIndependently()
    {
        var result = await RunAsync("""
            { "answer": "x", "conclusions": [
              { "statement": "A calls B.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "edgeSourceId": "A", "edgeTargetId": "B", "edgeKind": "Calls" } ] },
              { "statement": "A calls PaymentService.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "PaymentService" } ] }
            ]}
            """);

        Assert.Equal(2, result.Conclusions.Count);
        Assert.Contains(result.Conclusions, c => c.Status == ConclusionStatus.Confirmed && c.ValidationStatus == ValidationStatus.Validated);
        Assert.Contains(result.Conclusions, c => c.Status == ConclusionStatus.Unknown && c.ValidationStatus == ValidationStatus.Rejected);
        Assert.Equal(ValidationStatus.Downgraded, result.ValidationStatus);
    }

    [Fact]
    public async Task ProviderFailure_ProducesARejectedResult_DoesNotThrow()
    {
        var failingProvider = new ThrowingProvider();
        var engine = new AIReasoningEngine(failingProvider);

        var result = await engine.ReasonAsync(new ReasoningRequest("Q", SimpleContext()));

        Assert.Empty(result.Conclusions);
        Assert.Equal(ValidationStatus.Rejected, result.ValidationStatus);
        Assert.NotEmpty(result.Warnings);
    }

    private sealed class ThrowingProvider : IAIProvider
    {
        public string Name => "Throwing";
        public Task<AIResponse> CompleteAsync(AIRequest request, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("simulated provider failure");
    }
}
