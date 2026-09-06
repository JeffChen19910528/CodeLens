using Pia.Core.Models;

namespace Pia.AI.Context;

/// <summary>
/// A citable, evidence-backed fact — one per included node/edge that actually carries
/// <see cref="SourceEvidence"/> (Phase 6-2 §12). <paramref name="Confidence"/> is null when the
/// originating fact (a node) carries none; it is never invented.
/// </summary>
public sealed record EvidenceItem(
    string SymbolId,
    string? SourceFile,
    int? LineStart,
    int? LineEnd,
    string Description,
    Confidence? Confidence);
