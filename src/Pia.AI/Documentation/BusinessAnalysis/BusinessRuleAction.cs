using Pia.AI.Reasoning;

namespace Pia.AI.Documentation.BusinessAnalysis;

/// <summary>
/// One implementation-level action offered as evidence for a candidate <see cref="BusinessRule"/>
/// (Phase 7-4C). Wraps an existing <see cref="Conclusion"/> rather than duplicating Status/
/// Confidence/Evidence/Reasoning/ValidationStatus/Warnings, exactly like <see cref="BusinessRuleCondition"/>.
/// <see cref="Description"/> always prefers the existing method/execution-edge representation (e.g.
/// <c>"OrderSystem.OrderRepository.Insert(...) WRITES dbo.Orders"</c> for a real <c>Writes</c> edge)
/// over an invented friendlier phrase ("manager approval workflow") — the implementation
/// representation is preserved unless separate semantic evidence supports the nicer wording, which is
/// never fabricated here. A method name alone (e.g. <c>ApproveOrder()</c>/<c>CheckPermission()</c>)
/// is never treated as semantic truth: it may appear verbatim in <see cref="Description"/> as the
/// real call target, but that alone never upgrades the owning <see cref="BusinessRule"/>'s status.
/// </summary>
public sealed record BusinessRuleAction(string Description, Conclusion Conclusion);
