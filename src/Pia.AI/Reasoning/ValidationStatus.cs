namespace Pia.AI.Reasoning;

/// <summary>
/// What <see cref="EvidenceValidator"/> did to an AI's raw claim (Phase 6-3 §23) — distinct from
/// <see cref="ConclusionStatus"/>, which is the resulting classification. A conclusion is never
/// silently discarded: even a fully <see cref="Rejected"/> claim still appears in
/// <see cref="ReasoningResult.Conclusions"/>, forced to <see cref="ConclusionStatus.Unknown"/>,
/// with a warning explaining why.
/// </summary>
public enum ValidationStatus
{
    /// <summary>Every cited evidence reference exists and supports the claimed status as-is.</summary>
    Validated,

    /// <summary>Evidence exists but does not fully support the claimed status/confidence, so it was lowered.</summary>
    Downgraded,

    /// <summary>The claim cited evidence that does not exist in the supplied context, or cited none at all.</summary>
    Rejected,
}
