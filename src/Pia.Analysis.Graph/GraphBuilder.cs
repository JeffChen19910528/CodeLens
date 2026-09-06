using Pia.Core.Models;

namespace Pia.Analysis.Graph;

/// <summary>
/// Phase 4 entry point: materializes the <see cref="DependencyGraph"/>, <see cref="CallGraph"/>,
/// cross-stage <see cref="AnalysisReference"/>s, and traced <see cref="ExecutionPath"/>s from an
/// already-produced <see cref="CodeAnalysisResult"/> and <see cref="SqlAnalysisResult"/>. This
/// project deliberately has no dependency on Roslyn, ScriptDom, or any parser — everything it
/// needs is already in those two Core-model results (Phase 4 §12: "do not duplicate C# or SQL
/// parsing logic in the graph stage").
/// </summary>
public static class GraphBuilder
{
    public static GraphAnalysisResult Build(CodeAnalysisResult csharp, SqlAnalysisResult sql)
    {
        var dependencies = DependencyGraphBuilder.Build(csharp);
        var callGraph = CallGraphBuilder.Build(csharp);
        var references = AnalysisReferenceBuilder.Build(sql);
        var executionPaths = ExecutionPathBuilder.Build(callGraph, references);

        return new GraphAnalysisResult(dependencies, callGraph, references, executionPaths);
    }
}
