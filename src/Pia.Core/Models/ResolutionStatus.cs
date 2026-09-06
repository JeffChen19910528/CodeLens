namespace Pia.Core.Models;

/// <summary>Whether a call graph edge's target could be determined (Phase 4 §3).</summary>
public enum ResolutionStatus
{
    Resolved,
    Unresolved,
}
