using Pia.Core.Models;

namespace Pia.AI.Reasoning;

/// <summary>
/// Parses one statement/status/confidence/reasoning/evidence group into a <see cref="CandidateConclusion"/>
/// (still untrusted) — extracted out of <c>Interpretation.SystemInterpretationResponseParser</c> so
/// <c>BusinessProcess.BusinessProcessResponseParser</c> (Phase 6-6-4B) reuses the exact same
/// per-conclusion parsing rules rather than a second copy of them, mirroring how
/// <see cref="EvidenceReferenceParsing"/> is already shared. Never throws: a missing/invalid field
/// degrades to a skip (with warning) or, for confidence only, a safe <see cref="Confidence.Unknown"/>
/// default — the caller's rest of the batch is unaffected.
/// </summary>
internal static class ConclusionCandidateParsing
{
    public static CandidateConclusion? TryParse(
        string? statement, string? status, string? confidence, string? reasoning,
        List<RawEvidenceReference>? evidence, string label, List<string> warnings)
    {
        if (string.IsNullOrWhiteSpace(statement))
        {
            warnings.Add($"Skipped {label}: missing or empty statement/description.");
            return null;
        }

        if (!Enum.TryParse<ConclusionStatus>(status, ignoreCase: true, out var parsedStatus))
        {
            warnings.Add($"Skipped {label}: missing or invalid 'status' value '{status}'.");
            return null;
        }

        if (!Enum.TryParse<Confidence>(confidence, ignoreCase: true, out var parsedConfidence))
        {
            warnings.Add($"{label} had a missing or invalid 'confidence' value; treated as Unknown.");
            parsedConfidence = Confidence.Unknown;
        }

        var parsedEvidence = EvidenceReferenceParsing.Parse(evidence, label, warnings);
        return new CandidateConclusion(statement, parsedStatus, parsedConfidence, parsedEvidence, reasoning);
    }
}
