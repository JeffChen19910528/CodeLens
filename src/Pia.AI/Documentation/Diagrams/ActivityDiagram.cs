using Pia.Core.Models;

namespace Pia.AI.Documentation.Diagrams;

/// <summary>
/// One evidence-backed Activity Diagram, scoped to exactly one method's control-flow evidence
/// (Phase 7-4D-3C) — a thin grouping container over the exact <see cref="ControlFlowNode"/>/
/// <see cref="ControlFlowEdge"/> records <see cref="SystemUnderstanding.StructuralSystemModel.ControlFlowNodes"/>/
/// <see cref="SystemUnderstanding.StructuralSystemModel.ControlFlowEdges"/> already expose (Phase
/// 7-4D-3B-2C) — neither a node nor an edge is copied into a new field or a new shape, deliberately
/// avoiding a second representation of control-flow evidence. <see cref="MethodId"/> is recovered
/// from the existing <c>"{methodId}#cf:{sequence}"</c> id convention <c>ControlFlowExtractor</c>
/// already established (Phase 7-4D-3B-2A) — never rediscovered via a new traversal.
/// <see cref="HasBranching"/> is a pure derived fact (whether any
/// <see cref="ControlFlowNodeKind.Decision"/> node exists in <see cref="Nodes"/>) — a method with
/// only <see cref="ControlFlowNodeKind.Return"/> evidence (like samples/OrderSystem's own methods)
/// is still a valid diagram, honestly reporting no branching rather than fabricating a Decision.
/// </summary>
public sealed record ActivityDiagram(string MethodId, IReadOnlyList<ControlFlowNode> Nodes, IReadOnlyList<ControlFlowEdge> Edges, bool HasBranching);
