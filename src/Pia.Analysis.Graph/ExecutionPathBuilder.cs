using Pia.Core.Models;

namespace Pia.Analysis.Graph;

/// <summary>
/// Traces concrete <see cref="ExecutionPath"/> chains (Phase 4 §7) by walking the already-built
/// <see cref="CallGraph"/> and <see cref="AnalysisReference"/>s — Method -CALLS-&gt; Method
/// -EXECUTES_SQL-&gt; SqlStatement -READS/WRITES-&gt; DatabaseObject. A path never revisits a node
/// (a would-be cycle just ends the path there); the underlying graph itself still allows cycles
/// (Phase 4 §10) — only path *enumeration* needs this cutoff to terminate.
/// </summary>
internal static class ExecutionPathBuilder
{
    private const int MaxDepth = 30;
    private const int MaxPaths = 500;

    public static List<ExecutionPath> Build(CallGraph callGraph, IReadOnlyList<AnalysisReference> references)
    {
        var outgoingCalls = callGraph.Edges
            .Where(e => e.TargetMethodId is not null)
            .GroupBy(e => e.SourceMethodId)
            .ToDictionary(g => g.Key, g => g.Select(e => e.TargetMethodId!).Distinct().ToList());

        var executesSql = references
            .Where(r => r.Kind == AnalysisRelationshipKind.ExecutesSql)
            .GroupBy(r => r.FromId)
            .ToDictionary(g => g.Key, g => g.Select(r => r.ToId).Distinct().ToList());

        var tableAccess = references
            .Where(r => r.Kind is AnalysisRelationshipKind.Reads or AnalysisRelationshipKind.Writes)
            .GroupBy(r => r.FromId)
            .ToDictionary(g => g.Key, g => g.Select(r => (r.ToId, r.Kind)).Distinct().ToList());

        var calledMethodIds = callGraph.Edges
            .Where(e => e.ResolutionStatus == ResolutionStatus.Resolved)
            .Select(e => e.TargetMethodId!)
            .ToHashSet();

        var candidateStarts = outgoingCalls.Keys.Concat(executesSql.Keys).Distinct().ToList();
        var roots = candidateStarts.Where(id => !calledMethodIds.Contains(id)).ToList();
        if (roots.Count == 0)
        {
            // Every candidate start is itself called by something else — e.g. a fully cyclic call
            // graph with no natural entry point. Fall back to all candidates so cycles still yield
            // paths (Phase 4 §10) instead of silently producing none.
            roots = candidateStarts;
        }

        var results = new List<ExecutionPath>();
        foreach (var root in roots)
        {
            if (results.Count >= MaxPaths)
            {
                break;
            }

            Walk(root, ExecutionNodeKind.Method, null, [], new HashSet<string>(), outgoingCalls, executesSql, tableAccess, results);
        }

        return results;
    }

    private static void Walk(
        string nodeId,
        ExecutionNodeKind kind,
        string? relationshipFromPrevious,
        IReadOnlyList<ExecutionPathStep> pathSoFar,
        IReadOnlySet<string> visitedSoFar,
        IReadOnlyDictionary<string, List<string>> outgoingCalls,
        IReadOnlyDictionary<string, List<string>> executesSql,
        IReadOnlyDictionary<string, List<(string ToId, AnalysisRelationshipKind Kind)>> tableAccess,
        List<ExecutionPath> results)
    {
        if (results.Count >= MaxPaths)
        {
            return;
        }

        if (visitedSoFar.Contains(nodeId) || pathSoFar.Count >= MaxDepth)
        {
            if (pathSoFar.Count > 0)
            {
                results.Add(new ExecutionPath(pathSoFar));
            }

            return;
        }

        var newPath = new List<ExecutionPathStep>(pathSoFar) { new(nodeId, kind, relationshipFromPrevious) };
        var newVisited = new HashSet<string>(visitedSoFar) { nodeId };

        var branches = new List<(string NextId, ExecutionNodeKind NextKind, string Relationship)>();

        if (kind == ExecutionNodeKind.Method)
        {
            if (outgoingCalls.TryGetValue(nodeId, out var calls))
            {
                branches.AddRange(calls.Select(c => (c, ExecutionNodeKind.Method, "CALLS")));
            }

            if (executesSql.TryGetValue(nodeId, out var sqlIds))
            {
                branches.AddRange(sqlIds.Select(s => (s, ExecutionNodeKind.SqlStatement, "EXECUTES_SQL")));
            }
        }
        else if (kind == ExecutionNodeKind.SqlStatement && tableAccess.TryGetValue(nodeId, out var tables))
        {
            branches.AddRange(tables.Select(t => (t.ToId, ExecutionNodeKind.DatabaseObject, t.Kind == AnalysisRelationshipKind.Writes ? "WRITES" : "READS")));
        }

        if (branches.Count == 0)
        {
            results.Add(new ExecutionPath(newPath));
            return;
        }

        foreach (var (nextId, nextKind, relationship) in branches)
        {
            if (results.Count >= MaxPaths)
            {
                return;
            }

            Walk(nextId, nextKind, relationship, newPath, newVisited, outgoingCalls, executesSql, tableAccess, results);
        }
    }
}
