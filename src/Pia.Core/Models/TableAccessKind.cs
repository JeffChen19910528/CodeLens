namespace Pia.Core.Models;

/// <summary>Whether a table reference in a <see cref="SqlStatement"/> is read or written (Skill.md §6).</summary>
public enum TableAccessKind
{
    Read,
    Write,
}
