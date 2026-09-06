using Pia.AI.Context;
using Pia.AI.Reasoning;
using Pia.Core.Models;

namespace Pia.AI.SystemUnderstanding;

/// <summary>
/// A deterministic projection of a <see cref="KnowledgeGraph"/> (Phase 6-6-2 §7) — every list here
/// is a filtered/grouped *view* of existing nodes and edges, never a recomputation. Reuses
/// <see cref="KnowledgeNode"/>/<see cref="KnowledgeEdge"/> directly (no duplicate node/edge model),
/// <see cref="EvidenceContextPath"/> for execution paths (no rebuilt traversal), and
/// <see cref="EvidenceReference"/> for citable evidence (no new evidence model) — see Phase 6-6-2
/// §4/§22 "do not duplicate". Building this performs no parsing and mutates nothing.
/// <see cref="Properties"/>/<see cref="Fields"/>/<see cref="Parameters"/> and
/// <see cref="Declarations"/> (Phase 7-3) complete this projection — <c>KnowledgeGraphBuilder</c>
/// already produced these node/edge kinds (<c>Declares</c>/<c>HasParameter</c>), Phase 6-6-2 simply
/// hadn't surfaced them yet; adding them here is exposing an existing fact, never new analysis.
/// <see cref="Declarations"/> (a member's <c>Declares</c>/<c>HasParameter</c> edge back to its
/// declaring type/method) is what lets the Phase 7-3 Software Design generator look up "declaring
/// type/method" via a plain dictionary lookup rather than any new graph traversal.
/// <see cref="ControlFlowNodes"/>/<see cref="ControlFlowEdges"/> (Phase 7-4D-3B-2C) are the
/// established consumption boundary for basic control-flow evidence: a straight, capped,
/// deterministically-sorted pass-through of <see cref="KnowledgeGraph.ControlFlowNodes"/>/
/// <see cref="KnowledgeGraph.ControlFlowEdges"/>, reusing <see cref="ControlFlowNode"/>/
/// <see cref="ControlFlowEdge"/> directly (no third control-flow model). This is safe precisely
/// because those two lists were never mixed into <see cref="KnowledgeGraph.Nodes"/>/
/// <see cref="KnowledgeGraph.Edges"/> in the first place (Phase 7-4D-3B-2B) — every list above is
/// built via kind-filtered queries or <c>KnowledgeGraphContextBuilder</c>'s own edge-kind-scoped
/// traversal, neither of which can ever see a <see cref="ControlFlowNode"/>/
/// <see cref="ControlFlowEdge"/> (a different C# type entirely, not a <see cref="KnowledgeNode"/>/
/// <see cref="KnowledgeEdge"/>), so exposing them here required touching no existing list's logic.
/// Deliberately NOT folded into <see cref="Evidence"/> or <see cref="SystemStructureSummary.NodesWithEvidence"/>/
/// <see cref="SystemStructureSummary.EvidenceCoveragePercentage"/> (which remain defined purely over
/// <see cref="KnowledgeGraph.Nodes"/>, unchanged) — a future consumer traces a control-flow fact via
/// its own <c>ControlFlowNode.Evidence</c>/<c>ControlFlowEdge.Evidence</c> directly, never through a
/// generic node/edge evidence lookup that assumes a <see cref="KnowledgeNode"/>/
/// <see cref="KnowledgeEdge"/> identity.
/// </summary>
/// <param name="Modules">
/// Phase 8-3: a capped, sorted pass-through of every discovered project's <c>Module</c> node
/// (empty for a scope with no discoverable <c>.csproj</c>, exactly like every prior phase). A
/// project reference needs no separate list here — it is already an ordinary <c>DependsOn</c>
/// edge, already captured by <see cref="Dependencies"/>.
/// </param>
public sealed record StructuralSystemModel(
    IReadOnlyList<KnowledgeNode> SourceFiles,
    IReadOnlyList<KnowledgeNode> Namespaces,
    IReadOnlyList<KnowledgeNode> Types,
    IReadOnlyList<KnowledgeNode> Methods,
    IReadOnlyList<KnowledgeNode> DatabaseObjects,
    IReadOnlyList<KnowledgeNode> SqlStatements,
    IReadOnlyList<KnowledgeNode> Properties,
    IReadOnlyList<KnowledgeNode> Fields,
    IReadOnlyList<KnowledgeNode> Parameters,
    IReadOnlyList<KnowledgeNode> Modules,
    IReadOnlyList<KnowledgeEdge> Dependencies,
    IReadOnlyList<KnowledgeEdge> CallRelationships,
    IReadOnlyList<KnowledgeEdge> DatabaseAccess,
    IReadOnlyList<KnowledgeEdge> ForeignKeys,
    IReadOnlyList<KnowledgeEdge> Declarations,
    IReadOnlyList<ControlFlowNode> ControlFlowNodes,
    IReadOnlyList<ControlFlowEdge> ControlFlowEdges,
    IReadOnlyList<ComponentGroup> NamespaceGroups,
    IReadOnlyList<ComponentGroup> DatabaseSchemaGroups,
    IReadOnlyList<CandidateEntryPoint> CandidateEntryPoints,
    IReadOnlyList<EvidenceContextPath> ExecutionPaths,
    IReadOnlyList<EvidenceReference> Evidence,
    SystemStructureSummary Summary,
    bool IsTruncated,
    string? TruncationReason,
    IReadOnlyList<string> Warnings);
