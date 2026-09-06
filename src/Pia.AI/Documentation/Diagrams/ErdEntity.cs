using Pia.AI.Reasoning;

namespace Pia.AI.Documentation.Diagrams;

/// <summary>
/// One database entity in an <see cref="ErdDocumentGenerator"/>-produced ERD (Phase 7-4D-2) — wraps
/// an existing <see cref="Conclusion"/> rather than duplicating Status/Confidence/Evidence/Reasoning/
/// ValidationStatus/Warnings. <see cref="Id"/>/<see cref="NodeId"/> always preserve the real,
/// schema-qualified database object identity (e.g. <c>"dbo.Orders"</c>, never collapsed to
/// <c>"Orders"</c>) — <see cref="Name"/> is the presentation label only ("SCHEMA PRESERVATION"). An
/// entity is created only for a real <c>Table</c>/<c>View</c> <see cref="Pia.Core.Models.KnowledgeNode"/>
/// — never for a <c>Column</c>/<c>StoredProcedure</c>/<c>Function</c>/<c>Trigger</c> node, which
/// <see cref="Pia.AI.SystemUnderstanding.StructuralSystemModel.DatabaseObjects"/> lumps in together
/// (the same fact Phase 7-4C already had to filter around — see
/// <see cref="ErdDocumentGenerator.ProjectErd"/>'s own doc comment).
/// </summary>
public sealed record ErdEntity(string Id, string NodeId, string Name, IReadOnlyList<ErdAttribute> Attributes, Conclusion Conclusion);
