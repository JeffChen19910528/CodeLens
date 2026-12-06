using System.Text.RegularExpressions;

namespace Pia.AI.Context;

/// <summary>
/// Defense-in-depth text scrubbing for anything that ends up in an <see cref="EvidenceContext"/>
/// (Phase 6-2 §22). In practice the Knowledge Graph never carries secret *values* — node labels
/// are structural names (a method name, a table name, an operation), and
/// <c>SourceEvidence</c> is only a file/line/column span, never a text snippet — so this should
/// be a no-op on real data. It exists as a safety net for any free-text field a future phase
/// might enrich (e.g. a code snippet), so a credential-shaped substring can never slip through.
/// </summary>
public static class SecretRedactor
{
    private static readonly Regex SecretLikeAssignment = new(
        @"(?i)(password|pwd|api[_-]?key|secret|token|connectionstring|access[_-]?key|private[_-]?key)\s*[:=]\s*\S+",
        RegexOptions.Compiled,
        TimeSpan.FromSeconds(2));

    public static string Redact(string text) =>
        SecretLikeAssignment.Replace(text, match => match.Value[..match.Value.IndexOfAny([':', '='])] + "=[REDACTED]");
}
