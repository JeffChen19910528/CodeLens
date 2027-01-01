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
    public IReadOnlyList<string>? FindPath(string sourceId, string targetId) => Search(sourceId, targetId).PathTo(targetId);

    /// <summary>Shortest paths from one source to every reachable node, computed once — use instead of repeated <see cref="FindPath"/> calls from the same source.</summary>
    public ShortestPathTree ShortestPathsFrom(string sourceId) => Search(sourceId, stopAtId: null);

    private ShortestPathTree Search(string sourceId, string? stopAtId)
    {
        var previous = new Dictionary<string, string>();
        var queue = new Queue<string>();
        queue.Enqueue(sourceId);

        while (queue.Count > 0 && sourceId != stopAtId)
        {
            var current = queue.Dequeue();
            foreach (var edge in GetOutgoing(current))
            {
                if (edge.TargetId is not string next || next == sourceId || !previous.TryAdd(next, current))
                {
                    continue;
                }

                if (next == stopAtId)
                {
                    return new ShortestPathTree(sourceId, previous);
                }

                queue.Enqueue(next);
            }
        }

        return new ShortestPathTree(sourceId, previous);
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
