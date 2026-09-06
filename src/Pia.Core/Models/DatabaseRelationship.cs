namespace Pia.Core.Models;

/// <summary>
/// An explicit foreign-key relationship (Skill.md §15). Only ever produced from an actual FOREIGN
/// KEY declaration — a naming-convention guess (e.g. matching "CustomerId" columns across tables
/// without a declared FK) is out of scope for this phase and must not be represented here.
/// </summary>
public sealed record DatabaseRelationship(
    string FromTable,
    string FromColumn,
    string ToTable,
    string ToColumn,
    Confidence Confidence,
    SourceEvidence Evidence);
