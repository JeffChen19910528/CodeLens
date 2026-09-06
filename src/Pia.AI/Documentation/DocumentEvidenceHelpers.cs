using Pia.AI.BusinessProcess;
using Pia.AI.Context;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;

namespace Pia.AI.Documentation;

/// <summary>
/// Shared, small pieces of claim-construction logic reused by every <see cref="IDocumentGenerator"/>
/// (Phase 7-1's <see cref="GenericDocumentGenerator"/> and Phase 7-2's
/// <see cref="SoftwareArchitecture.SoftwareArchitectureDocumentGenerator"/>) — extracted specifically
/// so a second generator never has to duplicate the parameter-node evidence-filtering fix or the
/// business-process claim projection. Nothing here performs new analysis: every method is a pure
/// function over already-validated <see cref="StructuralSystemModel"/>/<see cref="BusinessProcessResult"/>
/// data.
/// </summary>
internal static class DocumentEvidenceHelpers
{
    /// <summary>
    /// Every node id from the "main" structural kinds (excluding <see cref="StructuralSystemModel.Parameters"/>
    /// — Phase 7-3 added that list, but a parameter node is still deliberately excluded here, since
    /// an execution path terminating at one is a real, valid graph fact that isn't meaningful
    /// *execution* evidence). Callers use this to filter execution-path *evidence* citations, not to
    /// decide what a path may contain.
    /// </summary>
    public static HashSet<string> KnownStructuralNodeIds(StructuralSystemModel structure) => structure.SourceFiles
        .Concat(structure.Namespaces).Concat(structure.Types).Concat(structure.Methods)
        .Concat(structure.DatabaseObjects).Concat(structure.SqlStatements)
        .Select(n => n.Id)
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// A member-id → declaring-owner-id lookup built from <see cref="StructuralSystemModel.Declarations"/>
    /// (Phase 7-3) — a single pass over an already-materialized edge list, never a graph traversal.
    /// Used for both "declaring type of a method/property/field" (pass the set of known type ids as
    /// <paramref name="validOwnerIds"/>) and "declaring method of a parameter" (pass the set of known
    /// method ids). The first `Declares`/`HasParameter` edge whose source is a valid owner wins,
    /// which is deterministic because <c>Declarations</c> is itself already sorted.
    /// </summary>
    public static Dictionary<string, string> BuildDeclaringOwnerLookup(IReadOnlyList<KnowledgeEdge> declarations, IReadOnlySet<string> validOwnerIds)
    {
        var lookup = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var edge in declarations)
        {
            if (edge.TargetId is null || !validOwnerIds.Contains(edge.SourceId))
            {
                continue;
            }

            lookup.TryAdd(edge.TargetId, edge.SourceId);
        }

        return lookup;
    }

    /// <summary>One claim per execution path, citing only the subset of path nodes Structure actually captured (the full path text is still shown) — see <see cref="KnownStructuralNodeIds"/>.</summary>
    public static DocumentClaim BuildExecutionPathClaim(string id, EvidenceContextPath path, IReadOnlySet<string> knownStructuralNodeIds) =>
        new(id, new Conclusion(
            "Execution path: " + string.Join(" -> ", path.NodeIds),
            ConclusionStatus.Confirmed, Confidence.High,
            path.NodeIds.Where(knownStructuralNodeIds.Contains).Select(EvidenceReference.ForNode).ToList(),
            null, ValidationStatus.Validated, []));

    /// <summary>
    /// One claim per process (and, in the same authoritative order the process itself already
    /// carries — Phase 6-6-4B's own step ordering is never re-derived here) one claim per step,
    /// filtered by <paramref name="includeInferred"/>/<paramref name="includeUnknowns"/> and capped
    /// at <paramref name="maxClaims"/>.
    /// </summary>
    public static (List<DocumentClaim> Claims, bool Truncated) BuildBusinessProcessClaims(
        string idPrefix, BusinessProcessResult businessProcesses, bool includeInferred, bool includeUnknowns, int maxClaims)
    {
        var candidates = businessProcesses.Processes
            .SelectMany(p => new[] { p.Conclusion }.Concat(p.Steps.Select(s => s.Conclusion)))
            .Where(c => ShouldInclude(c.Status, includeInferred, includeUnknowns))
            .ToList();

        var claims = candidates
            .Take(maxClaims)
            .Select((conclusion, index) => new DocumentClaim($"{idPrefix}#{index + 1}", conclusion))
            .ToList();

        return (claims, candidates.Count > maxClaims);
    }

    public static bool ShouldInclude(ConclusionStatus status, bool includeInferred, bool includeUnknowns) => status switch
    {
        ConclusionStatus.Inferred => includeInferred,
        ConclusionStatus.Unknown => includeUnknowns,
        _ => true,
    };

    /// <summary>
    /// One claim per edge, always proposing <see cref="ConclusionStatus.Confirmed"/> and leaving
    /// <see cref="DocumentValidator"/>'s existing unresolved-edge rule to correct any edge whose
    /// target is genuinely null — shared by every generator that projects a raw
    /// <see cref="KnowledgeEdge"/> list (dependencies, calls, database access, foreign keys,
    /// declarations) so none of them keeps its own copy of this one-line claim shape.
    /// </summary>
    public static (List<DocumentClaim> Claims, bool Truncated) BuildEdgeClaims(string idPrefix, IReadOnlyList<KnowledgeEdge> edges, int maxClaims)
    {
        var claims = edges
            .Take(maxClaims)
            .Select((edge, index) => new DocumentClaim(
                $"{idPrefix}#{index + 1}",
                new Conclusion(
                    $"{edge.SourceId} {edge.Kind} {edge.TargetId ?? "(unresolved)"}.",
                    ConclusionStatus.Confirmed, edge.Confidence,
                    [EvidenceReference.ForEdge(edge.SourceId, edge.TargetId, edge.Kind)], null, ValidationStatus.Validated, [])))
            .ToList();

        return (claims, edges.Count > maxClaims);
    }

    /// <summary>One claim per node, always Confirmed with a single node-evidence reference — shared by every generator that projects a raw <see cref="KnowledgeNode"/> list.</summary>
    public static (List<DocumentClaim> Claims, bool Truncated) BuildNodeClaims(string idPrefix, IReadOnlyList<KnowledgeNode> nodes, int maxClaims)
    {
        var claims = nodes
            .Take(maxClaims)
            .Select((node, index) => new DocumentClaim(
                $"{idPrefix}#{index + 1}",
                new Conclusion(
                    $"{node.Kind} '{node.Label}' exists ({node.Id}).",
                    ConclusionStatus.Confirmed, Confidence.High,
                    [EvidenceReference.ForNode(node.Id)], null, ValidationStatus.Validated, [])))
            .ToList();

        return (claims, nodes.Count > maxClaims);
    }

    /// <summary>
    /// Recovers the entry-point node id from <see cref="BusinessProcess"/>'s own deterministic
    /// <c>"process:&lt;entryId&gt;"</c> id convention (Phase 6-6-4B) — never guessed from the
    /// process's name. Shared by every generator that needs to display a process's entry point
    /// (Phase 7-4A's Business Flow, Phase 7-4B's Use Case).
    /// </summary>
    public static string ExtractEntryPoint(string processId) =>
        processId.StartsWith("process:", StringComparison.Ordinal) ? processId["process:".Length..] : processId;

    /// <summary>
    /// The deterministic <c>"usecase:&lt;processId&gt;"</c> id convention a <see cref="BusinessProcess"/>'s
    /// corresponding <see cref="BusinessAnalysis.UseCase"/> always uses (Phase 7-4B) — shared so a
    /// second generator (Phase 7-4C's Business Rule) can reference the same use case id without
    /// rediscovering or duplicating the convention.
    /// </summary>
    public static string BuildUseCaseId(string processId) => $"usecase:{processId}";

    /// <summary>
    /// Resolves a possibly-column-level id (e.g. <c>"dbo.Orders.CustomerId"</c>) back to its owning
    /// table/view id (e.g. <c>"dbo.Orders"</c>) by checking against the real, already-known
    /// <see cref="StructuralSystemModel.DatabaseObjects"/> ids — never a guess. Returns the id itself
    /// when it is already a known table id, and <c>null</c> when neither the id itself nor its
    /// longest dot-separated prefix is a known database object (e.g. a schema-only id, or an id from
    /// a different, unrelated vocabulary). Used to correlate a column-level <c>ForeignKey</c> edge
    /// with the table-level <c>Writes</c> edges already used for Data Effects (Phase 7-4C).
    /// </summary>
    public static string? OwningTableId(string? id, IReadOnlySet<string> tableIds)
    {
        if (id is null)
        {
            return null;
        }

        if (tableIds.Contains(id))
        {
            return id;
        }

        var lastDot = id.LastIndexOf('.');
        if (lastDot < 0)
        {
            return null;
        }

        var candidate = id[..lastDot];
        return tableIds.Contains(candidate) ? candidate : null;
    }

    /// <summary>Every node <see cref="StructuralSystemModel"/> captured, across every kind — the union source for the label/evidence lookups below.</summary>
    private static IEnumerable<KnowledgeNode> AllNodes(StructuralSystemModel structure) => structure.SourceFiles
        .Concat(structure.Namespaces).Concat(structure.Types).Concat(structure.Methods)
        .Concat(structure.DatabaseObjects).Concat(structure.SqlStatements)
        .Concat(structure.Properties).Concat(structure.Fields).Concat(structure.Parameters);

    /// <summary>A node-id → real captured <see cref="KnowledgeNode.Label"/> lookup, for Mermaid diagram node text that must never be a nicer invented name.</summary>
    public static Dictionary<string, string> BuildLabelLookup(StructuralSystemModel structure) =>
        AllNodes(structure).GroupBy(n => n.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Label, StringComparer.Ordinal);

    /// <summary>A node-id → real captured <see cref="SourceEvidence"/> lookup, for attaching genuine file/line traceability to a Mermaid diagram node's <see cref="DocumentEvidence"/>.</summary>
    public static Dictionary<string, SourceEvidence?> BuildNodeEvidenceLookup(StructuralSystemModel structure) =>
        AllNodes(structure).GroupBy(n => n.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Evidence, StringComparer.Ordinal);

    /// <summary>
    /// Database access/foreign-key facts touching any of the given (already-known) execution node
    /// ids — a pure set-intersection filter over already-materialized edge lists, never new
    /// correlation or traversal. Shared by every generator that needs "data effects for this set of
    /// processes" (Phase 7-4A's Business Flow, Phase 7-4B's Use Case).
    /// </summary>
    public static (List<DocumentClaim> Claims, bool Truncated) BuildProcessScopedDataEffectClaims(
        string idPrefix, StructuralSystemModel structure, IReadOnlySet<string> processNodeIds, int maxClaims)
    {
        var relevantAccess = structure.DatabaseAccess
            .Where(e => processNodeIds.Contains(e.SourceId) || (e.TargetId is not null && processNodeIds.Contains(e.TargetId)))
            .ToList();
        var relevantForeignKeys = structure.ForeignKeys
            .Where(e => processNodeIds.Contains(e.SourceId) || (e.TargetId is not null && processNodeIds.Contains(e.TargetId)))
            .ToList();

        var (accessClaims, accessTruncated) = BuildEdgeClaims($"{idPrefix}#access", relevantAccess, maxClaims);
        var (fkClaims, fkTruncated) = BuildEdgeClaims($"{idPrefix}#fk", relevantForeignKeys, maxClaims);

        return (accessClaims.Concat(fkClaims).ToList(), accessTruncated || fkTruncated);
    }

    /// <summary>A node-id → real captured <see cref="KnowledgeNode.Kind"/> lookup — the third leg alongside <see cref="BuildLabelLookup"/>/<see cref="BuildNodeEvidenceLookup"/>, needed by a generator that must tell a <c>Method</c> node apart from a <c>SqlStatement</c>/<c>Table</c>/<c>Parameter</c> node without re-deriving it (Phase 7-4D-1).</summary>
    public static Dictionary<string, KnowledgeNodeKind> BuildNodeKindLookup(StructuralSystemModel structure) =>
        AllNodes(structure).GroupBy(n => n.Id, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First().Kind, StringComparer.Ordinal);

    /// <summary>
    /// A (sourceId, targetId) → edge lookup built once from already-materialized edge lists — a
    /// single pass, never a graph traversal. Used to look up the real edge connecting two nodes that
    /// already appear adjacent to each other in an existing <see cref="EvidenceContextPath"/> (Phase
    /// 7-4D-1's Sequence Diagram generator) — never to discover a new path or a new relationship.
    /// </summary>
    public static Dictionary<(string SourceId, string? TargetId), KnowledgeEdge> BuildEdgeLookup(IEnumerable<KnowledgeEdge> edges) =>
        edges.GroupBy(e => (e.SourceId, e.TargetId)).ToDictionary(g => g.Key, g => g.First());
}
