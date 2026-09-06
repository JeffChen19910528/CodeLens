using Pia.Analyzers.Sql;
using Pia.Core.Models;

namespace Pia.Analyzers.Sql.Tests;

/// <summary>A throwaway project directory for a test, cleaned up on dispose (same pattern as Pia.Scanner.Tests.ProjectScannerTests).</summary>
public sealed class SqlFixture : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetTempPath(), "pia-sql-tests-" + Guid.NewGuid());

    public string WriteFile(string relativePath, string content)
    {
        var fullPath = Path.Combine(Root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
        return relativePath;
    }

    public SqlAnalysisResult AnalyzeSqlFiles(params string[] relativePaths) =>
        new SqlAnalyzer().Analyze(Root, relativePaths, []);

    public SqlAnalysisResult AnalyzeCSharpFiles(params string[] relativePaths) =>
        new SqlAnalyzer().Analyze(Root, [], relativePaths);

    public void Dispose()
    {
        if (Directory.Exists(Root))
        {
            Directory.Delete(Root, recursive: true);
        }
    }
}
