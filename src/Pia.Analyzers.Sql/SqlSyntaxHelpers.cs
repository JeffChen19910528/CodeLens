using Microsoft.SqlServer.TransactSql.ScriptDom;

namespace Pia.Analyzers.Sql;

/// <summary>
/// Small ScriptDom-facing utilities shared by the .sql-file analyzer and the embedded-SQL
/// extractor. Nothing here is public — ScriptDom's AST types never leave this project.
/// </summary>
internal static class SqlSyntaxHelpers
{
    /// <summary>Returns (Id, Name, Schema) — Id is schema-qualified ("dbo.Orders") only when a schema was actually present in source.</summary>
    public static (string Id, string Name, string? Schema) SchemaQualifiedName(SchemaObjectName name)
    {
        var baseName = name.BaseIdentifier.Value;
        var schema = name.SchemaIdentifier?.Value;
        var id = schema is not null ? $"{schema}.{baseName}" : baseName;
        return (id, baseName, schema);
    }

    /// <summary>
    /// Reconstructs the original source text spanned by a fragment by concatenating its tokens
    /// (the token stream includes whitespace/comments, so this reproduces the source closely
    /// enough for evidence/raw-text purposes without needing a separate deparser).
    /// </summary>
    public static string GetFragmentText(TSqlFragment fragment)
    {
        if (fragment.ScriptTokenStream is null || fragment.FirstTokenIndex < 0 || fragment.LastTokenIndex < fragment.FirstTokenIndex)
        {
            return string.Empty;
        }

        var builder = new System.Text.StringBuilder();
        for (var i = fragment.FirstTokenIndex; i <= fragment.LastTokenIndex; i++)
        {
            builder.Append(fragment.ScriptTokenStream[i].Text);
        }

        return builder.ToString();
    }

    /// <summary>Line/column span of a fragment, using the token stream to find the true end (fragments don't expose EndLine directly).</summary>
    public static (int StartLine, int StartColumn, int EndLine, int EndColumn) GetSpan(TSqlFragment fragment)
    {
        var startLine = fragment.StartLine;
        var startColumn = fragment.StartColumn;

        if (fragment.ScriptTokenStream is null || fragment.LastTokenIndex < 0)
        {
            return (startLine, startColumn, startLine, startColumn);
        }

        var lastToken = fragment.ScriptTokenStream[fragment.LastTokenIndex];
        var text = lastToken.Text ?? string.Empty;
        var lastNewline = text.LastIndexOf('\n');

        if (lastNewline >= 0)
        {
            var linesInToken = text.Count(c => c == '\n');
            return (startLine, startColumn, lastToken.Line + linesInToken, text.Length - lastNewline - 1);
        }

        return (startLine, startColumn, lastToken.Line, lastToken.Column + text.Length);
    }

    /// <summary>Recursively collects physical table names referenced by a FROM/JOIN tree, in encounter order, skipping known CTE aliases.</summary>
    public static void CollectTableNames(TableReference? tableRef, List<string> names, IReadOnlySet<string> cteNames)
    {
        switch (tableRef)
        {
            case NamedTableReference named:
                var (id, name, schema) = SchemaQualifiedName(named.SchemaObject);
                if (!(schema is null && cteNames.Contains(name)))
                {
                    names.Add(id);
                }

                break;

            case JoinTableReference join:
                CollectTableNames(join.FirstTableReference, names, cteNames);
                CollectTableNames(join.SecondTableReference, names, cteNames);
                break;

            // QueryDerivedTable (derived subquery), SchemaObjectFunctionTableReference (table-valued
            // function), VariableTableReference, etc. have no simple physical table name — skipped
            // rather than guessed.
        }
    }

    public static HashSet<string> CteNames(WithCtesAndXmlNamespaces? withCtes)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (withCtes is null)
        {
            return names;
        }

        foreach (var cte in withCtes.CommonTableExpressions)
        {
            names.Add(cte.ExpressionName.Value);
        }

        return names;
    }

    /// <summary>Collects every ColumnReferenceExpression in a subtree (safe to run on a bounded fragment such as a WHERE clause).</summary>
    public static List<Pia.Core.Models.ColumnReference> CollectColumnReferences(TSqlFragment? fragment)
    {
        var collector = new ColumnReferenceCollector();
        fragment?.Accept(collector);
        return collector.Columns;
    }

    private sealed class ColumnReferenceCollector : TSqlFragmentVisitor
    {
        public List<Pia.Core.Models.ColumnReference> Columns { get; } = [];

        public override void ExplicitVisit(ColumnReferenceExpression node)
        {
            var identifiers = node.MultiPartIdentifier?.Identifiers;
            if (identifiers is { Count: > 0 })
            {
                var column = identifiers[^1].Value;
                var table = identifiers.Count >= 2 ? identifiers[^2].Value : null;
                Columns.Add(new Pia.Core.Models.ColumnReference(table, column));
            }

            base.ExplicitVisit(node);
        }
    }

    public static string? ColumnNameOf(ColumnReferenceExpression expr) =>
        expr.MultiPartIdentifier is { Identifiers.Count: > 0 } id ? id.Identifiers[^1].Value : null;
}
