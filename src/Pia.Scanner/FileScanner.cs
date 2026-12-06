using Pia.Core.Configuration;

namespace Pia.Scanner;

/// <summary>
/// Walks a directory tree, honoring the default + user ignore rules from Skill.md §8.
/// Enumeration is lazy so large trees are not loaded into memory at once (Skill.md §57).
/// </summary>
/// <remarks>
/// Hardening: symlinks / junctions / any reparse point are never followed. Following them lets a
/// hostile repo (a) loop forever or until the OS path limit, and (b) point at directories outside
/// the scan root (e.g. <c>/etc</c>, <c>~/.ssh</c>) so their contents are read and analyzed. The walk is
/// also iterative (explicit stack) so very deep trees cannot overflow the call stack, and each entry
/// costs one metadata read (<see cref="FileSystemInfo.Attributes"/>) instead of an extra
/// <c>Directory.Exists</c> syscall.
/// </remarks>
public static class FileScanner
{
    /// <summary>Directory nesting beyond this is treated as hostile/accidental and not descended into.</summary>
    internal const int MaxDirectoryDepth = 100;

    public static IEnumerable<string> EnumerateFiles(string projectRoot, ScanOptions options)
    {
        var ignoredDirs = new HashSet<string>(options.IgnoredDirectories, StringComparer.OrdinalIgnoreCase);
        var userIgnored = new HashSet<string>(options.UserIgnoreRules, StringComparer.OrdinalIgnoreCase);

        var pending = new Stack<(string Dir, int Depth)>();
        pending.Push((projectRoot, 0));

        while (pending.Count > 0)
        {
            var (currentDir, depth) = pending.Pop();

            IEnumerable<FileSystemInfo> entries;
            try
            {
                // Materialized so an access error mid-enumeration drops only this directory, deterministically.
                entries = new DirectoryInfo(currentDir).EnumerateFileSystemInfos().ToList();
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                continue;
            }

            var subDirs = new List<string>();
            foreach (var entry in entries)
            {
                var name = entry.Name;

                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || entry.LinkTarget is not null)
                {
                    continue;
                }

                if (entry.Attributes.HasFlag(FileAttributes.Directory))
                {
                    if (depth < MaxDirectoryDepth && !ignoredDirs.Contains(name) && !userIgnored.Contains(name))
                    {
                        subDirs.Add(entry.FullName);
                    }
                }
                else if (!userIgnored.Contains(name))
                {
                    yield return Path.GetRelativePath(projectRoot, entry.FullName).Replace('\\', '/');
                }
            }

            // Reverse so the stack pops in the original enumeration order (keeps output order stable).
            for (var i = subDirs.Count - 1; i >= 0; i--)
            {
                pending.Push((subDirs[i], depth + 1));
            }
        }
    }
}
