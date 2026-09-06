namespace Pia.Core.Models;

/// <summary>
/// A schema-defined database object discovered from a CREATE TABLE/VIEW/PROCEDURE/FUNCTION/TRIGGER
/// statement (Skill.md §14, §19, §11). <paramref name="Id"/> preserves the schema-qualified name
/// (e.g. "dbo.Orders") when a schema is present in source — it must never be silently collapsed to
/// the bare name, since "dbo.Orders" and "reporting.Orders" are different objects.
/// </summary>
/// <param name="Columns">Column names, populated for <see cref="DatabaseObjectKind.Table"/> only.</param>
/// <param name="PrimaryKeyColumns">Empty when no primary key was declared.</param>
/// <param name="Parameters">Parameter names (without the leading '@'), for StoredProcedure/Function.</param>
public sealed record DatabaseObject(
    string Id,
    string Name,
    string? Schema,
    DatabaseObjectKind Kind,
    IReadOnlyList<string> Columns,
    IReadOnlyList<string> PrimaryKeyColumns,
    IReadOnlyList<string> Parameters,
    Confidence Confidence,
    SourceEvidence Evidence);
