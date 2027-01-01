using Pia.AI.Context;
using Pia.AI.Reasoning;
using Pia.Analysis.Knowledge;
using Pia.Core.Models;

namespace Pia.AI.SystemUnderstanding;

/// <summary>
/// Projects a <see cref="KnowledgeGraph"/> into a <see cref="StructuralSystemModel"/> (Phase
/// 6-6-2) — read-only, deterministic, no AI call, no re-parsing. Every list is built once from
/// <see cref="KnowledgeGraph.Nodes"/>/<see cref="KnowledgeGraph.Edges"/> or via
/// <see cref="KnowledgeGraphQuery"/>'s existing lookups, then sorted by id so output never depends
/// on dictionary/enumeration order (Phase 6-6-2 §37). It organizes facts; it never invents one —
/// see the type-level docs on <see cref="StructuralSystemModel"/> for what is and isn't reused.
/// </summary>
public static class StructuralDiscovery
{
    private static readonly KnowledgeNodeKind[] TypeKinds = [KnowledgeNodeKind.Class, KnowledgeNodeKind.Interface, KnowledgeNodeKind.Struct, KnowledgeNodeKind.Enum];
    private static readonly KnowledgeNodeKind[] MethodKinds = [KnowledgeNodeKind.Method, KnowledgeNodeKind.Constructor];
    private static readonly KnowledgeNodeKind[] DatabaseObjectKinds =
    [
        KnowledgeNodeKind.Database, KnowledgeNodeKind.Schema, KnowledgeNodeKind.Table, KnowledgeNodeKind.View,
        KnowledgeNodeKind.StoredProcedure, KnowledgeNodeKind.Function, KnowledgeNodeKind.Trigger, KnowledgeNodeKind.Column,
    ];

    public static StructuralSystemModel Build(KnowledgeGraph graph, StructuralDiscoveryOptions? options = null)
    {
        options ??= new StructuralDiscoveryOptions();
        var query = new KnowledgeGraphQuery(graph);
        var nodesById = graph.Nodes.ToDictionary(n => n.Id);

        var warnings = new List<string>();

        var (sourceFiles, sourceFilesTruncated) = Cap(NodesOfKind(graph, KnowledgeNodeKind.SourceFile), options.MaxNodes);
        var (namespaces, namespacesTruncated) = Cap(NodesOfKind(graph, KnowledgeNodeKind.Namespace), options.MaxNodes);
        var (types, typesTruncated) = Cap(NodesOfKind(graph, TypeKinds), options.MaxNodes);
        var (methods, methodsTruncated) = Cap(NodesOfKind(graph, MethodKinds), options.MaxNodes);
        var (databaseObjects, databaseObjectsTruncated) = Cap(NodesOfKind(graph, DatabaseObjectKinds), options.MaxNodes);
        var (sqlStatements, sqlStatementsTruncated) = Cap(NodesOfKind(graph, KnowledgeNodeKind.SqlStatement), options.MaxNodes);
        var (properties, propertiesTruncated) = Cap(NodesOfKind(graph, KnowledgeNodeKind.Property), options.MaxNodes);
        var (fields, fieldsTruncated) = Cap(NodesOfKind(graph, KnowledgeNodeKind.Field), options.MaxNodes);
        var (parameters, parametersTruncated) = Cap(NodesOfKind(graph, KnowledgeNodeKind.Parameter), options.MaxNodes);
        // Phase 8-3: a straight, capped, sorted pass-through of every discovered project's Module
        // node — empty for every scope with no discoverable .csproj (unchanged from every prior
        // phase). Its DependsOn (project reference) edges need no separate list: they are already
        // captured by the existing `dependencies` projection below (EdgesOfKind DependsOn/Implements/Inherits).
        var (modules, modulesTruncated) = Cap(NodesOfKind(graph, KnowledgeNodeKind.Module), options.MaxNodes);

        var (dependencies, dependenciesTruncated) = Cap(EdgesOfKind(graph, KnowledgeEdgeKind.DependsOn, KnowledgeEdgeKind.Implements, KnowledgeEdgeKind.Inherits), options.MaxEdges);
        var (callRelationships, callsTruncated) = Cap(EdgesOfKind(graph, KnowledgeEdgeKind.Calls), options.MaxEdges);
        var (databaseAccess, databaseAccessTruncated) = Cap(EdgesOfKind(graph, KnowledgeEdgeKind.Reads, KnowledgeEdgeKind.Writes, KnowledgeEdgeKind.ExecutesSql), options.MaxEdges);
        var (foreignKeys, foreignKeysTruncated) = Cap(EdgesOfKind(graph, KnowledgeEdgeKind.ForeignKey), options.MaxEdges);
        var (declarations, declarationsTruncated) = Cap(EdgesOfKind(graph, KnowledgeEdgeKind.Declares, KnowledgeEdgeKind.HasParameter), options.MaxEdges);

        // Phase 7-4D-3B-2C: a straight, capped, deterministically-sorted pass-through of the
        // KnowledgeGraph's own separate control-flow lists — never merged with the KnowledgeEdge-
        // typed lists above, and never re-derived (ControlFlowNode/ControlFlowEdge are a different
        // type entirely, so no NodesOfKind/EdgesOfKind filter could ever pick them up by accident).
        var (controlFlowNodes, controlFlowNodesTruncated) = Cap(
            graph.ControlFlowNodes.OrderBy(n => n.Id, StringComparer.Ordinal).ToList(), options.MaxNodes);
        var (controlFlowEdges, controlFlowEdgesTruncated) = Cap(
            graph.ControlFlowEdges.OrderBy(e => e.SourceNodeId, StringComparer.Ordinal).ThenBy(e => e.TargetNodeId, StringComparer.Ordinal).ThenBy(e => e.Kind).ToList(),
            options.MaxEdges);

        var namespaceGroups = GroupByContainment(graph, nodesById, namespaces, TypeKinds, ComponentGroupingDimension.Namespace);
        var schemaGroups = GroupByContainment(graph, nodesById, NodesOfKind(graph, KnowledgeNodeKind.Schema), DatabaseObjectKinds, ComponentGroupingDimension.DatabaseSchema);

        var candidateEntryPoints = DiscoverCandidateEntryPoints(query, methods, options.MaxEntryPoints);
        var (entryPoints, entryPointsTruncated) = Cap(candidateEntryPoints, options.MaxEntryPoints);

        var executionPaths = SelectExecutionPaths(query, entryPoints, options.MaxExecutionPaths);
        var pathsTruncated = executionPaths.Count >= options.MaxExecutionPaths;

        var unresolvedCount = graph.Edges.Count(e => e.ResolutionStatus == ResolutionStatus.Unresolved);

        // The Knowledge Graph does not carry Phase 3's IsDynamic flag on a node — the closest
        // honest proxy is a SqlStatement with an incoming EXECUTES_SQL but no outgoing
        // READS/WRITES at all. This never fabricates a table; it only counts absence of one.
        var sqlIdsWithAccess = databaseAccess.Where(e => e.Kind is KnowledgeEdgeKind.Reads or KnowledgeEdgeKind.Writes).Select(e => e.SourceId).ToHashSet();
        var dynamicSqlCandidateCount = sqlStatements.Count(s => !sqlIdsWithAccess.Contains(s.Id));

        var evidence = CollectEvidence(
            sourceFiles.Concat(types).Concat(methods).Concat(databaseObjects).Concat(sqlStatements).Concat(properties).Concat(fields).Concat(parameters).Concat(modules).ToList(),
            dependencies.Concat(callRelationships).Concat(databaseAccess).Concat(foreignKeys).Concat(declarations).ToList());

        var evidencedNodeCount = graph.Nodes.Count(n => n.Evidence is not null);
        var coverage = graph.Nodes.Count == 0 ? 0.0 : Math.Round(100.0 * evidencedNodeCount / graph.Nodes.Count, 1);

        var nodeCountsByKind = graph.Nodes
            .GroupBy(n => n.Kind)
            .OrderBy(g => g.Key.ToString(), StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count());

        var summary = new SystemStructureSummary(
            SourceFileCount: sourceFiles.Count,
            NamespaceCount: namespaces.Count,
            TypeCount: types.Count,
            MethodCount: methods.Count,
            DatabaseObjectCount: databaseObjects.Count,
            SqlStatementCount: sqlStatements.Count,
            PropertyCount: properties.Count,
            FieldCount: fields.Count,
            ParameterCount: parameters.Count,
            ModuleCount: modules.Count,
            DependencyCount: dependencies.Count,
            CallCount: callRelationships.Count,
            DatabaseAccessCount: databaseAccess.Count,
            ForeignKeyCount: foreignKeys.Count,
            ControlFlowNodeCount: controlFlowNodes.Count,
            ControlFlowEdgeCount: controlFlowEdges.Count,
            ExecutionPathCount: executionPaths.Count,
            CandidateEntryPointCount: entryPoints.Count,
            UnresolvedRelationshipCount: unresolvedCount,
            DynamicSqlStatementCandidateCount: dynamicSqlCandidateCount,
            NodesWithEvidence: evidencedNodeCount,
            TotalNodes: graph.Nodes.Count,
            EvidenceCoveragePercentage: coverage,
            NodeCountsByKind: nodeCountsByKind);

        var truncatedFlags = new[]
        {
            sourceFilesTruncated, namespacesTruncated, typesTruncated, methodsTruncated, databaseObjectsTruncated,
            sqlStatementsTruncated, propertiesTruncated, fieldsTruncated, parametersTruncated, modulesTruncated,
            dependenciesTruncated, callsTruncated, databaseAccessTruncated, foreignKeysTruncated, declarationsTruncated,
            controlFlowNodesTruncated, controlFlowEdgesTruncated,
            entryPointsTruncated, pathsTruncated,
        };

        var isTruncated = truncatedFlags.Any(t => t);
        if (isTruncated)
        {
            warnings.Add("One or more structural lists were capped by StructuralDiscoveryOptions; the model is not exhaustive.");
        }

        return new StructuralSystemModel(
            sourceFiles, namespaces, types, methods, databaseObjects, sqlStatements, properties, fields, parameters, modules,
            dependencies, callRelationships, databaseAccess, foreignKeys, declarations,
            controlFlowNodes, controlFlowEdges,
            namespaceGroups, schemaGroups, entryPoints, executionPaths, evidence, summary,
            isTruncated, isTruncated ? "One or more structural lists were capped; see StructuralDiscoveryOptions." : null,
            warnings);
    }

    private static List<KnowledgeNode> NodesOfKind(KnowledgeGraph graph, params KnowledgeNodeKind[] kinds)
    {
        var set = kinds.ToHashSet();
        return graph.Nodes.Where(n => set.Contains(n.Kind)).OrderBy(n => n.Id, StringComparer.Ordinal).ToList();
    }

    private static List<KnowledgeEdge> EdgesOfKind(KnowledgeGraph graph, params KnowledgeEdgeKind[] kinds)
    {
        var set = kinds.ToHashSet();
        return graph.Edges
            .Where(e => set.Contains(e.Kind))
            .OrderBy(e => e.SourceId, StringComparer.Ordinal)
            .ThenBy(e => e.TargetId, StringComparer.Ordinal)
            .ThenBy(e => e.Kind)
            .ToList();
    }

    private static (List<T> Items, bool Truncated) Cap<T>(List<T> items, int max) =>
        items.Count > max ? (items.Take(max).ToList(), true) : (items, false);

    private static List<ComponentGroup> GroupByContainment(
        KnowledgeGraph graph,
        IReadOnlyDictionary<string, KnowledgeNode> nodesById,
        IReadOnlyList<KnowledgeNode> containerNodes,
        IReadOnlyCollection<KnowledgeNodeKind> memberKinds,
        ComponentGroupingDimension dimension)
    {
        var memberKindSet = memberKinds.ToHashSet();
        var groups = new List<ComponentGroup>();
        var containedByContainerId = graph.Edges
            .Where(e => e.Kind == KnowledgeEdgeKind.Contains && e.TargetId is not null)
            .ToLookup(e => e.SourceId, e => e.TargetId!);
        foreach (var container in containerNodes)
        {
            var memberIds = containedByContainerId[container.Id]
                .Where(id => nodesById.TryGetValue(id, out var member) && memberKindSet.Contains(member.Kind))
                .OrderBy(id => id, StringComparer.Ordinal)
                .ToList();

            if (memberIds.Count > 0)
            {
                groups.Add(new ComponentGroup(dimension, container.Label, memberIds));
            }
        }

        return groups.OrderBy(g => g.GroupKey, StringComparer.Ordinal).ToList();
    }

    private static List<CandidateEntryPoint> DiscoverCandidateEntryPoints(
        KnowledgeGraphQuery query, IReadOnlyList<KnowledgeNode> methods, int maxEntryPoints)
    {
        var candidates = new List<CandidateEntryPoint>();

        foreach (var method in methods)
        {
            var hasIncomingCall = query.GetIncoming(method.Id).Any(e => e.Kind == KnowledgeEdgeKind.Calls);
            if (hasIncomingCall)
            {
                continue;
            }

            var hasOutgoingExecution = query.GetOutgoing(method.Id).Any(e => e.Kind is KnowledgeEdgeKind.Calls or KnowledgeEdgeKind.ExecutesSql);
            var confidence = hasOutgoingExecution ? Confidence.Medium : Confidence.Low;
            var reason = hasOutgoingExecution
                ? "No incoming CALLS edge; participates in at least one outgoing CALLS/EXECUTES_SQL relationship."
                : "No incoming CALLS edge; call-graph root with no further outgoing execution relationship observed.";

            candidates.Add(new CandidateEntryPoint(method.Id, confidence, reason));
            if (candidates.Count >= maxEntryPoints)
            {
                break;
            }
        }

        return candidates;
    }

    /// <summary>
    /// Reuses <see cref="KnowledgeGraphContextBuilder"/>'s existing terminal-based path detection
    /// (Phase 6-2) for each candidate entry point, rather than reimplementing traversal — Phase
    /// 6-6-2 §12/§49.
    /// </summary>
    private static List<EvidenceContextPath> SelectExecutionPaths(
        KnowledgeGraphQuery query, IReadOnlyList<CandidateEntryPoint> entryPoints, int maxExecutionPaths)
    {
        var paths = new List<EvidenceContextPath>();
        var seen = new HashSet<string>();

        foreach (var entryPoint in entryPoints)
        {
            if (paths.Count >= maxExecutionPaths)
            {
                break;
            }

            var entryPaths = KnowledgeGraphContextBuilder.FindExecutionPaths(
                query,
                ContextRequest.ForNode(entryPoint.NodeId) with { IncludeIncoming = false, MaxPaths = maxExecutionPaths });

            foreach (var path in entryPaths)
            {
                if (paths.Count >= maxExecutionPaths)
                {
                    break;
                }

                var key = string.Join(">", path.NodeIds);
                if (seen.Add(key))
                {
                    paths.Add(path);
                }
            }
        }

        return paths;
    }

    private static List<EvidenceReference> CollectEvidence(IReadOnlyList<KnowledgeNode> nodes, IReadOnlyList<KnowledgeEdge> edges)
    {
        var evidence = new List<EvidenceReference>();

        foreach (var node in nodes)
        {
            if (node.Evidence is not null)
            {
                evidence.Add(EvidenceReference.ForNode(node.Id));
            }
        }

        foreach (var edge in edges)
        {
            if (edge.Evidence is not null)
            {
                evidence.Add(EvidenceReference.ForEdge(edge.SourceId, edge.TargetId, edge.Kind));
            }
        }

        return evidence;
    }
}
