namespace Pia.Core.Models;

/// <summary>
/// One table touched by a <see cref="SqlStatement"/>. <paramref name="Table"/> is null when the
/// table identity is dynamic/unresolvable (Skill.md §9) — a null here is a deliberate "Unknown",
/// never a guessed or invented name.
/// </summary>
public sealed record TableAccess(string? Table, TableAccessKind AccessKind);
