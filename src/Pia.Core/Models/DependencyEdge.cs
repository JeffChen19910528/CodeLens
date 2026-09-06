namespace Pia.Core.Models;

/// <summary>A type-level "DEPENDS_ON" edge (Phase 4 §1). Ids reuse <see cref="TypeDeclaration.Id"/> — never a newly invented identifier.</summary>
public sealed record DependencyEdge(
    string FromTypeId,
    string ToTypeId,
    DependencyKind Kind,
    SourceEvidence Evidence);
