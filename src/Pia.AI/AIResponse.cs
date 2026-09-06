namespace Pia.AI;

/// <summary>A provider-neutral completion result (Phase 6-1 §7).</summary>
public sealed record AIResponse(
    string Content,
    string? Model,
    string Provider,
    AIUsage? Usage = null,
    string? FinishReason = null);
