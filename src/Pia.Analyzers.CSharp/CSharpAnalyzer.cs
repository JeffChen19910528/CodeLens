using Microsoft.CodeAnalysis.CSharp;
using Pia.Analyzers.Roslyn;
using Pia.Core.Interfaces;
using Pia.Core.Models;

namespace Pia.Analyzers.CSharp;

/// <summary>
/// C# implementation of <see cref="ICodeAnalyzer"/> (Skill.md §9-§11), using Roslyn's compiler
/// APIs — never regex — for both syntax and semantic (cross-file) analysis.
/// </summary>
public sealed class CSharpAnalyzer : ICodeAnalyzer
{
    public string Language => "C#";

    public CodeAnalysisResult Analyze(string projectRoot, IReadOnlyList<string> relativeFilePaths) =>
        Analyze(CSharpSourceSet.Load(projectRoot, relativeFilePaths));

    /// <summary>Convenience entry point for already-loaded source text, e.g. tests.</summary>
    public static CodeAnalysisResult AnalyzeSources(IReadOnlyDictionary<string, string> sourcesByRelativePath) =>
        Analyze(CSharpSourceSet.FromSources(sourcesByRelativePath));

    public static CodeAnalysisResult Analyze(CSharpSourceSet sources)
    {
        var namespaces = new List<NamespaceInfo>();
        var types = new List<TypeDeclaration>();
        var methods = new List<MethodDeclaration>();
        var properties = new List<PropertyDeclaration>();
        var fields = new List<FieldDeclaration>();
        var invocations = new List<MethodInvocation>();
        var controlFlowNodes = new List<ControlFlowNode>();
        var controlFlowEdges = new List<ControlFlowEdge>();

        foreach (var tree in sources.Trees)
        {
            var model = sources.Compilation.GetSemanticModel(tree);
            var walker = new CSharpSemanticWalker(model, namespaces, types, methods, properties, fields, invocations, controlFlowNodes, controlFlowEdges);
            walker.Visit(tree.GetRoot());
        }

        return new CodeAnalysisResult(
            Language: "C#",
            Namespaces: namespaces,
            Types: types,
            Methods: methods,
            Properties: properties,
            Fields: fields,
            Invocations: invocations,
            ControlFlowNodes: controlFlowNodes,
            ControlFlowEdges: controlFlowEdges);
    }
}
