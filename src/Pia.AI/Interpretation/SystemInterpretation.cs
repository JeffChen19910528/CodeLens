using Pia.AI.Reasoning;

namespace Pia.AI.Interpretation;

/// <summary>
/// The final output of Phase 6-6-3 — an AI interpretation of a <see cref="Ask.SystemOverviewContextBuilder"/>-
/// derived <see cref="Context.EvidenceContext"/>, validated exactly like any other AI reasoning
/// output (Phase 6-6-3 §6). <see cref="Confirmed"/>/<see cref="Inferred"/>/<see cref="Unknown"/> are
/// always a deterministic partition of every validated <see cref="Conclusion"/> reachable from
/// <see cref="Purpose"/>/<see cref="FunctionalAreas"/>/<see cref="BusinessConcepts"/>/
/// <see cref="ArchitecturalObservations"/> by <see cref="Conclusion.Status"/> — there is no
/// independent code path that could ever make these lists inconsistent with those (Phase 6-6-3 §44).
/// </summary>
public sealed record SystemInterpretation(
    string? Project,
    SystemPurpose? Purpose,
    IReadOnlyList<FunctionalArea> FunctionalAreas,
    IReadOnlyList<BusinessConceptCandidate> BusinessConcepts,
    IReadOnlyList<ArchitecturalObservation> ArchitecturalObservations,
    IReadOnlyList<Conclusion> Confirmed,
    IReadOnlyList<Conclusion> Inferred,
    IReadOnlyList<Conclusion> Unknown,
    IReadOnlyList<EvidenceReference> Evidence,
    IReadOnlyList<string> Warnings,
    ValidationStatus ValidationStatus,
    bool IsTruncated,
    string? TruncationReason)
{
    /// <summary>
    /// The honest fallback (Phase 6-6-3 §46/§48) for "no AI provider configured", a provider
    /// failure, or any other case where no interpretation could be produced at all. Never
    /// fabricates a purpose or any other field — everything empty/Unknown, with the reason recorded
    /// in <see cref="Warnings"/>.
    /// </summary>
    public static SystemInterpretation Unavailable(string? project, string warning, bool isTruncated = false, string? truncationReason = null) =>
        new(project, null, [], [], [], [], [], [], [], [warning], ValidationStatus.Rejected, isTruncated, truncationReason);
}
