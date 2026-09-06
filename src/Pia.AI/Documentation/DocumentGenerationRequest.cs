namespace Pia.AI.Documentation;

/// <summary>
/// Bounded settings for document generation (Phase 7-1 §6), mirroring the plain-positional-record
/// style every other <c>*Request</c> type in <c>Pia.AI</c> already uses (<c>ContextRequest</c>,
/// <c>SystemInterpretationRequest</c>, <c>BusinessProcessRequest</c>) rather than adding a throwing
/// constructor no sibling type has. Deliberately has no <c>OutputFormat</c> field — Markdown vs.
/// JSON is a rendering concern handled by <see cref="DocumentFormatter"/>/<see cref="DocumentSerializer"/>
/// after generation, not something that changes what a <see cref="Document"/> contains, so a field
/// with no effect on generation was left out rather than added as a decorative no-op. The three
/// <c>Maximum*</c> limits are enforced independently per section by
/// <see cref="GenericDocumentGenerator"/> (which clamps a non-positive value to a safe minimum
/// rather than throwing — "validate arguments" here means "never let a bad limit produce unbounded
/// output," matching this codebase's everywhere-else preference for degrading gracefully over
/// throwing to the caller) — an unbounded project must never produce an unbounded document.
/// </summary>
public sealed record DocumentGenerationRequest(
    DocumentType Type = DocumentType.Generic,
    bool IncludeEvidence = true,
    bool IncludeUnknowns = true,
    bool IncludeInferred = true,
    int MaximumSections = 20,
    int MaximumClaims = 200,
    int MaximumArtifacts = 20);
