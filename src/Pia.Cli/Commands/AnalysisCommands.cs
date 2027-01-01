using Pia.AI.Context;

namespace Pia.Cli.Commands;

/// <summary><c>scan</c>, <c>analyze</c>, <c>graph</c> and <c>context</c>: static analysis only, no AI.</summary>
internal static class AnalysisCommands
{
    public static int Scan(string[] args)
    {
        if (!CliArguments.TryParseProject(args, out var projectPath, out var outputDir))
        {
            return 1;
        }

        Console.WriteLine("Scanning Project...");
        var overview = new Pia.Scanner.ProjectScanner().Scan(projectPath, new Pia.Core.Configuration.ScanOptions());
        PipelineReporter.Overview(overview);

        Console.WriteLine();
        Console.WriteLine("Analysis completed.");

        if (outputDir is not null)
        {
            Directory.CreateDirectory(outputDir);
            var jsonPath = Path.Combine(outputDir, "project.json");
            CliOutput.WriteJson(jsonPath, overview);
            CliOutput.Wrote(jsonPath);
        }

        return 0;
    }

    public static int Analyze(string[] args)
    {
        if (!CliArguments.TryParseProject(args, out var projectPath, out var outputDir))
        {
            return 1;
        }

        var result = AnalysisPipeline.Run(projectPath);

        if (outputDir is not null)
        {
            var analysisDir = Path.Combine(outputDir, "analysis");
            Directory.CreateDirectory(analysisDir);
            CliOutput.WriteJson(Path.Combine(analysisDir, "project.json"), result.Overview);
            CliOutput.WriteJson(Path.Combine(analysisDir, "csharp.json"), result.CSharp);
            CliOutput.WriteJson(Path.Combine(analysisDir, "sql.json"), result.Sql);
            CliOutput.WriteJson(Path.Combine(analysisDir, "dependencies.json"), result.Graph.Dependencies);
            CliOutput.WriteJson(Path.Combine(analysisDir, "callgraph.json"), new
            {
                result.Graph.CallGraph,
                result.Graph.References,
                result.Graph.ExecutionPaths,
            });
            CliOutput.WriteJson(Path.Combine(analysisDir, "knowledge-graph.json"), result.Knowledge);
            CliOutput.Wrote(analysisDir);
        }

        return 0;
    }

    public static int Graph(string[] args)
    {
        if (!CliArguments.TryParseProject(args, out var projectPath, out var outputDir))
        {
            return 1;
        }

        var result = AnalysisPipeline.Run(projectPath);

        var graphsDir = Path.Combine(outputDir ?? ".", "graphs");
        Directory.CreateDirectory(graphsDir);
        File.WriteAllText(Path.Combine(graphsDir, "dependency.mmd"), MermaidWriter.WriteDependencyGraph(result.Graph.Dependencies));
        File.WriteAllText(Path.Combine(graphsDir, "callgraph.mmd"), MermaidWriter.WriteCallGraph(result.Graph.CallGraph));
        File.WriteAllText(Path.Combine(graphsDir, "execution-paths.mmd"), MermaidWriter.WriteExecutionPaths(result.Graph.ExecutionPaths));
        File.WriteAllText(Path.Combine(graphsDir, "knowledge-graph.mmd"), MermaidWriter.WriteKnowledgeGraph(result.Knowledge));
        CliOutput.Wrote(graphsDir);

        return 0;
    }

    /// <summary><c>&lt;projectPath&gt; &lt;targetNodeId&gt; [--output &lt;dir&gt;]</c></summary>
    public static int Context(string[] args)
    {
        if (args.Length < 2)
        {
            CliArguments.Missing("<projectPath> or <targetNodeId>");
            return 1;
        }

        var targetNodeId = args[1];
        if (!CliArguments.TryParseProject([args[0], .. args[2..]], out var projectPath, out var outputDir))
        {
            return 1;
        }

        var knowledgeGraph = AnalysisPipeline.Run(projectPath).Knowledge;

        Console.WriteLine();
        Console.WriteLine($"Building evidence context for '{targetNodeId}'...");

        var context = KnowledgeGraphContextBuilder.Build(knowledgeGraph, ContextRequest.ForNode(targetNodeId));

        Console.WriteLine();
        Console.WriteLine(context.Summary);
        Console.WriteLine($"Context nodes: {context.Nodes.Count}, edges: {context.Edges.Count}, paths: {context.Paths.Count}, evidence items: {context.Evidence.Count}");
        if (context.IsTruncated)
        {
            Console.WriteLine($"TRUNCATED: {context.TruncationReason}");
        }

        // Debug output, kept apart from the authoritative analysis/ artifacts so it is never mistaken for a graph fact.
        if (outputDir is not null)
        {
            CliOutput.WriteArtifact(
                Path.Combine(outputDir, "analysis", "ai-context"),
                CliOutput.SafeFileName(targetNodeId) + ".json",
                EvidenceContextSerializer.ToJson(context));
        }

        return 0;
    }
}
