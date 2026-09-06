using Pia.Core.Models;

namespace Pia.Analysis.Graph;

/// <summary>
/// Materializes the cross-stage links Phase 3 already established (Phase 4 §5, §6) —
/// method-executes-SQL and SQL-reads/writes-table. No SQL is re-parsed here; every fact and its
/// <see cref="Confidence"/>/<see cref="SourceEvidence"/> is copied verbatim from the originating
/// <see cref="SqlStatement"/>.
/// </summary>
internal static class AnalysisReferenceBuilder
{
    public static List<AnalysisReference> Build(SqlAnalysisResult sql)
    {
        var references = new List<AnalysisReference>();

        foreach (var statement in sql.Statements)
        {
            if (statement.CallerMethodId is not null)
            {
                references.Add(new AnalysisReference(
                    FromId: statement.CallerMethodId,
                    ToId: statement.Id,
                    Kind: AnalysisRelationshipKind.ExecutesSql,
                    Confidence: statement.Confidence,
                    Evidence: statement.Evidence));
            }

            foreach (var table in statement.Tables)
            {
                if (table.Table is null)
                {
                    // Never fabricate a target for a dynamic/unresolved table (Phase 4 §9 principle).
                    continue;
                }

                references.Add(new AnalysisReference(
                    FromId: statement.Id,
                    ToId: table.Table,
                    Kind: table.AccessKind == TableAccessKind.Write ? AnalysisRelationshipKind.Writes : AnalysisRelationshipKind.Reads,
                    Confidence: statement.Confidence,
                    Evidence: statement.Evidence));
            }
        }

        return references;
    }
}
