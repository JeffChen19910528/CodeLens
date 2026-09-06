namespace Pia.Core.Models;

/// <summary>
/// Unified, language-neutral semantic model produced by any <see cref="Interfaces.ICodeAnalyzer"/>
/// (Skill.md §9-§11). This is the shape every future consumer (SQL Analyzer cross-references,
/// API Analyzer, Dependency Analyzer, Call Graph, Knowledge Graph, Business Rule Analysis, SA/SD
/// generation) reads — no Roslyn (or other parser) types ever cross this boundary.
/// </summary>
/// <param name="ControlFlowNodes">
/// Basic source-level control-flow evidence (Phase 7-4D-3B-2A) — currently populated only for
/// <c>if</c>/<c>if-else</c> decisions, their branches, provable merge points, and <c>return</c>
/// statements (see <c>ControlFlowExtractor</c>). Empty for any analyzer that does not yet produce
/// this evidence (Phase 7-4D-3B-1's models existed with no producer until this phase).
/// </param>
/// <param name="ControlFlowEdges">The <see cref="ControlFlowEdge"/> counterpart of <paramref name="ControlFlowNodes"/> — see its own remarks.</param>
public sealed record CodeAnalysisResult(
    string Language,
    IReadOnlyList<NamespaceInfo> Namespaces,
    IReadOnlyList<TypeDeclaration> Types,
    IReadOnlyList<MethodDeclaration> Methods,
    IReadOnlyList<PropertyDeclaration> Properties,
    IReadOnlyList<FieldDeclaration> Fields,
    IReadOnlyList<MethodInvocation> Invocations,
    IReadOnlyList<ControlFlowNode> ControlFlowNodes,
    IReadOnlyList<ControlFlowEdge> ControlFlowEdges);
