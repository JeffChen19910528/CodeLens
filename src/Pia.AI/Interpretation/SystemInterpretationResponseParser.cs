using System.Text.Json;
using Pia.AI.Reasoning;
using Pia.Core.Models;

namespace Pia.AI.Interpretation;

/// <summary>
/// The untrusted candidates parsed from one AI response, not yet checked against an
/// <see cref="Context.EvidenceContext"/> — mirrors <see cref="CandidateConclusion"/>'s "candidate
/// reasoning" role for Phase 6-6-3's richer, multi-category response shape.
/// </summary>
internal sealed record SystemInterpretationCandidates(
    CandidateConclusion? Purpose,
    List<(string Name, CandidateConclusion Candidate)> FunctionalAreas,
    List<(string Name, CandidateConclusion Candidate)> BusinessConcepts,
    List<CandidateConclusion> ArchitecturalObservations,
    List<string> Warnings);

/// <summary>
/// Parses an AI's raw JSON text into <see cref="SystemInterpretationCandidates"/> (Phase 6-6-3 §14) —
/// still untrusted at this point; <see cref="EvidenceValidator"/> (reused as-is, not reimplemented)
/// is what checks each candidate against real evidence. Reuses <see cref="EvidenceReferenceParsing"/>
/// and <see cref="CandidateConclusion"/> from Phase 6-3 rather than a second parsing/evidence model.
/// Never throws: malformed JSON or a missing required field degrades gracefully with a warning,
/// exactly like <see cref="ReasoningResponseParser"/>.
/// </summary>
internal static class SystemInterpretationResponseParser
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    public static SystemInterpretationCandidates Parse(string rawContent)
    {
        var warnings = new List<string>();

        RawPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<RawPayload>(rawContent, Options);
        }
        catch (JsonException)
        {
            return new SystemInterpretationCandidates(null, [], [], [], ["AI response was not valid JSON."]);
        }

        if (payload is null)
        {
            return new SystemInterpretationCandidates(null, [], [], [], ["AI response deserialized to null."]);
        }

        var purpose = payload.Purpose is { } rawPurpose
            ? ConclusionCandidateParsing.TryParse(rawPurpose.Statement, rawPurpose.Status, rawPurpose.Confidence, rawPurpose.Reasoning, rawPurpose.Evidence, "purpose", warnings)
            : null;

        var functionalAreas = new List<(string Name, CandidateConclusion Candidate)>();
        foreach (var raw in payload.FunctionalAreas ?? [])
        {
            if (string.IsNullOrWhiteSpace(raw.Name))
            {
                warnings.Add("Skipped a functional area with a missing or empty 'name' field.");
                continue;
            }

            var statement = string.IsNullOrWhiteSpace(raw.Description) ? raw.Name : raw.Description;
            var candidate = ConclusionCandidateParsing.TryParse(statement, raw.Status, raw.Confidence, raw.Reasoning, raw.Evidence, $"functional area '{raw.Name}'", warnings);
            if (candidate is not null)
            {
                functionalAreas.Add((raw.Name, candidate));
            }
        }

        var businessConcepts = new List<(string Name, CandidateConclusion Candidate)>();
        foreach (var raw in payload.BusinessConcepts ?? [])
        {
            if (string.IsNullOrWhiteSpace(raw.Name))
            {
                warnings.Add("Skipped a business concept with a missing or empty 'name' field.");
                continue;
            }

            var statement = string.IsNullOrWhiteSpace(raw.Description) ? raw.Name : raw.Description;
            var candidate = ConclusionCandidateParsing.TryParse(statement, raw.Status, raw.Confidence, raw.Reasoning, raw.Evidence, $"business concept '{raw.Name}'", warnings);
            if (candidate is not null)
            {
                businessConcepts.Add((raw.Name, candidate));
            }
        }

        var architecturalObservations = new List<CandidateConclusion>();
        foreach (var raw in payload.ArchitecturalObservations ?? [])
        {
            var candidate = ConclusionCandidateParsing.TryParse(raw.Statement, raw.Status, raw.Confidence, raw.Reasoning, raw.Evidence, "architectural observation", warnings);
            if (candidate is not null)
            {
                architecturalObservations.Add(candidate);
            }
        }

        return new SystemInterpretationCandidates(purpose, functionalAreas, businessConcepts, architecturalObservations, warnings);
    }

    private sealed record RawConclusionLike(string? Statement, string? Status, string? Confidence, string? Reasoning, List<RawEvidenceReference>? Evidence);

    private sealed record RawNamedConclusion(string? Name, string? Description, string? Status, string? Confidence, string? Reasoning, List<RawEvidenceReference>? Evidence);

    private sealed record RawPayload(
        RawConclusionLike? Purpose,
        List<RawNamedConclusion>? FunctionalAreas,
        List<RawNamedConclusion>? BusinessConcepts,
        List<RawConclusionLike>? ArchitecturalObservations);
}
