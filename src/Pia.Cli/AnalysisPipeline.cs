using Pia.Analysis.Graph;
using Pia.Analysis.Knowledge;
using Pia.Analyzers.CSharp;
using Pia.Analyzers.Roslyn;
using Pia.Core.Configuration;
using Pia.Core.IO;
using Pia.Core.Models;
using Pia.Scanner;
using SqlAnalyzer = Pia.Analyzers.Sql.SqlAnalyzer;

namespace Pia.Cli;

internal sealed record PipelineResult(
    ProjectOverview Overview,
    CodeAnalysisResult CSharp,
    SqlAnalysisResult Sql,
    GraphAnalysisResult Graph,
    KnowledgeGraph Knowledge);

/// <summary>Scan → C# → SQL → graphs → solution structure → Knowledge Graph, reporting each stage as it completes.</summary>
internal static class AnalysisPipeline
{
    public static PipelineResult Run(string projectPath)
    {
        Console.WriteLine("Scanning Project...");
        var root = Path.GetFullPath(projectPath);
        var overview = new ProjectScanner().Scan(root, new ScanOptions());
        PipelineReporter.Overview(overview);

        var csharpFiles = FilesOf(overview, FileCategory.SourceCode, "C#");
        Step("Analyzing C#...");
        var csharpSources = CSharpSourceSet.Load(root, csharpFiles);
        var csharp = CSharpAnalyzer.Analyze(csharpSources);
        PipelineReporter.CSharp(csharp, csharpFiles.Count);

        var sqlFiles = FilesOf(overview, FileCategory.DatabaseScript, "SQL");
        Step("Analyzing SQL...");
        var sql = new SqlAnalyzer().Analyze(root, sqlFiles, csharpSources);
        PipelineReporter.Sql(sql, sqlFiles.Count);

        Step("Building dependency & call graph...");
        var graph = GraphBuilder.Build(csharp, sql);
        PipelineReporter.Graph(graph);

        Step("Discovering project/solution structure...");
        var solution = SolutionDiscovery.Discover(
            overview.Files, relativePath => SafeSourceReader.ReadOrEmpty(Path.Combine(root, relativePath), relativePath));
        PipelineReporter.Solution(solution);

        Step("Building knowledge graph...");
        var knowledge = KnowledgeGraphBuilder.Build(overview, csharp, sql, graph, solution);
        PipelineReporter.Knowledge(knowledge);

        Step("Analysis completed.");
        return new PipelineResult(overview, csharp, sql, graph, knowledge);
    }

    private static List<string> FilesOf(ProjectOverview overview, FileCategory category, string language) => overview.Files
        .Where(f => f.Category == category && f.Language == language)
        .Select(f => f.RelativePath)
        .ToList();

    private static void Step(string message)
    {
        Console.WriteLine();
        Console.WriteLine(message);
    }
}
