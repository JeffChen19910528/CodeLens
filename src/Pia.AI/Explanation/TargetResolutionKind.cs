namespace Pia.AI.Explanation;

/// <summary>Outcome of resolving a user-supplied target string to a <see cref="Pia.Core.Models.KnowledgeNode"/> (Phase 6-4 §6).</summary>
public enum TargetResolutionKind
{
    Resolved,
    NotFound,
    Ambiguous,
}
