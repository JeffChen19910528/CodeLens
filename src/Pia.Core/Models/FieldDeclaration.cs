namespace Pia.Core.Models;

public sealed record FieldDeclaration(
    string Id,
    string Name,
    string ContainingTypeId,
    string Type,
    IReadOnlyList<string> Modifiers,
    SourceEvidence Evidence);
