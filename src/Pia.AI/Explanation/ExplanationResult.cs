using Pia.AI.Context;
using Pia.AI.Reasoning;
using Pia.Core.Models;

namespace Pia.AI.Explanation;

/// <summary>
/// The output of <see cref="SoftwareExplanationService"/> (Phase 6-4 §13) — reuses
/// <see cref="Conclusion"/>/<see cref="EvidenceReference"/>/<see cref="Pia.Core.Models.Confidence"/>/
/// <see cref="Pia.AI.Reasoning.ValidationStatus"/> from Phase 6-3 rather than duplicating them.
/// <see cref="Confirmed"/>/<see cref="Inferred"/>/<see cref="Unknown"/> are simply
/// <c>Conclusions</c> partitioned by <see cref="Conclusion.Status"/> — nothing is reclassified
/// here, that judgment already happened in <see cref="EvidenceValidator"/>.
/// A <see cref="ResolutionStatus"/> of anything other than <see cref="TargetResolutionKind.Resolved"/>
/// means every reasoning-related field is empty and <see cref="Summary"/> explains why — this
/// type represents both the success and the "could not resolve a target" outcomes, so a caller
/// never needs a separate result wrapper to branch on.
/// </summary>
public sealed record ExplanationResult(
    string Target,
    TargetResolutionKind ResolutionStatus,
    string? TargetNodeId,
    KnowledgeNodeKind? TargetKind,
    string Summary,
    IReadOnlyList<Conclusion> Confirmed,
    IReadOnlyList<Conclusion> Inferred,
    IReadOnlyList<Conclusion> Unknown,
    IReadOnlyList<EvidenceContextPath> ExecutionPaths,
    IReadOnlyList<DatabaseAccessEntry> DatabaseAccess,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<EvidenceReference> Evidence,
    IReadOnlyList<KnowledgeNode> Candidates,
    IReadOnlyList<string> Warnings,
    ValidationStatus ValidationStatus)
{
    public static ExplanationResult NotFound(string target) => new(
        target, TargetResolutionKind.NotFound, null, null,
        $"No Knowledge Graph node matches target '{target}'.",
        [], [], [], [], [], [], [], [], [], ValidationStatus.Rejected);

    public static ExplanationResult Ambiguous(string target, IReadOnlyList<KnowledgeNode> candidates) => new(
        target, TargetResolutionKind.Ambiguous, null, null,
        $"Target '{target}' is ambiguous — {candidates.Count} nodes match. " +
        "Provide the exact Knowledge Graph node id shown in the candidates list.",
        [], [], [], [], [], [], [], candidates, [], ValidationStatus.Rejected);

    public static ExplanationResult FromReasoning(
        string target, KnowledgeNode node, EvidenceContext context, ReasoningResult reasoning)
    {
        var confirmed = reasoning.Conclusions.Where(c => c.Status == ConclusionStatus.Confirmed).ToList();
        var inferred = reasoning.Conclusions.Where(c => c.Status == ConclusionStatus.Inferred).ToList();
        var unknown = reasoning.Conclusions.Where(c => c.Status == ConclusionStatus.Unknown).ToList();

        // Database access: any Reads/Writes edge reachable in this node's context, regardless of
        // which specific SQL statement it originates from — these are already-validated Phase 5
        // facts, never recomputed here.
        var access = context.Edges
            .Where(e => e.Kind is KnowledgeEdgeKind.Reads or KnowledgeEdgeKind.Writes && e.TargetId is not null)
            .Select(e => new DatabaseAccessEntry(e.TargetId!, e.Kind == KnowledgeEdgeKind.Writes ? TableAccessKind.Write : TableAccessKind.Read))
            .Distinct()
            .ToList();

        var dependencies = context.Edges
            .Where(e => e.SourceId == node.Id && e.Kind is KnowledgeEdgeKind.DependsOn or KnowledgeEdgeKind.Implements or KnowledgeEdgeKind.Inherits && e.TargetId is not null)
            .Select(e => e.TargetId!)
            .Distinct()
            .ToList();

        var summary = reasoning.ValidationStatus == ValidationStatus.Validated
            ? reasoning.Answer
            : BuildFallbackSummary(reasoning, confirmed);

        return new ExplanationResult(
            target,
            TargetResolutionKind.Resolved,
            node.Id,
            node.Kind,
            summary,
            confirmed,
            inferred,
            unknown,
            context.Paths,
            access,
            dependencies,
            reasoning.Evidence,
            [],
            reasoning.Warnings,
            reasoning.ValidationStatus);
    }

    private static string BuildFallbackSummary(ReasoningResult reasoning, IReadOnlyList<Conclusion> confirmed)
    {
        // The AI's free-text answer was not fully validated (some conclusion was downgraded or
        // rejected) — rather than presenting it as authoritative, fall back to a mechanically
        // composed summary built only from what actually validated (Phase 6-4 §14).
        if (confirmed.Count == 0)
        {
            return "The AI-provided summary could not be fully validated against the available evidence, " +
                   "and no conclusion could be confirmed. See Warnings for details.";
        }

        var statements = string.Join(" ", confirmed.Select(c => c.Statement));
        return $"The AI-provided summary could not be fully validated against the available evidence. " +
               $"Confirmed findings: {statements}";
    }
}
