using Pia.Core.Models;

namespace Pia.AI.Tests;

/// <summary>Small factories for hand-built <see cref="KnowledgeGraph"/> fixtures — the context builder only ever needs a KnowledgeGraph, not the earlier-phase results that produced one.</summary>
internal static class ContextTestHelpers
{
    public static SourceEvidence Ev(string file = "Test.cs", int line = 1) => new(file, line, line, 1, 1);

    public static KnowledgeNode Node(string id, KnowledgeNodeKind kind, string? label = null, SourceEvidence? evidence = null) =>
        new(id, kind, label ?? id, evidence);

    public static KnowledgeEdge Edge(
        string sourceId, string? targetId, KnowledgeEdgeKind kind,
        Confidence confidence = Confidence.High, ResolutionStatus status = ResolutionStatus.Resolved, SourceEvidence? evidence = null) =>
        new(sourceId, targetId, kind, confidence, status, evidence ?? (targetId is not null ? Ev() : null));

    public static KnowledgeGraph Graph(
        IReadOnlyList<KnowledgeNode> nodes, IReadOnlyList<KnowledgeEdge> edges,
        IReadOnlyList<ControlFlowNode>? controlFlowNodes = null, IReadOnlyList<ControlFlowEdge>? controlFlowEdges = null) =>
        new(nodes, edges, controlFlowNodes ?? [], controlFlowEdges ?? []);
}
