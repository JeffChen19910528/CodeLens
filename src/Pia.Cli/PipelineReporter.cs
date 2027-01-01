using Pia.Core.Models;

namespace Pia.Cli;

/// <summary>Console summaries of each analysis stage. Presentation only: it computes nothing other commands depend on.</summary>
internal static class PipelineReporter
{
    public static void Overview(ProjectOverview overview)
    {
        Console.WriteLine();
        Console.WriteLine($"Files:     {overview.TotalFileCount}");
        Console.WriteLine($"Source:    {overview.SourceFileCount}");
        Console.WriteLine($"Tests:     {overview.TestFileCount}");
        Console.WriteLine($"Languages: {string.Join(", ", overview.Languages)}");
    }

    public static void CSharp(CodeAnalysisResult csharpResult, int fileCount)
    {
        Console.WriteLine();
        Console.WriteLine($"C# files analyzed: {fileCount}");
        Console.WriteLine($"Namespaces:        {csharpResult.Namespaces.Count}");
        Console.WriteLine($"Types:             {csharpResult.Types.Count}");
        Console.WriteLine($"  Classes:           {csharpResult.Types.Count(t => t.Kind == TypeKind.Class)}");
        Console.WriteLine($"  Interfaces:        {csharpResult.Types.Count(t => t.Kind == TypeKind.Interface)}");
        Console.WriteLine($"  Structs:           {csharpResult.Types.Count(t => t.Kind == TypeKind.Struct)}");
        Console.WriteLine($"  Enums:             {csharpResult.Types.Count(t => t.Kind == TypeKind.Enum)}");
        Console.WriteLine($"Methods:           {csharpResult.Methods.Count} (constructors: {csharpResult.Methods.Count(m => m.IsConstructor)}, async: {csharpResult.Methods.Count(m => m.IsAsync)})");
        Console.WriteLine($"Properties:        {csharpResult.Properties.Count}");
        Console.WriteLine($"Fields:            {csharpResult.Fields.Count}");
        Console.WriteLine($"Invocations:       {csharpResult.Invocations.Count} (resolved: {csharpResult.Invocations.Count(i => i.TargetMethodId is not null)})");
    }

    public static void Sql(SqlAnalysisResult sqlResult, int fileCount)
    {
        Console.WriteLine();
        Console.WriteLine($"SQL files analyzed: {fileCount}");
        Console.WriteLine($"SQL statements:     {sqlResult.Statements.Count}");
        Console.WriteLine($"  SELECT:             {sqlResult.Statements.Count(s => s.Operation == SqlOperationKind.Select)}");
        Console.WriteLine($"  INSERT:             {sqlResult.Statements.Count(s => s.Operation == SqlOperationKind.Insert)}");
        Console.WriteLine($"  UPDATE:             {sqlResult.Statements.Count(s => s.Operation == SqlOperationKind.Update)}");
        Console.WriteLine($"  DELETE:             {sqlResult.Statements.Count(s => s.Operation == SqlOperationKind.Delete)}");
        Console.WriteLine($"  MERGE:              {sqlResult.Statements.Count(s => s.Operation == SqlOperationKind.Merge)}");
        Console.WriteLine($"  EXECUTE:            {sqlResult.Statements.Count(s => s.Operation == SqlOperationKind.Execute)}");
        Console.WriteLine($"Dynamic/unresolved: {sqlResult.Statements.Count(s => s.IsDynamic)}");
        Console.WriteLine($"Database objects:   {sqlResult.DatabaseObjects.Count}");
        Console.WriteLine($"  Tables:             {sqlResult.DatabaseObjects.Count(o => o.Kind == DatabaseObjectKind.Table)}");
        Console.WriteLine($"  Views:              {sqlResult.DatabaseObjects.Count(o => o.Kind == DatabaseObjectKind.View)}");
        Console.WriteLine($"  Stored procedures:  {sqlResult.DatabaseObjects.Count(o => o.Kind == DatabaseObjectKind.StoredProcedure)}");
        Console.WriteLine($"  Functions:          {sqlResult.DatabaseObjects.Count(o => o.Kind == DatabaseObjectKind.Function)}");
        Console.WriteLine($"  Triggers:           {sqlResult.DatabaseObjects.Count(o => o.Kind == DatabaseObjectKind.Trigger)}");
        Console.WriteLine($"Relationships (FK): {sqlResult.Relationships.Count}");
        Console.WriteLine($"ORM accesses:       {sqlResult.OrmAccesses.Count}");
    }

    public static void Graph(GraphAnalysisResult graphResult)
    {
        Console.WriteLine();
        Console.WriteLine($"Dependency edges:   {graphResult.Dependencies.Edges.Count} ({graphResult.Dependencies.Nodes.Count} types)");
        Console.WriteLine($"Call graph nodes:   {graphResult.CallGraph.Nodes.Count}");
        Console.WriteLine($"Call graph edges:   {graphResult.CallGraph.Edges.Count} (unresolved: {graphResult.CallGraph.Edges.Count(e => e.ResolutionStatus == ResolutionStatus.Unresolved)})");
        Console.WriteLine($"SQL linkages:       {graphResult.References.Count(r => r.Kind == AnalysisRelationshipKind.ExecutesSql)}");
        Console.WriteLine($"Table linkages:     {graphResult.References.Count(r => r.Kind is AnalysisRelationshipKind.Reads or AnalysisRelationshipKind.Writes)}");
        Console.WriteLine($"Execution paths:    {graphResult.ExecutionPaths.Count}");
    }

    public static void Solution(SolutionMetadata solution)
    {
        if (solution.Projects.Count > 0)
        {
            Console.WriteLine($"Projects discovered: {solution.Projects.Count}" + (solution.Name is not null ? $" (solution: {solution.Name})" : string.Empty));
            foreach (var project in solution.Projects)
            {
                Console.WriteLine($"  {project.Id}" + (project.ProjectReferenceIds.Count > 0 ? $" -> {string.Join(", ", project.ProjectReferenceIds)}" : string.Empty));
            }
        }
        else
        {
            Console.WriteLine("Projects discovered: 0 (single flat scope; no .csproj found)");
        }

        foreach (var warning in solution.Warnings)
        {
            Console.WriteLine($"  {Localization.Warning(warning)}");
        }
    }

    public static void Knowledge(KnowledgeGraph knowledgeGraph)
    {
        Console.WriteLine();
        Console.WriteLine($"Knowledge graph nodes: {knowledgeGraph.Nodes.Count}");
        foreach (var group in knowledgeGraph.Nodes.GroupBy(n => n.Kind).OrderByDescending(g => g.Count()))
        {
            Console.WriteLine($"  {group.Key,-16} {group.Count()}");
        }

        Console.WriteLine($"Knowledge graph edges: {knowledgeGraph.Edges.Count} (unresolved: {knowledgeGraph.Edges.Count(e => e.ResolutionStatus == ResolutionStatus.Unresolved)})");
        foreach (var group in knowledgeGraph.Edges.GroupBy(e => e.Kind).OrderByDescending(g => g.Count()))
        {
            Console.WriteLine($"  {group.Key,-16} {group.Count()}");
        }

        var evidenced = knowledgeGraph.Nodes.Count(n => n.Evidence is not null);
        Console.WriteLine($"Evidence coverage:  {evidenced}/{knowledgeGraph.Nodes.Count} nodes ({(knowledgeGraph.Nodes.Count == 0 ? 0 : evidenced * 100 / knowledgeGraph.Nodes.Count)}%)");
        Console.WriteLine("Confidence distribution (edges): " + string.Join(", ",
            knowledgeGraph.Edges.GroupBy(e => e.Confidence).OrderByDescending(g => g.Key).Select(g => $"{g.Key}={g.Count()}")));
    }
}
