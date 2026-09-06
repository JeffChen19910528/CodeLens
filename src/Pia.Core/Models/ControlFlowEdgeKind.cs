namespace Pia.Core.Models;

/// <summary>
/// How execution moves between two <see cref="ControlFlowNode"/>s (Phase 7-4D-3B-1) — deliberately
/// disjoint from <see cref="KnowledgeEdgeKind"/>'s <c>Calls</c>/<c>ExecutesSql</c>/<c>Reads</c>/
/// <c>Writes</c>, which answer "what invokes/accesses what," never "how does control move." A call
/// made inside a branch still gets its own ordinary <c>Calls</c> edge elsewhere in the pipeline; this
/// enum is never combined with or substituted for that one (Phase 7-4D-3A §11, "CALLS vs Control
/// Flow"). This phase establishes the type only — nothing in the current pipeline creates or
/// consumes a <see cref="ControlFlowEdge"/> yet.
/// </summary>
public enum ControlFlowEdgeKind
{
    Branch,
    LoopBack,
    LoopExit,
    Merge,
    ExceptionPath,
}
