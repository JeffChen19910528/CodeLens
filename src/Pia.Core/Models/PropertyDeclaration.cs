namespace Pia.Core.Models;

public sealed record PropertyDeclaration(
    string Id,
    string Name,
    string ContainingTypeId,
    string Type,
    bool HasGetter,
    bool HasSetter,
    IReadOnlyList<string> Modifiers,
    SourceEvidence Evidence);
