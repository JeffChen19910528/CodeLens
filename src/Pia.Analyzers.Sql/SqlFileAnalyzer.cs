using Microsoft.SqlServer.TransactSql.ScriptDom;
using Pia.Core.Models;

namespace Pia.Analyzers.Sql;

/// <summary>Parses whole .sql files with the T-SQL ScriptDom parser (Skill.md §10, §11).</summary>
internal static class SqlFileAnalyzer
{
    public static (
        List<DatabaseObject> Objects,
        List<SqlStatement> Statements,
        List<DatabaseRelationship> Relationships) Analyze(string relativeFilePath, string sqlText)
    {
        var objects = new List<DatabaseObject>();
        var statements = new List<SqlStatement>();
        var relationships = new List<DatabaseRelationship>();

        var parser = new TSql160Parser(initialQuotedIdentifiers: true);
        TSqlFragment fragment;
        try
        {
            using var reader = new StringReader(sqlText);
            fragment = parser.Parse(reader, out _);
        }
        catch
        {
            return (objects, statements, relationships);
        }

        if (fragment is not TSqlScript script)
        {
            return (objects, statements, relationships);
        }

        var statementId = 0;

        foreach (var batch in script.Batches)
        {
            foreach (var statement in batch.Statements)
            {
                ProcessTopLevelStatement(statement, relativeFilePath, ref statementId, objects, statements, relationships);
            }
        }

        return (objects, statements, relationships);
    }

    private static void ProcessTopLevelStatement(
        TSqlStatement statement,
        string relativeFilePath,
        ref int statementId,
        List<DatabaseObject> objects,
        List<SqlStatement> statements,
        List<DatabaseRelationship> relationships)
    {
        var objectFacts = DatabaseObjectExtractor.TryExtract(statement);
        if (objectFacts is not null)
        {
            var evidence = BuildEvidence(statement, relativeFilePath);

            objects.Add(new DatabaseObject(
                Id: objectFacts.Id,
                Name: objectFacts.Name,
                Schema: objectFacts.Schema,
                Kind: objectFacts.Kind,
                Columns: objectFacts.Columns,
                PrimaryKeyColumns: objectFacts.PrimaryKeyColumns,
                Parameters: objectFacts.Parameters,
                Confidence: Confidence.High,
                Evidence: evidence));

            foreach (var (fromColumn, toTable, toColumn) in objectFacts.ForeignKeys)
            {
                relationships.Add(new DatabaseRelationship(
                    FromTable: objectFacts.Id,
                    FromColumn: fromColumn,
                    ToTable: toTable,
                    ToColumn: toColumn,
                    Confidence: Confidence.High,
                    Evidence: evidence));
            }

            if (objectFacts.Body is not null)
            {
                foreach (var nested in objectFacts.Body.Statements)
                {
                    ProcessNestedStatement(nested, relativeFilePath, ref statementId, statements);
                }
            }

            return;
        }

        ProcessNestedStatement(statement, relativeFilePath, ref statementId, statements);
    }

    private static void ProcessNestedStatement(
        TSqlStatement statement, string relativeFilePath, ref int statementId, List<SqlStatement> statements)
    {
        // A BEGIN...END block wraps its contents one level deeper than the procedure/function/
        // trigger's own StatementList, so it must be unwrapped to reach the real DML statements.
        if (statement is BeginEndBlockStatement block)
        {
            foreach (var inner in block.StatementList.Statements)
            {
                ProcessNestedStatement(inner, relativeFilePath, ref statementId, statements);
            }

            return;
        }

        var facts = StatementFactExtractor.TryExtract(statement);
        if (facts is null)
        {
            return;
        }

        statements.Add(new SqlStatement(
            Id: $"{relativeFilePath}#{statementId++}",
            Operation: facts.Operation,
            Tables: facts.Tables,
            SelectedColumns: facts.SelectedColumns,
            InsertedColumns: facts.InsertedColumns,
            UpdatedColumns: facts.UpdatedColumns,
            WhereColumns: facts.WhereColumns,
            JoinTables: facts.JoinTables,
            GroupByColumns: facts.GroupByColumns,
            OrderByColumns: facts.OrderByColumns,
            Parameters: facts.Parameters,
            CallerMethodId: null,
            IsDynamic: false,
            Confidence: Confidence.High,
            RawText: SqlSyntaxHelpers.GetFragmentText(statement),
            Evidence: BuildEvidence(statement, relativeFilePath)));
    }

    private static SourceEvidence BuildEvidence(TSqlFragment fragment, string relativeFilePath)
    {
        var (startLine, startColumn, endLine, endColumn) = SqlSyntaxHelpers.GetSpan(fragment);
        return new SourceEvidence(relativeFilePath, startLine, endLine, startColumn, endColumn);
    }
}
