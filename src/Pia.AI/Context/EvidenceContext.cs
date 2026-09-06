namespace Pia.AI.Context;

/// <summary>
/// The bounded, evidence-backed slice of the Knowledge Graph handed to an AI reasoning step
/// (Phase 6-2 §12). Everything in it — nodes, edges, paths, evidence — is copied verbatim from
/// facts <see cref="KnowledgeGraphContextBuilder"/> retrieved through
/// <see cref="Pia.Analysis.Knowledge.KnowledgeGraphQuery"/>; nothing here is inferred or invented.
/// <see cref="Summary"/> is a mechanically generated structural caption (counts, target, whether
/// truncated) — never a claim about what the code *does*, since that judgment belongs to the AI
/// reasoning step this context feeds, not to this fact-only layer.
/// </summary>
public sealed record EvidenceContext(
    string Query,
    IReadOnlyList<EvidenceContextNode> Nodes,
    IReadOnlyList<EvidenceContextEdge> Edges,
    IReadOnlyList<EvidenceContextPath> Paths,
    IReadOnlyList<EvidenceItem> Evidence,
    string Summary,
    bool IsTruncated,
    string? TruncationReason);
