namespace Pia.AI;

/// <summary>One ordered message in an <see cref="AIRequest"/> (Phase 6-1 §6).</summary>
public sealed record AIMessage(AIMessageRole Role, string Content);
