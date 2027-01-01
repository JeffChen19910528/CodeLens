using System.Runtime.CompilerServices;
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
    private static readonly ConditionalWeakTable<EvidenceContext, ContextIndex> Indexes = [];

    public static bool NodeExists(EvidenceContext context, string nodeId) =>
        IndexOf(context).NodeIds.Contains(nodeId);

    public static bool EdgeExists(EvidenceContext context, EvidenceReference reference) =>
        reference.EdgeSourceId is not null && reference.EdgeKind is not null &&
        IndexOf(context).Edges.Contains((reference.EdgeSourceId, reference.EdgeTargetId, reference.EdgeKind.Value));

    public static bool Exists(EvidenceContext context, EvidenceReference reference) => reference switch
    {
        { NodeId: not null } => NodeExists(context, reference.NodeId),
        { EdgeSourceId: not null, EdgeKind: not null } => EdgeExists(context, reference),
        _ => false,
    };

    /// <summary>True when the edge a reference names is, in the actual graph, unresolved (<see cref="ResolutionStatus.Unresolved"/>) — i.e. citing it can never support a Confirmed relationship claim.</summary>
    public static bool ReferencesUnresolvedEdge(EvidenceContext context, EvidenceReference reference) =>
        reference.EdgeSourceId is not null && reference.EdgeKind is not null &&
        IndexOf(context).UnresolvedEdges.Contains((reference.EdgeSourceId, reference.EdgeKind.Value));

    private static ContextIndex IndexOf(EvidenceContext context) => Indexes.GetValue(context, static c => new ContextIndex(
        c.Nodes.Select(n => n.NodeId).ToHashSet(),
        c.Edges.Select(e => (e.SourceId, e.TargetId, e.Kind)).ToHashSet(),
        c.Edges.Where(e => e.ResolutionStatus == ResolutionStatus.Unresolved).Select(e => (e.SourceId, e.Kind)).ToHashSet()));

    private sealed record ContextIndex(
        HashSet<string> NodeIds,
        HashSet<(string SourceId, string? TargetId, KnowledgeEdgeKind Kind)> Edges,
        HashSet<(string SourceId, KnowledgeEdgeKind Kind)> UnresolvedEdges);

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
