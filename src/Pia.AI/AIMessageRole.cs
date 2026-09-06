namespace Pia.AI;

/// <summary>Role of one message in an <see cref="AIRequest"/> — provider-neutral (Phase 6-1 §6).</summary>
public enum AIMessageRole
{
    System,
    User,
    Assistant,
}
