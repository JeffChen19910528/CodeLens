using Pia.AI.Context;
using Pia.AI.Reasoning;

namespace Pia.AI.BusinessProcess;

/// <summary>
/// An AI-interpreted business process, evidence-anchored to one or more real
/// <see cref="EvidenceContextPath"/>s (Phase 6-6-4A §6, §10) — never a renaming of
/// <see cref="EvidenceContextPath"/> itself. <see cref="Id"/> is deterministically derived from
/// the process's entry-point node id (<c>"process:&lt;entryNodeId&gt;"</c>) rather than a random
/// UUID, so the same execution entry point always yields the same process identity across runs
/// (Phase 6-6-4B §43, §44, §45 — "same entry point" is the whole deduplication rule this phase
/// uses; no semantic clustering is attempted). <see cref="Steps"/> is always ordered by the
/// authoritative execution path, never by an AI-provided order. <see cref="Conclusion"/> is the
/// validated, process-level claim (name/description as its Statement) — a process may still carry
/// valid <see cref="Steps"/> even when its own top-level <see cref="Conclusion"/> was downgraded to
/// Unknown for weak/missing top-level evidence (Phase 6-6-4B §29, "partial validation").
/// </summary>
public sealed record BusinessProcess(
    string Id,
    string Name,
    IReadOnlyList<BusinessProcessStep> Steps,
    IReadOnlyList<EvidenceContextPath> ExecutionPaths,
    Conclusion Conclusion,
    IReadOnlyList<string> Warnings);
