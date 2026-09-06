namespace Pia.Core.Models;

/// <summary>
/// The unified, parser-neutral software fact graph (Phase 5). Built purely by materializing
/// facts already established by Phase 1-4 — no re-parsing, no AI reasoning, no inferred business
/// meaning. Round-trips through JSON without loss (Phase 5 §14).
/// </summary>
/// <param name="ControlFlowNodes">
/// Basic control-flow evidence (Phase 7-4D-3B-2B), carried forward verbatim from
/// <see cref="CodeAnalysisResult.ControlFlowNodes"/> — reusing the exact same
/// <see cref="ControlFlowNode"/> records, never converted into <see cref="KnowledgeNode"/>. This is
/// deliberately a separate list from <see cref="Nodes"/>, not merged into it: every existing
/// traversal in this codebase (<c>KnowledgeGraphQuery.FindPath</c>/<c>GetReachable</c>,
/// <c>KnowledgeGraphContextBuilder</c>'s BFS) follows <em>every</em> outgoing edge in
/// <see cref="Edges"/> with no kind filtering at all — mixing control-flow edges into that list
/// would silently corrupt every existing path/reachability query (a BFS could wander from a method
/// into a <c>Decision</c>/<c>TrueBranch</c> node as if it were an ordinary call target). Keeping
/// control flow in its own lists guarantees <see cref="Nodes"/>/<see cref="Edges"/>-based semantics
/// (CALLS, ExecutesSql, Reads, Writes, DependsOn, Contains, Declares, Implements, Inherits,
/// ForeignKey, and every existing query built on them) are byte-for-byte unchanged.
/// </param>
/// <param name="ControlFlowEdges">The <see cref="ControlFlowEdge"/> counterpart of <paramref name="ControlFlowNodes"/> — see its own remarks for why it is never merged into <see cref="Edges"/>.</param>
public sealed record KnowledgeGraph(
    IReadOnlyList<KnowledgeNode> Nodes,
    IReadOnlyList<KnowledgeEdge> Edges,
    IReadOnlyList<ControlFlowNode> ControlFlowNodes,
    IReadOnlyList<ControlFlowEdge> ControlFlowEdges);
