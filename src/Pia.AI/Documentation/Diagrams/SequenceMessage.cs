using Pia.AI.Reasoning;

namespace Pia.AI.Documentation.Diagrams;

/// <summary>
/// One directed interaction between two <see cref="SequenceParticipant"/>s in a
/// <see cref="SequenceDiagram"/> (Phase 7-4D-1) — wraps an existing <see cref="Conclusion"/> rather
/// than duplicating Status/Confidence/Evidence/Reasoning/ValidationStatus/Warnings.
/// <see cref="FromParticipantId"/>/<see cref="ToParticipantId"/> always reference a
/// <see cref="SequenceParticipant.Id"/> already present in the same diagram — this type is never
/// constructed for a participant pair that doesn't exist. <see cref="Label"/> is always derived from
/// a real, already-captured fact (a callee method's own <see cref="Pia.Core.Models.KnowledgeNode.Label"/>
/// with <c>"()"</c> appended, or a real <see cref="Pia.Core.Models.SqlStatement"/>'s own operation
/// word) — never an invented semantic phrase like "Validate customer" or "Process payment". A message
/// representing a genuinely unresolved call (<c>ResolutionStatus.Unresolved</c>) still carries real
/// edge evidence (the unresolved <c>Calls</c> edge itself) with <see cref="Conclusion.Status"/>
/// <see cref="ConclusionStatus.Unknown"/> — the uncertainty is preserved, never silently dropped or
/// upgraded to a guessed target.
/// </summary>
public sealed record SequenceMessage(string FromParticipantId, string ToParticipantId, string Label, Conclusion Conclusion);
