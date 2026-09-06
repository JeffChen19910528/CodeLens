namespace Pia.Core.Models;

/// <summary>
/// One fact-graph edge (Phase 5 §3, §9, §10, §11). <paramref name="TargetId"/> is null exactly
/// when <paramref name="ResolutionStatus"/> is <see cref="ResolutionStatus.Unresolved"/> — the
/// edge is still recorded (never dropped) so an unresolved relationship stays visible rather than
/// silently vanishing. <paramref name="Confidence"/> and <paramref name="Evidence"/> are always
/// copied verbatim from whichever earlier-phase fact produced this edge — graph construction
/// itself never manufactures or upgrades confidence.
/// </summary>
public sealed record KnowledgeEdge(
    string SourceId,
    string? TargetId,
    KnowledgeEdgeKind Kind,
    Confidence Confidence,
    ResolutionStatus ResolutionStatus,
    SourceEvidence? Evidence);
