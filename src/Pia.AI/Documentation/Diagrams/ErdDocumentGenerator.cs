using Pia.AI.BusinessProcess;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;

namespace Pia.AI.Documentation.Diagrams;

/// <summary>
/// Phase 7-4D-2's generator: a pure, no-AI, deterministic projection of already-existing database
/// evidence (<see cref="StructuralSystemModel.DatabaseObjects"/>/<see cref="StructuralSystemModel.ForeignKeys"/>/
/// <see cref="StructuralSystemModel.DatabaseAccess"/>) into an Entity Relationship Diagram — an
/// eighth, independent <see cref="IDocumentGenerator"/> alongside <see cref="GenericDocumentGenerator"/>/
/// <see cref="SoftwareArchitecture.SoftwareArchitectureDocumentGenerator"/>/
/// <see cref="SoftwareDesign.SoftwareDesignDocumentGenerator"/>/
/// <see cref="BusinessFlow.BusinessFlowDocumentGenerator"/>/
/// <see cref="BusinessAnalysis.UseCaseDocumentGenerator"/>/
/// <see cref="BusinessAnalysis.BusinessRuleDocumentGenerator"/>/<see cref="SequenceDiagramDocumentGenerator"/>,
/// sharing only <see cref="DocumentEvidenceHelpers"/>.
///
/// THE CRITICAL DATABASE OBJECT FILTER (Phase 7-4C's own regression risk, guarded against here too):
/// <see cref="StructuralSystemModel.DatabaseObjects"/> lumps every database node kind together
/// (tables, views, stored procedures, functions, triggers, AND columns). This generator never treats
/// that whole list as "entities" — only <see cref="KnowledgeNodeKind.Table"/>/<see cref="KnowledgeNodeKind.View"/>
/// nodes ever become an <see cref="ErdEntity"/>; a <see cref="KnowledgeNodeKind.Column"/> node is
/// resolved back to its owning table via <see cref="DocumentEvidenceHelpers.OwningTableId"/> (the
/// exact same shared helper Phase 7-4C introduced for the same reason) and becomes an
/// <see cref="ErdAttribute"/> under that entity — never its own entity.
///
/// TWO HONEST EVIDENCE CEILINGS (verified by inspecting the pipeline before writing any code, not
/// assumed): (1) a <c>Column</c> <see cref="KnowledgeNode"/> carries only an id/label — no data type
/// ever reaches the Knowledge Graph, so <see cref="ErdAttribute.DataType"/> is always <c>null</c>; (2)
/// <c>KnowledgeGraphBuilder.AddDatabaseSchema</c> never reads <see cref="DatabaseObject.PrimaryKeyColumns"/>
/// at all when building nodes/edges, so there is no accessible primary-key evidence anywhere in
/// <see cref="StructuralSystemModel"/> — <see cref="ErdAttribute.IsPrimaryKey"/> is therefore always
/// <c>null</c>, never inferred from a column's name (Phase 7-4D-2 "PRIMARY KEY" — "CustomerId does NOT
/// automatically mean PK"). Both are structural absences in the *existing* pipeline, not something
/// this documentation-only phase may fix (that would mean touching
/// <c>Pia.Analysis.Knowledge.KnowledgeGraphBuilder</c>, forbidden here) — "Unknown"/<c>null</c> is the
/// correct, successful result for both, exactly like <see cref="ErdRelationship.Cardinality"/> being
/// always <c>null</c> (no cardinality evidence exists anywhere either).
///
/// COMPOSITE FOREIGN KEYS: every real <c>ForeignKey</c> edge between the same resolved
/// (sourceTable, targetTable) pair is grouped into one <see cref="ErdRelationship"/> — see
/// <see cref="ErdRelationship"/>'s own doc comment for why table-pair is the only grouping key the
/// current evidence supports, and why this is disclosed as an assumption whenever more than one
/// column pair is grouped.
/// </summary>
public sealed class ErdDocumentGenerator : IDocumentGenerator
{
    private const string EvidenceTraceabilitySummary =
        "Every Confirmed/Inferred/Unknown claim in this document carries its own Evidence — one or more " +
        "references back to a specific Knowledge Graph node or edge that SystemUnderstanding already " +
        "validated, and every Mermaid diagram element is backed by the same evidence references named " +
        "in its artifact's evidence list.";

    private const string PrimaryKeyCeilingSummary =
        "No primary key evidence is available: the Knowledge Graph's Column nodes carry only an id and " +
        "label, and primary-key information is never carried forward from the SQL analyzer into any node " +
        "or edge. This is a structural absence in the existing pipeline, not a project-specific gap — no " +
        "column is ever marked as a primary key here, regardless of its name.";

    public Document Generate(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest request)
    {
        var maxClaims = Math.Max(1, request.MaximumClaims);
        var maxSections = Math.Max(1, request.MaximumSections);
        var maxArtifacts = Math.Max(0, request.MaximumArtifacts);
        var structure = understanding.Structure;
        var businessProcesses = understanding.BusinessProcesses;

        var (entities, relationships) = ProjectErd(structure);

        var built = new List<(DocumentSection Section, bool Truncated)>
        {
            (BuildOverviewSection(entities, relationships, understanding), false),
            BuildEntitiesSection(entities, maxClaims),
            BuildAttributesSection(entities, maxClaims),
            (BuildPrimaryKeysSection(entities), false),
            BuildForeignKeysSection(relationships, maxClaims),
            BuildRelationshipsSection(relationships, maxClaims, maxArtifacts, entities),
            BuildDatabaseAccessSummarySection(structure, maxClaims),
            BuildRelatedBusinessProcessesSection(entities, businessProcesses, maxClaims),
            BuildUnknownsLimitationsSection(entities, relationships, businessProcesses, understanding, request.IncludeUnknowns, maxClaims),
            (BuildEvidenceTraceabilitySection(), false),
        };

        var sectionsTruncated = built.Count > maxSections;
        var kept = built.Take(maxSections).ToList();
        var sections = kept.Select(k => k.Section).ToList();
        var claimsTruncated = kept.Any(k => k.Truncated);
        var isTruncated = sectionsTruncated || claimsTruncated;

        var reasons = new List<string>();
        if (sectionsTruncated)
        {
            reasons.Add($"sections truncated to {sections.Count} of {built.Count}");
        }

        if (claimsTruncated)
        {
            var truncatedTitles = string.Join(", ", kept.Where(k => k.Truncated).Select(k => k.Section.Title));
            reasons.Add($"claims/artifacts capped at {maxClaims}/{maxArtifacts} in: {truncatedTitles}");
        }

        var evidence = sections
            .SelectMany(s => s.Claims.SelectMany(c => c.Conclusion.Evidence)
                .Concat(s.Artifacts.SelectMany(a => a.Evidence.Select(e => e.Reference))))
            .Distinct()
            .ToList();

        return new Document(
            "document:erd", "Entity Relationship Diagram Document", DocumentType.EntityRelationshipDiagram,
            sections, evidence, [], ValidationStatus.Validated, isTruncated, reasons.Count > 0 ? string.Join("; ", reasons) : null);
    }

    /// <summary>The only entity/relationship derivation logic in this class. See the class doc comment for the two evidence ceilings (data type, primary key) and the composite-FK grouping rule.</summary>
    public static (List<ErdEntity> Entities, List<ErdRelationship> Relationships) ProjectErd(StructuralSystemModel structure)
    {
        var tableIds = structure.DatabaseObjects
            .Where(d => d.Kind is KnowledgeNodeKind.Table or KnowledgeNodeKind.View)
            .Select(d => d.Id)
            .ToHashSet(StringComparer.Ordinal);

        var columnsByTable = new Dictionary<string, List<KnowledgeNode>>(StringComparer.Ordinal);
        foreach (var column in structure.DatabaseObjects.Where(d => d.Kind == KnowledgeNodeKind.Column).OrderBy(c => c.Id, StringComparer.Ordinal))
        {
            var owner = DocumentEvidenceHelpers.OwningTableId(column.Id, tableIds);
            if (owner is null)
            {
                continue; // an orphan column whose owning table cannot be resolved — never fabricate one.
            }

            if (!columnsByTable.TryGetValue(owner, out var list))
            {
                list = [];
                columnsByTable[owner] = list;
            }

            list.Add(column);
        }

        var fkSourceColumnIds = structure.ForeignKeys.Select(fk => fk.SourceId).ToHashSet(StringComparer.Ordinal);

        var entities = structure.DatabaseObjects
            .Where(d => d.Kind is KnowledgeNodeKind.Table or KnowledgeNodeKind.View)
            .OrderBy(d => d.Id, StringComparer.Ordinal)
            .Select(table => BuildEntity(table, columnsByTable.GetValueOrDefault(table.Id, []), fkSourceColumnIds))
            .ToList();

        var relationships = BuildRelationships(structure.ForeignKeys, tableIds);

        return (entities, relationships);
    }

    private static ErdEntity BuildEntity(KnowledgeNode table, IReadOnlyList<KnowledgeNode> columns, IReadOnlySet<string> fkSourceColumnIds)
    {
        var attributes = columns.Select(column => BuildAttribute(column, fkSourceColumnIds)).ToList();
        var conclusion = new Conclusion(
            $"{table.Kind} '{table.Label}' exists in the analyzed database schema.", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForNode(table.Id)], null, ValidationStatus.Validated, []);

        return new ErdEntity(table.Id, table.Id, table.Label, attributes, conclusion);
    }

    private static ErdAttribute BuildAttribute(KnowledgeNode column, IReadOnlySet<string> fkSourceColumnIds)
    {
        var isForeignKey = fkSourceColumnIds.Contains(column.Id);
        var conclusion = new Conclusion(
            $"Column '{column.Label}' exists on this entity.", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForNode(column.Id)], null, ValidationStatus.Validated, []);

        return new ErdAttribute(column.Id, column.Id, column.Label, null, null, isForeignKey, conclusion);
    }

    private static List<ErdRelationship> BuildRelationships(IReadOnlyList<KnowledgeEdge> foreignKeys, IReadOnlySet<string> tableIds)
    {
        var withOwners = foreignKeys
            .Select(fk => (Edge: fk, Source: DocumentEvidenceHelpers.OwningTableId(fk.SourceId, tableIds), Target: DocumentEvidenceHelpers.OwningTableId(fk.TargetId, tableIds)))
            .ToList();

        var relationships = new List<ErdRelationship>();
        var index = 0;

        var resolvedGroups = withOwners
            .Where(x => x.Source is not null && x.Target is not null)
            .GroupBy(x => (x.Source, x.Target))
            .OrderBy(g => g.Key.Source, StringComparer.Ordinal).ThenBy(g => g.Key.Target, StringComparer.Ordinal);

        foreach (var group in resolvedGroups)
        {
            var edges = group.Select(x => x.Edge).OrderBy(e => e.SourceId, StringComparer.Ordinal).ThenBy(e => e.TargetId, StringComparer.Ordinal).ToList();
            relationships.Add(BuildRelationship($"erd-relationship:{index++}", group.Key.Source, group.Key.Target, edges));
        }

        var unresolved = withOwners
            .Where(x => x.Source is null || x.Target is null)
            .OrderBy(x => x.Edge.SourceId, StringComparer.Ordinal).ThenBy(x => x.Edge.TargetId, StringComparer.Ordinal);

        foreach (var x in unresolved)
        {
            relationships.Add(BuildRelationship($"erd-relationship:{index++}", x.Source, x.Target, [x.Edge]));
        }

        return relationships;
    }

    private static ErdRelationship BuildRelationship(string id, string? sourceEntityId, string? targetEntityId, IReadOnlyList<KnowledgeEdge> edges)
    {
        var sourceColumns = edges.Select(e => e.SourceId).ToList();
        var targetColumns = edges.Where(e => e.TargetId is not null).Select(e => e.TargetId!).ToList();
        var evidence = edges.Select(e => EvidenceReference.ForEdge(e.SourceId, e.TargetId, e.Kind)).ToList();
        var confidence = edges.Select(e => e.Confidence).Min();
        var status = sourceEntityId is not null && targetEntityId is not null ? ConclusionStatus.Confirmed : ConclusionStatus.Unknown;

        var statement = status == ConclusionStatus.Confirmed
            ? $"{sourceEntityId} references {targetEntityId} via foreign key ({string.Join(", ", sourceColumns)} -> {string.Join(", ", targetColumns)})."
            : $"A foreign key relationship exists but its {(sourceEntityId is null ? "source" : "target")} entity could not be resolved from the current structural model ({string.Join(", ", sourceColumns)} -> {string.Join(", ", edges.Select(e => e.TargetId ?? "(unresolved)"))}).";

        var conclusion = new Conclusion(statement, status, confidence, evidence, null, ValidationStatus.Validated, []);
        return new ErdRelationship(id, sourceEntityId, targetEntityId, sourceColumns, targetColumns, "ForeignKey", null, conclusion);
    }

    // 1. ERD Overview
    private static DocumentSection BuildOverviewSection(IReadOnlyList<ErdEntity> entities, IReadOnlyList<ErdRelationship> relationships, SystemUnderstanding.SystemUnderstanding understanding)
    {
        var attributeCount = entities.Sum(e => e.Attributes.Count);
        var pkCount = entities.SelectMany(e => e.Attributes).Count(a => a.IsPrimaryKey == true);
        var fkCount = entities.SelectMany(e => e.Attributes).Count(a => a.IsForeignKey == true);
        var unknownRelationshipCount = relationships.Count(r => r.Conclusion.Status == ConclusionStatus.Unknown);

        var summary =
            $"Entities: {entities.Count}, Attributes: {attributeCount}, Relationships: {relationships.Count}\n" +
            $"Primary keys identified: {pkCount}, Foreign keys identified: {fkCount}, Unknown relationships: {unknownRelationshipCount}\n" +
            $"Structural evidence coverage: {understanding.Structure.Summary.NodesWithEvidence}/{understanding.Structure.Summary.TotalNodes} nodes " +
            $"({understanding.Structure.Summary.EvidenceCoveragePercentage}%)." +
            (understanding.IsTruncated ? " Some underlying analysis was bounded/truncated — this is not necessarily complete database coverage." : string.Empty);

        return new DocumentSection("erd-overview", "ERD Overview", 1, summary, [], [], []);
    }

    // 2. Entities
    private static (DocumentSection, bool Truncated) BuildEntitiesSection(IReadOnlyList<ErdEntity> entities, int maxClaims)
    {
        var claims = entities
            .Take(maxClaims)
            .Select((entity, index) => new DocumentClaim($"entities#{index + 1}", entity.Conclusion))
            .ToList();

        return (new DocumentSection("entities", "Entities", 2, null, claims, [], []), entities.Count > maxClaims);
    }

    // 3. Attributes
    private static (DocumentSection, bool Truncated) BuildAttributesSection(IReadOnlyList<ErdEntity> entities, int maxClaims)
    {
        var allAttributes = entities.SelectMany(e => e.Attributes.Select(a => (Entity: e, Attribute: a))).ToList();

        var claims = allAttributes
            .Take(maxClaims)
            .Select((entry, index) =>
            {
                var flags = entry.Attribute.IsForeignKey == true ? " (FK)" : string.Empty;
                var statement = $"{entry.Entity.Name}.{entry.Attribute.Name}{flags}. {entry.Attribute.Conclusion.Statement}";
                return new DocumentClaim($"attributes#{index + 1}", entry.Attribute.Conclusion with { Statement = statement });
            })
            .ToList();

        return (new DocumentSection("attributes", "Attributes", 3, null, claims, [], []), allAttributes.Count > maxClaims);
    }

    // 4. Primary Keys
    private static DocumentSection BuildPrimaryKeysSection(IReadOnlyList<ErdEntity> entities)
    {
        var pkAttributes = entities.SelectMany(e => e.Attributes.Where(a => a.IsPrimaryKey == true).Select(a => (Entity: e, Attribute: a))).ToList();
        var claims = pkAttributes
            .Select((entry, index) => new DocumentClaim($"primary-keys#{index + 1}", entry.Attribute.Conclusion with { Statement = $"{entry.Entity.Name}.{entry.Attribute.Name} is a primary key." }))
            .ToList();

        var summary = claims.Count == 0 ? PrimaryKeyCeilingSummary : null;
        return new DocumentSection("primary-keys", "Primary Keys", 4, summary, claims, [], []);
    }

    // 5. Foreign Keys
    private static (DocumentSection, bool Truncated) BuildForeignKeysSection(IReadOnlyList<ErdRelationship> relationships, int maxClaims)
    {
        var claims = relationships
            .Take(maxClaims)
            .Select((relationship, index) =>
            {
                var statement = $"{string.Join("+", relationship.SourceColumnIds)} -> {string.Join("+", relationship.TargetColumnIds)}. {relationship.Conclusion.Statement}";
                return new DocumentClaim($"foreign-keys#{index + 1}", relationship.Conclusion with { Statement = statement });
            })
            .ToList();

        return (new DocumentSection("foreign-keys", "Foreign Keys", 5, null, claims, [], []), relationships.Count > maxClaims);
    }

    // 6. Relationships (+ Mermaid erDiagram artifact)
    private static (DocumentSection, bool Truncated) BuildRelationshipsSection(IReadOnlyList<ErdRelationship> relationships, int maxClaims, int maxArtifacts, IReadOnlyList<ErdEntity> entities)
    {
        var claims = relationships
            .Take(maxClaims)
            .Select((relationship, index) =>
            {
                var cardinalityText = relationship.Cardinality ?? "Unknown";
                var statement = $"{relationship.SourceEntityId ?? "(unknown)"} -[{relationship.RelationshipType}]-> {relationship.TargetEntityId ?? "(unknown)"} (Cardinality: {cardinalityText}). {relationship.Conclusion.Statement}";
                return new DocumentClaim($"relationships#{index + 1}", relationship.Conclusion with { Statement = statement });
            })
            .ToList();

        var artifacts = maxArtifacts > 0 && entities.Count > 0
            ? new List<DocumentArtifact> { BuildMermaidArtifact(entities, relationships) }
            : [];

        return (new DocumentSection("relationships", "Relationships", 6, null, claims, [], artifacts), relationships.Count > maxClaims);
    }

    // 7. Database Access Summary
    private static (DocumentSection, bool Truncated) BuildDatabaseAccessSummarySection(StructuralSystemModel structure, int maxClaims)
    {
        var (claims, truncated) = DocumentEvidenceHelpers.BuildEdgeClaims("database-access", structure.DatabaseAccess, maxClaims);
        var summary = claims.Count == 0 ? "No database access was established from the available evidence." : null;
        return (new DocumentSection("database-access-summary", "Database Access Summary", 7, summary, claims, [], []), truncated);
    }

    // 8. Related Business Processes
    private static (DocumentSection, bool Truncated) BuildRelatedBusinessProcessesSection(IReadOnlyList<ErdEntity> entities, BusinessProcessResult businessProcesses, int maxClaims)
    {
        var entityIds = entities.Select(e => e.Id).ToHashSet(StringComparer.Ordinal);

        var candidates = businessProcesses.Processes
            .SelectMany(process =>
            {
                var processNodeIds = process.ExecutionPaths.SelectMany(p => p.NodeIds).ToHashSet(StringComparer.Ordinal);
                return entityIds.Intersect(processNodeIds).OrderBy(id => id, StringComparer.Ordinal).Select(entityId => (Process: process, EntityId: entityId));
            })
            .ToList();

        var claims = candidates
            .Take(maxClaims)
            .Select((entry, index) => new DocumentClaim(
                $"related-business-processes#{index + 1}",
                new Conclusion($"Business process '{entry.Process.Name}' ({entry.Process.Id}) accesses entity '{entry.EntityId}'.", ConclusionStatus.Confirmed, Confidence.High,
                    entry.Process.Conclusion.Evidence, null, ValidationStatus.Validated, [])))
            .ToList();

        return (new DocumentSection("related-business-processes", "Related Business Processes", 8, null, claims, [], []), candidates.Count > maxClaims);
    }

    // 9. Unknowns and Limitations
    private static (DocumentSection, bool Truncated) BuildUnknownsLimitationsSection(
        IReadOnlyList<ErdEntity> entities, IReadOnlyList<ErdRelationship> relationships, BusinessProcessResult businessProcesses,
        SystemUnderstanding.SystemUnderstanding understanding, bool includeUnknowns, int maxClaims)
    {
        var unknownConclusions = new List<Conclusion>();
        if (includeUnknowns)
        {
            unknownConclusions.AddRange(relationships.Where(r => r.Conclusion.Status == ConclusionStatus.Unknown).Select(r => r.Conclusion));
        }

        var claims = unknownConclusions
            .Take(maxClaims)
            .Select((conclusion, index) => new DocumentClaim($"unknowns-limitations#{index + 1}", conclusion))
            .ToList();

        var warnings = new List<string> { PrimaryKeyCeilingSummary, "No column data type is available: Column nodes carry only an id and label." };
        var compositeGroups = relationships.Where(r => r.SourceColumnIds.Count > 1).ToList();
        if (compositeGroups.Count > 0)
        {
            warnings.Add(
                $"{compositeGroups.Count} relationship(s) group more than one foreign key column pair between the same table pair — this " +
                "assumes those column pairs form one logical (composite) relationship, since the underlying evidence carries no separate " +
                "constraint-name field to confirm or refute that grouping.");
        }

        warnings.AddRange(businessProcesses.Warnings);
        warnings.AddRange(understanding.Warnings);
        var distinctWarnings = warnings.Distinct(StringComparer.Ordinal).ToList();

        var summary = "Additional limitations affecting this ERD:\n" + string.Join("\n", distinctWarnings.Select(w => $"- {w}"));
        return (new DocumentSection("unknowns-limitations", "Unknowns and Limitations", 9, summary, claims, [], []), unknownConclusions.Count > maxClaims);
    }

    // 10. Evidence and Traceability
    private static DocumentSection BuildEvidenceTraceabilitySection() =>
        new("evidence-traceability", "Evidence and Traceability", 10, EvidenceTraceabilitySummary, [], [], []);

    private static DocumentArtifact BuildMermaidArtifact(IReadOnlyList<ErdEntity> entities, IReadOnlyList<ErdRelationship> relationships)
    {
        var aliasByEntityId = entities.Select((e, index) => (e.Id, Alias: $"E{index}")).ToDictionary(x => x.Id, x => x.Alias, StringComparer.Ordinal);

        var lines = new List<string> { "erDiagram" };
        foreach (var entity in entities)
        {
            lines.Add($"    {aliasByEntityId[entity.Id]} {{");
            foreach (var attribute in entity.Attributes)
            {
                var flag = attribute.IsForeignKey == true ? " FK" : string.Empty;
                lines.Add($"        {Sanitize(attribute.Name)}{flag}");
            }

            lines.Add("    }");
        }

        foreach (var relationship in relationships)
        {
            if (relationship.SourceEntityId is null || relationship.TargetEntityId is null)
            {
                continue; // an unresolved endpoint has no diagram node to connect to — never fabricated.
            }

            if (!aliasByEntityId.TryGetValue(relationship.SourceEntityId, out var sourceAlias) || !aliasByEntityId.TryGetValue(relationship.TargetEntityId, out var targetAlias))
            {
                continue;
            }

            // Deliberately no crow's-foot cardinality marker on either side: Phase 7-4D-2's own
            // explicit example notation ("ORDERS }-- CUSTOMERS : FK") — no cardinality evidence
            // exists anywhere in this codebase, so none is ever encoded here.
            lines.Add($"    {sourceAlias} }}-- {targetAlias} : {relationship.RelationshipType}");
        }

        var content = string.Join("\n", lines);

        var evidence = entities.SelectMany(e => new[] { EvidenceReference.ForNode(e.Id) }.Concat(e.Attributes.Select(a => EvidenceReference.ForNode(a.NodeId))))
            .Concat(relationships.SelectMany(r => r.Conclusion.Evidence))
            .Select(reference => new DocumentEvidence(reference, reference.NodeId ?? $"{reference.EdgeSourceId} -> {reference.EdgeTargetId ?? "(unresolved)"}", null))
            .ToList();

        return new DocumentArtifact("erd:database-schema", "Entity Relationship Diagram", DocumentArtifactKind.Mermaid, content, evidence, []);
    }

    private static string Sanitize(string label) => label.Replace(':', '_').Replace('\n', ' ');
}
