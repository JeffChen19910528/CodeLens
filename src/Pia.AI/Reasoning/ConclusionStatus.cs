namespace Pia.AI.Reasoning;

/// <summary>
/// The final, validated classification of an AI conclusion (Phase 6-3 §5). This is the AI's
/// claimed status only after <see cref="EvidenceValidator"/> has checked it against the
/// <see cref="Context.EvidenceContext"/> that produced it — never the AI's raw, unverified claim.
/// </summary>
public enum ConclusionStatus
{
    /// <summary>Directly supported by evidence present in the Knowledge Graph / EvidenceContext.</summary>
    Confirmed,

    /// <summary>A reasonable interpretation derived from multiple confirmed facts, but not explicitly stated in source.</summary>
    Inferred,

    /// <summary>Insufficient evidence to determine the answer — a valid, successful result, not an error.</summary>
    Unknown,
}
