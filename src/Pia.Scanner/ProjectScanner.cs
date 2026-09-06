using Pia.Core.Configuration;
using Pia.Core.Interfaces;
using Pia.Core.Models;

namespace Pia.Scanner;

/// <summary>Default <see cref="IProjectScanner"/> implementation (Skill.md §7).</summary>
public sealed class ProjectScanner : IProjectScanner
{
    public ProjectOverview Scan(string projectRoot, ScanOptions options)
    {
        var fullRoot = Path.GetFullPath(projectRoot);
        var files = new List<ScannedFile>();
        var languages = new SortedSet<string>(StringComparer.Ordinal);
        int sourceCount = 0;
        int testCount = 0;

        foreach (var relativePath in FileScanner.EnumerateFiles(fullRoot, options))
        {
            var category = FileClassifier.Classify(relativePath);
            var language = LanguageDetector.Detect(relativePath);
            var absolutePath = Path.Combine(fullRoot, relativePath);

            long size;
            try
            {
                size = new FileInfo(absolutePath).Length;
            }
            catch (IOException)
            {
                size = 0;
            }

            files.Add(new ScannedFile(relativePath, category, language, size));

            if (language is not null)
            {
                languages.Add(language);
            }

            if (category == FileCategory.SourceCode)
            {
                sourceCount++;
            }
            else if (category == FileCategory.Test)
            {
                testCount++;
            }
        }

        return new ProjectOverview(
            ProjectRoot: fullRoot,
            Languages: [.. languages],
            SourceFileCount: sourceCount,
            TestFileCount: testCount,
            TotalFileCount: files.Count,
            Files: files);
    }
}
