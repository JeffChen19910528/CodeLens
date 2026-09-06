namespace Pia.Core.Models;

/// <summary>How a call was resolved (Skill.md §11: Call Graph must distinguish call shapes).</summary>
public enum InvocationKind
{
    /// <summary>The target symbol could not be resolved semantically.</summary>
    Unknown,
    InstanceMethod,
    StaticMethod,
    InterfaceMethod,
    Constructor,
}
