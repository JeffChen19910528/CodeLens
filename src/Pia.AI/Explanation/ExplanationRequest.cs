using Pia.AI.Context;

namespace Pia.AI.Explanation;

/// <summary>
/// The resolved, ready-to-reason-over request built after <see cref="TargetResolver"/> succeeds
/// (Phase 6-4 §8) — <see cref="TargetNodeId"/>/<see cref="TargetName"/> are always the resolved
/// node's <c>Id</c>/<c>Label</c>, never a second identity. <see cref="ContextOptions"/> reuses
/// <see cref="ContextRequest"/> as-is; this type adds nothing to context traversal.
/// </summary>
public sealed record ExplanationRequest(
    string TargetNodeId,
    string TargetName,
    string Question,
    ContextRequest ContextOptions);
