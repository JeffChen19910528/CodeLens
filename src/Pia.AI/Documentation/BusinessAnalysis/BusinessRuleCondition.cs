using Pia.AI.Reasoning;

namespace Pia.AI.Documentation.BusinessAnalysis;

/// <summary>
/// One implementation-level condition offered as evidence for a candidate <see cref="BusinessRule"/>
/// (Phase 7-4C) — PROGRAM CONDITION != BUSINESS RULE. Wraps an existing <see cref="Conclusion"/>
/// rather than duplicating Status/Confidence/Evidence/Reasoning/ValidationStatus/Warnings, exactly
/// like every other semantic wrapper in this codebase (<see cref="Interpretation.SystemPurpose"/>,
/// <see cref="BusinessProcess.BusinessProcessStep"/>, <see cref="UseCase"/>).
/// <see cref="Expression"/> is always the observable implementation-level fact the underlying
/// evidence actually supports (e.g. <c>"dbo.Orders.CustomerId REFERENCES dbo.Customers.CustomerId"</c>
/// for a real <c>ForeignKey</c> edge) — never rewritten into a nicer business phrase ("high-value
/// order") unless separate semantic evidence supports that transformation, which this codebase's
/// current Knowledge Graph vocabulary never provides (there is no if-statement/branch-condition node
/// kind at all — see <see cref="BusinessRuleDocumentGenerator"/>'s own doc comment). A condition's
/// own <see cref="Conclusion.Status"/> can be <see cref="ConclusionStatus.Confirmed"/> (the
/// implementation fact is real) even when the <see cref="BusinessRule"/> that references it stays
/// <see cref="ConclusionStatus.Inferred"/>/<see cref="ConclusionStatus.Unknown"/> — "the condition
/// exists" and "this condition constitutes an officially defined business rule" are different claims.
/// </summary>
public sealed record BusinessRuleCondition(string Expression, Conclusion Conclusion);
