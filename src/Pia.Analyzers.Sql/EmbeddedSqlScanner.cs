using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using Pia.Core.IO;
using Pia.Core.Models;

namespace Pia.Analyzers.Sql;

/// <summary>
/// Finds SQL embedded in C# source (Skill.md §3, §12, §13): string/verbatim/raw literals and
/// interpolated strings that look like SQL, common ADO.NET/Dapper/EF call shapes, and EF Core
/// `DbSet&lt;T&gt;` member access. This is intentionally a separate, syntax-driven Roslyn pass —
/// it does not reference or depend on <c>Pia.Analyzers.CSharp</c> (Phase 3 spec §1: "do not
/// tightly couple the SQL analyzer to the C# analyzer yet").
/// </summary>
internal static class EmbeddedSqlScanner
{
    private static readonly string[] SqlKeywords = ["SELECT", "INSERT", "UPDATE", "DELETE", "MERGE", "EXEC", "EXECUTE", "WITH"];

    private static readonly HashSet<string> SqlCallNames = new(StringComparer.Ordinal)
    {
        "ExecuteSqlRaw", "ExecuteSqlRawAsync", "ExecuteSqlInterpolated", "ExecuteSqlInterpolatedAsync",
        "Query", "QueryAsync", "QueryFirst", "QueryFirstAsync", "QueryFirstOrDefault", "QueryFirstOrDefaultAsync",
        "QuerySingle", "QuerySingleAsync", "QuerySingleOrDefault", "QuerySingleOrDefaultAsync",
        "QueryMultiple", "QueryMultipleAsync", "Execute", "ExecuteAsync", "ExecuteScalar", "ExecuteScalarAsync",
        "ExecuteReader", "ExecuteReaderAsync", "ExecuteNonQuery", "ExecuteNonQueryAsync",
    };

    private static readonly HashSet<string> DbSetWriteMethods = new(StringComparer.Ordinal)
    {
        "Add", "AddRange", "AddAsync", "AddRangeAsync", "Remove", "RemoveRange", "Update", "UpdateRange", "Attach",
    };

    private static readonly HashSet<string> DbSetReadMethods = new(StringComparer.Ordinal)
    {
        "Where", "Select", "ToList", "ToListAsync", "ToArray", "ToArrayAsync", "FirstOrDefault", "FirstOrDefaultAsync",
        "First", "FirstAsync", "SingleOrDefault", "SingleOrDefaultAsync", "Single", "SingleAsync", "Any", "AnyAsync",
        "Count", "CountAsync", "Include", "AsEnumerable", "AsNoTracking", "OrderBy", "OrderByDescending",
        "GroupBy", "Find", "FindAsync",
    };

    public static (List<SqlStatement> Statements, List<DatabaseAccess> OrmAccesses) Analyze(
        string projectRoot, IReadOnlyList<string> relativeCSharpFilePaths)
    {
        var trees = relativeCSharpFilePaths
            .AsParallel().AsOrdered()
            .Select(relativePath => CSharpSyntaxTree.ParseText(
                SafeSourceReader.ReadOrEmpty(Path.Combine(projectRoot, relativePath), relativePath), path: relativePath))
            .ToList();

        var dbSetPropertyNames = CollectDbSetPropertyNames(trees);

        var compilation = CSharpCompilation.Create(
            assemblyName: "PiaSqlAnalysis",
            syntaxTrees: [ImplicitUsingsTree, .. trees],
            references: TrustedPlatformReferences.Value,
            options: new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var statements = new List<SqlStatement>();
        var ormAccesses = new List<DatabaseAccess>();

        foreach (var tree in trees)
        {
            var model = compilation.GetSemanticModel(tree);
            var walker = new Walker(model, dbSetPropertyNames, statements, ormAccesses);
            walker.Visit(tree.GetRoot());
        }

        return (statements, ormAccesses);
    }

    /// <summary>
    /// Syntax-only scan for `DbSet&lt;T&gt;`-typed property declarations. Matching later happens
    /// purely by property name, not by resolving the containing DbContext's type — EF Core is a
    /// NuGet package, not part of the BCL, so it is not in our standalone compilation's references
    /// and a real symbol-type check would fail even for genuine DbSet properties.
    /// </summary>
    private static HashSet<string> CollectDbSetPropertyNames(IEnumerable<SyntaxTree> trees)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tree in trees)
        {
            foreach (var property in tree.GetRoot().DescendantNodes().OfType<PropertyDeclarationSyntax>())
            {
                if (property.Type is GenericNameSyntax { Identifier.Text: "DbSet" })
                {
                    names.Add(property.Identifier.Text);
                }
            }
        }

        return names;
    }

    private sealed class Walker(
        SemanticModel model,
        HashSet<string> dbSetPropertyNames,
        List<SqlStatement> statements,
        List<DatabaseAccess> ormAccesses) : CSharpSyntaxWalker
    {
        private readonly HashSet<SyntaxNode> _handledSqlNodes = [];
        private int _statementCounter;

        public override void VisitInvocationExpression(InvocationExpressionSyntax node)
        {
            if (node.Expression is MemberAccessExpressionSyntax { Name.Identifier.Text: var methodName } member)
            {
                if (SqlCallNames.Contains(methodName))
                {
                    foreach (var arg in node.ArgumentList.Arguments)
                    {
                        TryEmitFromExpression(arg.Expression);
                    }
                }
            }
            else if (node.Expression is IdentifierNameSyntax { Identifier.Text: var plainName } && SqlCallNames.Contains(plainName))
            {
                foreach (var arg in node.ArgumentList.Arguments)
                {
                    TryEmitFromExpression(arg.Expression);
                }
            }

            base.VisitInvocationExpression(node);
        }

        public override void VisitObjectCreationExpression(ObjectCreationExpressionSyntax node)
        {
            if (node.Type is IdentifierNameSyntax { Identifier.Text: "SqlCommand" } && node.ArgumentList?.Arguments.Count > 0)
            {
                TryEmitFromExpression(node.ArgumentList.Arguments[0].Expression);
            }

            base.VisitObjectCreationExpression(node);
        }

        public override void VisitAssignmentExpression(AssignmentExpressionSyntax node)
        {
            if (node.Left is MemberAccessExpressionSyntax { Name.Identifier.Text: "CommandText" })
            {
                TryEmitFromExpression(node.Right);
            }

            base.VisitAssignmentExpression(node);
        }

        public override void VisitLiteralExpression(LiteralExpressionSyntax node)
        {
            if (node.IsKind(SyntaxKind.StringLiteralExpression) && !_handledSqlNodes.Contains(node))
            {
                TryEmitFromExpression(node);
            }

            base.VisitLiteralExpression(node);
        }

        public override void VisitInterpolatedStringExpression(InterpolatedStringExpressionSyntax node)
        {
            if (!_handledSqlNodes.Contains(node) && IsTopOfConcatenationChain(node))
            {
                TryEmitFromExpression(node);
            }

            base.VisitInterpolatedStringExpression(node);
        }

        public override void VisitBinaryExpression(BinaryExpressionSyntax node)
        {
            if (node.IsKind(SyntaxKind.AddExpression) && !_handledSqlNodes.Contains(node) && IsTopOfConcatenationChain(node))
            {
                TryEmitFromExpression(node);
            }

            base.VisitBinaryExpression(node);
        }

        public override void VisitMemberAccessExpression(MemberAccessExpressionSyntax node)
        {
            if (dbSetPropertyNames.Contains(node.Name.Identifier.Text))
            {
                ormAccesses.Add(new DatabaseAccess(
                    Table: node.Name.Identifier.Text,
                    AccessKind: ClassifyDbSetAccess(node),
                    SourceKind: "EFCore.DbSet",
                    CallerMethodId: FindEnclosingMethodId(node),
                    Confidence: Confidence.Medium,
                    Evidence: BuildEvidence(node)));
            }

            base.VisitMemberAccessExpression(node);
        }

        private static TableAccessKind? ClassifyDbSetAccess(MemberAccessExpressionSyntax node)
        {
            if (node.Parent is MemberAccessExpressionSyntax { Expression: var expr, Name.Identifier.Text: var chainedName } && expr == node)
            {
                if (DbSetWriteMethods.Contains(chainedName)) return TableAccessKind.Write;
                if (DbSetReadMethods.Contains(chainedName)) return TableAccessKind.Read;
            }

            return null;
        }

        /// <summary>True unless this node is itself an operand of a bigger '+' chain (so a chain is only ever processed once, at its outermost node).</summary>
        private static bool IsTopOfConcatenationChain(ExpressionSyntax node) =>
            node.Parent is not BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression };

        private void TryEmitFromExpression(ExpressionSyntax expression)
        {
            if (_handledSqlNodes.Contains(expression))
            {
                return;
            }

            switch (expression)
            {
                case LiteralExpressionSyntax lit when lit.IsKind(SyntaxKind.StringLiteralExpression):
                    EmitFromText(lit, lit.Token.ValueText, isDynamic: false, Confidence.High, requireSqlLike: true);
                    break;

                case InterpolatedStringExpressionSyntax interpolated:
                    EmitFromInterpolatedString(interpolated);
                    break;

                case BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } concat:
                    EmitFromConcatenation(concat);
                    break;
            }
        }

        private void EmitFromInterpolatedString(InterpolatedStringExpressionSyntax node)
        {
            var placeholder = 0;
            var text = string.Concat(node.Contents.Select(c => c switch
            {
                InterpolatedStringTextSyntax t => t.TextToken.ValueText,
                InterpolationSyntax => $"@p{placeholder++}",
                _ => string.Empty,
            }));

            EmitFromText(node, text, isDynamic: false, Confidence.Medium, requireSqlLike: true);
        }

        private void EmitFromConcatenation(BinaryExpressionSyntax node)
        {
            var operands = FlattenConcatenation(node);
            var literalTexts = operands.Select(AsLiteralText).ToList();

            // Mark every literal operand handled up front so the generic VisitLiteralExpression
            // pass doesn't also independently re-detect and double-emit each piece of the chain.
            _handledSqlNodes.Add(node);
            foreach (var operand in operands.Where(o => o is LiteralExpressionSyntax))
            {
                _handledSqlNodes.Add(operand);
            }

            if (literalTexts.All(t => t is not null))
            {
                var fullText = string.Concat(literalTexts);
                EmitFromText(node, fullText!, isDynamic: false, Confidence.High, requireSqlLike: true);
                return;
            }

            var firstLiteral = literalTexts.FirstOrDefault(t => t is not null);
            if (firstLiteral is null || !IsSqlLike(firstLiteral))
            {
                return;
            }

            var operation = SniffOperation(firstLiteral);
            var rawText = string.Concat(literalTexts.Select(t => t ?? "<dynamic>"));

            statements.Add(new SqlStatement(
                Id: $"{node.SyntaxTree.FilePath}#{_statementCounter++}",
                Operation: operation,
                Tables: DynamicTableAccessFor(operation),
                SelectedColumns: [],
                InsertedColumns: [],
                UpdatedColumns: [],
                WhereColumns: [],
                JoinTables: [],
                GroupByColumns: [],
                OrderByColumns: [],
                Parameters: [],
                CallerMethodId: FindEnclosingMethodId(node),
                IsDynamic: true,
                Confidence: Confidence.Low,
                RawText: rawText,
                Evidence: BuildEvidence(node)));
        }

        private static List<ExpressionSyntax> FlattenConcatenation(ExpressionSyntax node)
        {
            var result = new List<ExpressionSyntax>();
            void Flatten(ExpressionSyntax e)
            {
                if (e is BinaryExpressionSyntax { RawKind: (int)SyntaxKind.AddExpression } bin)
                {
                    Flatten(bin.Left);
                    Flatten(bin.Right);
                }
                else
                {
                    result.Add(e);
                }
            }

            Flatten(node);
            return result;
        }

        private static string? AsLiteralText(ExpressionSyntax expr) => expr switch
        {
            LiteralExpressionSyntax lit when lit.IsKind(SyntaxKind.StringLiteralExpression) => lit.Token.ValueText,
            _ => null,
        };

        private static IReadOnlyList<TableAccess> DynamicTableAccessFor(SqlOperationKind operation) => operation switch
        {
            SqlOperationKind.Select => [new TableAccess(null, TableAccessKind.Read)],
            SqlOperationKind.Insert or SqlOperationKind.Update or SqlOperationKind.Delete or SqlOperationKind.Merge =>
                [new TableAccess(null, TableAccessKind.Write)],
            _ => [],
        };

        private void EmitFromText(SyntaxNode node, string text, bool isDynamic, Confidence baseConfidence, bool requireSqlLike)
        {
            if (requireSqlLike && !IsSqlLike(text))
            {
                return;
            }

            _handledSqlNodes.Add(node);

            var parsed = TryParseSql(text);
            var callerMethodId = FindEnclosingMethodId(node);
            var evidence = BuildEvidence(node);

            if (parsed.Count == 0)
            {
                statements.Add(new SqlStatement(
                    Id: $"{node.SyntaxTree.FilePath}#{_statementCounter++}",
                    Operation: SniffOperation(text),
                    Tables: [],
                    SelectedColumns: [],
                    InsertedColumns: [],
                    UpdatedColumns: [],
                    WhereColumns: [],
                    JoinTables: [],
                    GroupByColumns: [],
                    OrderByColumns: [],
                    Parameters: [],
                    CallerMethodId: callerMethodId,
                    IsDynamic: isDynamic,
                    Confidence: Confidence.Low,
                    RawText: text,
                    Evidence: evidence));
                return;
            }

            foreach (var facts in parsed)
            {
                statements.Add(new SqlStatement(
                    Id: $"{node.SyntaxTree.FilePath}#{_statementCounter++}",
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
                    CallerMethodId: callerMethodId,
                    IsDynamic: isDynamic,
                    Confidence: baseConfidence,
                    RawText: text,
                    Evidence: evidence));
            }
        }

        private static List<StatementFacts> TryParseSql(string text)
        {
            try
            {
                var parser = new TSql160Parser(initialQuotedIdentifiers: true);
                using var reader = new StringReader(text);
                var fragment = parser.Parse(reader, out var errors);
                if (errors.Count > 0 || fragment is not TSqlScript script)
                {
                    return [];
                }

                var facts = new List<StatementFacts>();
                foreach (var batch in script.Batches)
                {
                    foreach (var statement in batch.Statements)
                    {
                        if (StatementFactExtractor.TryExtract(statement) is { } f)
                        {
                            facts.Add(f);
                        }
                    }
                }

                return facts;
            }
            catch
            {
                return [];
            }
        }

        private string? FindEnclosingMethodId(SyntaxNode node)
        {
            foreach (var ancestor in node.Ancestors())
            {
                switch (ancestor)
                {
                    case MethodDeclarationSyntax method:
                        return model.GetDeclaredSymbol(method) is { } m ? SymbolId(m) : null;
                    case ConstructorDeclarationSyntax ctor:
                        return model.GetDeclaredSymbol(ctor) is { } c ? SymbolId(c) : null;
                }
            }

            return null;
        }

        private static SourceEvidence BuildEvidence(SyntaxNode node)
        {
            var span = node.GetLocation().GetLineSpan();
            return new SourceEvidence(
                FilePath: span.Path,
                StartLine: span.StartLinePosition.Line + 1,
                EndLine: span.EndLinePosition.Line + 1,
                StartColumn: span.StartLinePosition.Character + 1,
                EndColumn: span.EndLinePosition.Character + 1);
        }

        /// <summary>
        /// Must match Pia.Analyzers.CSharp's CSharpSemanticWalker.IdFormat exactly so
        /// CallerMethodId values line up with MethodDeclaration.Id from the C# analyzer for a
        /// future phase to join on — duplicated rather than referenced, per the Phase 3 spec's
        /// "do not tightly couple the SQL analyzer to the C# analyzer yet."
        /// </summary>
        private static readonly SymbolDisplayFormat IdFormat = new(
            globalNamespaceStyle: SymbolDisplayGlobalNamespaceStyle.Omitted,
            typeQualificationStyle: SymbolDisplayTypeQualificationStyle.NameAndContainingTypesAndNamespaces,
            genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
            memberOptions: SymbolDisplayMemberOptions.IncludeContainingType | SymbolDisplayMemberOptions.IncludeParameters,
            parameterOptions: SymbolDisplayParameterOptions.IncludeType,
            miscellaneousOptions: SymbolDisplayMiscellaneousOptions.UseSpecialTypes | SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

        private static string SymbolId(ISymbol symbol) => symbol.ToDisplayString(IdFormat);
    }

    private static bool IsSqlLike(string text)
    {
        var trimmed = text.TrimStart();
        var firstWordEnd = trimmed.IndexOfAny([' ', '\t', '\r', '\n', '(']);
        if (firstWordEnd < 0)
        {
            // Phase 8-8 real-world-validation finding: a bare keyword with nothing else in the
            // string (e.g. the literal "SELECT" inside a lookup table of SQL keyword names, as
            // this very analyzer's own SqlKeywords array is written in source) is not a SQL
            // statement — every real SQL statement has at least one token after its leading
            // keyword. Treating a bare keyword as SQL-like previously produced a false-positive
            // SqlStatement with no table/column evidence whenever such a string literal existed
            // anywhere in the analyzed source, self-referentially including this analyzer's own code.
            return false;
        }

        var firstWord = trimmed[..firstWordEnd].ToUpperInvariant();
        return SqlKeywords.Contains(firstWord);
    }

    private static SqlOperationKind SniffOperation(string text)
    {
        var trimmed = text.TrimStart();
        var firstWordEnd = trimmed.IndexOfAny([' ', '\t', '\r', '\n', '(']);
        var firstWord = (firstWordEnd >= 0 ? trimmed[..firstWordEnd] : trimmed).ToUpperInvariant();
        return firstWord switch
        {
            "SELECT" or "WITH" => SqlOperationKind.Select,
            "INSERT" => SqlOperationKind.Insert,
            "UPDATE" => SqlOperationKind.Update,
            "DELETE" => SqlOperationKind.Delete,
            "MERGE" => SqlOperationKind.Merge,
            "EXEC" or "EXECUTE" => SqlOperationKind.Execute,
            _ => SqlOperationKind.Unknown,
        };
    }

    /// <summary>Same technique as Pia.Analyzers.CSharp.CSharpAnalyzer: restores the SDK's implicit global usings, which our standalone compilation otherwise lacks (see that project's comment for why).</summary>
    private static readonly SyntaxTree ImplicitUsingsTree = CSharpSyntaxTree.ParseText(
        """
        global using System;
        global using System.Collections.Generic;
        global using System.IO;
        global using System.Linq;
        global using System.Threading.Tasks;
        """,
        path: "<pia-implicit-usings>");

    private static readonly Lazy<List<MetadataReference>> TrustedPlatformReferences = new(() =>
    {
        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is not string trustedAssemblies || string.IsNullOrEmpty(trustedAssemblies))
        {
            return [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)];
        }

        return trustedAssemblies
            .Split(Path.PathSeparator)
            .Where(File.Exists)
            .Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
            .ToList();
    });
}
