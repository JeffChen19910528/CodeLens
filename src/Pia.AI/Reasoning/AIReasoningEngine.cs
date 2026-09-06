using Pia.AI.Context;
using Pia.AI.Prompts;

namespace Pia.AI.Reasoning;

/// <summary>
/// Orchestrates one reasoning turn (Phase 6-3 §18): calls the given <see cref="IAIProvider"/>,
/// parses its structured output, validates every cited evidence reference against the request's
/// <see cref="EvidenceContext"/>, and produces a <see cref="ReasoningResult"/>. It does no source
/// parsing, no C#/SQL analysis, no graph construction, and it never mutates the Knowledge Graph
/// that produced its input context — those all remain Phase 1-5's responsibility.
/// </summary>
public sealed class AIReasoningEngine(IAIProvider provider)
{
    public async Task<ReasoningResult> ReasonAsync(ReasoningRequest request, CancellationToken cancellationToken = default)
    {
        var systemPrompt = string.IsNullOrWhiteSpace(request.AdditionalInstructions)
            ? EvidenceBasedReasoningPrompt.Text
            : EvidenceBasedReasoningPrompt.Text + "\n\n" + request.AdditionalInstructions;

        var aiRequest = AIRequestBuilder.Build(
            request.Question,
            request.Context,
            model: request.Model,
            temperature: request.Temperature,
            maxOutputTokens: request.MaxOutputTokens,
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
            return new ReasoningResult(
                "The AI provider could not be reached, so no conclusions could be produced.",
                [],
                [],
                [$"AI provider call failed: {ex.Message}"],
                ValidationStatus.Rejected);
        }

        return BuildResult(response.Content, request.Context);
    }

    /// <summary>Parses and validates a raw AI response against a context — split out from <see cref="ReasonAsync"/> so parsing/validation behavior is directly testable without a provider round-trip.</summary>
    public static ReasoningResult BuildResult(string rawContent, EvidenceContext context)
    {
        var (answer, candidates, parseWarnings) = ReasoningResponseParser.Parse(rawContent);
        var warnings = new List<string>(parseWarnings);
        var conclusions = new List<Conclusion>();

        foreach (var candidate in candidates)
        {
            var conclusion = EvidenceValidator.Validate(candidate, context);
            conclusions.Add(conclusion);
            warnings.AddRange(conclusion.Warnings);
        }

        var evidence = conclusions.SelectMany(c => c.Evidence).Distinct().ToList();

        var overallStatus = conclusions.Count == 0
            // A clean parse with zero conclusions is a legitimate response shape (nothing to
            // conclude); only a genuine parse failure (malformed JSON, etc.) counts as rejected.
            ? (parseWarnings.Count > 0 ? ValidationStatus.Rejected : ValidationStatus.Validated)
            : conclusions.All(c => c.ValidationStatus == ValidationStatus.Validated)
                ? ValidationStatus.Validated
                : conclusions.Any(c => c.ValidationStatus == ValidationStatus.Validated)
                    ? ValidationStatus.Downgraded
                    : ValidationStatus.Rejected;

        return new ReasoningResult(answer, conclusions, evidence, warnings, overallStatus);
    }
}
