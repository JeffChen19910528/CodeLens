namespace Pia.Core.Models;

/// <summary>Vocabulary of edge kinds the Knowledge Graph can represent (Phase 5 §3).</summary>
public enum KnowledgeEdgeKind
{
    Contains,
    Declares,
    Implements,
    Inherits,
    DependsOn,
    Calls,
    ExecutesSql,
    Reads,
    Writes,
    HasColumn,
    HasParameter,
    ForeignKey,
    Exposes,
}
