namespace Pia.Core.Models;

/// <summary>
/// Project Scanner output (Skill.md §7): high-level facts about the scanned project plus
/// every file found and how it was classified. This is the seed of the Knowledge Graph.
/// </summary>
/// <param name="ProjectRoot">Absolute path to the scanned project root.</param>
/// <param name="Languages">Distinct languages detected across source files.</param>
/// <param name="SourceFileCount">Count of files classified as SourceCode.</param>
/// <param name="TestFileCount">Count of files classified as Test.</param>
/// <param name="TotalFileCount">Count of all files scanned (after ignore rules).</param>
/// <param name="Files">Every scanned file with its classification.</param>
public sealed record ProjectOverview(
    string ProjectRoot,
    IReadOnlyList<string> Languages,
    int SourceFileCount,
    int TestFileCount,
    int TotalFileCount,
    IReadOnlyList<ScannedFile> Files);
