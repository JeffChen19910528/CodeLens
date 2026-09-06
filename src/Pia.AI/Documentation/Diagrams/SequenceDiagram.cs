using Pia.AI.Reasoning;

namespace Pia.AI.Documentation.Diagrams;

/// <summary>
/// One evidence-backed sequence diagram, projected from exactly one already-existing
/// <see cref="Pia.AI.Context.EvidenceContextPath"/> belonging to one existing
/// <see cref="Pia.AI.BusinessProcess.BusinessProcess"/> (Phase 7-4D-1) — <c>ExecutionPath →
/// SequenceDiagram</c>, never a newly discovered execution structure and never a second graph
/// traversal. <see cref="Id"/> uses the deterministic <c>"sequence:&lt;processId&gt;:&lt;pathIndex&gt;"</c>
/// convention (the path's own position within <c>BusinessProcess.ExecutionPaths</c>, which is itself
/// already deterministic) — never a random id. <see cref="UseCaseId"/>/<see cref="BusinessProcessId"/>
/// always reference an existing <see cref="Pia.AI.Documentation.BusinessAnalysis.UseCase"/>/
/// <see cref="Pia.AI.BusinessProcess.BusinessProcess"/> — this phase never creates a new one of
/// either. <see cref="Participants"/>/<see cref="Messages"/> both preserve the source path's own
/// order (first-appearance order for participants, strict path order for messages) — neither is ever
/// re-sorted by name, kind, or any other derived criterion.
/// </summary>
public sealed record SequenceDiagram(
    string Id,
    string Name,
    IReadOnlyList<SequenceParticipant> Participants,
    IReadOnlyList<SequenceMessage> Messages,
    string? UseCaseId,
    string? BusinessProcessId,
    IReadOnlyList<EvidenceReference> Evidence,
    IReadOnlyList<string> Warnings,
    bool IsTruncated);
