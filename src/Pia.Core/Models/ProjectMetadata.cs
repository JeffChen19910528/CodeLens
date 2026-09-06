namespace Pia.Core.Models;

/// <summary>
/// One discovered project (a <c>.csproj</c>) within an analyzed scope (Phase 8-3). <paramref name="Id"/>
/// is the project file's path relative to the scanned root, forward-slash separated — the same
/// scheme <see cref="ScannedFile.RelativePath"/> already uses, deterministic and source-derived
/// (never a `.sln`-embedded GUID, never a random id). <paramref name="ProjectReferenceIds"/> holds
/// the <em>same id scheme</em> for every <c>&lt;ProjectReference&gt;</c> found in the project file,
/// resolved relative to this project's own directory — a reference whose target could not be
/// resolved among the projects actually discovered is still listed here (never silently dropped);
/// it is <see cref="Pia.Core.Models.ResolutionStatus.Unresolved"/> only once projected onto a
/// <see cref="KnowledgeGraph"/> edge, never at this evidence-collection layer.
/// </summary>
public sealed record ProjectMetadata(
    string Id,
    string Name,
    IReadOnlyList<string> ProjectReferenceIds,
    SourceEvidence Evidence);
