namespace Pia.Core.Models;

/// <summary>The method-level call graph (Phase 4 §2). Supports cycles — no acyclicity is assumed anywhere over this shape (Phase 4 §10).</summary>
public sealed record CallGraph(
    IReadOnlyList<CallGraphNode> Nodes,
    IReadOnlyList<CallGraphEdge> Edges);
