using Microsoft.SqlServer.TransactSql.ScriptDom;
using Pia.Core.Models;

namespace Pia.Analyzers.Sql;

/// <summary>
/// Turns one ScriptDom DML/EXEC statement into <see cref="StatementFacts"/> (Skill.md §4, §6, §7).
/// Only SELECT/INSERT/UPDATE/DELETE/MERGE/EXECUTE are handled — CREATE TABLE/VIEW/PROCEDURE/
/// FUNCTION/TRIGGER are schema definitions, extracted separately by <see cref="DatabaseObjectExtractor"/>.
/// </summary>
internal static class StatementFactExtractor
{
    public static StatementFacts? TryExtract(TSqlStatement statement) => statement switch
    {
        SelectStatement select => ExtractSelect(select),
        InsertStatement insert => ExtractInsert(insert),
        UpdateStatement update => ExtractUpdate(update),
        DeleteStatement delete => ExtractDelete(delete),
        MergeStatement merge => ExtractMerge(merge),
        ExecuteStatement execute => ExtractExecute(execute),
        _ => null,
    };

    private static StatementFacts ExtractSelect(SelectStatement select)
    {
        var cteNames = SqlSyntaxHelpers.CteNames(select.WithCtesAndXmlNamespaces);
        var query = select.QueryExpression;
        var spec = FirstQuerySpecification(query);

        var tableNames = new List<string>();
        CollectAllTables(query, cteNames, tableNames);

        // A CTE's own defining query reads real tables too (Skill.md §6) — the outer query's FROM
        // only ever references the CTE's alias, which CollectAllTables above correctly excludes.
        if (select.WithCtesAndXmlNamespaces is not null)
        {
            foreach (var cte in select.WithCtesAndXmlNamespaces.CommonTableExpressions)
            {
                CollectAllTables(cte.QueryExpression, cteNames, tableNames);
            }
        }

        return new StatementFacts(
            Operation: SqlOperationKind.Select,
            Tables: tableNames.Select(t => new TableAccess(t, TableAccessKind.Read)).ToList(),
            SelectedColumns: spec is null ? [] : ExtractSelectColumns(spec.SelectElements),
            InsertedColumns: [],
            UpdatedColumns: [],
            WhereColumns: SqlSyntaxHelpers.CollectColumnReferences(spec?.WhereClause),
            JoinTables: tableNames.Skip(1).ToList(),
            GroupByColumns: spec is null ? [] : ExtractGroupByColumns(spec.GroupByClause),
            OrderByColumns: ExtractOrderByColumns(query?.OrderByClause),
            Parameters: []);
    }

    private static StatementFacts ExtractInsert(InsertStatement insert)
    {
        var spec = insert.InsertSpecification;
        var tables = new List<TableAccess>();
        var targetName = TargetName(spec.Target);
        if (targetName is not null)
        {
            tables.Add(new TableAccess(targetName, TableAccessKind.Write));
        }

        var readTables = new List<string>();
        if (spec.InsertSource is SelectInsertSource selectSource)
        {
            CollectAllTables(selectSource.Select, new HashSet<string>(), readTables);
        }

        tables.AddRange(readTables.Where(t => t != targetName).Select(t => new TableAccess(t, TableAccessKind.Read)));

        return new StatementFacts(
            Operation: SqlOperationKind.Insert,
            Tables: tables,
            SelectedColumns: [],
            InsertedColumns: spec.Columns.Select(c => SqlSyntaxHelpers.ColumnNameOf(c)).OfType<string>().ToList(),
            UpdatedColumns: [],
            WhereColumns: [],
            JoinTables: [],
            GroupByColumns: [],
            OrderByColumns: [],
            Parameters: []);
    }

    private static StatementFacts ExtractUpdate(UpdateStatement update)
    {
        var spec = update.UpdateSpecification;
        var tables = new List<TableAccess>();
        var targetName = TargetName(spec.Target);
        if (targetName is not null)
        {
            tables.Add(new TableAccess(targetName, TableAccessKind.Write));
        }

        var readTables = new List<string>();
        if (spec.FromClause is not null)
        {
            foreach (var tableRef in spec.FromClause.TableReferences)
            {
                SqlSyntaxHelpers.CollectTableNames(tableRef, readTables, new HashSet<string>());
            }
        }

        tables.AddRange(readTables.Where(t => t != targetName).Select(t => new TableAccess(t, TableAccessKind.Read)));

        var updatedColumns = spec.SetClauses
            .OfType<AssignmentSetClause>()
            .Select(c => c.Column is not null ? SqlSyntaxHelpers.ColumnNameOf(c.Column) : null)
            .OfType<string>()
            .ToList();

        return new StatementFacts(
            Operation: SqlOperationKind.Update,
            Tables: tables,
            SelectedColumns: [],
            InsertedColumns: [],
            UpdatedColumns: updatedColumns,
            WhereColumns: SqlSyntaxHelpers.CollectColumnReferences(spec.WhereClause),
            JoinTables: [],
            GroupByColumns: [],
            OrderByColumns: [],
            Parameters: []);
    }

    private static StatementFacts ExtractDelete(DeleteStatement delete)
    {
        var spec = delete.DeleteSpecification;
        var tables = new List<TableAccess>();
        var targetName = TargetName(spec.Target);
        if (targetName is not null)
        {
            tables.Add(new TableAccess(targetName, TableAccessKind.Write));
        }

        var readTables = new List<string>();
        if (spec.FromClause is not null)
        {
            foreach (var tableRef in spec.FromClause.TableReferences)
            {
                SqlSyntaxHelpers.CollectTableNames(tableRef, readTables, new HashSet<string>());
            }
        }

        tables.AddRange(readTables.Where(t => t != targetName).Select(t => new TableAccess(t, TableAccessKind.Read)));

        return new StatementFacts(
            Operation: SqlOperationKind.Delete,
            Tables: tables,
            SelectedColumns: [],
            InsertedColumns: [],
            UpdatedColumns: [],
            WhereColumns: SqlSyntaxHelpers.CollectColumnReferences(spec.WhereClause),
            JoinTables: [],
            GroupByColumns: [],
            OrderByColumns: [],
            Parameters: []);
    }

    private static StatementFacts ExtractMerge(MergeStatement merge)
    {
        var spec = merge.MergeSpecification;
        var tables = new List<TableAccess>();

        var targetName = TargetName(spec.Target);
        if (targetName is not null)
        {
            tables.Add(new TableAccess(targetName, TableAccessKind.Write));
        }

        var sourceNames = new List<string>();
        SqlSyntaxHelpers.CollectTableNames(spec.TableReference, sourceNames, new HashSet<string>());
        tables.AddRange(sourceNames.Where(t => t != targetName).Select(t => new TableAccess(t, TableAccessKind.Read)));

        return new StatementFacts(
            Operation: SqlOperationKind.Merge,
            Tables: tables,
            SelectedColumns: [],
            InsertedColumns: [],
            UpdatedColumns: [],
            WhereColumns: [],
            JoinTables: [],
            GroupByColumns: [],
            OrderByColumns: [],
            Parameters: []);
    }

    private static StatementFacts ExtractExecute(ExecuteStatement execute) => new(
        Operation: SqlOperationKind.Execute,
        Tables: [],
        SelectedColumns: [],
        InsertedColumns: [],
        UpdatedColumns: [],
        WhereColumns: [],
        JoinTables: [],
        GroupByColumns: [],
        OrderByColumns: [],
        Parameters: []);

    private static string? TargetName(TableReference? target)
    {
        var names = new List<string>();
        SqlSyntaxHelpers.CollectTableNames(target, names, new HashSet<string>());
        return names.Count > 0 ? names[0] : null;
    }

    private static QuerySpecification? FirstQuerySpecification(QueryExpression? query) => query switch
    {
        QuerySpecification spec => spec,
        BinaryQueryExpression binary => FirstQuerySpecification(binary.FirstQueryExpression),
        _ => null,
    };

    /// <summary>Collects FROM-clause tables from every side of a query, including both arms of a UNION/EXCEPT/INTERSECT.</summary>
    private static void CollectAllTables(QueryExpression? query, IReadOnlySet<string> cteNames, List<string> names)
    {
        switch (query)
        {
            case QuerySpecification spec when spec.FromClause is not null:
                foreach (var tableRef in spec.FromClause.TableReferences)
                {
                    SqlSyntaxHelpers.CollectTableNames(tableRef, names, cteNames);
                }

                break;

            case BinaryQueryExpression binary:
                CollectAllTables(binary.FirstQueryExpression, cteNames, names);
                CollectAllTables(binary.SecondQueryExpression, cteNames, names);
                break;
        }
    }

    private static List<string> ExtractSelectColumns(IList<SelectElement> elements)
    {
        var columns = new List<string>();
        foreach (var element in elements)
        {
            switch (element)
            {
                case SelectStarExpression star:
                    columns.Add(star.Qualifier is { Count: > 0 } q ? $"{q.Identifiers[^1].Value}.*" : "*");
                    break;
                case SelectScalarExpression scalar:
                    if (scalar.Expression is ColumnReferenceExpression colRef && SqlSyntaxHelpers.ColumnNameOf(colRef) is { } colName)
                    {
                        columns.Add(colName);
                    }
                    else if (scalar.ColumnName?.Value is { } alias)
                    {
                        columns.Add(alias);
                    }

                    break;
            }
        }

        return columns;
    }

    private static List<string> ExtractGroupByColumns(GroupByClause? groupBy)
    {
        if (groupBy is null)
        {
            return [];
        }

        return groupBy.GroupingSpecifications
            .OfType<ExpressionGroupingSpecification>()
            .Select(g => g.Expression is ColumnReferenceExpression colRef ? SqlSyntaxHelpers.ColumnNameOf(colRef) : null)
            .OfType<string>()
            .ToList();
    }

    private static List<string> ExtractOrderByColumns(OrderByClause? orderBy)
    {
        if (orderBy is null)
        {
            return [];
        }

        return orderBy.OrderByElements
            .Select(o => o.Expression is ColumnReferenceExpression colRef ? SqlSyntaxHelpers.ColumnNameOf(colRef) : null)
            .OfType<string>()
            .ToList();
    }
}
