using Pia.Core.Models;

namespace Pia.AI.Reasoning;

/// <summary>
/// A citation an AI conclusion makes back to one specific fact in the supplied
/// <see cref="Context.EvidenceContext"/> (Phase 6-3 §7) — either a node (<see cref="NodeId"/> set)
/// or an edge (<see cref="EdgeSourceId"/>/<see cref="EdgeKind"/> set; <see cref="EdgeTargetId"/> is
/// legitimately null when citing an unresolved edge). This deliberately does not duplicate
/// <see cref="Context.EvidenceItem"/> or <see cref="Context.EvidenceContextEdge"/> — it only
/// carries enough identity to look a claim up in those existing structures;
/// <see cref="EvidenceValidator"/> is what resolves a reference back to the real fact.
/// </summary>
public sealed record EvidenceReference(string? NodeId, string? EdgeSourceId, string? EdgeTargetId, KnowledgeEdgeKind? EdgeKind)
{
    public static EvidenceReference ForNode(string nodeId) => new(nodeId, null, null, null);

    public static EvidenceReference ForEdge(string sourceId, string? targetId, KnowledgeEdgeKind kind) => new(null, sourceId, targetId, kind);
}
