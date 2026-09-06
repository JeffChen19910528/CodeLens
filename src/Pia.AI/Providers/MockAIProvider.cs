namespace Pia.AI.Providers;

/// <summary>
/// Deterministic, network-free <see cref="IAIProvider"/> for tests (Phase 6-1 §9). Every request
/// it receives is recorded in <see cref="ReceivedRequests"/> so a test can assert on exactly what
/// was sent (e.g. that the evidence context ended up in the request), without needing a real AI
/// API anywhere in the test suite.
/// </summary>
public sealed class MockAIProvider(Func<AIRequest, string>? responder = null) : IAIProvider
{
    public string Name => "Mock";

    public List<AIRequest> ReceivedRequests { get; } = [];

    public Task<AIResponse> CompleteAsync(AIRequest request, CancellationToken cancellationToken = default)
    {
        ReceivedRequests.Add(request);

        var content = responder is not null
            ? responder(request)
            : $"[mock response to {request.Messages.Count} message(s)]";

        return Task.FromResult(new AIResponse(content, request.Model, Name, Usage: null, FinishReason: "stop"));
    }
}
