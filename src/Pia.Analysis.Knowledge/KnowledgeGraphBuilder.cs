using Pia.Core.Models;

namespace Pia.Analysis.Knowledge;

/// <summary>
/// Phase 5 entry point: materializes the unified <see cref="KnowledgeGraph"/> purely from facts
/// Phase 1-4 already established. This class does no parsing and no re-computation of
/// relationships Phase 4 already derived (Phase 5 §5, §7) — it only projects existing records
/// into the graph's node/edge shape, reusing every existing id, <see cref="Confidence"/> and
/// <see cref="SourceEvidence"/> verbatim.
/// </summary>
public static class KnowledgeGraphBuilder
{
    private const string ProjectNodeId = "project";

    public static KnowledgeGraph Build(
        ProjectOverview overview,
        CodeAnalysisResult csharp,
        SqlAnalysisResult sql,
        GraphAnalysisResult graph,
        SolutionMetadata? solution = null)
    {
        solution ??= SolutionMetadata.Empty;
        var nodes = new Dictionary<string, KnowledgeNode>();
        var edges = new List<KnowledgeEdge>();

        void AddNode(KnowledgeNode node)
        {
            // Never create a duplicate node for the same entity (Phase 5 §20).
            nodes.TryAdd(node.Id, node);
        }

        AddProject(overview, AddNode);
        var moduleOwnerLookup = AddModules(solution, AddNode, edges);
        var sourceFileIds = AddSourceFiles(csharp, sql, AddNode, edges, moduleOwnerLookup);
        AddNamespacesAndTypes(csharp, AddNode, edges, sourceFileIds);
        AddMembers(csharp, AddNode, edges);
        AddDatabaseSchema(sql, AddNode, edges);
        AddSqlStatements(sql, AddNode);
        AddDependencyGraphFacts(graph, AddNode, edges);
        AddCallGraphFacts(graph, AddNode, edges);
        AddCrossStageReferences(graph, edges);

        // Control-flow evidence (Phase 7-4D-3B-2B) is carried forward verbatim — the same
        // ControlFlowNode/ControlFlowEdge records CodeAnalysisResult already produced, never
        // re-derived, re-ordered, or converted into KnowledgeNode/KnowledgeEdge. Kept as its own
        // pair of lists rather than merged into nodes/edges — see KnowledgeGraph's own doc comment
        // for why mixing them would corrupt every existing path/reachability query.
        return new KnowledgeGraph(nodes.Values.ToList(), edges, csharp.ControlFlowNodes, csharp.ControlFlowEdges);
    }

    private static void AddProject(ProjectOverview overview, Action<KnowledgeNode> addNode)
    {
        var label = new DirectoryInfo(overview.ProjectRoot).Name;
        addNode(new KnowledgeNode(ProjectNodeId, KnowledgeNodeKind.Project, label, Evidence: null));
    }

    /// <summary>
    /// Phase 8-3: one <see cref="KnowledgeNodeKind.Module"/> node per discovered project, each
    /// <c>Contains</c>-linked from the single synthetic <see cref="KnowledgeNodeKind.Project"/> root
    /// — never replacing it, since the root still represents the whole analyzed scope regardless of
    /// how many (if any) modules it contains. <see cref="ProjectMetadata.ProjectReferenceIds"/>
    /// becomes an ordinary <see cref="KnowledgeEdgeKind.DependsOn"/> edge between two module nodes —
    /// deliberately reusing the exact edge kind a class-to-class dependency already uses, rather
    /// than inventing a parallel "project reference" taxonomy, per Phase 8-3's own "prefer
    /// additive/reuse" instruction. A reference to a project that was never discovered becomes an
    /// <see cref="ResolutionStatus.Unresolved"/> edge (<c>TargetId: null</c>) — recorded, never
    /// silently dropped and never fabricated as if the target existed (Phase 8-3 "Error Handling").
    /// Returns a lookup from each project's own directory (scan-root-relative, no trailing slash) to
    /// its module id, used by <see cref="AddSourceFiles"/> to attribute a file to its owning
    /// project by nearest-enclosing-directory — never by namespace or naming convention. Solution
    /// metadata with zero projects (every existing hand-built fixture, including
    /// <c>samples/OrderSystem</c>) adds no node and no edge at all: today's single-scope graph shape
    /// is preserved exactly.
    /// </summary>
    private static List<(string Directory, string ModuleId)> AddModules(
        SolutionMetadata solution, Action<KnowledgeNode> addNode, List<KnowledgeEdge> edges)
    {
        var moduleIdByProjectId = solution.Projects.ToDictionary(p => p.Id, p => ModuleNodeId(p.Id), StringComparer.Ordinal);
        var ownerLookup = new List<(string Directory, string ModuleId)>();

        foreach (var project in solution.Projects)
        {
            var moduleId = moduleIdByProjectId[project.Id];
            addNode(new KnowledgeNode(moduleId, KnowledgeNodeKind.Module, project.Name, project.Evidence));
            edges.Add(new KnowledgeEdge(ProjectNodeId, moduleId, KnowledgeEdgeKind.Contains, Confidence.High, ResolutionStatus.Resolved, Evidence: null));

            var directory = DirectoryOf(project.Id);
            ownerLookup.Add((directory, moduleId));

            foreach (var referenceId in project.ProjectReferenceIds)
            {
                if (moduleIdByProjectId.TryGetValue(referenceId, out var targetModuleId))
                {
                    edges.Add(new KnowledgeEdge(moduleId, targetModuleId, KnowledgeEdgeKind.DependsOn, Confidence.High, ResolutionStatus.Resolved, project.Evidence));
                }
                else
                {
                    edges.Add(new KnowledgeEdge(moduleId, null, KnowledgeEdgeKind.DependsOn, Confidence.Low, ResolutionStatus.Unresolved, project.Evidence));
                }
            }
        }

        // Longest directory prefix wins, so a file under a nested project directory resolves to the
        // nearest enclosing project rather than an outer one.
        return [.. ownerLookup.OrderByDescending(x => x.Directory.Length)];
    }

    private static string ModuleNodeId(string projectId) => $"module:{projectId}";

    private static string DirectoryOf(string relativeFilePath)
    {
        var index = relativeFilePath.LastIndexOf('/');
        return index >= 0 ? relativeFilePath[..index] : string.Empty;
    }

    /// <summary>The module owning a file, by nearest-enclosing-directory match — never by namespace or naming convention (Phase 8-3 "Source of Truth"). Null when no discovered project's directory contains the file.</summary>
    private static string? OwningModuleId(List<(string Directory, string ModuleId)> ownerLookup, string filePath)
    {
        var fileDirectory = DirectoryOf(filePath);
        foreach (var (directory, moduleId) in ownerLookup)
        {
            if (directory.Length == 0 || fileDirectory == directory || fileDirectory.StartsWith(directory + "/", StringComparison.Ordinal))
            {
                return moduleId;
            }
        }

        return null;
    }

    private static HashSet<string> AddSourceFiles(
        CodeAnalysisResult csharp, SqlAnalysisResult sql, Action<KnowledgeNode> addNode, List<KnowledgeEdge> edges,
        List<(string Directory, string ModuleId)> moduleOwnerLookup)
    {
        var filePaths = csharp.Types.Select(t => t.Evidence.FilePath)
            .Concat(sql.Statements.Select(s => s.Evidence.FilePath))
            .Concat(sql.DatabaseObjects.Select(o => o.Evidence.FilePath))
            .Distinct()
            .ToList();

        foreach (var path in filePaths)
        {
            addNode(new KnowledgeNode(path, KnowledgeNodeKind.SourceFile, path, Evidence: null));

            // A file owned by a discovered project is contained by that project's Module node
            // instead of the root — falling back to the root exactly as before this phase when no
            // project owns it (including every scope with zero discovered projects at all).
            var containerId = OwningModuleId(moduleOwnerLookup, path) ?? ProjectNodeId;
            edges.Add(new KnowledgeEdge(containerId, path, KnowledgeEdgeKind.Contains, Confidence.High, ResolutionStatus.Resolved, Evidence: null));
        }

        return [.. filePaths];
    }

    private static void AddNamespacesAndTypes(
        CodeAnalysisResult csharp, Action<KnowledgeNode> addNode, List<KnowledgeEdge> edges, HashSet<string> sourceFileIds)
    {
        foreach (var ns in csharp.Namespaces.Select(n => n.Name).Distinct())
        {
            addNode(new KnowledgeNode(NamespaceNodeId(ns), KnowledgeNodeKind.Namespace, ns, Evidence: null));
        }

        foreach (var type in csharp.Types)
        {
            var kind = type.Kind switch
            {
                TypeKind.Class => KnowledgeNodeKind.Class,
                TypeKind.Interface => KnowledgeNodeKind.Interface,
                TypeKind.Struct => KnowledgeNodeKind.Struct,
                TypeKind.Enum => KnowledgeNodeKind.Enum,
                _ => KnowledgeNodeKind.Class,
            };

            addNode(new KnowledgeNode(type.Id, kind, type.Name, type.Evidence));

            if (sourceFileIds.Contains(type.Evidence.FilePath))
            {
                edges.Add(new KnowledgeEdge(type.Evidence.FilePath, type.Id, KnowledgeEdgeKind.Declares, Confidence.High, ResolutionStatus.Resolved, type.Evidence));
            }

            if (type.Namespace is not null)
            {
                edges.Add(new KnowledgeEdge(NamespaceNodeId(type.Namespace), type.Id, KnowledgeEdgeKind.Contains, Confidence.High, ResolutionStatus.Resolved, type.Evidence));
            }
        }
    }

    private static void AddMembers(CodeAnalysisResult csharp, Action<KnowledgeNode> addNode, List<KnowledgeEdge> edges)
    {
        foreach (var method in csharp.Methods)
        {
            var kind = method.IsConstructor ? KnowledgeNodeKind.Constructor : KnowledgeNodeKind.Method;
            addNode(new KnowledgeNode(method.Id, kind, method.Name, method.Evidence));
            edges.Add(new KnowledgeEdge(method.ContainingTypeId, method.Id, KnowledgeEdgeKind.Declares, Confidence.High, ResolutionStatus.Resolved, method.Evidence));

            foreach (var parameter in method.Parameters)
            {
                var paramId = ParameterNodeId(method.Id, parameter.Name);
                addNode(new KnowledgeNode(paramId, KnowledgeNodeKind.Parameter, parameter.Name, method.Evidence));
                edges.Add(new KnowledgeEdge(method.Id, paramId, KnowledgeEdgeKind.HasParameter, Confidence.High, ResolutionStatus.Resolved, method.Evidence));
            }
        }

        foreach (var property in csharp.Properties)
        {
            addNode(new KnowledgeNode(property.Id, KnowledgeNodeKind.Property, property.Name, property.Evidence));
            edges.Add(new KnowledgeEdge(property.ContainingTypeId, property.Id, KnowledgeEdgeKind.Declares, Confidence.High, ResolutionStatus.Resolved, property.Evidence));
        }

        foreach (var field in csharp.Fields)
        {
            addNode(new KnowledgeNode(field.Id, KnowledgeNodeKind.Field, field.Name, field.Evidence));
            edges.Add(new KnowledgeEdge(field.ContainingTypeId, field.Id, KnowledgeEdgeKind.Declares, Confidence.High, ResolutionStatus.Resolved, field.Evidence));
        }
    }

    private static void AddDatabaseSchema(SqlAnalysisResult sql, Action<KnowledgeNode> addNode, List<KnowledgeEdge> edges)
    {
        foreach (var obj in sql.DatabaseObjects)
        {
            var kind = obj.Kind switch
            {
                DatabaseObjectKind.Table => KnowledgeNodeKind.Table,
                DatabaseObjectKind.View => KnowledgeNodeKind.View,
                DatabaseObjectKind.StoredProcedure => KnowledgeNodeKind.StoredProcedure,
                DatabaseObjectKind.Function => KnowledgeNodeKind.Function,
                DatabaseObjectKind.Trigger => KnowledgeNodeKind.Trigger,
                _ => KnowledgeNodeKind.Table,
            };

            addNode(new KnowledgeNode(obj.Id, kind, obj.Name, obj.Evidence));

            if (obj.Schema is not null)
            {
                var schemaId = SchemaNodeId(obj.Schema);
                addNode(new KnowledgeNode(schemaId, KnowledgeNodeKind.Schema, obj.Schema, Evidence: null));
                edges.Add(new KnowledgeEdge(schemaId, obj.Id, KnowledgeEdgeKind.Contains, Confidence.High, ResolutionStatus.Resolved, obj.Evidence));
            }

            foreach (var column in obj.Columns)
            {
                var columnId = ColumnNodeId(obj.Id, column);
                addNode(new KnowledgeNode(columnId, KnowledgeNodeKind.Column, column, obj.Evidence));
                edges.Add(new KnowledgeEdge(obj.Id, columnId, KnowledgeEdgeKind.HasColumn, Confidence.High, ResolutionStatus.Resolved, obj.Evidence));
            }

            foreach (var parameter in obj.Parameters)
            {
                var paramId = ParameterNodeId(obj.Id, parameter);
                addNode(new KnowledgeNode(paramId, KnowledgeNodeKind.Parameter, parameter, obj.Evidence));
                edges.Add(new KnowledgeEdge(obj.Id, paramId, KnowledgeEdgeKind.HasParameter, Confidence.High, ResolutionStatus.Resolved, obj.Evidence));
            }
        }

        foreach (var relationship in sql.Relationships)
        {
            var fromColumnId = ColumnNodeId(relationship.FromTable, relationship.FromColumn);
            var toColumnId = ColumnNodeId(relationship.ToTable, relationship.ToColumn);

            // The FK's endpoints are always real per Phase 3 (only explicit FKs are ever recorded),
            // but ensure both Column nodes exist even if a CREATE TABLE for one side wasn't seen.
            addNode(new KnowledgeNode(fromColumnId, KnowledgeNodeKind.Column, relationship.FromColumn, relationship.Evidence));
            addNode(new KnowledgeNode(toColumnId, KnowledgeNodeKind.Column, relationship.ToColumn, relationship.Evidence));

            edges.Add(new KnowledgeEdge(fromColumnId, toColumnId, KnowledgeEdgeKind.ForeignKey, relationship.Confidence, ResolutionStatus.Resolved, relationship.Evidence));
        }
    }

    private static void AddSqlStatements(SqlAnalysisResult sql, Action<KnowledgeNode> addNode)
    {
        foreach (var statement in sql.Statements)
        {
            var label = statement.Tables.Count > 0
                ? $"{statement.Operation} {statement.Tables[0].Table ?? "?"}"
                : statement.Operation.ToString();

            addNode(new KnowledgeNode(statement.Id, KnowledgeNodeKind.SqlStatement, label, statement.Evidence));
        }
    }

    private static void AddDependencyGraphFacts(GraphAnalysisResult graph, Action<KnowledgeNode> addNode, List<KnowledgeEdge> edges)
    {
        foreach (var nodeId in graph.Dependencies.Nodes)
        {
            // Types are already added by AddNamespacesAndTypes when known; this only fills in the
            // rare case a dependency edge endpoint wasn't otherwise declared in this analysis run.
            addNode(new KnowledgeNode(nodeId, KnowledgeNodeKind.Class, ShortName(nodeId), Evidence: null));
        }

        foreach (var edge in graph.Dependencies.Edges)
        {
            var kind = edge.Kind switch
            {
                DependencyKind.Inheritance => KnowledgeEdgeKind.Inherits,
                DependencyKind.InterfaceImplementation => KnowledgeEdgeKind.Implements,
                _ => KnowledgeEdgeKind.DependsOn,
            };

            edges.Add(new KnowledgeEdge(edge.FromTypeId, edge.ToTypeId, kind, Confidence.High, ResolutionStatus.Resolved, edge.Evidence));
        }
    }

    private static void AddCallGraphFacts(GraphAnalysisResult graph, Action<KnowledgeNode> addNode, List<KnowledgeEdge> edges)
    {
        foreach (var node in graph.CallGraph.Nodes)
        {
            // Methods declared in the analyzed project are already added by AddMembers with full
            // evidence; this only adds a minimal stub for an external/BCL call target, so CALLS
            // edges never dangle to a missing node.
            addNode(new KnowledgeNode(node.Id, KnowledgeNodeKind.Method, ShortMethodName(node.Id), Evidence: null));
        }

        foreach (var edge in graph.CallGraph.Edges)
        {
            edges.Add(new KnowledgeEdge(edge.SourceMethodId, edge.TargetMethodId, KnowledgeEdgeKind.Calls, edge.Confidence, edge.ResolutionStatus, edge.Evidence));
        }
    }

    private static void AddCrossStageReferences(GraphAnalysisResult graph, List<KnowledgeEdge> edges)
    {
        foreach (var reference in graph.References)
        {
            var kind = reference.Kind switch
            {
                AnalysisRelationshipKind.ExecutesSql => KnowledgeEdgeKind.ExecutesSql,
                AnalysisRelationshipKind.Writes => KnowledgeEdgeKind.Writes,
                _ => KnowledgeEdgeKind.Reads,
            };

            edges.Add(new KnowledgeEdge(reference.FromId, reference.ToId, kind, reference.Confidence, ResolutionStatus.Resolved, reference.Evidence));
        }
    }

    private static string NamespaceNodeId(string name) => $"namespace:{name}";
    private static string SchemaNodeId(string schema) => $"schema:{schema}";
    private static string ColumnNodeId(string tableId, string column) => $"{tableId}.{column}";
    private static string ParameterNodeId(string ownerId, string parameterName) => $"{ownerId}#param:{parameterName}";

    private static string ShortName(string id) => id.Contains('.') ? id[(id.LastIndexOf('.') + 1)..] : id;

    private static string ShortMethodName(string id)
    {
        var paren = id.IndexOf('(');
        var head = paren >= 0 ? id[..paren] : id;
        return ShortName(head);
    }
}
