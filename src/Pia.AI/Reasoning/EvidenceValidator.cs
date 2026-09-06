using Pia.AI.Context;
using Pia.Core.Models;

namespace Pia.AI.Reasoning;

/// <summary>
/// Checks an AI's <see cref="CandidateConclusion"/> against the real <see cref="EvidenceContext"/>
/// it was given (Phase 6-3 §13, §14, §19) — never against source code or the raw Knowledge Graph
/// directly, only the bounded context the AI actually saw. This is the hallucination guard: the
/// validator, not the AI, is authoritative over whether cited evidence exists and supports the
/// claimed status. A claim is never silently discarded — even a fully rejected one still comes
/// back as a <see cref="Conclusion"/>, forced to <see cref="ConclusionStatus.Unknown"/> with a
/// warning (Phase 6-3 §23).
/// </summary>
public static class EvidenceValidator
{
    public static bool NodeExists(EvidenceContext context, string nodeId) =>
        context.Nodes.Any(n => n.NodeId == nodeId);

    public static bool EdgeExists(EvidenceContext context, EvidenceReference reference) =>
        reference.EdgeSourceId is not null && reference.EdgeKind is not null &&
        context.Edges.Any(e => e.SourceId == reference.EdgeSourceId && e.TargetId == reference.EdgeTargetId && e.Kind == reference.EdgeKind);

    /// <summary>True when a reference names something (node or edge) actually present in the context.</summary>
    public static bool Exists(EvidenceContext context, EvidenceReference reference) => reference switch
    {
        { NodeId: not null } => NodeExists(context, reference.NodeId),
        { EdgeSourceId: not null, EdgeKind: not null } => EdgeExists(context, reference),
        _ => false,
    };

    /// <summary>True when the edge a reference names is, in the actual graph, unresolved (<see cref="ResolutionStatus.Unresolved"/>) — i.e. citing it can never support a Confirmed relationship claim.</summary>
    public static bool ReferencesUnresolvedEdge(EvidenceContext context, EvidenceReference reference) =>
        reference.EdgeSourceId is not null && reference.EdgeKind is not null &&
        context.Edges.Any(e => e.SourceId == reference.EdgeSourceId && e.Kind == reference.EdgeKind &&
                                e.ResolutionStatus == ResolutionStatus.Unresolved);

    public static Conclusion Validate(CandidateConclusion candidate, EvidenceContext context)
    {
        var validEvidence = new List<EvidenceReference>();
        var invalidCount = 0;

        foreach (var reference in candidate.Evidence)
        {
            if (Exists(context, reference))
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
                candidate.Statement,
                ConclusionStatus.Unknown,
                Confidence.Unknown,
                validEvidence,
                candidate.Reasoning,
                ValidationStatus.Rejected,
                [$"{invalidCount} cited evidence reference(s) do not exist in the supplied context; " +
                 "the AI conclusion could not be validated and was downgraded to Unknown."]);
        }

        if (validEvidence.Count == 0)
        {
            return new Conclusion(
                candidate.Statement,
                ConclusionStatus.Unknown,
                Confidence.Unknown,
                [],
                candidate.Reasoning,
                ValidationStatus.Rejected,
                ["No supporting evidence was cited; the AI conclusion could not be validated."]);
        }

        if (candidate.Status == ConclusionStatus.Confirmed && validEvidence.Any(r => ReferencesUnresolvedEdge(context, r)))
        {
            return new Conclusion(
                candidate.Statement,
                ConclusionStatus.Unknown,
                Confidence.Unknown,
                validEvidence,
                candidate.Reasoning,
                ValidationStatus.Downgraded,
                ["The cited relationship is unresolved in the Knowledge Graph and cannot be treated as Confirmed."]);
        }

        return new Conclusion(
            candidate.Statement,
            candidate.Status,
            candidate.Confidence,
            validEvidence,
            candidate.Reasoning,
            ValidationStatus.Validated,
            []);
    }
}
