namespace Pia.Core.Models;

/// <summary>
/// Pinpoints where a symbol was found, so every conclusion can be traced back to source
/// (Skill.md §33, "Evidence Traceability"). Columns are nullable because not every future
/// language analyzer will be able to supply them.
/// </summary>
public sealed record SourceEvidence(
    string FilePath,
    int StartLine,
    int EndLine,
    int? StartColumn,
    int? EndColumn);
