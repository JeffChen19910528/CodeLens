using Pia.AI.Reasoning;

namespace Pia.AI.Documentation.BusinessAnalysis;

/// <summary>
/// A documentation-level interpretation of an existing <see cref="BusinessProcess.BusinessProcess"/>
/// (Phase 7-4B) — <c>BusinessProcess → UseCase</c>, never a newly discovered execution structure.
/// Wraps an existing <see cref="Conclusion"/> rather than duplicating Status/Confidence/Evidence/
/// Reasoning/ValidationStatus/Warnings. <see cref="EntryPoint"/> and <see cref="BusinessProcessId"/>
/// both come straight from the source <see cref="BusinessProcess.BusinessProcess.Id"/> — never
/// rediscovered or guessed. <see cref="UseCaseDocumentGenerator"/> always caps
/// <see cref="Conclusion.Status"/> at <see cref="ConclusionStatus.Inferred"/> even when the
/// underlying <see cref="BusinessProcess.BusinessProcess.Conclusion"/> is
/// <see cref="ConclusionStatus.Confirmed"/> (Phase 7-4B "STATUS PROPAGATION": a method/process being
/// Confirmed structural fact never by itself makes the *use-case semantics* Confirmed) — an
/// already-<see cref="ConclusionStatus.Unknown"/> process still yields an Unknown use case.
/// </summary>
public sealed record UseCase(string Id, string Name, string EntryPoint, string BusinessProcessId, Conclusion Conclusion);
