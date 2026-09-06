using Pia.AI.Reasoning;

namespace Pia.AI.Documentation;

/// <summary>
/// One generated documentation artifact (Phase 7-1 §1) — a REPRESENTATION layer over an already-
/// validated <see cref="SystemUnderstanding.SystemUnderstanding"/>, never a second analysis engine.
/// <see cref="Id"/> is a deterministic slug (e.g. <c>"document:generic"</c>), never a random GUID.
/// <see cref="Evidence"/> and <see cref="ValidationStatus"/> are always recomputed by
/// <see cref="DocumentValidator"/> from the document's own final, validated
/// <see cref="DocumentSection.Claims"/>/<see cref="DocumentSection.Artifacts"/> (recursively through
/// <see cref="DocumentSection.ChildSections"/>) — there is no independent field that could disagree
/// with what the sections actually contain.
/// </summary>
public sealed record Document(
    string Id,
    string Title,
    DocumentType DocumentType,
    IReadOnlyList<DocumentSection> Sections,
    IReadOnlyList<EvidenceReference> Evidence,
    IReadOnlyList<string> Warnings,
    ValidationStatus ValidationStatus,
    bool IsTruncated,
    string? TruncationReason);
