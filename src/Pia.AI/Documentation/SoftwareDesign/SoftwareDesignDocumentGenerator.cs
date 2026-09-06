using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;

namespace Pia.AI.Documentation.SoftwareDesign;

/// <summary>
/// Phase 7-3's generator: a pure, no-AI projection of an already-validated
/// <see cref="SystemUnderstanding.SystemUnderstanding"/> into a 16-section
/// <see cref="Document"/> — implementation-level design (types, methods, parameters, properties,
/// fields, dependencies, calls, SQL access, execution paths, database relationships), as opposed to
/// <see cref="SoftwareArchitecture.SoftwareArchitectureDocumentGenerator"/>'s system-level view. A
/// third, independent <see cref="IDocumentGenerator"/> — not a variant of either sibling — sharing
/// only the generator-agnostic helpers in <see cref="DocumentEvidenceHelpers"/>.
///
/// Every section reads a field <see cref="StructuralSystemModel"/> already computed (Phase 6-6-2,
/// extended in Phase 7-3 to also project <see cref="StructuralSystemModel.Properties"/>/
/// <see cref="StructuralSystemModel.Fields"/>/<see cref="StructuralSystemModel.Parameters"/>/
/// <see cref="StructuralSystemModel.Declarations"/> — real facts <c>KnowledgeGraphBuilder</c>
/// already produced but Phase 6-6-2 had not yet surfaced, not new analysis). This class performs no
/// new graph traversal (declaring-type/method lookups are single-pass dictionaries over an
/// already-materialized edge list, via <see cref="DocumentEvidenceHelpers.BuildDeclaringOwnerLookup"/>),
/// no naming-convention inference, and no AI call. Every direct structural fact is proposed as
/// <see cref="ConclusionStatus.Confirmed"/> and left to <see cref="DocumentValidator"/>'s existing
/// unresolved-edge rule to correct — there is no second copy of that rule here.
/// </summary>
public sealed class SoftwareDesignDocumentGenerator : IDocumentGenerator
{
    private const string DesignOverviewSummary =
        "This document describes the analyzed software types, interfaces, methods, parameters, " +
        "properties, fields, dependencies, call relationships, database access, execution paths, and " +
        "database relationships, exactly as established by SystemUnderstanding. It contains no new " +
        "analysis of its own.";

    private const string EvidenceTraceabilitySummary =
        "Every Confirmed/Inferred/Unknown claim in this document carries its own Evidence — one or more " +
        "references back to a specific Knowledge Graph node or edge that SystemUnderstanding already " +
        "validated. In the JSON rendering, each claim's \"evidence\" array names the exact node/edge " +
        "identifiers a reader can trace back through SystemUnderstanding to the originating source " +
        "location, where the underlying analyzer captured one.";

    public Document Generate(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest request)
    {
        var maxClaims = Math.Max(1, request.MaximumClaims);
        var maxSections = Math.Max(1, request.MaximumSections);
        var structure = understanding.Structure;

        var typeIds = structure.Types.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        var methodIds = structure.Methods.Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
        var declaringTypeOf = DocumentEvidenceHelpers.BuildDeclaringOwnerLookup(structure.Declarations, typeIds);
        var declaringMethodOf = DocumentEvidenceHelpers.BuildDeclaringOwnerLookup(structure.Declarations, methodIds);

        var built = new List<(DocumentSection Section, bool Truncated)>
        {
            (BuildDesignOverviewSection(), false),
            BuildTypeClassDesignSection(structure, declaringTypeOf, maxClaims),
            BuildInheritanceImplementationSection(structure, maxClaims),
            BuildInterfaceDesignSection(structure, maxClaims),
            BuildMethodDesignSection(structure, declaringTypeOf, maxClaims),
            BuildParameterDesignSection(structure, declaringMethodOf, maxClaims),
            BuildPropertyDesignSection(structure, declaringTypeOf, maxClaims),
            BuildFieldDesignSection(structure, declaringTypeOf, maxClaims),
            BuildEdgeSection("dependency-design", "Dependency Design", 9, structure.Dependencies, maxClaims),
            BuildEdgeSection("call-relationship-design", "Call Relationship Design", 10, structure.CallRelationships, maxClaims),
            BuildEdgeSection("sql-database-design", "SQL / Database Design", 11, structure.DatabaseAccess, maxClaims),
            BuildExecutionDesignSection(structure, maxClaims),
            BuildEdgeSection("database-relationships", "Database Relationships", 13, structure.ForeignKeys, maxClaims),
            (BuildImplementationConstraintsSection(understanding), false),
            BuildDesignUnknownsSection(understanding, request.IncludeUnknowns, maxClaims),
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
            reasons.Add($"claims capped at {maxClaims} in: {truncatedTitles}");
        }

        var evidence = sections.SelectMany(s => s.Claims.SelectMany(c => c.Conclusion.Evidence)).Distinct().ToList();

        return new Document(
            "document:software-design", "Software Design Document", DocumentType.SoftwareDesign,
            sections, evidence, [], ValidationStatus.Validated, isTruncated, reasons.Count > 0 ? string.Join("; ", reasons) : null);
    }

    // 1. Design Overview — documentation metadata only, not a system-specific fact.
    private static DocumentSection BuildDesignOverviewSection() =>
        new("design-overview", "Design Overview", 1, DesignOverviewSummary, [], [], []);

    // 2. Type / Class Design — deterministically ordered by (namespace, label, node id); namespace
    // and declaring members are both looked up via existing NamespaceGroups/Declarations, never
    // inferred from the type's own name.
    private static (DocumentSection, bool Truncated) BuildTypeClassDesignSection(
        StructuralSystemModel structure, IReadOnlyDictionary<string, string> declaringTypeOf, int maxClaims)
    {
        var namespaceByTypeId = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in structure.NamespaceGroups)
        {
            foreach (var memberId in group.MemberNodeIds)
            {
                namespaceByTypeId.TryAdd(memberId, group.GroupKey);
            }
        }

        var membersByType = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (memberId, typeId) in declaringTypeOf)
        {
            if (!membersByType.TryGetValue(typeId, out var members))
            {
                membersByType[typeId] = members = [];
            }

            members.Add(memberId);
        }

        var ordered = structure.Types
            .OrderBy(t => namespaceByTypeId.GetValueOrDefault(t.Id, string.Empty), StringComparer.Ordinal)
            .ThenBy(t => t.Label, StringComparer.Ordinal)
            .ThenBy(t => t.Id, StringComparer.Ordinal)
            .ToList();

        var claims = ordered
            .Take(maxClaims)
            .Select((type, index) =>
            {
                var ns = namespaceByTypeId.GetValueOrDefault(type.Id);
                var memberCount = membersByType.GetValueOrDefault(type.Id)?.Count ?? 0;
                var statement = string.IsNullOrEmpty(ns)
                    ? $"{type.Kind} '{type.Label}' exists ({type.Id}), declaring {memberCount} member(s)."
                    : $"{type.Kind} '{type.Label}' exists in namespace '{ns}' ({type.Id}), declaring {memberCount} member(s).";

                return new DocumentClaim(
                    $"type-class-design#{index + 1}",
                    new Conclusion(statement, ConclusionStatus.Confirmed, Confidence.High, [EvidenceReference.ForNode(type.Id)], null, ValidationStatus.Validated, []));
            })
            .ToList();

        return (new DocumentSection("type-class-design", "Type / Class Design", 2, null, claims, [], []), structure.Types.Count > maxClaims);
    }

    // 3. Inheritance and Implementation — only Implements/Inherits edges; DependsOn is a separate,
    // more generic relationship covered by Dependency Design.
    private static (DocumentSection, bool Truncated) BuildInheritanceImplementationSection(StructuralSystemModel structure, int maxClaims)
    {
        var edges = structure.Dependencies.Where(e => e.Kind is KnowledgeEdgeKind.Implements or KnowledgeEdgeKind.Inherits).ToList();
        var (claims, truncated) = DocumentEvidenceHelpers.BuildEdgeClaims("inheritance-implementation", edges, maxClaims);
        return (new DocumentSection("inheritance-implementation", "Inheritance and Implementation", 3, null, claims, [], []), truncated);
    }

    // 4. Interface Design — existing interfaces plus their (already-validated) implementers only.
    private static (DocumentSection, bool Truncated) BuildInterfaceDesignSection(StructuralSystemModel structure, int maxClaims)
    {
        var interfaceIds = structure.Types.Where(t => t.Kind == KnowledgeNodeKind.Interface).Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        var implementsEdges = structure.Dependencies
            .Where(e => e.Kind == KnowledgeEdgeKind.Implements && e.TargetId is not null && interfaceIds.Contains(e.TargetId))
            .OrderBy(e => e.TargetId, StringComparer.Ordinal)
            .ThenBy(e => e.SourceId, StringComparer.Ordinal)
            .ToList();

        var (claims, truncated) = DocumentEvidenceHelpers.BuildEdgeClaims("interface-design", implementsEdges, maxClaims);
        var summary = claims.Count == 0 ? "No interface implementation relationship was established from available evidence." : null;

        return (new DocumentSection("interface-design", "Interface Design", 4, summary, claims, [], []), truncated);
    }

    // 5. Method Design — the core SD section: declaring type, outgoing calls, and outgoing SQL
    // execution, all read directly off already-captured edges (no new traversal).
    private static (DocumentSection, bool Truncated) BuildMethodDesignSection(
        StructuralSystemModel structure, IReadOnlyDictionary<string, string> declaringTypeOf, int maxClaims)
    {
        var callsBySource = structure.CallRelationships
            .GroupBy(e => e.SourceId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);
        var sqlBySource = structure.DatabaseAccess
            .Where(e => e.Kind == KnowledgeEdgeKind.ExecutesSql)
            .GroupBy(e => e.SourceId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        var ordered = structure.Methods
            .OrderBy(m => declaringTypeOf.GetValueOrDefault(m.Id, string.Empty), StringComparer.Ordinal)
            .ThenBy(m => m.Label, StringComparer.Ordinal)
            .ThenBy(m => m.Id, StringComparer.Ordinal)
            .ToList();

        var claims = ordered
            .Take(maxClaims)
            .Select((method, index) =>
            {
                var declaringType = declaringTypeOf.GetValueOrDefault(method.Id);
                var calls = callsBySource.GetValueOrDefault(method.Id, []);
                var sql = sqlBySource.GetValueOrDefault(method.Id, []);

                var declaringPart = string.IsNullOrEmpty(declaringType) ? string.Empty : $" declared by {declaringType}";
                var callsPart = calls.Count == 0 ? string.Empty : $"; calls {calls.Count} method(s)";
                var sqlPart = sql.Count == 0 ? string.Empty : $"; executes {sql.Count} SQL statement(s)";
                var statement = $"{method.Kind} '{method.Label}' ({method.Id}){declaringPart}{callsPart}{sqlPart}.";

                var evidence = new List<EvidenceReference> { EvidenceReference.ForNode(method.Id) };
                evidence.AddRange(calls.Select(e => EvidenceReference.ForEdge(e.SourceId, e.TargetId, e.Kind)));
                evidence.AddRange(sql.Select(e => EvidenceReference.ForEdge(e.SourceId, e.TargetId, e.Kind)));

                return new DocumentClaim(
                    $"method-design#{index + 1}",
                    new Conclusion(statement, ConclusionStatus.Confirmed, Confidence.High, evidence, null, ValidationStatus.Validated, []));
            })
            .ToList();

        return (new DocumentSection("method-design", "Method Design", 5, null, claims, [], []), structure.Methods.Count > maxClaims);
    }

    // 6. Parameter Design — ordered by (declaring method, name, node id); no Position field exists on
    // KnowledgeNode, so it is never fabricated here.
    private static (DocumentSection, bool Truncated) BuildParameterDesignSection(
        StructuralSystemModel structure, IReadOnlyDictionary<string, string> declaringMethodOf, int maxClaims)
    {
        var ordered = structure.Parameters
            .OrderBy(p => declaringMethodOf.GetValueOrDefault(p.Id, string.Empty), StringComparer.Ordinal)
            .ThenBy(p => p.Label, StringComparer.Ordinal)
            .ThenBy(p => p.Id, StringComparer.Ordinal)
            .ToList();

        var claims = ordered
            .Take(maxClaims)
            .Select((parameter, index) =>
            {
                var declaringMethod = declaringMethodOf.GetValueOrDefault(parameter.Id);
                var statement = string.IsNullOrEmpty(declaringMethod)
                    ? $"Parameter '{parameter.Label}' exists ({parameter.Id})."
                    : $"Parameter '{parameter.Label}' exists on {declaringMethod} ({parameter.Id}).";

                return new DocumentClaim(
                    $"parameter-design#{index + 1}",
                    new Conclusion(statement, ConclusionStatus.Confirmed, Confidence.High, [EvidenceReference.ForNode(parameter.Id)], null, ValidationStatus.Validated, []));
            })
            .ToList();

        return (new DocumentSection("parameter-design", "Parameter Design", 6, null, claims, [], []), structure.Parameters.Count > maxClaims);
    }

    // 7. Property Design.
    private static (DocumentSection, bool Truncated) BuildPropertyDesignSection(
        StructuralSystemModel structure, IReadOnlyDictionary<string, string> declaringTypeOf, int maxClaims) =>
        BuildMemberSection("property-design", "Property Design", 7, structure.Properties, declaringTypeOf, maxClaims);

    // 8. Field Design.
    private static (DocumentSection, bool Truncated) BuildFieldDesignSection(
        StructuralSystemModel structure, IReadOnlyDictionary<string, string> declaringTypeOf, int maxClaims) =>
        BuildMemberSection("field-design", "Field Design", 8, structure.Fields, declaringTypeOf, maxClaims);

    private static (DocumentSection, bool Truncated) BuildMemberSection(
        string id, string title, int order, IReadOnlyList<KnowledgeNode> members, IReadOnlyDictionary<string, string> declaringTypeOf, int maxClaims)
    {
        var ordered = members
            .OrderBy(m => declaringTypeOf.GetValueOrDefault(m.Id, string.Empty), StringComparer.Ordinal)
            .ThenBy(m => m.Label, StringComparer.Ordinal)
            .ThenBy(m => m.Id, StringComparer.Ordinal)
            .ToList();

        var claims = ordered
            .Take(maxClaims)
            .Select((member, index) =>
            {
                var declaringType = declaringTypeOf.GetValueOrDefault(member.Id);
                var statement = string.IsNullOrEmpty(declaringType)
                    ? $"{member.Kind} '{member.Label}' exists ({member.Id})."
                    : $"{member.Kind} '{member.Label}' exists on {declaringType} ({member.Id}).";

                return new DocumentClaim(
                    $"{id}#{index + 1}",
                    new Conclusion(statement, ConclusionStatus.Confirmed, Confidence.High, [EvidenceReference.ForNode(member.Id)], null, ValidationStatus.Validated, []));
            })
            .ToList();

        return (new DocumentSection(id, title, order, null, claims, [], []), members.Count > maxClaims);
    }

    private static (DocumentSection, bool Truncated) BuildEdgeSection(string id, string title, int order, IReadOnlyList<KnowledgeEdge> edges, int maxClaims)
    {
        var (claims, truncated) = DocumentEvidenceHelpers.BuildEdgeClaims(id, edges, maxClaims);
        return (new DocumentSection(id, title, order, null, claims, [], []), truncated);
    }

    // 12. Detailed Execution Design — reuses StructuralSystemModel.ExecutionPaths verbatim; the
    // existing authoritative order is never re-derived.
    private static (DocumentSection, bool Truncated) BuildExecutionDesignSection(StructuralSystemModel structure, int maxClaims)
    {
        var knownStructuralNodeIds = DocumentEvidenceHelpers.KnownStructuralNodeIds(structure);
        var claims = structure.ExecutionPaths
            .Take(maxClaims)
            .Select((path, index) => DocumentEvidenceHelpers.BuildExecutionPathClaim($"detailed-execution-design#{index + 1}", path, knownStructuralNodeIds))
            .ToList();

        return (new DocumentSection("detailed-execution-design", "Detailed Execution Design", 12, null, claims, [], []), structure.ExecutionPaths.Count > maxClaims);
    }

    // 14. Implementation Constraints — existing warnings only; never a new analysis finding.
    private static DocumentSection BuildImplementationConstraintsSection(SystemUnderstanding.SystemUnderstanding understanding)
    {
        var summary = understanding.Warnings.Count == 0
            ? "No implementation constraints were recorded."
            : "Known limitations affecting software design:\n" + string.Join("\n", understanding.Warnings.Select(w => $"- {w}"));

        return new DocumentSection("implementation-constraints", "Implementation Constraints", 14, summary, [], [], []);
    }

    // 15. Design Unknowns — validated Unknown findings only; uncertainty is never silently removed.
    private static (DocumentSection, bool Truncated) BuildDesignUnknownsSection(
        SystemUnderstanding.SystemUnderstanding understanding, bool includeUnknowns, int maxClaims)
    {
        var unknowns = includeUnknowns ? understanding.Unknown : [];
        var claims = unknowns
            .Take(maxClaims)
            .Select((conclusion, index) => new DocumentClaim($"design-unknowns#{index + 1}", conclusion))
            .ToList();

        return (new DocumentSection("design-unknowns", "Design Unknowns", 15, null, claims, [], []), unknowns.Count > maxClaims);
    }

    // 16. Evidence and Traceability — explanatory only; per-claim evidence is already attached above.
    private static DocumentSection BuildEvidenceTraceabilitySection() =>
        new("evidence-traceability", "Evidence and Traceability", 16, EvidenceTraceabilitySummary, [], [], []);
}
