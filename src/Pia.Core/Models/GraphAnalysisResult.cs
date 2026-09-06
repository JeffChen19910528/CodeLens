namespace Pia.Core.Models;

/// <summary>
/// Unified output of Phase 4's graph builder: the type-level <see cref="DependencyGraph"/>, the
/// method-level <see cref="CallGraph"/>, the cross-stage <see cref="AnalysisReference"/>s bridging
/// C# methods to SQL statements and SQL statements to database objects, and the concrete
/// <see cref="ExecutionPath"/>s traced through all of it. Built purely from a
/// <see cref="CodeAnalysisResult"/> and a <see cref="SqlAnalysisResult"/> — no parser type of any
/// kind is involved in producing this.
/// </summary>
public sealed record GraphAnalysisResult(
    DependencyGraph Dependencies,
    CallGraph CallGraph,
    IReadOnlyList<AnalysisReference> References,
    IReadOnlyList<ExecutionPath> ExecutionPaths);
