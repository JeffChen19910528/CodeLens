using Pia.AI.Prompts;

namespace Pia.AI.Context;

/// <summary>
/// Combines the centralized <see cref="EvidenceBasedSystemPrompt"/>, a serialized
/// <see cref="EvidenceContext"/>, and the caller's question into one deterministic
/// <see cref="AIRequest"/> (Phase 6-2 §20). This is the one place those three pieces are ever
/// assembled — nothing else in the codebase should build an evidence-reasoning
/// <see cref="AIRequest"/> by hand.
/// </summary>
public static class AIRequestBuilder
{
    public static AIRequest Build(
        string userQuestion,
        EvidenceContext context,
        string? model = null,
        double? temperature = null,
        int? maxOutputTokens = null,
        string? systemPrompt = null)
    {
        var messages = new List<AIMessage>
        {
            new(AIMessageRole.System, systemPrompt ?? EvidenceBasedSystemPrompt.Text),
            new(AIMessageRole.User, EvidenceContextSerializer.ToJson(context)),
            new(AIMessageRole.User, userQuestion),
        };

        return new AIRequest(messages, model, temperature, maxOutputTokens);
    }
}
