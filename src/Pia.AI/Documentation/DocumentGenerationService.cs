using Pia.AI.Reasoning;

namespace Pia.AI.Documentation;

/// <summary>
/// Orchestrates Phase 7-1: <see cref="IDocumentGenerator.Generate"/> then
/// <see cref="DocumentValidator.Validate"/> (Phase 7-1 §12, CLI steps 3-4 kept as two distinct
/// calls) — deliberately static and synchronous, since no step in this layer ever calls an
/// <see cref="IAIProvider"/>. After validation, the "Evidence Coverage" and "Warnings" placeholder
/// sections <see cref="GenericDocumentGenerator"/> left pending are filled in from the FINAL,
/// validated <see cref="Document"/> — evidence coverage numbers (Confirmed/Inferred/Unknown/
/// Unsupported counts) can only be honest once validation has actually run, since "Unsupported" is
/// literally "how many claims validation downgraded."
/// </summary>
public static class DocumentGenerationService
{
    public static DocumentGenerationResult Generate(
        SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest? request = null, IDocumentGenerator? generator = null)
    {
        request ??= new DocumentGenerationRequest();
        generator ??= new GenericDocumentGenerator();

        Document generated;
        try
        {
            generated = generator.Generate(understanding, request);
        }
        catch (Exception ex)
        {
            return DocumentGenerationResult.Failed($"Document generation failed unexpectedly: {ex.Message}");
        }

        var context = DocumentValidationContext.From(understanding);
        var (validated, validationWarnings) = DocumentValidator.Validate(generated, context);

        var warnings = understanding.Warnings
            .Concat(validationWarnings)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var isTruncated = validated.IsTruncated || understanding.IsTruncated;
        var truncationReasons = new[] { validated.TruncationReason, understanding.TruncationReason }
            .Where(r => !string.IsNullOrWhiteSpace(r))
            .ToList();

        var withWarnings = validated with { Warnings = warnings, IsTruncated = isTruncated, TruncationReason = truncationReasons.Count > 0 ? string.Join(" ", truncationReasons) : null };
        var document = FillPlaceholderSections(withWarnings, understanding);

        return new DocumentGenerationResult(document, document.ValidationStatus, warnings, [], isTruncated, document.TruncationReason);
    }

    private static Document FillPlaceholderSections(Document document, SystemUnderstanding.SystemUnderstanding understanding)
    {
        var allClaims = document.Sections.SelectMany(s => s.Claims).ToList();
        var confirmed = allClaims.Count(c => c.Conclusion.Status == ConclusionStatus.Confirmed);
        var inferred = allClaims.Count(c => c.Conclusion.Status == ConclusionStatus.Inferred);
        var unknown = allClaims.Count(c => c.Conclusion.Status == ConclusionStatus.Unknown);
        var unsupported = allClaims.Count(c => c.Conclusion.ValidationStatus != ValidationStatus.Validated);
        var evidenceBacked = allClaims.Count(c => c.Conclusion.Evidence.Count > 0);

        var coverageSummary =
            $"Confirmed claims: {confirmed}\nEvidence-backed: {evidenceBacked}\nInferred: {inferred}\nUnknown: {unknown}\nUnsupported (downgraded during validation): {unsupported}\n" +
            $"Structural evidence coverage: {understanding.Structure.Summary.NodesWithEvidence}/{understanding.Structure.Summary.TotalNodes} nodes ({understanding.Structure.Summary.EvidenceCoveragePercentage}%)";

        var warningsSummary = document.Warnings.Count == 0
            ? "(none)"
            : string.Join("\n", document.Warnings.Select(w => $"- {w}"));

        var sections = document.Sections.Select(section => section.Id switch
        {
            "evidence-coverage" => section with { Summary = coverageSummary },
            "warnings" => section with { Summary = warningsSummary },
            _ => section,
        }).ToList();

        return document with { Sections = sections };
    }
}
