using Pia.Core.Models;

namespace Pia.Analysis.Knowledge;

/// <summary>
/// In-process query API over a <see cref="KnowledgeGraph"/> (Phase 5 §12). Adjacency is
/// precomputed once at construction (dictionaries keyed by stable node id, per §20), and every
/// traversal is iterative — never recursive — so it cannot stack-overflow on a deep or cyclic
/// graph (§20). Every traversal tracks visited nodes explicitly, so cycles are always safe (§12).
/// </summary>
public sealed class KnowledgeGraphQuery
{
    private readonly KnowledgeGraph _graph;
    private readonly Dictionary<string, KnowledgeNode> _nodesById;
    private readonly Dictionary<string, List<KnowledgeEdge>> _outgoingByNodeId;
    private readonly Dictionary<string, List<KnowledgeEdge>> _incomingByNodeId;

    public KnowledgeGraphQuery(KnowledgeGraph graph)
    {
        _graph = graph;
        _nodesById = graph.Nodes.ToDictionary(n => n.Id);

        _outgoingByNodeId = [];
        _incomingByNodeId = [];
        foreach (var edge in graph.Edges)
        {
            AddTo(_outgoingByNodeId, edge.SourceId, edge);
            if (edge.TargetId is not null)
            {
                AddTo(_incomingByNodeId, edge.TargetId, edge);
            }
        }
    }

    private static void AddTo(Dictionary<string, List<KnowledgeEdge>> map, string key, KnowledgeEdge edge)
    {
        if (!map.TryGetValue(key, out var list))
        {
            map[key] = list = [];
        }

        list.Add(edge);
    }

    public KnowledgeNode? GetNode(string id) => _nodesById.GetValueOrDefault(id);

    /// <summary>Case-insensitive match against a node's <see cref="KnowledgeNode.Label"/> or <see cref="KnowledgeNode.Id"/>.</summary>
    public IReadOnlyList<KnowledgeNode> FindNodes(string name) =>
        _graph.Nodes
            .Where(n => n.Label.Contains(name, StringComparison.OrdinalIgnoreCase) || n.Id.Contains(name, StringComparison.OrdinalIgnoreCase))
            .ToList();

    public IReadOnlyList<KnowledgeEdge> GetOutgoing(string nodeId) => _outgoingByNodeId.GetValueOrDefault(nodeId, []);

    public IReadOnlyList<KnowledgeEdge> GetIncoming(string nodeId) => _incomingByNodeId.GetValueOrDefault(nodeId, []);

    public IReadOnlyList<KnowledgeNode> GetNeighbors(string nodeId)
    {
        var ids = GetOutgoing(nodeId).Select(e => e.TargetId)
            .Concat(GetIncoming(nodeId).Select(e => e.SourceId))
            .OfType<string>()
            .Distinct();

        return ids.Select(GetNode).OfType<KnowledgeNode>().ToList();
    }

    /// <summary>Shortest path (by edge count) from source to target, following outgoing edges only. Null if unreachable.</summary>
    public IReadOnlyList<string>? FindPath(string sourceId, string targetId)
    {
        if (sourceId == targetId)
        {
            return [sourceId];
        }

        var visited = new HashSet<string> { sourceId };
        var previous = new Dictionary<string, string>();
        var queue = new Queue<string>();
        queue.Enqueue(sourceId);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            foreach (var edge in GetOutgoing(current))
            {
                if (edge.TargetId is not string next || !visited.Add(next))
                {
                    continue;
                }

                previous[next] = current;
                if (next == targetId)
                {
                    return ReconstructPath(previous, sourceId, targetId);
                }

                queue.Enqueue(next);
            }
        }

        return null;
    }

    private static List<string> ReconstructPath(Dictionary<string, string> previous, string sourceId, string targetId)
    {
        var path = new List<string> { targetId };
        var current = targetId;
        while (current != sourceId)
        {
            current = previous[current];
            path.Add(current);
        }

        path.Reverse();
        return path;
    }

    /// <summary>All nodes reachable from <paramref name="nodeId"/> via outgoing edges, within <paramref name="maxDepth"/> hops (inclusive of the start node at depth 0).</summary>
    public IReadOnlyList<KnowledgeNode> GetReachable(string nodeId, int maxDepth)
    {
        var visited = new HashSet<string> { nodeId };
        var result = new List<KnowledgeNode>();
        if (GetNode(nodeId) is { } startNode)
        {
            result.Add(startNode);
        }

        var queue = new Queue<(string Id, int Depth)>();
        queue.Enqueue((nodeId, 0));

        while (queue.Count > 0)
        {
            var (current, depth) = queue.Dequeue();
            if (depth >= maxDepth)
            {
                continue;
            }

            foreach (var edge in GetOutgoing(current))
            {
                if (edge.TargetId is not string next || !visited.Add(next))
                {
                    continue;
                }

                if (GetNode(next) is { } node)
                {
                    result.Add(node);
                }

                queue.Enqueue((next, depth + 1));
            }
        }

        return result;
    }
}
