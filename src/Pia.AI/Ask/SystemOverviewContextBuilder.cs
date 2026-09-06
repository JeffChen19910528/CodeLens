using Pia.AI.Context;
using Pia.Analysis.Knowledge;
using Pia.Core.Models;

namespace Pia.AI.Ask;

/// <summary>
/// Builds a bounded, structural <see cref="EvidenceContext"/> for a targetless system-level
/// question (Phase 6-5 §9, §15) — e.g. "what does this system do?". This never dumps the full
/// Knowledge Graph (§14): it samples a capped set of structural nodes (types, database objects,
/// and — since Phase 8-4 — discovered project <c>Module</c> nodes) and composes
/// <see cref="KnowledgeGraphContextBuilder"/> for a few representative "entry point" methods to get
/// representative execution paths, rather than reimplementing any traversal of its own (Phase 6-5
/// §13). Module-to-Module <c>DependsOn</c> edges ride along for free through the existing
/// <c>DependsOn</c>/<c>Implements</c>/<c>Inherits</c> structural-edge filter below — no separate
/// edge-kind handling was needed for project references.
/// </summary>
public static class SystemOverviewContextBuilder
{
    private const int MaxStructuralNodes = 60;
    private const int MaxRootCandidates = 5;
    private const int MaxPaths = 5;

    public static EvidenceContext Build(KnowledgeGraph graph, int maxNodes = 200, int maxEdges = 400)
    {
        var query = new KnowledgeGraphQuery(graph);

        // Structural nodes: types and database objects are what best answers "what is this
        // system made of", deterministically ordered by id so results are stable (§47).
        var structuralKinds = new HashSet<KnowledgeNodeKind>
        {
            KnowledgeNodeKind.Class, KnowledgeNodeKind.Interface, KnowledgeNodeKind.Struct, KnowledgeNodeKind.Enum,
            KnowledgeNodeKind.Table, KnowledgeNodeKind.View, KnowledgeNodeKind.StoredProcedure, KnowledgeNodeKind.Function,
            // Phase 8-4: a discovered project's Module node is exactly as "what is this system made
            // of" as a class or table is — omitting it would silently hide multi-project structure
            // (Phase 8-3) from every AI-assisted whole-system question/interpretation. A scope with
            // zero discovered projects simply contributes zero Module nodes here, unchanged from
            // every prior phase.
            KnowledgeNodeKind.Module,
        };

        var structuralNodes = graph.Nodes
            .Where(n => structuralKinds.Contains(n.Kind))
            .OrderBy(n => n.Id, StringComparer.Ordinal)
            .Take(MaxStructuralNodes)
            .ToList();
        var structuralIds = structuralNodes.Select(n => n.Id).ToHashSet();

        var structuralEdges = graph.Edges
            .Where(e => e.Kind is KnowledgeEdgeKind.DependsOn or KnowledgeEdgeKind.Implements or KnowledgeEdgeKind.Inherits or KnowledgeEdgeKind.ForeignKey or KnowledgeEdgeKind.HasColumn)
            .Where(e => structuralIds.Contains(e.SourceId) && (e.TargetId is null || structuralIds.Contains(e.TargetId)))
            .Select(ToContextEdge)
            .ToList();

        // Representative execution paths: methods nothing else calls are the closest evidence-based
        // proxy for "entry points" without claiming a framework role (e.g. "controller") that
        // static analysis never actually confirmed.
        var rootMethodIds = graph.Nodes
            .Where(n => n.Kind is KnowledgeNodeKind.Method or KnowledgeNodeKind.Constructor)
            .Where(n => !query.GetIncoming(n.Id).Any(e => e.Kind == KnowledgeEdgeKind.Calls))
            .Select(n => n.Id)
            .OrderBy(id => id, StringComparer.Ordinal)
            .Take(MaxRootCandidates)
            .ToList();

        var paths = new List<EvidenceContextPath>();
        var pathNodes = new Dictionary<string, KnowledgeNode>();
        var pathEdges = new List<EvidenceContextEdge>();

        foreach (var rootId in rootMethodIds)
        {
            if (paths.Count >= MaxPaths)
            {
                break;
            }

            var rootContext = KnowledgeGraphContextBuilder.Build(
                graph,
                ContextRequest.ForNode(rootId) with { IncludeIncoming = false, MaxPaths = 2 });

            foreach (var path in rootContext.Paths)
            {
                if (paths.Count >= MaxPaths)
                {
                    break;
                }

                paths.Add(path);
                foreach (var nodeId in path.NodeIds)
                {
                    if (query.GetNode(nodeId) is { } node)
                    {
                        pathNodes.TryAdd(nodeId, node);
                    }
                }
            }

            pathEdges.AddRange(rootContext.Edges);
        }

        var allNodes = structuralNodes.Concat(pathNodes.Values.Where(n => !structuralIds.Contains(n.Id))).Take(maxNodes).ToList();
        var allNodeIds = allNodes.Select(n => n.Id).ToHashSet();

        var allEdges = structuralEdges.Concat(pathEdges)
            .Where(e => allNodeIds.Contains(e.SourceId) && (e.TargetId is null || allNodeIds.Contains(e.TargetId)))
            .Distinct()
            .Take(maxEdges)
            .ToList();

        var evidence = new List<EvidenceItem>();
        foreach (var node in allNodes)
        {
            if (node.Evidence is { } ev)
            {
                evidence.Add(new EvidenceItem(node.Id, ev.FilePath, ev.StartLine, ev.EndLine, $"{node.Kind} {node.Label}", null));
            }
        }

        var truncated = structuralNodes.Count >= MaxStructuralNodes || allEdges.Count >= maxEdges;

        return new EvidenceContext(
            Query: "<system overview>",
            Nodes: allNodes.Select(n => new EvidenceContextNode(n.Id, n.Kind, n.Label, null, n.Evidence)).ToList(),
            Edges: allEdges,
            Paths: paths,
            Evidence: evidence,
            Summary: $"{allNodes.Count} structural node(s), {allEdges.Count} edge(s), {paths.Count} representative execution path(s) sampled for a system-level overview.",
            IsTruncated: truncated,
            TruncationReason: truncated ? "Structural sample capped for a system-wide question; not every node/edge is included." : null);
    }

    private static EvidenceContextEdge ToContextEdge(KnowledgeEdge edge) =>
        new(edge.SourceId, edge.TargetId, edge.Kind, edge.Confidence, edge.ResolutionStatus, edge.Evidence);
}
