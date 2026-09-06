namespace Pia.AI.Question;

/// <summary>
/// A raw natural-language question, validated at construction (Phase 6-5 §53) — untrusted input
/// (Phase 6-5 §51): it is only ever placed into an <see cref="AIRequest"/> as a plain user-role
/// message, never concatenated into a system instruction, so it cannot override the evidence-based
/// reasoning rules.
/// </summary>
public sealed record UserQuestion
{
    public const int MaxLength = 2000;

    public string Text { get; }

    private UserQuestion(string text) => Text = text;

    /// <summary>Returns null when the question is empty, whitespace-only, or exceeds <see cref="MaxLength"/> — the caller decides how to report that, this type never throws for bad input.</summary>
    public static UserQuestion? TryCreate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim();
        return trimmed.Length > MaxLength ? null : new UserQuestion(trimmed);
    }
}
