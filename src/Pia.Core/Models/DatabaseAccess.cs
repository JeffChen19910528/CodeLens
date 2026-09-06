namespace Pia.Core.Models;

/// <summary>
/// Lightweight ORM-style database access that has no literal SQL text to parse (e.g. an EF Core
/// `DbSet&lt;T&gt;` member access) — Skill.md §13. This is intentionally shallow: no EF model
/// reconstruction is attempted, so <paramref name="Table"/> and <paramref name="AccessKind"/> are
/// nullable and left null whenever they cannot be safely inferred from syntax alone.
/// </summary>
public sealed record DatabaseAccess(
    string? Table,
    TableAccessKind? AccessKind,
    string SourceKind,
    string? CallerMethodId,
    Confidence Confidence,
    SourceEvidence Evidence);
