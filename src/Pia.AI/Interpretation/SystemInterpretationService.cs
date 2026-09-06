using Pia.AI.Ask;
using Pia.AI.Context;
using Pia.AI.Prompts;
using Pia.AI.Reasoning;
using Pia.Core.Models;

namespace Pia.AI.Interpretation;

/// <summary>
/// Orchestrates Phase 6-6-3: <see cref="SystemOverviewContextBuilder"/> (reused, not reimplemented)
/// → <see cref="SystemInterpretationPrompt"/> → <see cref="IAIProvider"/> → untrusted candidates
/// (<see cref="SystemInterpretationResponseParser"/>) → <see cref="EvidenceValidator"/> (reused
/// as-is) → <see cref="SystemInterpretation"/>. Thin orchestration only — no graph traversal, no
/// evidence validation logic, and no Knowledge Graph mutation of its own (Phase 6-6-3 §42).
/// </summary>
public sealed class SystemInterpretationService(IAIProvider provider)
{
    private const string Question =
        "What does this software system appear to do, and what functional areas, business concepts, " +
        "and architectural patterns does the supplied evidence support?";

    public async Task<SystemInterpretation> InterpretAsync(
        KnowledgeGraph graph, string? projectName = null, SystemInterpretationRequest? request = null, CancellationToken cancellationToken = default)
    {
        request ??= new SystemInterpretationRequest();

        var context = SystemOverviewContextBuilder.Build(graph, request.MaxNodes, request.MaxEdges);

        var systemPrompt = SystemInterpretationPrompt.Text;
        if (context.IsTruncated)
        {
            // Phase 6-6-3 §27: the model must never treat something absent from a truncated
            // context as proof of absence from the whole system.
            systemPrompt += "\n\nNote: the supplied context below is truncated (" + context.TruncationReason +
                             "). Absence from this context does not prove that the corresponding fact does not exist in the complete system.";
        }

        var aiRequest = AIRequestBuilder.Build(
            Question, context,
            model: request.Model, temperature: request.Temperature, maxOutputTokens: request.MaxOutputTokens,
            systemPrompt: systemPrompt);

        AIResponse response;
        try
        {
            response = await provider.CompleteAsync(aiRequest, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return SystemInterpretation.Unavailable(
                projectName, $"AI provider call failed: {ex.Message}", context.IsTruncated, context.TruncationReason);
        }

        return BuildResult(projectName, response.Content, context);
    }

    /// <summary>Parses and validates a raw AI response against a context — split out from <see cref="InterpretAsync"/> so parsing/validation behavior is directly testable without a provider round-trip.</summary>
    public static SystemInterpretation BuildResult(string? projectName, string rawContent, EvidenceContext context)
    {
        var candidates = SystemInterpretationResponseParser.Parse(rawContent);
        var warnings = new List<string>(candidates.Warnings);

        SystemPurpose? purpose = null;
        if (candidates.Purpose is { } purposeCandidate)
        {
            var conclusion = EvidenceValidator.Validate(purposeCandidate, context);
            purpose = new SystemPurpose(conclusion);
            warnings.AddRange(conclusion.Warnings);
        }

        var functionalAreas = candidates.FunctionalAreas
            .Select(fa => new FunctionalArea(fa.Name, EvidenceValidator.Validate(fa.Candidate, context)))
            .OrderBy(fa => fa.Name, StringComparer.Ordinal)
            .ToList();
        foreach (var area in functionalAreas)
        {
            warnings.AddRange(area.Conclusion.Warnings);
        }

        var businessConcepts = candidates.BusinessConcepts
            .Select(bc => new BusinessConceptCandidate(bc.Name, EvidenceValidator.Validate(bc.Candidate, context)))
            .OrderBy(bc => bc.Name, StringComparer.Ordinal)
            .ToList();
        foreach (var concept in businessConcepts)
        {
            warnings.AddRange(concept.Conclusion.Warnings);
        }

        var architecturalObservations = candidates.ArchitecturalObservations
            .Select(a => new ArchitecturalObservation(EvidenceValidator.Validate(a, context)))
            .OrderBy(a => a.Conclusion.Statement, StringComparer.Ordinal)
            .ToList();
        foreach (var observation in architecturalObservations)
        {
            warnings.AddRange(observation.Conclusion.Warnings);
        }

        var allConclusions = new List<Conclusion>();
        if (purpose is not null)
        {
            allConclusions.Add(purpose.Conclusion);
        }

        allConclusions.AddRange(functionalAreas.Select(f => f.Conclusion));
        allConclusions.AddRange(businessConcepts.Select(b => b.Conclusion));
        allConclusions.AddRange(architecturalObservations.Select(a => a.Conclusion));

        var confirmed = allConclusions.Where(c => c.Status == ConclusionStatus.Confirmed).ToList();
        var inferred = allConclusions.Where(c => c.Status == ConclusionStatus.Inferred).ToList();
        var unknown = allConclusions.Where(c => c.Status == ConclusionStatus.Unknown).ToList();
        var evidence = allConclusions.SelectMany(c => c.Evidence).Distinct().ToList();

        var overallStatus = allConclusions.Count == 0
            // A clean parse with nothing to report is a legitimate response shape (Phase 6-6-3
            // §31); only a genuine parse failure counts as rejected.
            ? (candidates.Warnings.Count > 0 ? ValidationStatus.Rejected : ValidationStatus.Validated)
            : allConclusions.All(c => c.ValidationStatus == ValidationStatus.Validated)
                ? ValidationStatus.Validated
                : allConclusions.Any(c => c.ValidationStatus == ValidationStatus.Validated)
                    ? ValidationStatus.Downgraded
                    : ValidationStatus.Rejected;

        return new SystemInterpretation(
            projectName, purpose, functionalAreas, businessConcepts, architecturalObservations,
            confirmed, inferred, unknown, evidence, warnings, overallStatus,
            context.IsTruncated, context.TruncationReason);
    }
}
