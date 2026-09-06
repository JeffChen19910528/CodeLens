using Pia.AI.BusinessProcess;
using Pia.AI.Interpretation;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;

namespace Pia.AI.Documentation.SoftwareArchitecture;

/// <summary>
/// Phase 7-2's generator (extended by Phase 8-3 with one additional section): a pure, no-AI
/// projection of an already-validated <see cref="SystemUnderstanding.SystemUnderstanding"/> into a
/// 14-section <see cref="Document"/> (Phase 7-2 "DOCUMENT SECTION ORDER"). This is a second, distinct
/// <see cref="IDocumentGenerator"/> alongside <see cref="GenericDocumentGenerator"/> — not a
/// variant or subclass of it — sharing only the small, generator-agnostic helpers in
/// <see cref="DocumentEvidenceHelpers"/> (execution-path evidence filtering, business-process claim
/// projection) so neither generator duplicates the other's logic.
///
/// Every section reads a field <see cref="StructuralSystemModel"/>/<see cref="SystemInterpretation"/>/
/// <see cref="BusinessProcessResult"/> already computed and validated — this class performs no new
/// analysis, no independent graph traversal, no naming-convention inference (a class named
/// "...Controller" is never treated as architectural proof by itself), and no AI call. Every direct
/// structural fact is proposed as <see cref="ConclusionStatus.Confirmed"/> and left to
/// <see cref="DocumentValidator"/>'s existing unresolved-edge rule to correct, exactly like
/// <see cref="GenericDocumentGenerator"/> already does — there is no second copy of that rule here.
/// </summary>
public sealed class SoftwareArchitectureDocumentGenerator : IDocumentGenerator
{
    private const string ExternalInteractionsSummary =
        "External system interaction (external API, message broker, or third-party service) was not " +
        "confirmed from the analyzed evidence. The current analysis vocabulary does not model external " +
        "systems as a distinct fact, so this is reported as not established rather than as a negative claim.";

    private const string EvidenceTraceabilitySummary =
        "Every Confirmed/Inferred/Unknown claim in this document carries its own Evidence — one or more " +
        "references back to a specific Knowledge Graph node or edge that SystemUnderstanding already " +
        "validated. In the JSON rendering, each claim's \"evidence\" array names the exact node/edge " +
        "identifiers; a node id traces to the source file/line recorded on that node's original evidence " +
        "where the underlying analyzer captured one.";

    public Document Generate(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest request)
    {
        var maxClaims = Math.Max(1, request.MaximumClaims);
        var maxSections = Math.Max(1, request.MaximumSections);
        var structure = understanding.Structure;
        var interpretation = understanding.Interpretation;
        var knownStructuralNodeIds = DocumentEvidenceHelpers.KnownStructuralNodeIds(structure);

        var built = new List<(DocumentSection Section, bool Truncated)>
        {
            (BuildSystemOverviewSection(interpretation), false),
            BuildFunctionalAreasSection(interpretation.FunctionalAreas, maxClaims),
            BuildArchitectureOverviewSection(interpretation.ArchitecturalObservations, maxClaims),
            BuildComponentsSection(structure, maxClaims),
            BuildProjectStructureSection(structure, maxClaims),
            BuildEdgeSection("dependency-architecture", "Dependency Architecture", 6, structure.Dependencies, maxClaims),
            BuildExecutionArchitectureSection(structure, knownStructuralNodeIds, maxClaims),
            BuildDataArchitectureSection(structure, maxClaims),
            BuildEdgeSection("database-access", "Database Access Summary", 9, structure.DatabaseAccess, maxClaims),
            (BuildExternalInteractionsSection(), false),
            BuildArchitecturalObservationsSection(interpretation.ArchitecturalObservations, maxClaims),
            BuildBusinessProcessSummarySection(understanding.BusinessProcesses, request.IncludeInferred, request.IncludeUnknowns, maxClaims),
            BuildKnownLimitationsSection(understanding, request.IncludeUnknowns, maxClaims),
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
            "document:software-architecture", "Software Architecture Document", DocumentType.SoftwareArchitecture,
            sections, evidence, [], ValidationStatus.Validated, isTruncated, reasons.Count > 0 ? string.Join("; ", reasons) : null);
    }

    // 1. System Overview — SystemPurpose only; never derived from project/namespace/class names.
    private static DocumentSection BuildSystemOverviewSection(SystemInterpretation interpretation)
    {
        if (interpretation.Purpose is null)
        {
            const string summary = "The system's purpose could not be established from available evidence.";
            return new DocumentSection("system-overview", "System Overview", 1, summary, [], [], []);
        }

        var claim = new DocumentClaim("system-overview#1", interpretation.Purpose.Conclusion);
        return new DocumentSection("system-overview", "System Overview", 1, null, [claim], [], []);
    }

    // 2. Functional Areas — direct projection of SystemInterpretation.FunctionalAreas.
    private static (DocumentSection, bool Truncated) BuildFunctionalAreasSection(IReadOnlyList<FunctionalArea> areas, int maxClaims)
    {
        var claims = areas
            .Take(maxClaims)
            .Select((area, index) => new DocumentClaim($"functional-areas#{index + 1}", area.Conclusion))
            .ToList();

        var summary = claims.Count == 0 ? "No functional areas were established from available evidence." : null;
        return (new DocumentSection("functional-areas", "Functional Areas", 2, summary, claims, [], []), areas.Count > maxClaims);
    }

    // 3. Architecture Overview — a narrative-level view sourced from the same ArchitecturalObservations
    // SystemInterpretation already validated; never independently inferred from naming conventions.
    private static (DocumentSection, bool Truncated) BuildArchitectureOverviewSection(IReadOnlyList<ArchitecturalObservation> observations, int maxClaims)
    {
        var claims = observations
            .Take(maxClaims)
            .Select((observation, index) => new DocumentClaim($"architecture-overview#{index + 1}", observation.Conclusion))
            .ToList();

        var summary = claims.Count == 0
            ? "No architectural pattern was established from available evidence; see Components / Dependency Architecture for the raw structural facts."
            : null;
        return (new DocumentSection("architecture-overview", "Architecture Overview", 3, summary, claims, [], []), observations.Count > maxClaims);
    }

    // 4. Components / Type Overview — deterministically ordered by (namespace, type label, node id).
    private static (DocumentSection, bool Truncated) BuildComponentsSection(StructuralSystemModel structure, int maxClaims)
    {
        var namespaceByTypeId = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var group in structure.NamespaceGroups)
        {
            foreach (var memberId in group.MemberNodeIds)
            {
                namespaceByTypeId.TryAdd(memberId, group.GroupKey);
            }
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
                var statement = string.IsNullOrEmpty(ns)
                    ? $"{type.Kind} '{type.Label}' exists ({type.Id})."
                    : $"{type.Kind} '{type.Label}' exists in namespace '{ns}' ({type.Id}).";

                return new DocumentClaim(
                    $"components#{index + 1}",
                    new Conclusion(statement, ConclusionStatus.Confirmed, Confidence.High, [EvidenceReference.ForNode(type.Id)], null, ValidationStatus.Validated, []));
            })
            .ToList();

        return (new DocumentSection("components", "Components / Type Overview", 4, null, claims, [], []), structure.Types.Count > maxClaims);
    }

    // 5. Project Structure (Phase 8-3) — one claim per discovered Module (project), plus its
    // project-reference claims (a subset of the same DependsOn edges Dependency Architecture already
    // shows, filtered to Module-to-Module edges specifically so a reader sees project boundaries in
    // one place). A scope with no discoverable .csproj (every hand-built fixture, and any project
    // analyzed before Phase 8-3) honestly reports a single analyzed project — never fabricated.
    private static (DocumentSection, bool Truncated) BuildProjectStructureSection(StructuralSystemModel structure, int maxClaims)
    {
        if (structure.Modules.Count == 0)
        {
            const string summary = "Single analyzed project (no multi-project/.csproj structure was detected in the analyzed scope).";
            return (new DocumentSection("project-structure", "Project Structure", 5, summary, [], [], []), false);
        }

        var moduleIds = structure.Modules.Select(m => m.Id).ToHashSet(StringComparer.Ordinal);
        var (moduleClaims, modulesTruncated) = DocumentEvidenceHelpers.BuildNodeClaims("project-structure#module", structure.Modules, maxClaims);

        var referenceEdges = structure.Dependencies
            .Where(e => e.Kind == KnowledgeEdgeKind.DependsOn && moduleIds.Contains(e.SourceId))
            .ToList();
        var (referenceClaims, referencesTruncated) = DocumentEvidenceHelpers.BuildEdgeClaims("project-structure#reference", referenceEdges, maxClaims);

        var claims = moduleClaims.Concat(referenceClaims).ToList();
        return (new DocumentSection("project-structure", "Project Structure", 5, null, claims, [], []), modulesTruncated || referencesTruncated);
    }

    private static (DocumentSection, bool Truncated) BuildEdgeSection(string id, string title, int order, IReadOnlyList<KnowledgeEdge> edges, int maxClaims)
    {
        var (claims, truncated) = DocumentEvidenceHelpers.BuildEdgeClaims(id, edges, maxClaims);
        return (new DocumentSection(id, title, order, null, claims, [], []), truncated);
    }

    // 7. Execution Architecture — reuses StructuralSystemModel.ExecutionPaths verbatim; no new traversal.
    private static (DocumentSection, bool Truncated) BuildExecutionArchitectureSection(
        StructuralSystemModel structure, IReadOnlySet<string> knownStructuralNodeIds, int maxClaims)
    {
        var claims = structure.ExecutionPaths
            .Take(maxClaims)
            .Select((path, index) => DocumentEvidenceHelpers.BuildExecutionPathClaim($"execution-architecture#{index + 1}", path, knownStructuralNodeIds))
            .ToList();

        return (new DocumentSection("execution-architecture", "Execution Architecture", 7, null, claims, [], []), structure.ExecutionPaths.Count > maxClaims);
    }

    // 8. Data Architecture — database objects plus their foreign-key relationships.
    private static (DocumentSection, bool Truncated) BuildDataArchitectureSection(StructuralSystemModel structure, int maxClaims)
    {
        var (objectClaims, objectsTruncated) = DocumentEvidenceHelpers.BuildNodeClaims("data-architecture#object", structure.DatabaseObjects, maxClaims);
        var (fkClaims, fkTruncated) = DocumentEvidenceHelpers.BuildEdgeClaims("data-architecture#fk", structure.ForeignKeys, maxClaims);

        var claims = objectClaims.Concat(fkClaims).ToList();

        return (new DocumentSection("data-architecture", "Data Architecture", 8, null, claims, [], []), objectsTruncated || fkTruncated);
    }

    // 10. External Interactions — deliberately conservative: the current Knowledge Graph vocabulary has
    // no "external system" node kind at all, so nothing could ever be discovered here without new
    // inference (forbidden). This is always the honest answer under the current analysis schema.
    private static DocumentSection BuildExternalInteractionsSection() =>
        new("external-interactions", "External Interactions", 10, ExternalInteractionsSummary, [], [], []);

    // 10. Architectural Observations — the raw, unmodified ArchitecturalObservation list.
    private static (DocumentSection, bool Truncated) BuildArchitecturalObservationsSection(IReadOnlyList<ArchitecturalObservation> observations, int maxClaims)
    {
        var claims = observations
            .Take(maxClaims)
            .Select((observation, index) => new DocumentClaim($"architectural-observations#{index + 1}", observation.Conclusion))
            .ToList();

        return (new DocumentSection("architectural-observations", "Architectural Observations", 11, null, claims, [], []), observations.Count > maxClaims);
    }

    // 11. Business Process Summary — process + step conclusions, in the authoritative step order
    // BusinessProcessInterpretationService already assigned; never re-ordered here.
    private static (DocumentSection, bool Truncated) BuildBusinessProcessSummarySection(
        BusinessProcessResult businessProcesses, bool includeInferred, bool includeUnknowns, int maxClaims)
    {
        var (claims, truncated) = DocumentEvidenceHelpers.BuildBusinessProcessClaims(
            "business-process-summary", businessProcesses, includeInferred, includeUnknowns, maxClaims);

        return (new DocumentSection("business-process-summary", "Business Process Summary", 12, null, claims, [], []), truncated);
    }

    // 12. Known Limitations / Unknowns — validated Unknown findings plus relevant warnings; never
    // silently omitted just because it makes the document look less complete.
    private static (DocumentSection, bool Truncated) BuildKnownLimitationsSection(
        SystemUnderstanding.SystemUnderstanding understanding, bool includeUnknowns, int maxClaims)
    {
        var unknowns = includeUnknowns ? understanding.Unknown : [];
        var claims = unknowns
            .Take(maxClaims)
            .Select((conclusion, index) => new DocumentClaim($"known-limitations#{index + 1}", conclusion))
            .ToList();

        var summary = understanding.Warnings.Count == 0
            ? null
            : "Additional limitations affecting this analysis:\n" + string.Join("\n", understanding.Warnings.Select(w => $"- {w}"));

        return (new DocumentSection("known-limitations-unknowns", "Known Limitations and Unknowns", 13, summary, claims, [], []), unknowns.Count > maxClaims);
    }

    // 13. Evidence and Traceability — explanatory only; per-claim evidence is already attached to
    // every claim above, so this section documents how to read it rather than repeating it.
    private static DocumentSection BuildEvidenceTraceabilitySection() =>
        new("evidence-traceability", "Evidence and Traceability", 14, EvidenceTraceabilitySummary, [], [], []);
}
