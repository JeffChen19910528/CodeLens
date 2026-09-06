namespace Pia.AI.SystemUnderstanding;

/// <summary>Bounds for <see cref="StructuralDiscovery.Build"/> (Phase 6-6-2 §13) — a large project must never dump its entire Knowledge Graph into a single unbounded model.</summary>
public sealed record StructuralDiscoveryOptions(
    int MaxEntryPoints = 50,
    int MaxExecutionPaths = 20,
    int MaxNodes = 2000,
    int MaxEdges = 4000);
