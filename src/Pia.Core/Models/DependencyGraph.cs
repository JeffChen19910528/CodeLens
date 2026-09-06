namespace Pia.Core.Models;

/// <summary>The type-level dependency graph for a project (Phase 4 §1). <paramref name="Nodes"/> is every <see cref="TypeDeclaration.Id"/> touched by at least one edge.</summary>
public sealed record DependencyGraph(
    IReadOnlyList<string> Nodes,
    IReadOnlyList<DependencyEdge> Edges);
