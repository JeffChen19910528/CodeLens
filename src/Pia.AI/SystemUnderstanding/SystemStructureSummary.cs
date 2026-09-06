using Pia.Core.Models;

namespace Pia.AI.SystemUnderstanding;

/// <summary>
/// Answers the "how many...?" questions a caller would otherwise have to count itself (Phase
/// 6-6-2 §32) — every value is read directly off the Knowledge Graph / <see cref="StructuralSystemModel"/>,
/// never independently recomputed or filesystem-scanned. <see cref="DynamicSqlStatementCandidateCount"/>
/// is explicitly named "candidate": the Knowledge Graph does not carry Phase 3's <c>IsDynamic</c>
/// flag on a node, so this counts SQL-statement nodes with no READS/WRITES edge at all — the
/// closest honest proxy available, not a claim that these are confirmed dynamic (see
/// <see cref="StructuralDiscovery"/> for why).
/// </summary>
public sealed record SystemStructureSummary(
    int SourceFileCount,
    int NamespaceCount,
    int TypeCount,
    int MethodCount,
    int DatabaseObjectCount,
    int SqlStatementCount,
    int PropertyCount,
    int FieldCount,
    int ParameterCount,
    int ModuleCount,
    int DependencyCount,
    int CallCount,
    int DatabaseAccessCount,
    int ForeignKeyCount,
    int ControlFlowNodeCount,
    int ControlFlowEdgeCount,
    int ExecutionPathCount,
    int CandidateEntryPointCount,
    int UnresolvedRelationshipCount,
    int DynamicSqlStatementCandidateCount,
    int NodesWithEvidence,
    int TotalNodes,
    double EvidenceCoveragePercentage,
    IReadOnlyDictionary<KnowledgeNodeKind, int> NodeCountsByKind);
