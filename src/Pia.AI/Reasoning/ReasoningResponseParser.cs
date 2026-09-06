using System.Text.Json;
using Pia.Core.Models;

namespace Pia.AI.Reasoning;

/// <summary>
/// Parses an AI's raw JSON text into <see cref="CandidateConclusion"/>s (Phase 6-3 §11) — the
/// output is still untrusted "candidate reasoning" at this point; <see cref="EvidenceValidator"/>
/// is what checks it against real evidence. Never throws on malformed input: a parse failure, a
/// missing required field, or an invalid enum value on one conclusion degrades gracefully (that
/// item is skipped with a warning) rather than discarding the whole response or crashing the
/// analysis process (Phase 6-3 §33).
/// </summary>
internal static class ReasoningResponseParser
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static (string Answer, List<CandidateConclusion> Candidates, List<string> Warnings) Parse(string rawContent)
    {
        var warnings = new List<string>();

        RawPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<RawPayload>(rawContent, Options);
        }
        catch (JsonException)
        {
            return ("The AI response could not be parsed as structured JSON.", [], ["AI response was not valid JSON."]);
        }

        if (payload is null)
        {
            return ("The AI response could not be parsed.", [], ["AI response deserialized to null."]);
        }

        var answer = string.IsNullOrWhiteSpace(payload.Answer) ? "(no answer provided)" : payload.Answer;
        var candidates = new List<CandidateConclusion>();

        foreach (var raw in payload.Conclusions ?? [])
        {
            if (string.IsNullOrWhiteSpace(raw.Statement))
            {
                warnings.Add("Skipped a conclusion with a missing or empty 'statement' field.");
                continue;
            }

            if (!Enum.TryParse<ConclusionStatus>(raw.Status, ignoreCase: true, out var status))
            {
                warnings.Add($"Skipped conclusion '{raw.Statement}': missing or invalid 'status' value '{raw.Status}'.");
                continue;
            }

            if (!Enum.TryParse<Confidence>(raw.Confidence, ignoreCase: true, out var confidence))
            {
                warnings.Add($"Conclusion '{raw.Statement}' had a missing or invalid 'confidence' value; treated as Unknown.");
                confidence = Confidence.Unknown;
            }

            var evidence = EvidenceReferenceParsing.Parse(raw.Evidence, $"conclusion '{raw.Statement}'", warnings);

            candidates.Add(new CandidateConclusion(raw.Statement, status, confidence, evidence, raw.Reasoning));
        }

        return (answer, candidates, warnings);
    }

    private sealed record RawConclusion(string? Statement, string? Status, string? Confidence, string? Reasoning, List<RawEvidenceReference>? Evidence);

    private sealed record RawPayload(string? Answer, List<RawConclusion>? Conclusions);
}
