namespace Pia.Core.Configuration;

/// <summary>
/// Scanner configuration. Default ignore directories match Skill.md §8; callers may extend
/// them but the tool must always allow user-supplied ignore rules on top of the defaults.
/// </summary>
public sealed class ScanOptions
{
    public static readonly IReadOnlyList<string> DefaultIgnoredDirectories =
    [
        "node_modules", "bin", "obj", ".git", ".vs", "packages", "build", "dist",
    ];

    public IReadOnlyList<string> IgnoredDirectories { get; init; } = DefaultIgnoredDirectories;

    /// <summary>Additional glob-style directory/file name patterns supplied by the user.</summary>
    public IReadOnlyList<string> UserIgnoreRules { get; init; } = [];
}
