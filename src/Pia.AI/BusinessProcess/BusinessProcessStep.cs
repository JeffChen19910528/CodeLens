using Pia.AI.Reasoning;

namespace Pia.AI.BusinessProcess;

/// <summary>
/// One semantic step of a <see cref="BusinessProcess"/> (Phase 6-6-4A §7). <see cref="Order"/> is
/// always assigned by <see cref="BusinessProcessInterpretationService"/> from the authoritative
/// <see cref="Context.EvidenceContextPath"/> node order — never trusted from the AI's own numeric
/// "order" field (Phase 6-6-4B §41). <see cref="ExecutionNodeIds"/> is the subset of the step's
/// validated node evidence that is also part of that execution path, in path order — a second,
/// stronger guarantee than generic evidence validation that a step's claimed nodes are real
/// execution-path members, not just any node that happens to exist in the graph. Everything else —
/// Name/Description(Statement)/Status/Confidence/Evidence/Reasoning/ValidationStatus/Warnings — is
/// the wrapped, already-validated <see cref="Reasoning.Conclusion"/>, not duplicated here.
/// </summary>
public sealed record BusinessProcessStep(int Order, string Name, IReadOnlyList<string> ExecutionNodeIds, Conclusion Conclusion);
