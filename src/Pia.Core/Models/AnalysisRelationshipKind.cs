namespace Pia.Core.Models;

/// <summary>Kind of a cross-analysis-stage reference (Phase 4 §5, §6): a C# method executing a SQL statement, or a SQL statement reading/writing a table.</summary>
public enum AnalysisRelationshipKind
{
    ExecutesSql,
    Reads,
    Writes,
}
