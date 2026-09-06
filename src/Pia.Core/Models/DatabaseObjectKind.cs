namespace Pia.Core.Models;

/// <summary>Kind of a discovered database object (Skill.md §14, §15, §19).</summary>
public enum DatabaseObjectKind
{
    Table,
    View,
    StoredProcedure,
    Function,
    Trigger,
}
