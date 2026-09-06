using Pia.AI.Reasoning;
using Pia.Core.Models;

namespace Pia.AI.Documentation.Diagrams;

/// <summary>
/// One participant lane in a <see cref="SequenceDiagram"/> (Phase 7-4D-1) — wraps an existing
/// <see cref="Conclusion"/> rather than duplicating Status/Confidence/Evidence/Reasoning/
/// ValidationStatus/Warnings, exactly like every other semantic wrapper in this codebase.
/// <see cref="NodeId"/>/<see cref="Kind"/> are both nullable: a participant almost always corresponds
/// to a real, already-captured <see cref="KnowledgeNode"/> (a type, table, or — when no declaring
/// type is known — a method itself), but the one legitimate exception is the single "Unknown"
/// participant <see cref="SequenceDiagramDocumentGenerator"/> creates for a real but unresolved call
/// target (<c>ResolutionStatus.Unresolved</c>, <c>TargetId == null</c>) — there is no real node to
/// point <see cref="NodeId"/>/<see cref="Kind"/> at in that one case, and leaving them null is more
/// honest than fabricating either. <see cref="Id"/> is the participant identity messages reference
/// (a declaring type id, a database object id, a bare method id when no owner is known, or the
/// literal <c>"unknown"</c>) — never a random value.
/// </summary>
public sealed record SequenceParticipant(string Id, string Label, string? NodeId, KnowledgeNodeKind? Kind, Conclusion Conclusion);
