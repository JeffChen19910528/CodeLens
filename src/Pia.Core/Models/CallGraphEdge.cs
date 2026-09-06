namespace Pia.Core.Models;

/// <summary>
/// One CALLS edge (Phase 4 §2). <paramref name="TargetMethodId"/> is null exactly when
/// <paramref name="ResolutionStatus"/> is <see cref="ResolutionStatus.Unresolved"/> — never a
/// guessed id (Phase 4 §3, §9).
/// </summary>
public sealed record CallGraphEdge(
    string SourceMethodId,
    string? TargetMethodId,
    CallType CallType,
    ResolutionStatus ResolutionStatus,
    Confidence Confidence,
    SourceEvidence Evidence);
