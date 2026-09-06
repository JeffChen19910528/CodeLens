using Pia.AI.Reasoning;

namespace Pia.AI.Documentation.Diagrams;

/// <summary>
/// One column of an <see cref="ErdEntity"/> (Phase 7-4D-2) — wraps an existing
/// <see cref="Conclusion"/> rather than duplicating Status/Confidence/Evidence/Reasoning/
/// ValidationStatus/Warnings. <see cref="DataType"/> and <see cref="IsPrimaryKey"/> are always
/// <c>null</c> today: the Knowledge Graph's <c>Column</c> node carries only an id/label (no data
/// type), and <c>KnowledgeGraphBuilder</c> never carries a <c>DatabaseObject.PrimaryKeyColumns</c>
/// fact forward into any node or edge at all — there is no accessible evidence path to either fact
/// from <see cref="Pia.AI.SystemUnderstanding.StructuralSystemModel"/>, so this phase never fabricates
/// one (Phase 7-4D-2 "COLUMN DEFINITION"/"PRIMARY KEY" — "if the existing model does not contain the
/// property, do not create a fake value"). <see cref="IsForeignKey"/> is the one column-level fact
/// that genuinely is derivable: <c>true</c> exactly when this column is the source (child) side of a
/// real <see cref="Pia.Core.Models.KnowledgeEdgeKind.ForeignKey"/> edge.
/// </summary>
public sealed record ErdAttribute(string Id, string NodeId, string Name, string? DataType, bool? IsPrimaryKey, bool? IsForeignKey, Conclusion Conclusion);
