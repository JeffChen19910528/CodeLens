namespace Pia.Core.Models;

/// <summary>
/// A reference bridging two analysis stages that Phase 4 does not re-derive facts for — it only
/// materializes what Phase 2/3 already established (Skill.md Phase 4 §5, §6): a method executing
/// a SQL statement (<see cref="SqlStatement.CallerMethodId"/>), or a SQL statement reading/writing
/// a table (<see cref="SqlStatement.Tables"/>). <see cref="Confidence"/> and <see cref="Evidence"/>
/// are always copied from that originating fact, never recomputed.
/// </summary>
public sealed record AnalysisReference(
    string FromId,
    string ToId,
    AnalysisRelationshipKind Kind,
    Confidence Confidence,
    SourceEvidence Evidence);
