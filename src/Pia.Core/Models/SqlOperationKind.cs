namespace Pia.Core.Models;

/// <summary>Kind of DML/exec operation a <see cref="SqlStatement"/> performs (Skill.md §4).</summary>
public enum SqlOperationKind
{
    Select,
    Insert,
    Update,
    Delete,
    Merge,
    Execute,

    /// <summary>The statement text could not be parsed/classified (Skill.md §4.2, Unknown).</summary>
    Unknown,
}
