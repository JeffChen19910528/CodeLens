using Pia.AI.BusinessProcess;
using Pia.AI.Interpretation;
using Pia.AI.Reasoning;
using Pia.Core.Models;

namespace Pia.AI.SystemUnderstanding;

/// <summary>
/// The final Phase 6-6-5 unified result — this is the type Phase 6-6-1's own doc comment foretold
/// ("Phase 6-6-3's AI interpretation layer... will attach its own separate result type on top of
/// this one rather than have this type grow speculative empty fields today"): rather than
/// introducing a third overlapping container (a "SystemUnderstandingResult" or
/// "UnifiedSystemUnderstanding" next to this type), <see cref="Interpretation"/> and
/// <see cref="BusinessProcesses"/> are attached here, directly on the type `pia structure` already
/// produced a structural-only instance of. This is pure composition (Phase 6-6-5 §2, §6): no new AI
/// reasoning, no second <see cref="EvidenceValidator"/>, no second <see cref="Analysis.Knowledge.KnowledgeGraph"/> —
/// <see cref="Unify"/> only combines already-validated <see cref="StructuralSystemModel"/>/
/// <see cref="Interpretation"/>/<see cref="BusinessProcesses"/> results.
/// </summary>
public sealed record SystemUnderstanding(
    ProjectOverview? Project,
    StructuralSystemModel Structure,
    SystemInterpretation Interpretation,
    BusinessProcessResult BusinessProcesses,
    IReadOnlyList<Conclusion> Confirmed,
    IReadOnlyList<Conclusion> Inferred,
    IReadOnlyList<Conclusion> Unknown,
    IReadOnlyList<EvidenceReference> Evidence,
    IReadOnlyList<string> Warnings,
    ValidationStatus ValidationStatus,
    bool IsTruncated,
    string? TruncationReason)
{
    /// <summary>
    /// Structural-only construction (Phase 6-6-2, used by the deliberately AI-free `pia structure`
    /// command) — makes no <see cref="IAIProvider"/> call. <see cref="Interpretation"/> and
    /// <see cref="BusinessProcesses"/> are honest, empty-but-present placeholders (never null) with
    /// <see cref="ValidationStatus.Validated"/> — "not requested" is not the same claim as "AI
    /// returned something invalid", so this deliberately never reuses
    /// <c>SystemInterpretation.Unavailable</c>/<c>BusinessProcessResult.Unavailable</c> (which mean
    /// the latter).
    /// </summary>
    public static SystemUnderstanding FromKnowledgeGraph(
        KnowledgeGraph graph, ProjectOverview? project = null, StructuralDiscoveryOptions? options = null)
    {
        var structure = StructuralDiscovery.Build(graph, options);

        var interpretation = new SystemInterpretation(
            project?.ProjectRoot, null, [], [], [], [], [], [],
            [], ["Structural-only mode (`pia structure`): AI system interpretation was not requested."],
            ValidationStatus.Validated, false, null);

        var businessProcesses = new BusinessProcessResult(
            project?.ProjectRoot, [],
            ["Structural-only mode (`pia structure`): business process interpretation was not requested."],
            ValidationStatus.Validated, false, null);

        return Unify(project, structure, interpretation, businessProcesses);
    }

    /// <summary>
    /// The Phase 6-6-5 composition step used by <see cref="SystemUnderstandingService"/> (and by
    /// <see cref="FromKnowledgeGraph"/> for the structural-only case). Deterministic and read-only:
    /// it performs no AI call, no evidence (re-)validation, and no Knowledge Graph access of its
    /// own — every conclusion/evidence reference here was already validated by
    /// <see cref="SystemInterpretationService"/>/<see cref="BusinessProcessInterpretationService"/>.
    /// <see cref="Confirmed"/>/<see cref="Inferred"/>/<see cref="Unknown"/> are always a partition of
    /// <see cref="Interpretation"/>'s own partition plus every process/step
    /// <see cref="Conclusion"/> from <see cref="BusinessProcesses"/> — there is no independent list
    /// that could disagree with those (Phase 6-6-5 §12).
    /// </summary>
    public static SystemUnderstanding Unify(
        ProjectOverview? project, StructuralSystemModel structure, SystemInterpretation interpretation, BusinessProcessResult businessProcesses)
    {
        var businessProcessConclusions = businessProcesses.Processes
            .SelectMany(p => new[] { p.Conclusion }.Concat(p.Steps.Select(s => s.Conclusion)))
            .ToList();

        var confirmed = interpretation.Confirmed
            .Concat(businessProcessConclusions.Where(c => c.Status == ConclusionStatus.Confirmed))
            .ToList();
        var inferred = interpretation.Inferred
            .Concat(businessProcessConclusions.Where(c => c.Status == ConclusionStatus.Inferred))
            .ToList();
        var unknown = interpretation.Unknown
            .Concat(businessProcessConclusions.Where(c => c.Status == ConclusionStatus.Unknown))
            .ToList();

        // Structure/Interpretation/BusinessProcesses are each already deterministically ordered by
        // their own producing phase — simple concatenation preserves that determinism without
        // needing a fourth, independent sort here.
        var evidence = structure.Evidence
            .Concat(interpretation.Evidence)
            .Concat(businessProcessConclusions.SelectMany(c => c.Evidence))
            .Distinct()
            .ToList();

        var warnings = new List<string>();
        warnings.AddRange(structure.Warnings);
        warnings.AddRange(interpretation.Warnings);
        warnings.AddRange(businessProcesses.Warnings);

        // Phase 6-6-5 §27/§59/§75: "unavailable" must be a visible signal, not just quietly-empty
        // content — a caller reading only Warnings must still be able to tell AI interpretation
        // produced nothing, whether because no provider was configured or evidence was insufficient.
        if (interpretation.Purpose is null && interpretation.FunctionalAreas.Count == 0 &&
            interpretation.BusinessConcepts.Count == 0 && interpretation.ArchitecturalObservations.Count == 0)
        {
            warnings.Add(
                "System interpretation produced no validated purpose, functional areas, business concepts, " +
                "or architectural observations — this may mean no AI provider was configured, or the available evidence was insufficient.");
        }

        if (businessProcesses.Processes.Count == 0)
        {
            warnings.Add(
                "Business process interpretation produced no validated processes — this may mean no AI " +
                "provider was configured, or no candidate execution path supported a business-level interpretation.");
        }

        var distinctWarnings = warnings.Distinct(StringComparer.Ordinal).ToList();

        var validationStatus = AggregateValidationStatus(interpretation.ValidationStatus, businessProcesses.ValidationStatus);

        var isTruncated = structure.IsTruncated || interpretation.IsTruncated || businessProcesses.IsTruncated;
        var truncationReasons = new[] { structure.TruncationReason, interpretation.TruncationReason, businessProcesses.TruncationReason }
            .Where(reason => !string.IsNullOrWhiteSpace(reason))
            .ToList();

        return new SystemUnderstanding(
            project, structure, interpretation, businessProcesses,
            confirmed, inferred, unknown, evidence, distinctWarnings, validationStatus,
            isTruncated, truncationReasons.Count > 0 ? string.Join(" ", truncationReasons) : null);
    }

    /// <summary>Validated only if every present layer validated cleanly; rejected only if none did — mirrors the aggregation rule <see cref="Reasoning.AIReasoningEngine"/>/<see cref="Interpretation.SystemInterpretationService"/> already use for their own conclusion lists.</summary>
    private static ValidationStatus AggregateValidationStatus(ValidationStatus interpretationStatus, ValidationStatus businessProcessStatus)
    {
        if (interpretationStatus == ValidationStatus.Validated && businessProcessStatus == ValidationStatus.Validated)
        {
            return ValidationStatus.Validated;
        }

        if (interpretationStatus == ValidationStatus.Rejected && businessProcessStatus == ValidationStatus.Rejected)
        {
            return ValidationStatus.Rejected;
        }

        return ValidationStatus.Downgraded;
    }
}
