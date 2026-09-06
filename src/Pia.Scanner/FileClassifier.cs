using Pia.Core.Models;

namespace Pia.Scanner;

/// <summary>Classifies a single file into one of the buckets from Skill.md §8.</summary>
public static class FileClassifier
{
    private static readonly HashSet<string> ConfigExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".json", ".yaml", ".yml", ".xml", ".config", ".ini", ".properties", ".env",
    };

    private static readonly HashSet<string> ConfigFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "appsettings.json", "web.config", "app.config", ".env",
    };

    private static readonly HashSet<string> DocExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".md", ".txt", ".rst", ".adoc",
    };

    private static readonly HashSet<string> ResourceExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".svg", ".ico", ".resx", ".css", ".scss", ".html",
    };

    private static readonly HashSet<string> BuildScriptNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "makefile", "dockerfile", ".gitlab-ci.yml",
    };

    private static readonly HashSet<string> BuildScriptExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".csproj", ".sln", ".slnx", ".vcxproj", "gradle", ".gradle",
    };

    public static FileCategory Classify(string relativePath)
    {
        var fileName = Path.GetFileName(relativePath);
        var extension = Path.GetExtension(relativePath);

        if (extension.Equals(".sql", StringComparison.OrdinalIgnoreCase))
        {
            return FileCategory.DatabaseScript;
        }

        if (IsTestPath(relativePath))
        {
            return FileCategory.Test;
        }

        if (ConfigFileNames.Contains(fileName) || ConfigExtensions.Contains(extension))
        {
            return FileCategory.Configuration;
        }

        if (BuildScriptNames.Contains(fileName) || BuildScriptExtensions.Contains(extension))
        {
            return FileCategory.BuildScript;
        }

        if (DocExtensions.Contains(extension))
        {
            return FileCategory.Documentation;
        }

        if (ResourceExtensions.Contains(extension))
        {
            return FileCategory.Resource;
        }

        if (IsUnderDirectory(relativePath, "packages") || IsUnderDirectory(relativePath, "vendor"))
        {
            return FileCategory.ThirdPartyLibrary;
        }

        if (LanguageDetector.Detect(relativePath) is not null)
        {
            return FileCategory.SourceCode;
        }

        return FileCategory.Unknown;
    }

    private static bool IsUnderDirectory(string relativePath, string directoryName)
    {
        var segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Take(segments.Length - 1).Any(s => s.Equals(directoryName, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsTestPath(string relativePath)
    {
        var segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return segments.Any(s =>
            s.Equals("test", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("tests", StringComparison.OrdinalIgnoreCase) ||
            s.EndsWith(".test", StringComparison.OrdinalIgnoreCase) ||
            s.EndsWith("Tests", StringComparison.Ordinal) ||
            s.EndsWith(".Tests", StringComparison.Ordinal)) ||
            Path.GetFileNameWithoutExtension(relativePath).EndsWith("Test", StringComparison.Ordinal) ||
            Path.GetFileNameWithoutExtension(relativePath).EndsWith("Tests", StringComparison.Ordinal) ||
            Path.GetFileNameWithoutExtension(relativePath).EndsWith("Spec", StringComparison.Ordinal);
    }
}
