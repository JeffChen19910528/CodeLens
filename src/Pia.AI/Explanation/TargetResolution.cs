using Pia.Core.Models;

namespace Pia.AI.Explanation;

/// <summary>
/// Result of <see cref="TargetResolver.Resolve"/>. <see cref="Node"/> is set only when
/// <see cref="Kind"/> is <see cref="TargetResolutionKind.Resolved"/>; <see cref="Candidates"/> is
/// populated only for <see cref="TargetResolutionKind.Ambiguous"/>, listing every node the target
/// string matched so the caller can distinguish them — never arbitrarily picked for them.
/// </summary>
public sealed record TargetResolution(TargetResolutionKind Kind, KnowledgeNode? Node, IReadOnlyList<KnowledgeNode> Candidates);
