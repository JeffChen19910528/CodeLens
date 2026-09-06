namespace Pia.AI;

/// <summary>Token usage, if the provider reports it (Phase 6-1 §7) — every field is optional since not all providers expose usage.</summary>
public sealed record AIUsage(int? PromptTokens, int? CompletionTokens, int? TotalTokens);
