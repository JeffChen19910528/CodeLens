namespace Pia.Core.Models;

/// <summary>One file discovered by the Scanner, with its classification.</summary>
/// <param name="RelativePath">Path relative to the project root, forward-slash separated.</param>
/// <param name="Category">File classification (Skill.md §8).</param>
/// <param name="Language">Detected language, or null if not source code.</param>
/// <param name="SizeBytes">File size in bytes.</param>
public sealed record ScannedFile(
    string RelativePath,
    FileCategory Category,
    string? Language,
    long SizeBytes);
