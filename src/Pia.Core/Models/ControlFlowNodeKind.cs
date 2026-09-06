namespace Pia.Core.Models;

/// <summary>
/// Kind of a source-level control-flow construct (Phase 7-4D-3B-1) — the smallest taxonomy
/// sufficient to eventually represent decision/branch/merge/loop/exception/return/throw structure,
/// once a future analyzer phase actually produces <see cref="ControlFlowNode"/> instances. This
/// phase establishes the type only; nothing in the current pipeline creates or consumes one yet.
/// Deliberately excludes <c>Start</c>/<c>End</c>/<c>Break</c>/<c>Continue</c>/<c>Action</c>: a
/// loop/decision's start and end are already expressed by which <see cref="ControlFlowEdge"/>s
/// point at a node, an "activity" is already representable by an existing <c>Method</c>/
/// <c>SqlStatement</c> knowledge node, and <c>Break</c>/<c>Continue</c> are better represented
/// through a future edge/evidence choice than a first-class node — expanding this enum further is a
/// decision for whichever future phase actually extracts that evidence and discovers it is
/// insufficient, not a speculative one made here.
///
/// <see cref="CaseBranch"/> (Phase 8-9) is the one addition since Phase 7-4D-3B-1's original
/// "a switch case needs no dedicated node kind" assumption — that assumption did not survive
/// contact with a concrete consumer: <c>ActivityDiagramDocumentGenerator</c> already hard-codes
/// "Yes"/"No" edge labels specifically for a <see cref="ControlFlowEdgeKind.Branch"/> edge landing
/// on <see cref="TrueBranch"/>/<see cref="FalseBranch"/> (Phase 7-4D-3C) — reusing either of those
/// two binary-branch kinds for an N-ary switch case/arm would make every switch case's edge render
/// as a fabricated boolean "Yes", a genuine, concrete ambiguity, not a style preference. No new edge
/// kind was needed: a switch's own decision point reuses <see cref="Decision"/> (its
/// <see cref="ControlFlowNode.Condition"/> holds the governing expression, not necessarily
/// boolean — the same non-boolean reuse Phase 8-2's <see cref="LoopStart"/> already established),
/// <see cref="ControlFlowEdgeKind.Branch"/> connects it to each <see cref="CaseBranch"/> exactly
/// like it already connects <see cref="Decision"/> to <see cref="TrueBranch"/>/<see cref="FalseBranch"/>,
/// and non-terminal cases converge on an ordinary <see cref="Merge"/> exactly like if/else already
/// does. <c>default</c> and a switch-expression's discard <c>_</c> arm are both represented as an
/// ordinary <see cref="CaseBranch"/> too — distinguished only by their own real, source-derived
/// <see cref="ControlFlowNode.Condition"/> text ("default", "_"), never a further dedicated kind.
/// </summary>
public enum ControlFlowNodeKind
{
    Decision,
    TrueBranch,
    FalseBranch,
    Merge,
    LoopStart,
    LoopBody,
    LoopExit,
    TryBlock,
    CatchBlock,
    Finally,
    Return,
    Throw,
    CaseBranch,
}
