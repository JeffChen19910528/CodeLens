using System.Text.Json;
using Pia.AI.Reasoning;

namespace Pia.AI.BusinessProcess;

/// <summary>One untrusted step candidate, not yet checked against an <see cref="Context.EvidenceContext"/>. <see cref="Order"/> is the AI's own advisory number — never trusted as the final step order (Phase 6-6-4B §41).</summary>
internal sealed record CandidateBusinessProcessStep(int Order, string Name, CandidateConclusion Conclusion);

/// <summary>One untrusted process candidate, not yet checked against an <see cref="Context.EvidenceContext"/> — mirrors <see cref="CandidateConclusion"/>'s "candidate reasoning" role for the richer process+steps response shape.</summary>
internal sealed record CandidateBusinessProcess(string Name, CandidateConclusion Conclusion, IReadOnlyList<CandidateBusinessProcessStep> Steps);

/// <summary>
/// Parses an AI's raw JSON text into <see cref="CandidateBusinessProcess"/> candidates (Phase
/// 6-6-4B §26) — still untrusted; <see cref="EvidenceValidator"/> (reused as-is) is what checks
/// each one against real evidence. Reuses <see cref="EvidenceReferenceParsing"/> and
/// <see cref="ConclusionCandidateParsing"/> from Phase 6-3/6-6-3 rather than a second copy. Never
/// throws: malformed JSON, a missing process name, or a missing step name degrades gracefully with
/// a warning — the rest of the batch is still processed.
/// </summary>
internal static class BusinessProcessResponseParser
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static (List<CandidateBusinessProcess> Processes, List<string> Warnings) Parse(string rawContent)
    {
        var warnings = new List<string>();

        RawPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<RawPayload>(rawContent, Options);
        }
        catch (JsonException)
        {
            return ([], ["AI response was not valid JSON."]);
        }

        if (payload is null)
        {
            return ([], ["AI response deserialized to null."]);
        }

        var processes = new List<CandidateBusinessProcess>();

        foreach (var raw in payload.Processes ?? [])
        {
            if (string.IsNullOrWhiteSpace(raw.Name))
            {
                warnings.Add("Skipped a process with a missing or empty 'name' field.");
                continue;
            }

            var statement = string.IsNullOrWhiteSpace(raw.Description) ? raw.Name : raw.Description;
            var conclusion = ConclusionCandidateParsing.TryParse(statement, raw.Status, raw.Confidence, raw.Reasoning, raw.Evidence, $"process '{raw.Name}'", warnings);
            if (conclusion is null)
            {
                continue;
            }

            var steps = new List<CandidateBusinessProcessStep>();
            var fallbackOrder = 0;
            foreach (var rawStep in raw.Steps ?? [])
            {
                fallbackOrder++;
                if (string.IsNullOrWhiteSpace(rawStep.Name))
                {
                    warnings.Add($"Skipped a step with a missing or empty 'name' field in process '{raw.Name}'.");
                    continue;
                }

                var stepStatement = string.IsNullOrWhiteSpace(rawStep.Description) ? rawStep.Name : rawStep.Description;
                var stepConclusion = ConclusionCandidateParsing.TryParse(
                    stepStatement, rawStep.Status, rawStep.Confidence, rawStep.Reasoning, rawStep.Evidence,
                    $"step '{rawStep.Name}' in process '{raw.Name}'", warnings);
                if (stepConclusion is null)
                {
                    continue;
                }

                steps.Add(new CandidateBusinessProcessStep(rawStep.Order ?? fallbackOrder, rawStep.Name, stepConclusion));
            }

            processes.Add(new CandidateBusinessProcess(raw.Name, conclusion, steps));
        }

        return (processes, warnings);
    }

    private sealed record RawStep(int? Order, string? Name, string? Description, string? Status, string? Confidence, string? Reasoning, List<RawEvidenceReference>? Evidence);

    private sealed record RawProcess(string? Name, string? Description, string? Status, string? Confidence, string? Reasoning, List<RawEvidenceReference>? Evidence, List<RawStep>? Steps);

    private sealed record RawPayload(List<RawProcess>? Processes);
}
