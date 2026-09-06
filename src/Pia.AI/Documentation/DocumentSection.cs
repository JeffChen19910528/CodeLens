namespace Pia.AI.Documentation;

/// <summary>
/// One logical section of a <see cref="Document"/> (Phase 7-1 §2). <see cref="Order"/> is always
/// assigned by the generator in a fixed sequence (never inferred from insertion/dictionary order),
/// and <see cref="Id"/> is a deterministic slug (e.g. <c>"database-objects"</c>) — never a random
/// GUID or a timestamp-derived value. <see cref="Summary"/> is free-form descriptive text for
/// content that is a computed aggregate about the analysis itself (e.g. "System Structure" counts,
/// "Evidence Coverage" statistics, or the "Warnings" roll-up) rather than a per-fact
/// <see cref="DocumentClaim"/> — a pure statistic has nothing to validate an evidence reference
/// against, so it deliberately never goes through <see cref="DocumentValidator"/> as a claim.
/// <see cref="ChildSections"/> exists for a future richer document type (e.g. SA/SD needing
/// subsections); every section <see cref="GenericDocumentGenerator"/> produces in Phase 7-1 is flat
/// (an empty list here).
/// </summary>
public sealed record DocumentSection(
    string Id,
    string Title,
    int Order,
    string? Summary,
    IReadOnlyList<DocumentClaim> Claims,
    IReadOnlyList<DocumentSection> ChildSections,
    IReadOnlyList<DocumentArtifact> Artifacts);
