using Pia.AI.Reasoning;

namespace Pia.AI.Documentation.BusinessAnalysis;

/// <summary>
/// A documentation-level participant that performs a <see cref="UseCase"/> (Phase 7-4B) — wraps an
/// existing <see cref="Conclusion"/> rather than duplicating Status/Confidence/Evidence/Reasoning/
/// ValidationStatus/Warnings, exactly like every other semantic wrapper in this codebase
/// (<see cref="Interpretation.SystemPurpose"/>, <see cref="BusinessProcess.BusinessProcessStep"/>).
/// The current Knowledge Graph vocabulary carries no identity/authentication/external-participant
/// fact (no <c>ClaimsPrincipal</c>, no HTTP caller, no actor-shaped node kind at all), so
/// <see cref="UseCaseDocumentGenerator"/> can today only ever honestly produce the single
/// <c>"Unknown Actor"</c> singleton (<see cref="ConclusionStatus.Unknown"/>, no evidence) — never
/// "Customer"/"Administrator"/"Employee" invented from a method or class name. The model itself
/// still fully supports <see cref="ConclusionStatus.Confirmed"/>/<see cref="ConclusionStatus.Inferred"/>
/// so a future evidence source (e.g. an actual identity/claims fact) can be projected without a
/// breaking model change.
/// </summary>
public sealed record Actor(string Id, string Name, Conclusion Conclusion)
{
    public const string UnknownActorId = "actor:unknown";
    public const string UnknownActorName = "Unknown Actor";

    /// <summary>The honest, schema-driven default (Phase 7-4B "UNKNOWN ACTOR BEHAVIOR") — never a fabricated real-world role. The proposed <see cref="ValidationStatus.Validated"/> here is only a starting point; <see cref="DocumentValidator"/> always recomputes it (to <see cref="ValidationStatus.Rejected"/>, since there is no evidence to cite) exactly like it would for any other claim.</summary>
    public static Actor Unknown() => new(
        UnknownActorId, UnknownActorName,
        new Conclusion(
            "No validated actor identity was found in the analyzed evidence.",
            ConclusionStatus.Unknown, Pia.Core.Models.Confidence.Unknown, [], null, ValidationStatus.Validated, []));
}
