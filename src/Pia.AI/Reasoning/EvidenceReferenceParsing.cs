using Pia.Core.Models;

namespace Pia.AI.Reasoning;

/// <summary>Raw, unvalidated shape of one evidence reference as it appears in an AI response's JSON — shared by every response parser under <c>Pia.AI</c> so the node-vs-edge parsing rules are defined exactly once.</summary>
internal sealed record RawEvidenceReference(string? NodeId, string? EdgeSourceId, string? EdgeTargetId, string? EdgeKind);

/// <summary>
/// Parses a raw evidence-reference list into <see cref="EvidenceReference"/>s (Phase 6-3 §11) —
/// extracted out of <see cref="ReasoningResponseParser"/> so <see cref="Interpretation.SystemInterpretationResponseParser"/>
/// (Phase 6-6-3) reuses the exact same parsing rules rather than a second copy of them. Never
/// throws: an unparseable entry is skipped with a warning, the rest of the list is still processed.
/// </summary>
internal static class EvidenceReferenceParsing
{
    public static List<EvidenceReference> Parse(IEnumerable<RawEvidenceReference>? raw, string ownerLabel, List<string> warnings)
    {
        var evidence = new List<EvidenceReference>();

        foreach (var rawEvidence in raw ?? [])
        {
            if (!string.IsNullOrWhiteSpace(rawEvidence.NodeId))
            {
                evidence.Add(EvidenceReference.ForNode(rawEvidence.NodeId));
            }
            else if (!string.IsNullOrWhiteSpace(rawEvidence.EdgeSourceId) &&
                     Enum.TryParse<KnowledgeEdgeKind>(rawEvidence.EdgeKind, ignoreCase: true, out var kind))
            {
                evidence.Add(EvidenceReference.ForEdge(rawEvidence.EdgeSourceId, rawEvidence.EdgeTargetId, kind));
            }
            else
            {
                warnings.Add($"Ignored an unparseable evidence reference on '{ownerLabel}'.");
            }
        }

        return evidence;
    }
}
