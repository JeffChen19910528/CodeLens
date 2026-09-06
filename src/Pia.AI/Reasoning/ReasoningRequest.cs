using Pia.AI.Context;

namespace Pia.AI.Reasoning;

/// <summary>
/// Everything needed to reason over one <see cref="EvidenceContext"/> (Phase 6-3 §10). Operates
/// purely at the AI/evidence level — no Roslyn or ScriptDom type reaches this far up the pipeline.
/// </summary>
public sealed record ReasoningRequest(
    string Question,
    EvidenceContext Context,
    string? AdditionalInstructions = null,
    string? Model = null,
    double? Temperature = null,
    int? MaxOutputTokens = null);
