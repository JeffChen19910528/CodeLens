namespace Pia.Scanner;

/// <summary>Maps a file extension to a source language, per the languages listed in Skill.md §5.</summary>
public static class LanguageDetector
{
    private static readonly IReadOnlyDictionary<string, string> ExtensionToLanguage =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".cs"] = "C#",
            [".vb"] = "VB.NET",
            [".java"] = "Java",
            [".js"] = "JavaScript",
            [".jsx"] = "JavaScript",
            [".ts"] = "TypeScript",
            [".tsx"] = "TypeScript",
            [".py"] = "Python",
            [".sql"] = "SQL",
        };

    /// <summary>Returns the detected language for a source file, or null if not a recognized source extension.</summary>
    public static string? Detect(string filePath)
    {
        var extension = Path.GetExtension(filePath);
        return ExtensionToLanguage.TryGetValue(extension, out var language) ? language : null;
    }
}
