using Pia.Core.Configuration;

namespace Pia.Scanner;

/// <summary>
/// Walks a directory tree, honoring the default + user ignore rules from Skill.md §8.
/// Enumeration is lazy so large trees are not loaded into memory at once (Skill.md §57).
/// </summary>
public static class FileScanner
{
    public static IEnumerable<string> EnumerateFiles(string projectRoot, ScanOptions options)
    {
        var ignoredDirs = new HashSet<string>(options.IgnoredDirectories, StringComparer.OrdinalIgnoreCase);
        return EnumerateFiles(projectRoot, projectRoot, ignoredDirs, options.UserIgnoreRules);
    }

    private static IEnumerable<string> EnumerateFiles(
        string root, string currentDir, HashSet<string> ignoredDirs, IReadOnlyList<string> userIgnoreRules)
    {
        IEnumerable<string> entries;
        try
        {
            entries = Directory.EnumerateFileSystemEntries(currentDir);
        }
        catch (UnauthorizedAccessException)
        {
            yield break;
        }

        foreach (var entry in entries)
        {
            var name = Path.GetFileName(entry);

            if (Directory.Exists(entry))
            {
                if (ignoredDirs.Contains(name) || IsUserIgnored(name, userIgnoreRules))
                {
                    continue;
                }

                foreach (var file in EnumerateFiles(root, entry, ignoredDirs, userIgnoreRules))
                {
                    yield return file;
                }
            }
            else if (!IsUserIgnored(name, userIgnoreRules))
            {
                yield return Path.GetRelativePath(root, entry).Replace('\\', '/');
            }
        }
    }

    private static bool IsUserIgnored(string name, IReadOnlyList<string> userIgnoreRules) =>
        userIgnoreRules.Any(rule => name.Equals(rule, StringComparison.OrdinalIgnoreCase));
}
