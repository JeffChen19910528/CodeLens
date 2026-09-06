using Pia.Core.Models;

namespace Pia.Analyzers.Sql;

/// <summary>Everything <see cref="StatementFactExtractor"/> can determine from a statement's own syntax, before evidence/caller/confidence (which depend on where the statement was found) are attached.</summary>
internal sealed record StatementFacts(
    SqlOperationKind Operation,
    IReadOnlyList<TableAccess> Tables,
    IReadOnlyList<string> SelectedColumns,
    IReadOnlyList<string> InsertedColumns,
    IReadOnlyList<string> UpdatedColumns,
    IReadOnlyList<ColumnReference> WhereColumns,
    IReadOnlyList<string> JoinTables,
    IReadOnlyList<string> GroupByColumns,
    IReadOnlyList<string> OrderByColumns,
    IReadOnlyList<string> Parameters);
