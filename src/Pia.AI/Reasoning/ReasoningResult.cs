namespace Pia.AI.Reasoning;

/// <summary>
/// The final output of <see cref="AIReasoningEngine"/> (Phase 6-3 §9) — an interpretation
/// artifact, never a Knowledge Graph fact. Not persisted under <c>analysis/</c> as a sibling of
/// <c>knowledge-graph.json</c>; if debugged to disk, it belongs under a clearly separate location
/// such as <c>analysis/ai-reasoning/</c> so it can never be mistaken for static-analysis output.
/// <see cref="ValidationStatus"/> here is an aggregate over <see cref="Conclusions"/>: Validated
/// only if every conclusion validated cleanly; Rejected only if none did; Downgraded otherwise.
/// </summary>
public sealed record ReasoningResult(
    string Answer,
    IReadOnlyList<Conclusion> Conclusions,
    IReadOnlyList<EvidenceReference> Evidence,
    IReadOnlyList<string> Warnings,
    ValidationStatus ValidationStatus);
