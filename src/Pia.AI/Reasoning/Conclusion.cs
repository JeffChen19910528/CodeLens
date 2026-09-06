using Pia.Core.Models;

namespace Pia.AI.Reasoning;

/// <summary>
/// One validated AI conclusion (Phase 6-3 §8). <see cref="Confidence"/> deliberately reuses
/// <see cref="Pia.Core.Models.Confidence"/> (High/Medium/Low/Unknown) rather than a new
/// "ConclusionConfidence" enum — the value sets are identical, and the spec's own instruction to
/// reuse existing evidence models rather than duplicate them applies just as well to confidence.
/// <see cref="Status"/> and <see cref="Confidence"/> here are always the post-validation values —
/// see <see cref="ValidationStatus"/> for whether they match what the AI originally claimed.
/// </summary>
public sealed record Conclusion(
    string Statement,
    ConclusionStatus Status,
    Confidence Confidence,
    IReadOnlyList<EvidenceReference> Evidence,
    string? Reasoning,
    ValidationStatus ValidationStatus,
    IReadOnlyList<string> Warnings);
