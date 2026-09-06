using Pia.Core.Models;

namespace Pia.Analysis.Knowledge;

/// <summary>Simple, non-recursive filtered views over a <see cref="KnowledgeGraph"/> (Phase 5 §16). Deliberately not a query language — just a few practical presets.</summary>
public static class KnowledgeGraphFilters
{
    /// <summary>Keeps only nodes of the given kinds, and only edges whose endpoints are both kept (an edge to a filtered-out node is dropped, never left dangling).</summary>
    public static KnowledgeGraph ByNodeKinds(KnowledgeGraph graph, IReadOnlySet<KnowledgeNodeKind> kinds)
    {
        var keptNodes = graph.Nodes.Where(n => kinds.Contains(n.Kind)).ToList();
        var keptIds = keptNodes.Select(n => n.Id).ToHashSet();
        var keptEdges = graph.Edges.Where(e => keptIds.Contains(e.SourceId) && (e.TargetId is null || keptIds.Contains(e.TargetId))).ToList();
        return new KnowledgeGraph(keptNodes, keptEdges, graph.ControlFlowNodes, graph.ControlFlowEdges);
    }

    /// <summary>Keeps only edges of the given kinds, plus the nodes they touch.</summary>
    public static KnowledgeGraph ByEdgeKinds(KnowledgeGraph graph, IReadOnlySet<KnowledgeEdgeKind> kinds)
    {
        var keptEdges = graph.Edges.Where(e => kinds.Contains(e.Kind)).ToList();
        var touchedIds = keptEdges.SelectMany(e => new[] { e.SourceId, e.TargetId }).OfType<string>().ToHashSet();
        var keptNodes = graph.Nodes.Where(n => touchedIds.Contains(n.Id)).ToList();
        return new KnowledgeGraph(keptNodes, keptEdges, graph.ControlFlowNodes, graph.ControlFlowEdges);
    }

    /// <summary>Keeps only nodes reachable from <paramref name="rootId"/> (via <see cref="KnowledgeGraphQuery.GetReachable"/>) and the edges between them.</summary>
    public static KnowledgeGraph ReachableFrom(KnowledgeGraph graph, string rootId, int maxDepth)
    {
        var query = new KnowledgeGraphQuery(graph);
        var keptNodes = query.GetReachable(rootId, maxDepth);
        var keptIds = keptNodes.Select(n => n.Id).ToHashSet();
        var keptEdges = graph.Edges.Where(e => keptIds.Contains(e.SourceId) && (e.TargetId is null || keptIds.Contains(e.TargetId))).ToList();
        return new KnowledgeGraph(keptNodes, keptEdges, graph.ControlFlowNodes, graph.ControlFlowEdges);
    }
}
