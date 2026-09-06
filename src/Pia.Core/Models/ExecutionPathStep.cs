namespace Pia.Core.Models;

/// <summary>
/// One node in a traced <see cref="ExecutionPath"/>. <paramref name="RelationshipFromPrevious"/> is
/// null for the first step (the root), and one of "CALLS" / "EXECUTES_SQL" / "READS" / "WRITES"
/// for every subsequent step, naming how it connects to the step before it.
/// </summary>
public sealed record ExecutionPathStep(string NodeId, ExecutionNodeKind Kind, string? RelationshipFromPrevious);
