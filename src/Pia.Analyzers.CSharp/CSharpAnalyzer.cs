using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Pia.Core.Interfaces;
using Pia.Core.IO;
using Pia.Core.Models;

namespace Pia.Analyzers.CSharp;

/// <summary>
/// C# implementation of <see cref="ICodeAnalyzer"/> (Skill.md §9-§11), using Roslyn's compiler
/// APIs — never regex — for both syntax and semantic (cross-file) analysis.
/// </summary>
public sealed class CSharpAnalyzer : ICodeAnalyzer
{
    public string Language => "C#";

    private static readonly Lazy<List<MetadataReference>> TrustedPlatformReferences = new(LoadTrustedPlatformReferences);

    /// <summary>
    /// Modern SDK-style projects (ImplicitUsings enabled, the default template) rely on an
    /// SDK-generated `&lt;AssemblyName&gt;.GlobalUsings.g.cs` file under obj/ — which we
    /// correctly never scan, since obj/ is an ignored build-artifact directory (Skill.md §8).
    /// Without it, common BCL types (List, Task, LINQ extension methods, ...) fail to resolve
    /// in our standalone compilation purely because of a missing using, not because the call is
    /// actually unresolvable. This synthetic tree restores those standard implicit usings so
    /// resolution accuracy matches what the project actually compiles against. It carries no
    /// declarations of its own, so it is added to the compilation but never walked.
    /// </summary>
    private static readonly SyntaxTree ImplicitUsingsTree = CSharpSyntaxTree.ParseText(
        """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Threading.Tasks;
        """,
        path: "<pia-implicit-usings>");

    public CodeAnalysisResult Analyze(string projectRoot, IReadOnlyList<string> relativeFilePaths)
    {
        // Reads are independent I/O: do them in parallel, keep input order for deterministic output.
        var texts = relativeFilePaths
            .AsParallel().AsOrdered()
            .Select(relativePath => SafeSourceReader.ReadOrEmpty(Path.Combine(projectRoot, relativePath), relativePath))
            .ToList();
        var sources = new Dictionary<string, string>(relativeFilePaths.Count);
        for (var i = 0; i < relativeFilePaths.Count; i++)
        {
            sources[relativeFilePaths[i]] = texts[i];
        }

        return AnalyzeSources(sources);
    }

    /// <summary>
    /// Analyzes in-memory source text keyed by (project-relative) path, without touching disk.
    /// This is what <see cref="Analyze"/> delegates to after reading files, and it is the entry
    /// point unit tests use directly with small fixtures.
    /// </summary>
    public static CodeAnalysisResult AnalyzeSources(IReadOnlyDictionary<string, string> sourcesByRelativePath)
    {
        // Parsing is CPU-bound and per-file independent; AsOrdered keeps tree order (and so all output) deterministic.
        var sourceTrees = sourcesByRelativePath
            .AsParallel().AsOrdered()
            .Select(kvp => CSharpSyntaxTree.ParseText(kvp.Value, path: kvp.Key))
            .ToList();

        var compilation = CSharpCompilation.Create(
            assemblyName: "PiaAnalysis",
            syntaxTrees: [ImplicitUsingsTree, .. sourceTrees],
            references: TrustedPlatformReferences.Value,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var namespaces = new List<NamespaceInfo>();
        var types = new List<TypeDeclaration>();
        var methods = new List<MethodDeclaration>();
        var properties = new List<PropertyDeclaration>();
        var fields = new List<FieldDeclaration>();
        var invocations = new List<MethodInvocation>();
        var controlFlowNodes = new List<ControlFlowNode>();
        var controlFlowEdges = new List<ControlFlowEdge>();

        foreach (var tree in sourceTrees)
        {
            var model = compilation.GetSemanticModel(tree);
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

    /// <summary>
    /// References every assembly the current .NET runtime has loaded (BCL types like Console,
    /// Task, etc.), so calls into framework APIs resolve semantically too — without requiring a
    /// full MSBuild project/package restore, which an arbitrary unfamiliar project may not have.
    /// </summary>
    private static List<MetadataReference> LoadTrustedPlatformReferences()
    {
        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is not string trustedAssemblies ||
            string.IsNullOrEmpty(trustedAssemblies))
        {
            return [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)];
        }

        return trustedAssemblies
            .Split(Path.PathSeparator)
            .Where(File.Exists)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList();
    }
}
