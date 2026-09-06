namespace Pia.AI;

/// <summary>
/// A provider-independent AI completion source (Phase 6-1 §5). Implementations must not leak
/// vendor SDK types through this surface — everything crosses the boundary as
/// <see cref="AIRequest"/>/<see cref="AIResponse"/>.
/// </summary>
public interface IAIProvider
{
    /// <summary>A short, human-readable provider name (e.g. "Mock", "OpenAI") — echoed onto <see cref="AIResponse.Provider"/>.</summary>
    string Name { get; }

    Task<AIResponse> CompleteAsync(AIRequest request, CancellationToken cancellationToken = default);
}
