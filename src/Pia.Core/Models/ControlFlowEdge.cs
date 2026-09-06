namespace Pia.Core.Models;

/// <summary>
/// One control-flow relationship between two <see cref="ControlFlowNode"/>s (Phase 7-4D-3B-1),
/// identified by id rather than embedding the node objects themselves — the same source-id/target-id
/// convention every other Core relationship model already uses (<see cref="DatabaseRelationship"/>,
/// <see cref="CallGraphEdge"/>, <see cref="ExecutionPathStep"/>). Deliberately distinct from
/// <see cref="CallGraphEdge"/> (which answers "which method invokes which method") and from
/// <see cref="ExecutionPath"/> (which answers "what structural execution/data-access chain can be
/// traversed") — <see cref="ControlFlowEdge"/> answers only "how does execution move between
/// control-flow constructs" (Phase 7-4D-3A §11-§12). This phase establishes the type only: nothing
/// in the current pipeline creates or consumes a <see cref="ControlFlowEdge"/> yet.
/// </summary>
public sealed record ControlFlowEdge(string SourceNodeId, string TargetNodeId, ControlFlowEdgeKind Kind, SourceEvidence Evidence);
