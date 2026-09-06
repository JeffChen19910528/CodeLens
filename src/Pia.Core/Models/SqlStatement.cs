namespace Pia.Core.Models;

/// <summary>
/// One SQL statement occurrence — from a .sql file, a procedure/function/trigger body, or a SQL
/// string found embedded in host-language source (Skill.md §4, §6, §7, §9).
/// </summary>
/// <param name="CallerMethodId">
/// The enclosing method's id, using the same convention as <see cref="MethodDeclaration.Id"/>, so a
/// later phase can join them. Null when the statement has no enclosing method (a .sql file, or an
/// embedded string outside any method) — never fabricated (Skill.md §12).
/// </param>
/// <param name="IsDynamic">
/// True when part of the statement's identifiers (typically a table/column name) could not be
/// determined statically — e.g. string concatenation with a variable. The statement is still
/// reported (with whatever was statically known) rather than dropped.
/// </param>
/// <param name="RawText">
/// The literal SQL text that was found. For a dynamic statement this may contain a
/// "&lt;dynamic&gt;" placeholder in place of the unresolvable portion — it is never fabricated.
/// </param>
public sealed record SqlStatement(
    string Id,
    SqlOperationKind Operation,
    IReadOnlyList<TableAccess> Tables,
    IReadOnlyList<string> SelectedColumns,
    IReadOnlyList<string> InsertedColumns,
    IReadOnlyList<string> UpdatedColumns,
    IReadOnlyList<ColumnReference> WhereColumns,
    IReadOnlyList<string> JoinTables,
    IReadOnlyList<string> GroupByColumns,
    IReadOnlyList<string> OrderByColumns,
    IReadOnlyList<string> Parameters,
    string? CallerMethodId,
    bool IsDynamic,
    Confidence Confidence,
    string RawText,
    SourceEvidence Evidence);
