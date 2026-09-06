using Pia.AI.Reasoning;
using Pia.Core.Models;

namespace Pia.AI.Documentation;

/// <summary>
/// The "known evidence universe" a <see cref="DocumentValidator"/> checks claims against (Phase 7-1
/// Critical Evidence Rule) — built once from an already-validated
/// <see cref="SystemUnderstanding.SystemUnderstanding"/>, never from a fresh AI-call-scoped
/// <see cref="Context.EvidenceContext"/> (there is no AI call in this layer at all). It unions two
/// sources so nothing genuinely real is ever missed: (1) every node/edge <see cref="StructuralSystemModel"/>
/// itself captured (real <see cref="KnowledgeNode"/>/<see cref="KnowledgeEdge"/> facts), and (2) every
/// <see cref="EvidenceReference"/> already inside <see cref="SystemUnderstanding.SystemUnderstanding.Evidence"/>
/// — which itself only ever contains references that already passed <see cref="EvidenceValidator"/>
/// upstream (Phase 6-3/6-6-3/6-6-4B), covering anything a bounded AI context legitimately cited that
/// <see cref="StructuralSystemModel"/>'s own (differently bounded) projection happened to omit. A
/// fabricated node/edge id that exists in neither source is, by construction, unresolvable here —
/// this is checking against real recorded facts, never "does this string look like a plausible id."
/// <see cref="StructuralSystemModel.ControlFlowNodes"/> ids (Phase 7-4D-3C) are included in the known
/// node-id set for the same reason every other structural node list already is — without this, a
/// genuinely real <see cref="EvidenceReference.ForNode"/> citation of a <c>ControlFlowNode</c> would
/// be indistinguishable from a fabricated one and incorrectly downgraded to Unknown. Control-flow
/// *edges* are deliberately NOT added to the known-edge set below: <see cref="EvidenceReference.EdgeKind"/>
/// is typed as <see cref="KnowledgeEdgeKind"/>, which has no member for a <c>ControlFlowEdgeKind</c>
/// (e.g. <c>Branch</c>/<c>Merge</c>) — casting or mapping one taxonomy onto the other would conflate
/// two genuinely different relationship kinds, so a control-flow *relationship* is instead always
/// cited via its two real endpoint <c>ControlFlowNode</c> ids (both independently valid node
/// evidence) rather than as a single edge reference.
/// </summary>
public sealed class DocumentValidationContext
{
    private readonly HashSet<string> _knownNodeIds;
    private readonly HashSet<(string SourceId, string? TargetId, KnowledgeEdgeKind Kind)> _knownEdges;

    private DocumentValidationContext(HashSet<string> knownNodeIds, HashSet<(string, string?, KnowledgeEdgeKind)> knownEdges)
    {
        _knownNodeIds = knownNodeIds;
        _knownEdges = knownEdges;
    }

    public static DocumentValidationContext From(SystemUnderstanding.SystemUnderstanding understanding)
    {
        var structure = understanding.Structure;

        var knownNodeIds = structure.SourceFiles
            .Concat(structure.Namespaces)
            .Concat(structure.Types)
            .Concat(structure.Methods)
            .Concat(structure.DatabaseObjects)
            .Concat(structure.SqlStatements)
            .Select(n => n.Id)
            .Concat(structure.ControlFlowNodes.Select(n => n.Id))
            .Concat(understanding.Evidence.Where(e => e.NodeId is not null).Select(e => e.NodeId!))
            .ToHashSet(StringComparer.Ordinal);

        var knownEdges = structure.Dependencies
            .Concat(structure.CallRelationships)
            .Concat(structure.DatabaseAccess)
            .Concat(structure.ForeignKeys)
            .Select(e => (e.SourceId, e.TargetId, e.Kind))
            .Concat(understanding.Evidence
                .Where(e => e.EdgeSourceId is not null && e.EdgeKind is not null)
                .Select(e => (e.EdgeSourceId!, e.EdgeTargetId, e.EdgeKind!.Value)))
            .ToHashSet();

        return new DocumentValidationContext(knownNodeIds, knownEdges);
    }

    /// <summary>True when a reference names something (node or edge) actually present in the known evidence universe — mirrors <see cref="EvidenceValidator.Exists"/>.</summary>
    public bool Exists(EvidenceReference reference) => reference switch
    {
        { NodeId: not null } => _knownNodeIds.Contains(reference.NodeId),
        { EdgeSourceId: not null, EdgeKind: not null } => _knownEdges.Contains((reference.EdgeSourceId, reference.EdgeTargetId, reference.EdgeKind.Value)),
        _ => false,
    };

    /// <summary>True when the edge a reference names is, in the real underlying facts, unresolved (a real edge whose target is null) — mirrors <see cref="EvidenceValidator.ReferencesUnresolvedEdge"/>.</summary>
    public bool IsUnresolvedEdge(EvidenceReference reference) =>
        reference.EdgeSourceId is not null && reference.EdgeKind is not null && reference.EdgeTargetId is null &&
        _knownEdges.Contains((reference.EdgeSourceId, null, reference.EdgeKind.Value));
}
