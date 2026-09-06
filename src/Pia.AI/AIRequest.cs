namespace Pia.AI;

/// <summary>
/// A provider-neutral completion request (Phase 6-1 §6). No vendor SDK type (OpenAI, Azure
/// OpenAI, Ollama, ...) appears here or anywhere in this project — a system instruction and a
/// user prompt are just ordered <see cref="AIMessage"/> entries, the same way every major chat
/// API models them, so no separate "SystemInstruction"/"UserPrompt" fields are needed.
/// </summary>
public sealed record AIRequest(
    IReadOnlyList<AIMessage> Messages,
    string? Model = null,
    double? Temperature = null,
    int? MaxOutputTokens = null,
    IReadOnlyDictionary<string, string>? Metadata = null);
