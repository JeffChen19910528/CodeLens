using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Pia.Core.IO;

namespace Pia.Analyzers.Roslyn;

/// <summary>
/// The analyzed project's C# sources, read, parsed and compiled once. Every analyzer that needs a
/// Roslyn view of the code takes one of these, so they share the work without knowing each other.
/// </summary>
public sealed class CSharpSourceSet
{
    // Parsing is syntax-only, so a fixed set of global usings covers SDK-style implicit usings
    // without reading the project's .csproj.
    private static readonly SyntaxTree ImplicitUsingsTree = CSharpSyntaxTree.ParseText(
        """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Threading.Tasks;
        """,
        path: "<pia-implicit-usings>");

    private static readonly Lazy<List<MetadataReference>> TrustedPlatformReferences = new(LoadTrustedPlatformReferences);

    private CSharpSourceSet(IReadOnlyList<SyntaxTree> trees)
    {
        Trees = trees;
        Compilation = CSharpCompilation.Create(
            assemblyName: "PiaAnalysis",
            syntaxTrees: [ImplicitUsingsTree, .. trees],
            references: TrustedPlatformReferences.Value,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    /// <summary>The project's own trees, in input order; the synthetic implicit-usings tree is not among them.</summary>
    public IReadOnlyList<SyntaxTree> Trees { get; }

    public CSharpCompilation Compilation { get; }

    /// <summary>Reads the files (relative to <paramref name="projectRoot"/>) and parses them.</summary>
    public static CSharpSourceSet Load(string projectRoot, IReadOnlyList<string> relativeFilePaths)
    {
        var texts = relativeFilePaths
            .AsParallel().AsOrdered()
            .Select(relativePath => SafeSourceReader.ReadOrEmpty(Path.Combine(projectRoot, relativePath), relativePath))
            .ToList();

        var sources = new Dictionary<string, string>(relativeFilePaths.Count);
        for (var i = 0; i < relativeFilePaths.Count; i++)
        {
            sources[relativeFilePaths[i]] = texts[i];
        }

        return FromSources(sources);
    }

    public static CSharpSourceSet FromSources(IReadOnlyDictionary<string, string> sourcesByRelativePath) => new(
        sourcesByRelativePath
            .AsParallel().AsOrdered()
            .Select(kvp => CSharpSyntaxTree.ParseText(kvp.Value, path: kvp.Key))
            .ToList());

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
