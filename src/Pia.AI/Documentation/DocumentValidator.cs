using Pia.AI.Reasoning;
using Pia.Core.Models;

namespace Pia.AI.Documentation;

/// <summary>
/// The Phase 7-1 document-layer trust boundary (Phase 7-1 §8) — deliberately mirrors
/// <see cref="EvidenceValidator"/>'s exact four-branch decision rule (invalid evidence → reject;
/// zero evidence → reject; Confirmed citing an unresolved edge → downgrade; otherwise validated)
/// rather than inventing a second, different set of rules. It is not a "competing" validation
/// framework: it applies the identical rules Phase 6-3 already established, adapted to check
/// against a <see cref="DocumentValidationContext"/> (built from a whole
/// <see cref="SystemUnderstanding.SystemUnderstanding"/>) instead of a single AI-call-scoped
/// <see cref="Context.EvidenceContext"/>, because this layer has no per-call context to reuse. A
/// claim/artifact is never silently discarded — even a fully rejected one still comes back, forced
/// to <see cref="ConclusionStatus.Unknown"/> with a warning explaining why (Phase 7-1 Rule 7).
/// Never touches a <see cref="Pia.Analysis.Knowledge.KnowledgeGraph"/> (Phase 7-1 Rule 9) and is
/// fully deterministic (Phase 7-1 Rule 10) — no randomness, no timestamps, no I/O.
/// </summary>
public static class DocumentValidator
{
    /// <summary>Re-validates every claim/artifact in every section (recursively through child sections), then recomputes <see cref="Document.Evidence"/> and <see cref="Document.ValidationStatus"/> from the final, validated content.</summary>
    public static (Document Document, IReadOnlyList<string> Warnings) Validate(Document document, DocumentValidationContext context)
    {
        var warnings = new List<string>();
        var sections = document.Sections.Select(section => ValidateSection(section, context, warnings)).ToList();

        var allClaims = CollectClaims(sections);
        var allArtifacts = CollectArtifacts(sections);

        var evidence = allClaims.SelectMany(c => c.Conclusion.Evidence)
            .Concat(allArtifacts.SelectMany(a => a.Evidence.Select(e => e.Reference)))
            .Distinct()
            .ToList();

        var validationStatus = AggregateValidationStatus(allClaims.Select(c => c.Conclusion.ValidationStatus).ToList());

        var validated = document with { Sections = sections, Evidence = evidence, ValidationStatus = validationStatus };
        return (validated, warnings);
    }

    private static DocumentSection ValidateSection(DocumentSection section, DocumentValidationContext context, List<string> warnings)
    {
        var claims = section.Claims.Select(claim => ValidateClaim(claim, context, warnings)).ToList();
        var artifacts = section.Artifacts.Select(artifact => ValidateArtifact(artifact, context, warnings)).ToList();
        var children = section.ChildSections.Select(child => ValidateSection(child, context, warnings)).ToList();

        return section with { Claims = claims, Artifacts = artifacts, ChildSections = children };
    }

    /// <summary>Validates one claim in isolation — exposed directly so tests (and a future generator) can validate a single claim without needing a whole <see cref="Document"/>.</summary>
    public static DocumentClaim ValidateClaim(DocumentClaim claim, DocumentValidationContext context) => ValidateClaim(claim, context, null);

    private static DocumentClaim ValidateClaim(DocumentClaim claim, DocumentValidationContext context, List<string>? warnings)
    {
        var candidate = new CandidateConclusion(
            claim.Conclusion.Statement, claim.Conclusion.Status, claim.Conclusion.Confidence,
            claim.Conclusion.Evidence, claim.Conclusion.Reasoning);

        var validated = ValidateConclusion(candidate, context);
        warnings?.AddRange(validated.Warnings);

        return claim with { Conclusion = validated };
    }

    private static Conclusion ValidateConclusion(CandidateConclusion candidate, DocumentValidationContext context)
    {
        var validEvidence = new List<EvidenceReference>();
        var invalidCount = 0;

        foreach (var reference in candidate.Evidence)
        {
            if (context.Exists(reference))
            {
                validEvidence.Add(reference);
            }
            else
            {
                invalidCount++;
            }
        }

        if (invalidCount > 0)
        {
            return new Conclusion(
                candidate.Statement, ConclusionStatus.Unknown, Confidence.Unknown, validEvidence, candidate.Reasoning,
                ValidationStatus.Rejected,
                [$"{invalidCount} cited evidence reference(s) do not exist in the validated SystemUnderstanding; the claim could not be validated and was downgraded to Unknown."]);
        }

        if (validEvidence.Count == 0)
        {
            return new Conclusion(
                candidate.Statement, ConclusionStatus.Unknown, Confidence.Unknown, [], candidate.Reasoning,
                ValidationStatus.Rejected, ["No supporting evidence was cited; the claim could not be validated."]);
        }

        if (candidate.Status == ConclusionStatus.Confirmed && validEvidence.Any(context.IsUnresolvedEdge))
        {
            return new Conclusion(
                candidate.Statement, ConclusionStatus.Unknown, Confidence.Unknown, validEvidence, candidate.Reasoning,
                ValidationStatus.Downgraded, ["The cited relationship is unresolved and cannot be treated as Confirmed."]);
        }

        return new Conclusion(candidate.Statement, candidate.Status, candidate.Confidence, validEvidence, candidate.Reasoning, ValidationStatus.Validated, []);
    }

    private static DocumentArtifact ValidateArtifact(DocumentArtifact artifact, DocumentValidationContext context, List<string> warnings)
    {
        var validEvidence = new List<DocumentEvidence>();
        var invalidCount = 0;

        foreach (var evidence in artifact.Evidence)
        {
            if (context.Exists(evidence.Reference))
            {
                validEvidence.Add(evidence);
            }
            else
            {
                invalidCount++;
            }
        }

        if (invalidCount == 0)
        {
            return artifact;
        }

        var warning = $"Artifact '{artifact.Id}' cited {invalidCount} evidence reference(s) that do not exist in the validated SystemUnderstanding; they were removed.";
        warnings.Add(warning);

        return artifact with { Evidence = validEvidence, Warnings = [.. artifact.Warnings, warning] };
    }

    private static IReadOnlyList<DocumentClaim> CollectClaims(IReadOnlyList<DocumentSection> sections) =>
        sections.SelectMany(s => s.Claims.Concat(CollectClaims(s.ChildSections))).ToList();

    private static IReadOnlyList<DocumentArtifact> CollectArtifacts(IReadOnlyList<DocumentSection> sections) =>
        sections.SelectMany(s => s.Artifacts.Concat(CollectArtifacts(s.ChildSections))).ToList();

    /// <summary>Validated only if every claim validated cleanly; rejected only if none did — the same aggregation rule every other layer in <c>Pia.AI</c> already uses for its own conclusion lists.</summary>
    private static ValidationStatus AggregateValidationStatus(IReadOnlyList<ValidationStatus> statuses)
    {
        if (statuses.Count == 0)
        {
            return ValidationStatus.Validated;
        }

        if (statuses.All(s => s == ValidationStatus.Validated))
        {
            return ValidationStatus.Validated;
        }

        if (statuses.All(s => s == ValidationStatus.Rejected))
        {
            return ValidationStatus.Rejected;
        }

        return ValidationStatus.Downgraded;
    }
}
