using Microsoft.SqlServer.TransactSql.ScriptDom;
using Pia.Core.Models;

namespace Pia.Analyzers.Sql;

/// <summary>Result of extracting one CREATE statement (Skill.md §10, §11, §19).</summary>
internal sealed record ObjectFacts(
    string Id,
    string Name,
    string? Schema,
    DatabaseObjectKind Kind,
    IReadOnlyList<string> Columns,
    IReadOnlyList<string> PrimaryKeyColumns,
    IReadOnlyList<string> Parameters,
    IReadOnlyList<(string FromColumn, string ToTable, string ToColumn)> ForeignKeys,
    StatementList? Body);

/// <summary>Turns a ScriptDom CREATE TABLE/VIEW/PROCEDURE/FUNCTION/TRIGGER into <see cref="ObjectFacts"/>.</summary>
internal static class DatabaseObjectExtractor
{
    public static ObjectFacts? TryExtract(TSqlStatement statement) => statement switch
    {
        CreateTableStatement table => ExtractTable(table),
        CreateViewStatement view => ExtractView(view),
        CreateProcedureStatement proc => ExtractProcedure(proc),
        CreateFunctionStatement func => ExtractFunction(func),
        CreateTriggerStatement trigger => ExtractTrigger(trigger),
        _ => null,
    };

    private static ObjectFacts ExtractTable(CreateTableStatement table)
    {
        var (id, name, schema) = SqlSyntaxHelpers.SchemaQualifiedName(table.SchemaObjectName);

        var columns = new List<string>();
        var primaryKey = new List<string>();
        var foreignKeys = new List<(string, string, string)>();

        foreach (var column in table.Definition.ColumnDefinitions)
        {
            var columnName = column.ColumnIdentifier.Value;
            columns.Add(columnName);

            foreach (var constraint in column.Constraints)
            {
                CollectConstraint(constraint, [columnName], primaryKey, foreignKeys);
            }
        }

        foreach (var constraint in table.Definition.TableConstraints)
        {
            var constraintColumns = constraint switch
            {
                UniqueConstraintDefinition unique => unique.Columns.Select(c => SqlSyntaxHelpers.ColumnNameOf(c.Column)).OfType<string>().ToList(),
                ForeignKeyConstraintDefinition fk => fk.Columns.Select(c => c.Value).ToList(),
                _ => [],
            };

            CollectConstraint(constraint, constraintColumns, primaryKey, foreignKeys);
        }

        return new ObjectFacts(id, name, schema, DatabaseObjectKind.Table, columns, primaryKey, [], foreignKeys, Body: null);
    }

    private static void CollectConstraint(
        ConstraintDefinition constraint,
        IReadOnlyList<string> columns,
        List<string> primaryKey,
        List<(string, string, string)> foreignKeys)
    {
        switch (constraint)
        {
            case UniqueConstraintDefinition { IsPrimaryKey: true }:
                primaryKey.AddRange(columns);
                break;

            case ForeignKeyConstraintDefinition fk:
                var (referencedTableId, _, _) = SqlSyntaxHelpers.SchemaQualifiedName(fk.ReferenceTableName);
                for (var i = 0; i < columns.Count; i++)
                {
                    var referencedColumn = i < fk.ReferencedTableColumns.Count ? fk.ReferencedTableColumns[i].Value : null;
                    if (referencedColumn is not null)
                    {
                        foreignKeys.Add((columns[i], referencedTableId, referencedColumn));
                    }
                }

                break;
        }
    }

    private static ObjectFacts ExtractView(CreateViewStatement view)
    {
        var (id, name, schema) = SqlSyntaxHelpers.SchemaQualifiedName(view.SchemaObjectName);
        return new ObjectFacts(id, name, schema, DatabaseObjectKind.View, [], [], [], [], Body: null);
    }

    private static ObjectFacts ExtractProcedure(CreateProcedureStatement proc)
    {
        var (id, name, schema) = SqlSyntaxHelpers.SchemaQualifiedName(proc.ProcedureReference.Name);
        var parameters = proc.Parameters.Select(ParameterName).OfType<string>().ToList();
        return new ObjectFacts(id, name, schema, DatabaseObjectKind.StoredProcedure, [], [], parameters, [], proc.StatementList);
    }

    private static ObjectFacts ExtractFunction(CreateFunctionStatement func)
    {
        var (id, name, schema) = SqlSyntaxHelpers.SchemaQualifiedName(func.Name);
        var parameters = func.Parameters.Select(ParameterName).OfType<string>().ToList();
        return new ObjectFacts(id, name, schema, DatabaseObjectKind.Function, [], [], parameters, [], func.StatementList);
    }

    private static ObjectFacts ExtractTrigger(CreateTriggerStatement trigger)
    {
        var (id, name, schema) = SqlSyntaxHelpers.SchemaQualifiedName(trigger.Name);
        return new ObjectFacts(id, name, schema, DatabaseObjectKind.Trigger, [], [], [], [], trigger.StatementList);
    }

    private static string? ParameterName(ProcedureParameter parameter) =>
        parameter.VariableName?.Value.TrimStart('@');
}
