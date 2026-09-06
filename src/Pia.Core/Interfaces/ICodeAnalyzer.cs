using Pia.Core.Models;

namespace Pia.Core.Interfaces;

/// <summary>
/// A per-language static analyzer (Skill.md §9, plugin architecture). Implementations must not
/// leak their parser's own AST/symbol types — everything returned goes through
/// <see cref="CodeAnalysisResult"/>, so Core and downstream consumers stay parser-agnostic.
/// </summary>
public interface ICodeAnalyzer
{
    /// <summary>The language this analyzer handles, matching <see cref="ScannedFile.Language"/>.</summary>
    string Language { get; }

    /// <summary>
    /// Analyzes the given files (relative to <paramref name="projectRoot"/>). Implementations read
    /// file contents themselves so they can build whatever compilation unit their parser needs
    /// (e.g. Roslyn needs all files at once for cross-file symbol resolution).
    /// </summary>
    CodeAnalysisResult Analyze(string projectRoot, IReadOnlyList<string> relativeFilePaths);
}
