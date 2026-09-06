using Pia.Core.Models;

namespace Pia.AI.Context;

/// <summary>
/// One <see cref="KnowledgeEdge"/> included in an <see cref="EvidenceContext"/>, copied verbatim.
/// <paramref name="TargetId"/>/<paramref name="ResolutionStatus"/> preserve exactly what the
/// Knowledge Graph recorded — an unresolved edge (null target) stays unresolved here too; this
/// layer never guesses a target to make the context look more complete (Phase 6-2 §16).
/// </summary>
public sealed record EvidenceContextEdge(
    string SourceId,
    string? TargetId,
    KnowledgeEdgeKind Kind,
    Confidence Confidence,
    ResolutionStatus ResolutionStatus,
    SourceEvidence? Evidence);
