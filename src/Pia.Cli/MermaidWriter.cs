using System.Text;
using Pia.Core.Models;

namespace Pia.Cli;

/// <summary>Renders <see cref="GraphAnalysisResult"/> as Mermaid flowcharts for `pia graph` (Phase 4 §11).</summary>
internal static class MermaidWriter
{
    public static string WriteDependencyGraph(DependencyGraph graph)
    {
        var ids = new NodeIdMap();
        var sb = new StringBuilder("flowchart LR\n");

        foreach (var node in graph.Nodes)
        {
            sb.AppendLine($"    {ids.Get(node)}[\"{ShortTypeName(node)}\"]");
        }

        foreach (var edge in graph.Edges)
        {
            sb.AppendLine($"    {ids.Get(edge.FromTypeId)} -->|{edge.Kind}| {ids.Get(edge.ToTypeId)}");
        }

        return sb.ToString();
    }

    public static string WriteCallGraph(CallGraph graph)
    {
        var ids = new NodeIdMap();
        var sb = new StringBuilder("flowchart LR\n");

        foreach (var node in graph.Nodes)
        {
            sb.AppendLine($"    {ids.Get(node.Id)}[\"{ShortMethodName(node.Id)}\"]");
        }

        foreach (var edge in graph.Edges.Where(e => e.TargetMethodId is not null))
        {
            sb.AppendLine($"    {ids.Get(edge.SourceMethodId)} -->|{edge.CallType}| {ids.Get(edge.TargetMethodId!)}");
        }

        return sb.ToString();
    }

    public static string WriteExecutionPaths(IReadOnlyList<ExecutionPath> paths)
    {
        var ids = new NodeIdMap();
        var sb = new StringBuilder("flowchart LR\n");
        var seenNodes = new HashSet<string>();
        var seenEdges = new HashSet<(string, string)>();

        foreach (var path in paths)
        {
            for (var i = 0; i < path.Steps.Count; i++)
            {
                var step = path.Steps[i];
                if (seenNodes.Add(step.NodeId))
                {
                    var shape = step.Kind switch
                    {
                        ExecutionNodeKind.Method => $"[\"{ShortMethodName(step.NodeId)}\"]",
                        ExecutionNodeKind.SqlStatement => $"([\"{step.NodeId}\"])",
                        ExecutionNodeKind.DatabaseObject => $"[(\"{step.NodeId}\")]",
                        _ => $"[\"{step.NodeId}\"]",
                    };
                    sb.AppendLine($"    {ids.Get(step.NodeId)}{shape}");
                }

                if (i > 0)
                {
                    var prev = path.Steps[i - 1];
                    if (seenEdges.Add((prev.NodeId, step.NodeId)))
                    {
                        sb.AppendLine($"    {ids.Get(prev.NodeId)} -->|{step.RelationshipFromPrevious}| {ids.Get(step.NodeId)}");
                    }
                }
            }
        }

        return sb.ToString();
    }

    /// <summary>
    /// Renders a (possibly filtered) view of a Knowledge Graph (Phase 5 §15). Since a real project
    /// can have thousands of nodes, this never renders unbounded: it keeps evidenced (project-authored)
    /// nodes first, then fills up to <paramref name="nodeLimit"/> with the rest, in stable id order.
    /// </summary>
    public static string WriteKnowledgeGraph(KnowledgeGraph graph, int nodeLimit = 300)
    {
        var kept = graph.Nodes
            .OrderByDescending(n => n.Evidence is not null)
            .ThenBy(n => n.Id, StringComparer.Ordinal)
            .Take(nodeLimit)
            .ToList();
        var keptIds = kept.Select(n => n.Id).ToHashSet();

        var ids = new NodeIdMap();
        var sb = new StringBuilder("flowchart LR\n");

        foreach (var node in kept)
        {
            var shape = node.Kind switch
            {
                KnowledgeNodeKind.SqlStatement => $"([\"{Escape(node.Label)}\"])",
                KnowledgeNodeKind.Table or KnowledgeNodeKind.View => $"[(\"{Escape(node.Label)}\")]",
                _ => $"[\"{Escape(node.Label)}\"]",
            };

            sb.AppendLine($"    {ids.Get(node.Id)}{shape}");
        }

        foreach (var edge in graph.Edges)
        {
            if (edge.TargetId is null || !keptIds.Contains(edge.SourceId) || !keptIds.Contains(edge.TargetId))
            {
                continue;
            }

            sb.AppendLine($"    {ids.Get(edge.SourceId)} -->|{edge.Kind}| {ids.Get(edge.TargetId)}");
        }

        if (graph.Nodes.Count > nodeLimit)
        {
            sb.AppendLine($"    %% truncated: showing {kept.Count} of {graph.Nodes.Count} nodes (evidenced nodes prioritized)");
        }

        return sb.ToString();
    }

    private static string Escape(string label) => label.Replace("\"", "'");

    private static string ShortTypeName(string typeId) => typeId.Contains('.') ? typeId[(typeId.LastIndexOf('.') + 1)..] : typeId;

    private static string ShortMethodName(string methodId)
    {
        var parenIndex = methodId.IndexOf('(');
        var head = parenIndex >= 0 ? methodId[..parenIndex] : methodId;
        var lastDot = head.LastIndexOf('.');
        if (lastDot < 0)
        {
            return methodId;
        }

        var typeDot = head.LastIndexOf('.', lastDot - 1);
        var start = typeDot >= 0 ? typeDot + 1 : 0;
        return head[start..] + "()";
    }

    /// <summary>Maps arbitrary ids (fully-qualified names, SQL statement ids, ...) to Mermaid-safe node identifiers.</summary>
    private sealed class NodeIdMap
    {
        private readonly Dictionary<string, string> _map = [];
        private int _counter;

        public string Get(string id) => _map.TryGetValue(id, out var existing) ? existing : _map[id] = $"n{_counter++}";
    }
}
