using Pia.Core.Models;

namespace Pia.Core.Interfaces;

/// <summary>
/// A per-dialect database static analyzer (Skill.md §14, plugin architecture — mirrors
/// <see cref="ICodeAnalyzer"/>). Implementations must not leak their SQL parser's own AST types —
/// everything returned goes through <see cref="SqlAnalysisResult"/>.
/// </summary>
public interface ISqlAnalyzer
{
    /// <summary>The SQL dialect this analyzer targets, e.g. "T-SQL".</summary>
    string Dialect { get; }

    /// <summary>
    /// Analyzes both standalone SQL files and SQL embedded in host-language source. This phase
    /// only wires up C# as a host language for embedded detection (Skill.md §3); a future phase
    /// may generalize <paramref name="hostLanguageFilePaths"/> the way <see cref="ICodeAnalyzer"/>
    /// is generalized per-language, without changing this signature's shape.
    /// </summary>
    SqlAnalysisResult Analyze(
        string projectRoot,
        IReadOnlyList<string> sqlFilePaths,
        IReadOnlyList<string> hostLanguageFilePaths);
}
