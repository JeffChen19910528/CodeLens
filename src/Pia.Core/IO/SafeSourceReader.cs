
namespace Pia.Core.IO;

/// <summary>
/// Reads untrusted source/SQL text for analysis with two hard guards, because the analyzed
/// project is attacker-controllable input:
/// <list type="bullet">
/// <item>a size cap (<see cref="MaxFileBytes"/>) so a multi-hundred-MB generated/hostile file cannot exhaust memory;</item>
/// <item>a bracket-nesting cap (<see cref="MaxNestingDepth"/>) so a pathologically nested file cannot
/// overflow the stack of the recursive-descent parsers (Roslyn, ScriptDom). A stack overflow is not
/// catchable in .NET — it kills the whole process — so it must be prevented, not handled.</item>
/// </list>
/// A skipped file is reported once on stderr and treated as empty; it never aborts the analysis.
/// </summary>
public static class SafeSourceReader
{
    public const long MaxFileBytes = 10L * 1024 * 1024;
    public const int MaxNestingDepth = 500;

    public static string ReadOrEmpty(string absolutePath, string displayPath)
    {
        if (!TryRead(absolutePath, out var text, out var reason))
        {
            Console.Error.WriteLine($"Warning: skipped '{displayPath}': {reason}");
            return string.Empty;
        }

        return text;
    }

    public static bool TryRead(string absolutePath, out string text, out string? reason)
    {
        text = string.Empty;
        reason = null;

        var length = new FileInfo(absolutePath).Length;
        if (length > MaxFileBytes)
        {
            reason = $"file is {length / (1024 * 1024)} MB (limit {MaxFileBytes / (1024 * 1024)} MB)";
            return false;
        }

        var content = File.ReadAllText(absolutePath);
        if (!IsNestingSafe(content, out var depth))
        {
            reason = $"bracket nesting depth exceeds {MaxNestingDepth} (found {depth}); the parser could overflow the stack";
            return false;
        }

        text = content;
        return true;
    }

    /// <summary>
    /// O(n) lexical upper bound on nesting. Deliberately ignores strings/comments (over-counting only
    /// makes the guard stricter, never unsafe) and counts <c>(</c>, <c>[</c>, <c>{</c> together.
    /// </summary>
    public static bool IsNestingSafe(string content, out int maxDepth)
    {
        var depth = 0;
        maxDepth = 0;
        foreach (var c in content)
        {
            if (c is '(' or '[' or '{')
            {
                if (++depth > maxDepth)
                {
                    maxDepth = depth;
                    if (maxDepth > MaxNestingDepth)
                    {
                        return false;
                    }
                }
            }
            else if (c is ')' or ']' or '}' && depth > 0)
            {
                depth--;
            }
        }

        return true;
    }
}
