using Pia.AI.Reasoning;
using Pia.Core.Models;

namespace Pia.AI.Interpretation;

/// <summary>
/// The AI's interpretation of what the analyzed system appears to be for (Phase 6-6-3 §7) — wraps a
/// validated <see cref="Reasoning.Conclusion"/> rather than duplicating its Statement/Status/
/// Confidence/Evidence/Reasoning/ValidationStatus/Warnings fields (Phase 6-6-3 §45). A purpose is
/// never <see cref="ConclusionStatus.Confirmed"/> merely because the AI stated it with confidence —
/// <see cref="EvidenceValidator"/> decided <see cref="Conclusion.Status"/> exactly like it would for
/// any other conclusion.
/// </summary>
public sealed record SystemPurpose(Conclusion Conclusion)
{
    /// <summary>The honest fallback (Phase 6-6-3 §46) when no AI conclusion about purpose could be produced at all.</summary>
    public static SystemPurpose Unavailable(string warning) => new(new Conclusion(
        "The system's purpose could not be determined from the available evidence.",
        ConclusionStatus.Unknown, Confidence.Unknown, [], null, ValidationStatus.Rejected, [warning]));
}
