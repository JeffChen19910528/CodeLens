namespace Pia.Core.Models;

/// <summary>
/// A discovered class/interface/struct/enum (Skill.md §9-§10). <paramref name="Id"/> is a stable,
/// fully-qualified identifier produced by the owning analyzer (e.g. a Roslyn symbol display
/// string) — it is what <see cref="MethodInvocation.TargetMethodId"/>,
/// <see cref="MethodDeclaration.ContainingTypeId"/>, <paramref name="BaseType"/> and
/// <paramref name="Interfaces"/> use to cross-reference other symbols, including across files.
/// </summary>
public sealed record TypeDeclaration(
    string Id,
    string Name,
    string? Namespace,
    TypeKind Kind,
    string? BaseType,
    IReadOnlyList<string> Interfaces,
    IReadOnlyList<string> Modifiers,
    SourceEvidence Evidence);
