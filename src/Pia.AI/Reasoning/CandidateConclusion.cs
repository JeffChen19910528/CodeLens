using Pia.Core.Models;

namespace Pia.AI.Reasoning;

/// <summary>
/// An AI's raw, unverified claim, parsed from its structured JSON response but not yet checked
/// against the <see cref="Context.EvidenceContext"/> (Phase 6-3 §11). This is "candidate
/// reasoning" — it must pass through <see cref="EvidenceValidator"/> before it may be treated as
/// a <see cref="Conclusion"/>.
/// </summary>
public sealed record CandidateConclusion(
    string Statement,
    ConclusionStatus Status,
    Confidence Confidence,
    IReadOnlyList<EvidenceReference> Evidence,
    string? Reasoning);
