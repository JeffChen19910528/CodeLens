using Pia.AI.Reasoning;

namespace Pia.AI.Documentation.BusinessAnalysis;

/// <summary>
/// A candidate semantic business rule (Phase 7-4C) — the central principle is PROGRAM CONDITION !=
/// BUSINESS RULE: a <see cref="Conditions"/>/<see cref="Actions"/> pair being real, Confirmed
/// implementation evidence never by itself promotes <see cref="Conclusion.Status"/> above
/// <see cref="ConclusionStatus.Inferred"/> (see <see cref="BusinessRuleDocumentGenerator"/> — this
/// codebase has no path that would let a code structure alone reach
/// <see cref="ConclusionStatus.Confirmed"/> business semantics). Wraps an existing
/// <see cref="Conclusion"/> (the rule's own semantic-interpretation Statement/Status/Confidence/
/// Evidence/Reasoning/ValidationStatus/Warnings) rather than duplicating those fields, exactly like
/// <see cref="UseCase"/> already does for its own layer — there is no separate <c>Statement</c> field
/// here beyond <see cref="Conclusion.Statement"/>. <see cref="Conditions"/>/<see cref="Actions"/> are
/// each independently validated <see cref="BusinessRuleCondition"/>/<see cref="BusinessRuleAction"/>
/// wrappers: a condition or action can be <see cref="ConclusionStatus.Confirmed"/> (the underlying
/// fact is real) while the rule itself stays <see cref="ConclusionStatus.Inferred"/>/
/// <see cref="ConclusionStatus.Unknown"/>. <see cref="UseCaseId"/>/<see cref="BusinessProcessId"/>
/// always reference an existing <see cref="UseCase"/>/<see cref="BusinessProcess.BusinessProcess"/> —
/// this phase never creates a new one of either.
/// </summary>
public sealed record BusinessRule(
    string Id,
    IReadOnlyList<BusinessRuleCondition> Conditions,
    IReadOnlyList<BusinessRuleAction> Actions,
    string? UseCaseId,
    string? BusinessProcessId,
    Conclusion Conclusion);
