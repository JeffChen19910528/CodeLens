namespace Pia.Core.Models;

/// <summary>How a call graph edge's target was determined (Phase 4 §3).</summary>
public enum CallType
{
    Direct,
    Interface,
    Static,
    Constructor,

    /// <summary>The resolved target is virtual/override, so the actual runtime dispatch target may differ (Phase 4 §3).</summary>
    Virtual,

    /// <summary>Could not be resolved safely — dynamic dispatch, reflection, an unresolved delegate target, etc. (Phase 4 §9).</summary>
    Unknown,
}
