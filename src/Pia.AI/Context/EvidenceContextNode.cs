using Pia.Core.Models;

namespace Pia.AI.Context;

/// <summary>
/// One <see cref="KnowledgeNode"/> included in an <see cref="EvidenceContext"/>. Every field is
/// copied verbatim from the source node — nothing here is computed or guessed.
/// <see cref="Confidence"/> is always null: the Knowledge Graph does not currently attach a
/// confidence to a node (only to edges, via <see cref="KnowledgeEdge.Confidence"/>), and this
/// layer must never fabricate one just to fill the field.
/// </summary>
public sealed record EvidenceContextNode(
    string NodeId,
    KnowledgeNodeKind Kind,
    string Name,
    Confidence? Confidence,
    SourceEvidence? Evidence);
