namespace Pia.AI.Context;

/// <summary>
/// A structured description of what evidence to gather for a target (Phase 6-2 §14) — the
/// query-driven predecessor a future natural-language layer can resolve down to. All limits have
/// safe defaults (Phase 6-2 §15); pass smaller values for a tighter context.
/// </summary>
public sealed record ContextRequest(
    string TargetNodeId,
    int RelatedNodeDepth = 5,
    bool IncludeIncoming = true,
    bool IncludeOutgoing = true,
    bool IncludePaths = true,
    int MaxNodes = 200,
    int MaxEdges = 400,
    int MaxEvidenceItems = 200,
    int MaxPaths = 10)
{
    public static ContextRequest ForNode(string nodeId) => new(nodeId);
}
