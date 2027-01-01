using Pia.Analysis.Knowledge;
using Pia.Core.Models;

namespace Pia.AI.Context;

/// <summary>
/// Turns a bounded slice of a <see cref="KnowledgeGraph"/> into an <see cref="EvidenceContext"/>
/// (Phase 6-2 §11, §13). Everything is retrieved through <see cref="KnowledgeGraphQuery"/>'s
/// public API — this class never reaches into the graph's raw node/edge lists directly, and it
/// never re-parses source, recomputes a Phase 2-4 fact, or invents a relationship. All traversal
/// here is iterative (plain queues/sets), matching <see cref="KnowledgeGraphQuery"/>'s own
/// cycle-safety guarantee, so a cyclic graph can never cause unbounded work.
/// </summary>
public static class KnowledgeGraphContextBuilder
{
    public static EvidenceContext Build(KnowledgeGraph graph, ContextRequest request)
    {
        var query = new KnowledgeGraphQuery(graph);
        var target = query.GetNode(request.TargetNodeId);

        var includedIds = CollectIncludedIds(query, request);

        var nodesTruncated = includedIds.Count > request.MaxNodes;
        var keptIds = includedIds.Take(request.MaxNodes).ToList();
        var keptIdSet = keptIds.ToHashSet();

        var nodes = keptIds
            .Select(query.GetNode)
            .OfType<KnowledgeNode>()
            .Select(n => new EvidenceContextNode(n.Id, n.Kind, n.Label, Confidence: null, n.Evidence))
            .ToList();

        // An edge is relevant if it touches a kept node from either side — including an
        // unresolved edge (TargetId null) whose source is kept, so an unresolved fact about an
        // included node is never silently dropped (Phase 6-2 §16).
        var candidateEdges = graph.Edges
            .Where(e => keptIdSet.Contains(e.SourceId) || (e.TargetId is not null && keptIdSet.Contains(e.TargetId)))
            .ToList();

        var edgesTruncated = candidateEdges.Count > request.MaxEdges;
        var edges = candidateEdges
            .Take(request.MaxEdges)
            .Select(e => new EvidenceContextEdge(e.SourceId, e.TargetId, e.Kind, e.Confidence, e.ResolutionStatus, e.Evidence))
            .ToList();

        var paths = request.IncludePaths ? FindPaths(query, request, keptIds) : [];

        var evidenceItems = new List<EvidenceItem>();
        foreach (var node in nodes)
        {
            if (node.Evidence is { } ev)
            {
                evidenceItems.Add(new EvidenceItem(node.NodeId, ev.FilePath, ev.StartLine, ev.EndLine, SecretRedactor.Redact($"{node.Kind} {node.Name}"), node.Confidence));
            }
        }

        foreach (var edge in edges)
        {
            if (edge.Evidence is { } ev)
            {
                var description = $"{edge.SourceId} {edge.Kind} {edge.TargetId ?? "(unresolved)"}";
                evidenceItems.Add(new EvidenceItem(edge.SourceId, ev.FilePath, ev.StartLine, ev.EndLine, SecretRedactor.Redact(description), edge.Confidence));
            }
        }

        var evidenceTruncated = evidenceItems.Count > request.MaxEvidenceItems;
        var keptEvidence = evidenceItems.Take(request.MaxEvidenceItems).ToList();

        var reasons = new List<string>();
        if (nodesTruncated) reasons.Add($"nodes truncated to {keptIds.Count} of {includedIds.Count}");
        if (edgesTruncated) reasons.Add($"edges truncated to {edges.Count} of {candidateEdges.Count}");
        if (evidenceTruncated) reasons.Add($"evidence truncated to {keptEvidence.Count} of {evidenceItems.Count}");
        var isTruncated = reasons.Count > 0;

        var summary = target is null
            ? $"Target node '{request.TargetNodeId}' was not found in the Knowledge Graph."
            : $"{nodes.Count} node(s), {edges.Count} edge(s), {paths.Count} path(s) retrieved for '{target.Label}' ({target.Kind}), depth={request.RelatedNodeDepth}.";

        return new EvidenceContext(
            Query: request.TargetNodeId,
            Nodes: nodes,
            Edges: edges,
            Paths: paths,
            Evidence: keptEvidence,
            Summary: isTruncated ? $"{summary} TRUNCATED: {string.Join("; ", reasons)}." : summary,
            IsTruncated: isTruncated,
            TruncationReason: isTruncated ? string.Join("; ", reasons) : null);
    }

    /// <summary>Iterative, cycle-safe BFS up to <paramref name="maxDepth"/> hops, following outgoing edges (forward) or incoming edges (backward). Never includes <paramref name="startId"/> itself.</summary>
    /// <summary>The same paths <see cref="Build"/> would report, without materializing nodes, edges or evidence. Lets a caller probing many targets reuse one <paramref name="query"/>.</summary>
    internal static List<EvidenceContextPath> FindExecutionPaths(KnowledgeGraphQuery query, ContextRequest request) =>
        FindPaths(query, request, CollectIncludedIds(query, request).Take(request.MaxNodes).ToList());

    private static List<string> CollectIncludedIds(KnowledgeGraphQuery query, ContextRequest request)
    {
        var includedIds = new List<string>();
        var seen = new HashSet<string>();

        void Include(string id)
        {
            if (seen.Add(id))
            {
                includedIds.Add(id);
            }
        }

        Include(request.TargetNodeId);

        if (request.IncludeOutgoing)
        {
            foreach (var id in BreadthFirst(request.TargetNodeId, request.RelatedNodeDepth, forward: true, query))
            {
                Include(id);
            }
        }

        if (request.IncludeIncoming)
        {
            foreach (var id in BreadthFirst(request.TargetNodeId, request.RelatedNodeDepth, forward: false, query))
            {
                Include(id);
            }
        }

        return includedIds;
    }

    // Paths run from the target to "sink" nodes among the retrieved set — nodes with no further
    // outgoing execution-relevant edge (Calls/ExecutesSql/Reads/Writes) — which naturally covers
    // chains like Method -CALLS-> Method -EXECUTES_SQL-> SqlStatement -READS/WRITES-> Table.
    private static List<EvidenceContextPath> FindPaths(KnowledgeGraphQuery query, ContextRequest request, IReadOnlyList<string> keptIds)
    {
        var paths = new List<EvidenceContextPath>();
        var terminalIds = keptIds.Where(id => id != request.TargetNodeId && !query.GetOutgoing(id).Any(e => e.Kind is
            KnowledgeEdgeKind.Calls or KnowledgeEdgeKind.ExecutesSql or KnowledgeEdgeKind.Reads or KnowledgeEdgeKind.Writes));

        // One breadth-first tree answers every terminal, instead of one search per terminal.
        var shortestPaths = query.ShortestPathsFrom(request.TargetNodeId);
        foreach (var terminalId in terminalIds)
        {
            if (paths.Count >= request.MaxPaths)
            {
                break;
            }

            if (shortestPaths.PathTo(terminalId) is { Count: > 1 } path)
            {
                paths.Add(new EvidenceContextPath(path));
            }
        }

        return paths;
    }

    private static List<string> BreadthFirst(string startId, int maxDepth, bool forward, KnowledgeGraphQuery query)
    {
        var result = new List<string>();
        var visited = new HashSet<string> { startId };
        var queue = new Queue<(string Id, int Depth)>();
        queue.Enqueue((startId, 0));

        while (queue.Count > 0)
        {
            var (current, depth) = queue.Dequeue();
            if (depth >= maxDepth)
            {
                continue;
            }

            var edges = forward ? query.GetOutgoing(current) : query.GetIncoming(current);
            foreach (var edge in edges)
            {
                var next = forward ? edge.TargetId : edge.SourceId;
                if (next is null || !visited.Add(next))
                {
                    continue;
                }

                result.Add(next);
                queue.Enqueue((next, depth + 1));
            }
        }

        return result;
    }
}
