using Pia.AI.Reasoning;

namespace Pia.AI.Documentation.Diagrams;

/// <summary>
/// One foreign-key relationship between two <see cref="ErdEntity"/> instances (Phase 7-4D-2) — wraps
/// an existing <see cref="Conclusion"/> rather than duplicating Status/Confidence/Evidence/Reasoning/
/// ValidationStatus/Warnings. <see cref="SourceEntityId"/>/<see cref="TargetEntityId"/> are the real
/// owning-table ids the source/target FK columns resolve to (never guessed) — either is <c>null</c>
/// when the corresponding table cannot be resolved from the current structural model ("ORPHAN
/// RELATIONSHIPS"), in which case <see cref="Conclusion.Status"/> is <see cref="ConclusionStatus.Unknown"/>
/// while the column-level FK evidence itself is still preserved. <see cref="SourceColumnIds"/>/
/// <see cref="TargetColumnIds"/> may each contain more than one column id — every real
/// <c>ForeignKey</c> edge between the same resolved table pair is grouped into one logical
/// relationship (Phase 7-4D-2 "COMPOSITE FOREIGN KEYS"); this is a deterministic consolidation by
/// table pair, the only grouping key the current evidence actually supports (a
/// <see cref="Pia.Core.Models.DatabaseRelationship"/> carries no separate constraint-name field), and
/// is disclosed as an assumption in the generated document whenever more than one column pair is
/// grouped. <see cref="Cardinality"/> is always <c>null</c> — no cardinality evidence (a unique
/// constraint model, an explicit one/many marker) exists anywhere in this codebase's Knowledge Graph,
/// so a real <c>ForeignKey</c> edge existing never implies <c>||--o{{</c> or any other cardinality
/// (Phase 7-4D-2 "FOREIGN KEY DOES NOT IMPLY CARDINALITY" — a hard requirement).
/// </summary>
public sealed record ErdRelationship(
    string Id,
    string? SourceEntityId,
    string? TargetEntityId,
    IReadOnlyList<string> SourceColumnIds,
    IReadOnlyList<string> TargetColumnIds,
    string RelationshipType,
    string? Cardinality,
    Conclusion Conclusion);
