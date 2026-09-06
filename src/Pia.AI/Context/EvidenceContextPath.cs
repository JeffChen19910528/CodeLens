namespace Pia.AI.Context;

/// <summary>One concrete node-id chain from the target to a terminal node, found via <see cref="Pia.Analysis.Knowledge.KnowledgeGraphQuery.FindPath"/> — never fabricated, only ever a real path already present in the graph.</summary>
public sealed record EvidenceContextPath(IReadOnlyList<string> NodeIds);
