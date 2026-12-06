using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Pia.Core.Models;

namespace Pia.Scanner;

/// <summary>
/// Phase 8-3: discovers solution/project structure from already-scanned <c>.sln</c>/<c>.slnx</c>/
/// <c>.csproj</c> files — never from folder names, namespaces, or naming conventions (Phase 8-3
/// "Source of Truth"). Purely additive: it reads only files <see cref="FileScanner"/>/
/// <see cref="FileClassifier"/> already found and classified as <see cref="FileCategory.BuildScript"/>;
/// nothing about the existing scan changes. A scope with no <c>.csproj</c> at all (every existing
/// hand-built fixture in this repository, including <c>samples/OrderSystem</c>) yields
/// <see cref="SolutionMetadata.Empty"/>, which downstream (<c>KnowledgeGraphBuilder</c>) is defined
/// to project into exactly today's single-scope graph shape — zero behavior change for every
/// existing test and every project with no discoverable project file.
/// </summary>
public static class SolutionDiscovery
{
    private static readonly Regex ClassicSolutionProjectLine = new(
        """Project\("\{[0-9A-Fa-f-]+\}"\)\s*=\s*"[^"]*"\s*,\s*"([^"]+\.csproj)""",
        RegexOptions.Compiled,
        TimeSpan.FromSeconds(2));

    /// <param name="files">Every file the scanner already found (its own classification/language is irrelevant here — only the extension matters).</param>
    /// <param name="readContent">Reads one file's content by its scan-root-relative path. Production code passes <c>File.ReadAllText</c>; tests pass a dictionary lookup — no disk I/O required to test this class.</param>
    public static SolutionMetadata Discover(IReadOnlyList<ScannedFile> files, Func<string, string> readContent)
    {
        var warnings = new List<string>();

        var csprojFiles = files
            .Where(f => f.RelativePath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f.RelativePath, StringComparer.Ordinal)
            .ToList();

        var projects = new List<ProjectMetadata>();
        foreach (var csproj in csprojFiles)
        {
            string content;
            try
            {
                content = readContent(csproj.RelativePath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warnings.Add($"Could not read project file '{csproj.RelativePath}': {ex.Message}");
                continue;
            }

            var referenceIds = ParseProjectReferences(csproj.RelativePath, content, warnings);
            var name = Path.GetFileNameWithoutExtension(csproj.RelativePath);
            var evidence = new SourceEvidence(csproj.RelativePath, 1, 1, 1, 1);
            projects.Add(new ProjectMetadata(csproj.RelativePath, name, referenceIds, evidence));
        }

        projects = [.. projects.OrderBy(p => p.Id, StringComparer.Ordinal)];
        var knownIds = projects.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);

        foreach (var project in projects)
        {
            foreach (var referenceId in project.ProjectReferenceIds)
            {
                if (!knownIds.Contains(referenceId))
                {
                    warnings.Add($"Project '{project.Id}' references '{referenceId}', which was not found among the analyzed projects.");
                }
            }
        }

        var solutionFile = files.FirstOrDefault(f =>
            f.RelativePath.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase) ||
            f.RelativePath.EndsWith(".sln", StringComparison.OrdinalIgnoreCase));

        string? solutionId = null;
        string? solutionName = null;

        if (solutionFile is not null)
        {
            solutionId = solutionFile.RelativePath;
            solutionName = Path.GetFileNameWithoutExtension(solutionFile.RelativePath);

            try
            {
                var solutionContent = readContent(solutionFile.RelativePath);
                var declaredPaths = solutionFile.RelativePath.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase)
                    ? ParseSlnxProjectPaths(solutionFile.RelativePath, solutionContent, warnings)
                    : ParseClassicSlnProjectPaths(solutionFile.RelativePath, solutionContent);

                foreach (var declared in declaredPaths)
                {
                    if (!knownIds.Contains(declared))
                    {
                        warnings.Add($"Solution '{solutionId}' references project '{declared}', which could not be found or read.");
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                warnings.Add($"Could not read solution file '{solutionId}': {ex.Message}");
            }
        }

        return new SolutionMetadata(solutionId, solutionName, projects, [.. warnings.Distinct(StringComparer.Ordinal)]);
    }

    private static List<string> ParseProjectReferences(string csprojRelativePath, string content, List<string> warnings)
    {
        XDocument document;
        try
        {
            document = ParseXmlSafely(content);
        }
        catch (XmlException ex)
        {
            warnings.Add($"Malformed project file '{csprojRelativePath}': {ex.Message}");
            return [];
        }

        var referencingDirectory = NormalizeSeparators(Path.GetDirectoryName(csprojRelativePath) ?? string.Empty);
        var referenceIds = new List<string>();

        foreach (var element in document.Descendants().Where(e => e.Name.LocalName == "ProjectReference"))
        {
            var include = element.Attribute("Include")?.Value;
            if (string.IsNullOrWhiteSpace(include))
            {
                continue;
            }

            var resolved = ResolveRelativePath(referencingDirectory, NormalizeSeparators(include));
            referenceIds.Add(resolved);
        }

        return referenceIds;
    }

    /// <summary>DTDs are prohibited outright: project/solution files never need them, and they are the vector for entity-expansion attacks.</summary>
    private static XDocument ParseXmlSafely(string content)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new StringReader(content), settings);
        return XDocument.Load(reader);
    }

    private static List<string> ParseSlnxProjectPaths(string slnxRelativePath, string content, List<string> warnings)
    {
        XDocument document;
        try
        {
            document = ParseXmlSafely(content);
        }
        catch (XmlException ex)
        {
            warnings.Add($"Malformed solution file '{slnxRelativePath}': {ex.Message}");
            return [];
        }

        return document.Descendants()
            .Where(e => e.Name.LocalName == "Project")
            .Select(e => e.Attribute("Path")?.Value)
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => NormalizeSeparators(path!))
            .ToList();
    }

    private static List<string> ParseClassicSlnProjectPaths(string slnRelativePath, string content) =>
        ClassicSolutionProjectLine.Matches(content)
            .Select(m => NormalizeSeparators(m.Groups[1].Value))
            .ToList();

    private static string NormalizeSeparators(string path) => path.Replace('\\', '/');

    /// <summary>
    /// Resolves <paramref name="relativeInclude"/> (as written in a project file, e.g.
    /// <c>"..\Application\Application.csproj"</c>) against <paramref name="baseDirectory"/> (the
    /// referencing project's own directory, scan-root-relative) into a single scan-root-relative
    /// path — a pure string operation, deliberately never touching the filesystem (a referenced
    /// project may not even exist on disk, which is exactly the "missing referenced project" case
    /// this phase must report honestly rather than crash on).
    /// </summary>
    private static string ResolveRelativePath(string baseDirectory, string relativeInclude)
    {
        var combined = string.IsNullOrEmpty(baseDirectory) ? relativeInclude : $"{baseDirectory}/{relativeInclude}";
        var segments = combined.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var stack = new List<string>();

        foreach (var segment in segments)
        {
            if (segment == ".")
            {
                continue;
            }

            if (segment == "..")
            {
                if (stack.Count > 0)
                {
                    stack.RemoveAt(stack.Count - 1);
                }

                continue;
            }

            stack.Add(segment);
        }

        return string.Join('/', stack);
    }
}
