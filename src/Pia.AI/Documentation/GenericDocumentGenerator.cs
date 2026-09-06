using Pia.AI.Context;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;

namespace Pia.AI.Documentation;

/// <summary>
/// Phase 7-1's only generator: a pure projection of an already-validated
/// <see cref="SystemUnderstanding.SystemUnderstanding"/> into a <see cref="Document"/> — no new
/// analysis, no independent graph traversal, no AI call (Phase 7-1 §9, "NO-AI REQUIREMENT"). Every
/// section below reads directly off <see cref="StructuralSystemModel"/>/
/// <see cref="Interpretation.SystemInterpretation"/>/<see cref="BusinessProcess.BusinessProcessResult"/>
/// fields that Phase 6-6-2/6-6-3/6-6-4B already computed and validated. It deliberately proposes
/// <see cref="ConclusionStatus.Confirmed"/> for every direct structural fact (a type/method/database
/// object exists, an edge connects two real nodes) without first checking
/// <see cref="ResolutionStatus"/> itself — <see cref="DocumentValidator"/>'s existing unresolved-edge
/// rule already downgrades any such claim citing a genuinely unresolved edge (its target is
/// literally null in the underlying <see cref="KnowledgeEdge"/>), so duplicating that check here
/// would just be a second copy of the same rule.
/// </summary>
public sealed class GenericDocumentGenerator : IDocumentGenerator
{
    public Document Generate(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest request)
    {
        var maxClaims = Math.Max(1, request.MaximumClaims);
        var maxSections = Math.Max(1, request.MaximumSections);
        var structure = understanding.Structure;

        // StructuralSystemModel deliberately never captures parameter nodes (Phase 6-6-2 scope), so
        // an execution path terminating at one (a real, valid graph fact — just outside this
        // projection) would otherwise cite unverifiable evidence and get spuriously downgraded to
        // Unknown by DocumentValidator. Filtering the path's *evidence* to the subset of nodes
        // Structure actually captured (while still showing the full path text) keeps the claim
        // honestly Confirmed on real, checkable facts instead.
        var knownStructuralNodeIds = DocumentEvidenceHelpers.KnownStructuralNodeIds(structure);

        var built = new List<(DocumentSection Section, bool Truncated)>
        {
            (BuildSystemStructureSection(structure), false),
            BuildNodeSection("components-types", "Components / Types", 2, structure.Types, maxClaims),
            BuildNodeSection("methods", "Methods", 3, structure.Methods, maxClaims),
            BuildNodeSection("database-objects", "Database Objects", 4, structure.DatabaseObjects, maxClaims),
            BuildEdgeSection("dependencies", "Dependencies", 5, structure.Dependencies, maxClaims),
            BuildExecutionPathsSection(structure.ExecutionPaths, maxClaims, knownStructuralNodeIds),
            BuildBusinessProcessesSection(understanding.BusinessProcesses, maxClaims, request.IncludeInferred, request.IncludeUnknowns),
            BuildConclusionSection("confirmed-findings", "Confirmed Findings", 8, understanding.Confirmed, maxClaims),
            BuildConclusionSection("inferred-findings", "Inferred Findings", 9, request.IncludeInferred ? understanding.Inferred : [], maxClaims),
            BuildConclusionSection("unknowns", "Unknowns", 10, request.IncludeUnknowns ? understanding.Unknown : [], maxClaims),
            (BuildPlaceholderSection("evidence-coverage", "Evidence Coverage", 11), false),
            (BuildPlaceholderSection("warnings", "Warnings", 12), false),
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
            "document:" + request.Type.ToString().ToLowerInvariant(),
            "System Documentation", request.Type, sections, evidence, [],
            ValidationStatus.Validated, isTruncated, reasons.Count > 0 ? string.Join("; ", reasons) : null);
    }

    private static DocumentSection BuildSystemStructureSection(StructuralSystemModel structure)
    {
        var s = structure.Summary;
        var summary =
            $"Source files: {s.SourceFileCount}, Namespaces: {s.NamespaceCount}, Types: {s.TypeCount}, Methods: {s.MethodCount}\n" +
            $"Database objects: {s.DatabaseObjectCount}, SQL statements: {s.SqlStatementCount}\n" +
            $"Dependencies: {s.DependencyCount}, Calls: {s.CallCount}, Database access edges: {s.DatabaseAccessCount}, Foreign keys: {s.ForeignKeyCount}\n" +
            $"Candidate entry points: {s.CandidateEntryPointCount}, Execution paths: {s.ExecutionPathCount}\n" +
            $"Unresolved relationships: {s.UnresolvedRelationshipCount}, Dynamic SQL candidates: {s.DynamicSqlStatementCandidateCount}";

        return new DocumentSection("system-structure", "System Structure", 1, summary, [], [], []);
    }

    private static (DocumentSection, bool Truncated) BuildNodeSection(string id, string title, int order, IReadOnlyList<KnowledgeNode> nodes, int maxClaims)
    {
        var (claims, truncated) = DocumentEvidenceHelpers.BuildNodeClaims(id, nodes, maxClaims);
        return (new DocumentSection(id, title, order, null, claims, [], []), truncated);
    }

    private static (DocumentSection, bool Truncated) BuildEdgeSection(string id, string title, int order, IReadOnlyList<KnowledgeEdge> edges, int maxClaims)
    {
        var (claims, truncated) = DocumentEvidenceHelpers.BuildEdgeClaims(id, edges, maxClaims);
        return (new DocumentSection(id, title, order, null, claims, [], []), truncated);
    }

    private static (DocumentSection, bool Truncated) BuildExecutionPathsSection(
        IReadOnlyList<EvidenceContextPath> paths, int maxClaims, IReadOnlySet<string> knownStructuralNodeIds)
    {
        var claims = paths
            .Take(maxClaims)
            .Select((path, index) => DocumentEvidenceHelpers.BuildExecutionPathClaim($"execution-paths#{index + 1}", path, knownStructuralNodeIds))
            .ToList();

        return (new DocumentSection("execution-paths", "Execution Paths", 6, null, claims, [], []), paths.Count > maxClaims);
    }

    private static (DocumentSection, bool Truncated) BuildBusinessProcessesSection(
        BusinessProcess.BusinessProcessResult businessProcesses, int maxClaims, bool includeInferred, bool includeUnknowns)
    {
        var (claims, truncated) = DocumentEvidenceHelpers.BuildBusinessProcessClaims("business-processes", businessProcesses, includeInferred, includeUnknowns, maxClaims);
        return (new DocumentSection("business-processes", "Business Processes", 7, null, claims, [], []), truncated);
    }

    private static (DocumentSection, bool Truncated) BuildConclusionSection(string id, string title, int order, IReadOnlyList<Conclusion> conclusions, int maxClaims)
    {
        var claims = conclusions
            .Take(maxClaims)
            .Select((conclusion, index) => new DocumentClaim($"{id}#{index + 1}", conclusion))
            .ToList();

        return (new DocumentSection(id, title, order, null, claims, [], []), conclusions.Count > maxClaims);
    }

    /// <summary>Placeholder body — <see cref="DocumentGenerationService"/> fills this in from the final, post-validation <see cref="Document"/> so the numbers it reports (evidence coverage, aggregated warnings) reflect validated truth rather than a pre-validation guess.</summary>
    private static DocumentSection BuildPlaceholderSection(string id, string title, int order) =>
        new(id, title, order, "(pending)", [], [], []);
}
