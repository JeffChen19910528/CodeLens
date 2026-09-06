namespace Pia.Core.Models;

/// <summary>
/// The result of discovering project/solution structure within a scanned scope (Phase 8-3),
/// produced by <c>Pia.Scanner.SolutionDiscovery</c> purely from <c>.sln</c>/<c>.slnx</c>/<c>.csproj</c>
/// file content already found by the existing file scanner — never inferred from folder names,
/// namespaces, or naming conventions. <paramref name="Id"/>/<paramref name="Name"/> are <c>null</c>
/// when no <c>.sln</c>/<c>.slnx</c> file was found — a directory containing one or more loose
/// <c>.csproj</c> files (no solution file) still yields a non-empty <see cref="Projects"/> list;
/// a directory with none at all yields <see cref="Empty"/>, preserving today's flat single-scope
/// analysis exactly (Phase 8-3's own "do not force users to create a solution" rule).
/// <paramref name="Warnings"/> captures every honest discovery failure (a malformed project file, a
/// solution referencing a project that could not be found, a project reference that resolves to
/// nothing among the discovered projects) — this scope never fabricates a missing fact to paper
/// over one of these.
/// </summary>
public sealed record SolutionMetadata(
    string? Id,
    string? Name,
    IReadOnlyList<ProjectMetadata> Projects,
    IReadOnlyList<string> Warnings)
{
    public static readonly SolutionMetadata Empty = new(null, null, [], []);
}
