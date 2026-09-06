namespace Pia.Core.Models;

/// <summary>
/// Unified, parser-neutral output of an <see cref="Interfaces.ISqlAnalyzer"/> (Skill.md §14).
/// No SQL-parser-specific AST type (e.g. ScriptDom's TSqlFragment) ever crosses this boundary.
/// </summary>
public sealed record SqlAnalysisResult(
    string Dialect,
    IReadOnlyList<DatabaseObject> DatabaseObjects,
    IReadOnlyList<SqlStatement> Statements,
    IReadOnlyList<DatabaseRelationship> Relationships,
    IReadOnlyList<DatabaseAccess> OrmAccesses);
