namespace Pia.Core.Models;

/// <summary>
/// One fact-graph node (Phase 5 §2, §4). <paramref name="Id"/> always reuses an authoritative id
/// from an earlier phase where one exists (<see cref="TypeDeclaration.Id"/>,
/// <see cref="MethodDeclaration.Id"/>, <see cref="SqlStatement.Id"/>,
/// <see cref="DatabaseObject.Id"/>, a scanned file's relative path, ...) — never a second,
/// incompatible identity scheme. <paramref name="Evidence"/> is null only for a node with no
/// producing source location (e.g. the single synthetic Project root node, or a resolved call
/// target external to the analyzed project, for which no declaration was ever seen).
/// </summary>
public sealed record KnowledgeNode(
    string Id,
    KnowledgeNodeKind Kind,
    string Label,
    SourceEvidence? Evidence);
