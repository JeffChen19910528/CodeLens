namespace Pia.Core.Models;

/// <summary>A discovered method or constructor (Skill.md §9). See <see cref="TypeDeclaration"/> for the Id convention.</summary>
public sealed record MethodDeclaration(
    string Id,
    string Name,
    string ContainingTypeId,
    string? ReturnType,
    IReadOnlyList<ParameterInfo> Parameters,
    IReadOnlyList<string> Modifiers,
    bool IsAsync,
    bool IsConstructor,
    SourceEvidence Evidence);
