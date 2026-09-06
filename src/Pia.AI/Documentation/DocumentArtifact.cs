namespace Pia.AI.Documentation;

/// <summary>
/// Generated non-prose material attached to a <see cref="DocumentSection"/> (Phase 7-1 §5) — a
/// future-compatible abstraction only; <see cref="GenericDocumentGenerator"/> (Phase 7-1) never
/// produces one (no diagram generation exists yet), but <see cref="DocumentValidator"/> already
/// enforces that any artifact claiming to represent factual system structure carries traceable
/// <see cref="Evidence"/> (Phase 7-1 §8 Rule 8), so a future diagram generator has a real trust
/// boundary to plug into from day one.
/// </summary>
public sealed record DocumentArtifact(
    string Id,
    string Title,
    DocumentArtifactKind Kind,
    string Content,
    IReadOnlyList<DocumentEvidence> Evidence,
    IReadOnlyList<string> Warnings);
