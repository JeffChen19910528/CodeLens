using Pia.Analyzers.Roslyn;
using Pia.Core.Interfaces;
using Pia.Core.IO;
using Pia.Core.Models;

namespace Pia.Analyzers.Sql;

/// <summary>
/// T-SQL implementation of <see cref="ISqlAnalyzer"/> (Skill.md §14). Uses the real T-SQL parser
/// (Microsoft.SqlServer.TransactSql.ScriptDom) for .sql files and for SQL text extracted from C#
/// source — never regex as the parser, only as a lightweight "does this look like SQL" trigger.
/// Other dialects (PostgreSQL, MySQL, Oracle) get their own <see cref="ISqlAnalyzer"/>
/// implementation later; nothing here assumes T-SQL is the only one that will ever exist.
/// </summary>
public sealed class SqlAnalyzer : ISqlAnalyzer
{
    public string Dialect => "T-SQL";

    public SqlAnalysisResult Analyze(
        string projectRoot, IReadOnlyList<string> sqlFilePaths, IReadOnlyList<string> hostLanguageFilePaths) =>
        Analyze(projectRoot, sqlFilePaths, CSharpSourceSet.Load(projectRoot, hostLanguageFilePaths));

    /// <summary>Same analysis over C# sources that are already parsed, so they are not read and compiled twice.</summary>
    public SqlAnalysisResult Analyze(string projectRoot, IReadOnlyList<string> sqlFilePaths, CSharpSourceSet hostSources)
    {
        var objects = new List<DatabaseObject>();
        var statements = new List<SqlStatement>();
        var relationships = new List<DatabaseRelationship>();

        foreach (var relativePath in sqlFilePaths)
        {
            var text = SafeSourceReader.ReadOrEmpty(Path.Combine(projectRoot, relativePath), relativePath);
            var (fileObjects, fileStatements, fileRelationships) = SqlFileAnalyzer.Analyze(relativePath, text);
            objects.AddRange(fileObjects);
            statements.AddRange(fileStatements);
            relationships.AddRange(fileRelationships);
        }

        var (embeddedStatements, ormAccesses) = EmbeddedSqlScanner.Analyze(hostSources);
        statements.AddRange(embeddedStatements);

        return new SqlAnalysisResult(
            Dialect: Dialect,
            DatabaseObjects: objects,
            Statements: statements,
            Relationships: relationships,
            OrmAccesses: ormAccesses);
    }
}
