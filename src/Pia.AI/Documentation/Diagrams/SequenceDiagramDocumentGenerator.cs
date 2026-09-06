using Pia.AI.BusinessProcess;
using Pia.AI.Context;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using BusinessProcessModel = Pia.AI.BusinessProcess.BusinessProcess;

namespace Pia.AI.Documentation.Diagrams;

/// <summary>
/// Phase 7-4D-1's generator: a pure, no-AI, deterministic projection of already-existing
/// <see cref="EvidenceContextPath"/>s into evidence-backed <see cref="SequenceDiagram"/>s plus one
/// Mermaid <c>sequenceDiagram</c> <see cref="DocumentArtifact"/> per diagram — a seventh, independent
/// <see cref="IDocumentGenerator"/> alongside <see cref="GenericDocumentGenerator"/>/
/// <see cref="SoftwareArchitecture.SoftwareArchitectureDocumentGenerator"/>/
/// <see cref="SoftwareDesign.SoftwareDesignDocumentGenerator"/>/
/// <see cref="BusinessFlow.BusinessFlowDocumentGenerator"/>/
/// <see cref="BusinessAnalysis.UseCaseDocumentGenerator"/>/
/// <see cref="BusinessAnalysis.BusinessRuleDocumentGenerator"/>, sharing only
/// <see cref="DocumentEvidenceHelpers"/>.
///
/// THE CENTRAL PRINCIPLE: <c>ExecutionPath → SequenceDiagram</c> is a visualization projection, never
/// a second analysis engine. This class performs no graph traversal of its own — it only ever
/// iterates a <see cref="BusinessProcess.BusinessProcess.ExecutionPaths"/> list that
/// <see cref="BusinessProcessInterpretationService"/> already computed (itself reusing Phase 6-2's
/// <c>KnowledgeGraphContextBuilder</c>), and looks up the single real edge connecting two nodes that
/// already appear adjacent in that path (<see cref="DocumentEvidenceHelpers.BuildEdgeLookup"/>) — it
/// never searches for a path, a call chain, or a relationship that isn't already given.
///
/// Participant resolution: a <c>Method</c>/<c>Constructor</c> node resolves to its declaring type via
/// <see cref="DocumentEvidenceHelpers.BuildDeclaringOwnerLookup"/> (Phase 7-3's own
/// <c>Declares</c>-edge projection, reused verbatim) when one is known, otherwise the method node
/// itself is the participant — never a fabricated owner. A <c>SqlStatement</c> node is never its own
/// participant (Phase 7-4D-1 "SQL STATEMENT PARTICIPANTS") — it is folded into the message between
/// the calling participant and the real database object the statement's own <c>Writes</c>/<c>Reads</c>
/// edge targets, with the operation word read directly from the statement's own
/// <see cref="KnowledgeNode.Label"/> (e.g. <c>"Insert dbo.Orders"</c> → <c>"INSERT"</c>) — never
/// inferred from a method name. <c>Parameter</c>/<c>Column</c> nodes are never participants either
/// (Phase 7-4D-1 "PARTICIPANT GRANULARITY"/"DATABASE PARTICIPANT GRANULARITY") — a path that reduces
/// to zero real participants after this filtering simply produces no diagram, which is an honest
/// omission, never a fabricated one.
///
/// A genuinely unresolved call (a real <c>Calls</c> edge whose <c>TargetId</c> is <c>null</c>) at the
/// tail of a path becomes exactly one message to a single "Unknown" participant, carrying the real
/// edge as its evidence with <see cref="ConclusionStatus.Unknown"/> — never a guessed target name.
/// </summary>
public sealed class SequenceDiagramDocumentGenerator : IDocumentGenerator
{
    private const string UnknownParticipantId = "unknown";

    private const string EvidenceTraceabilitySummary =
        "Every Confirmed/Inferred/Unknown claim in this document carries its own Evidence — one or more " +
        "references back to a specific Knowledge Graph node or edge that SystemUnderstanding already " +
        "validated, and every Mermaid diagram node/message is backed by the same evidence references " +
        "named in its artifact's evidence list.";

    public Document Generate(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest request)
    {
        var maxClaims = Math.Max(1, request.MaximumClaims);
        var maxSections = Math.Max(1, request.MaximumSections);
        var maxArtifacts = Math.Max(0, request.MaximumArtifacts);
        var structure = understanding.Structure;
        var businessProcesses = understanding.BusinessProcesses;

        var diagrams = ProjectSequenceDiagrams(structure, businessProcesses);

        var built = new List<(DocumentSection Section, bool Truncated)>
        {
            (BuildOverviewSection(diagrams, understanding), false),
            BuildParticipantsSection(diagrams, maxClaims),
            BuildInteractionSequenceSection(diagrams, maxClaims, maxArtifacts),
            BuildDatabaseInteractionsSection(diagrams, maxClaims),
            BuildRelatedUseCasesSection(diagrams, maxClaims),
            BuildRelatedBusinessProcessesSection(diagrams, maxClaims),
            BuildExecutionPathsSection(diagrams, maxClaims),
            BuildUnknownsLimitationsSection(diagrams, businessProcesses, understanding, request.IncludeUnknowns, maxClaims),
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
            "document:sequence-diagrams", "Sequence Diagram Document", DocumentType.SequenceDiagram,
            sections, evidence, [], ValidationStatus.Validated, isTruncated, reasons.Count > 0 ? string.Join("; ", reasons) : null);
    }

    /// <summary>
    /// The only path-to-diagram derivation logic in this class. Builds at most one
    /// <see cref="SequenceDiagram"/> per <see cref="EvidenceContextPath"/>, drops any diagram with
    /// zero messages (an honest "nothing to visualize here", e.g. a parameter-terminal path) — a
    /// single-participant self-call is still kept, per Phase 7-4D-1 "SELF CALL" — then deduplicates
    /// diagrams that reduce to an identical participant/
    /// message sequence after filtering (several raw paths — e.g. one ending at a table, another
    /// continuing to one of that table's columns — legitimately collapse to the same visible
    /// interaction) — keeping the first (lowest path-index) occurrence, which is deterministic because
    /// <see cref="BusinessProcess.BusinessProcess.ExecutionPaths"/> is itself already deterministic.
    /// </summary>
    public static List<SequenceDiagram> ProjectSequenceDiagrams(StructuralSystemModel structure, BusinessProcessResult businessProcesses)
    {
        var nodeKindLookup = DocumentEvidenceHelpers.BuildNodeKindLookup(structure);
        var labelLookup = DocumentEvidenceHelpers.BuildLabelLookup(structure);
        var typeIds = structure.Types.Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        var ownerLookup = DocumentEvidenceHelpers.BuildDeclaringOwnerLookup(structure.Declarations, typeIds);
        var edgeLookup = DocumentEvidenceHelpers.BuildEdgeLookup(structure.CallRelationships.Concat(structure.DatabaseAccess));
        var unresolvedCallsBySource = structure.CallRelationships
            .Where(e => e.Kind == KnowledgeEdgeKind.Calls && e.TargetId is null)
            .GroupBy(e => e.SourceId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var diagrams = new List<SequenceDiagram>();
        foreach (var process in businessProcesses.Processes)
        {
            for (var pathIndex = 0; pathIndex < process.ExecutionPaths.Count; pathIndex++)
            {
                var diagram = BuildDiagramForPath(
                    process, pathIndex, process.ExecutionPaths[pathIndex],
                    nodeKindLookup, labelLookup, ownerLookup, edgeLookup, unresolvedCallsBySource);
                if (diagram is not null)
                {
                    diagrams.Add(diagram);
                }
            }
        }

        var seenSignatures = new HashSet<string>(StringComparer.Ordinal);
        var deduplicated = new List<SequenceDiagram>();
        foreach (var diagram in diagrams)
        {
            var signature =
                string.Join("|", diagram.Participants.Select(p => p.Id)) + "::" +
                string.Join("|", diagram.Messages.Select(m => $"{m.FromParticipantId}>{m.ToParticipantId}:{m.Label}"));
            if (seenSignatures.Add(signature))
            {
                deduplicated.Add(diagram);
            }
        }

        return deduplicated;
    }

    private static SequenceDiagram? BuildDiagramForPath(
        BusinessProcessModel process, int pathIndex, EvidenceContextPath path,
        IReadOnlyDictionary<string, KnowledgeNodeKind> nodeKindLookup, IReadOnlyDictionary<string, string> labelLookup,
        IReadOnlyDictionary<string, string> ownerLookup, IReadOnlyDictionary<(string, string?), KnowledgeEdge> edgeLookup,
        IReadOnlyDictionary<string, KnowledgeEdge> unresolvedCallsBySource)
    {
        var relevant = path.NodeIds
            .Where(id => nodeKindLookup.TryGetValue(id, out var kind) && kind is not (KnowledgeNodeKind.Parameter or KnowledgeNodeKind.Column))
            .ToList();
        if (relevant.Count == 0)
        {
            return null;
        }

        string ResolveParticipantId(string nodeId) =>
            nodeKindLookup[nodeId] is KnowledgeNodeKind.Method or KnowledgeNodeKind.Constructor
                ? ownerLookup.GetValueOrDefault(nodeId, nodeId)
                : nodeId;

        var participants = new List<SequenceParticipant>();
        var participantIds = new HashSet<string>(StringComparer.Ordinal);
        var messages = new List<SequenceMessage>();

        void EnsureParticipant(string participantId)
        {
            if (!participantIds.Add(participantId))
            {
                return;
            }

            // participantId is always itself a real, already-known node id — either the resolved
            // declaring type/database object, or (when no owner is known) the original method node —
            // so its own label/kind is looked up directly, never the raw path node that resolved to it.
            var kind = nodeKindLookup[participantId];
            var label = labelLookup.GetValueOrDefault(participantId, participantId);
            participants.Add(new SequenceParticipant(
                participantId, label, participantId, kind,
                new Conclusion($"{kind} '{label}' participates in this interaction sequence.", ConclusionStatus.Confirmed, Confidence.High,
                    [EvidenceReference.ForNode(participantId)], null, ValidationStatus.Validated, [])));
        }

        string? previousParticipantId = null;
        string? previousRawNodeId = null;
        var i = 0;

        while (i < relevant.Count)
        {
            var nodeId = relevant[i];
            var kind = nodeKindLookup[nodeId];

            if (kind == KnowledgeNodeKind.SqlStatement)
            {
                if (i + 1 < relevant.Count && previousParticipantId is not null)
                {
                    var targetNodeId = relevant[i + 1];
                    var targetParticipantId = ResolveParticipantId(targetNodeId);
                    EnsureParticipant(targetParticipantId);

                    var dbEdge = edgeLookup.GetValueOrDefault((nodeId, targetNodeId));
                    var operation = ExtractOperation(labelLookup.GetValueOrDefault(nodeId, string.Empty));
                    var messageLabel = operation ?? "database interaction";
                    var status = dbEdge is not null ? ConclusionStatus.Confirmed : ConclusionStatus.Unknown;
                    var confidence = dbEdge?.Confidence ?? Confidence.Unknown;
                    var edgeEvidence = dbEdge is not null
                        ? new List<EvidenceReference> { EvidenceReference.ForEdge(dbEdge.SourceId, dbEdge.TargetId, dbEdge.Kind) }
                        : [];

                    messages.Add(new SequenceMessage(
                        previousParticipantId, targetParticipantId, messageLabel,
                        new Conclusion($"{previousParticipantId} -> {targetParticipantId}: {messageLabel}", status, confidence, edgeEvidence, null, ValidationStatus.Validated, [])));

                    previousParticipantId = targetParticipantId;
                    previousRawNodeId = targetNodeId;
                    i += 2;
                    continue;
                }

                i += 1;
                continue;
            }

            var participantId = ResolveParticipantId(nodeId);
            EnsureParticipant(participantId);

            if (previousParticipantId is not null && previousRawNodeId is not null)
            {
                var edge = edgeLookup.GetValueOrDefault((previousRawNodeId, nodeId));
                var label = $"{labelLookup.GetValueOrDefault(nodeId, nodeId)}()";
                var status = edge is not null ? ConclusionStatus.Confirmed : ConclusionStatus.Unknown;
                var confidence = edge?.Confidence ?? Confidence.Unknown;
                var edgeEvidence = edge is not null
                    ? new List<EvidenceReference> { EvidenceReference.ForEdge(edge.SourceId, edge.TargetId, edge.Kind) }
                    : [];

                messages.Add(new SequenceMessage(
                    previousParticipantId, participantId, label,
                    new Conclusion($"{previousParticipantId} -> {participantId}: {label}", status, confidence, edgeEvidence, null, ValidationStatus.Validated, [])));
            }

            previousParticipantId = participantId;
            previousRawNodeId = nodeId;
            i += 1;
        }

        if (previousRawNodeId is not null && unresolvedCallsBySource.TryGetValue(previousRawNodeId, out var unresolvedEdge))
        {
            if (participantIds.Add(UnknownParticipantId))
            {
                participants.Add(new SequenceParticipant(
                    UnknownParticipantId, "Unknown", null, null,
                    new Conclusion("An unresolved call target could not be identified from existing evidence.", ConclusionStatus.Unknown, Confidence.Unknown, [], null, ValidationStatus.Validated, [])));
            }

            messages.Add(new SequenceMessage(
                previousParticipantId!, UnknownParticipantId, "unresolved call",
                new Conclusion($"{previousParticipantId} -> Unknown: unresolved call", ConclusionStatus.Unknown, Confidence.Unknown,
                    [EvidenceReference.ForEdge(unresolvedEdge.SourceId, unresolvedEdge.TargetId, unresolvedEdge.Kind)], null, ValidationStatus.Validated, [])));
        }

        // A self-call (A -> A, Phase 7-4D-1 "SELF CALL") legitimately has only one participant and
        // must still be preserved — only zero messages (nothing to visualize at all, e.g. a
        // parameter-terminal path) makes a diagram not worth producing.
        if (messages.Count == 0)
        {
            return null;
        }

        var evidence = participants.SelectMany(p => p.Conclusion.Evidence)
            .Concat(messages.SelectMany(m => m.Conclusion.Evidence))
            .Distinct()
            .ToList();

        return new SequenceDiagram(
            $"sequence:{process.Id}:{pathIndex}", $"{process.Name} — Path {pathIndex}",
            participants, messages, DocumentEvidenceHelpers.BuildUseCaseId(process.Id), process.Id, evidence, [], false);
    }

    /// <summary>Reads the operation word directly off a real <c>SqlStatement</c> node's own <see cref="KnowledgeNode.Label"/> (<c>"{Operation} {Table}"</c> or bare <c>"{Operation}"</c> — see <c>KnowledgeGraphBuilder.AddSqlStatements</c>) — never inferred from a method name. Returns <c>null</c> for an unclassifiable/"Unknown" statement so the caller can fall back to the honest generic label.</summary>
    private static string? ExtractOperation(string sqlStatementLabel)
    {
        var firstWord = sqlStatementLabel.Split(' ', 2)[0];
        return string.IsNullOrEmpty(firstWord) || firstWord.Equals("Unknown", StringComparison.OrdinalIgnoreCase)
            ? null
            : firstWord.ToUpperInvariant();
    }

    // 1. Sequence Diagram Overview
    private static DocumentSection BuildOverviewSection(IReadOnlyList<SequenceDiagram> diagrams, SystemUnderstanding.SystemUnderstanding understanding)
    {
        var participantCount = diagrams.SelectMany(d => d.Participants).Select(p => p.Id).Distinct().Count();
        var messageCount = diagrams.Sum(d => d.Messages.Count);
        var unresolvedCount = diagrams.Sum(d => d.Messages.Count(m => m.ToParticipantId == UnknownParticipantId));
        var pathCount = diagrams.Count;

        var summary =
            $"Sequence diagrams generated: {diagrams.Count}\n" +
            $"Distinct participants: {participantCount}, Messages: {messageCount}, Execution paths visualized: {pathCount}\n" +
            $"Unresolved interactions: {unresolvedCount}\n" +
            $"Structural evidence coverage: {understanding.Structure.Summary.NodesWithEvidence}/{understanding.Structure.Summary.TotalNodes} nodes " +
            $"({understanding.Structure.Summary.EvidenceCoveragePercentage}%)." +
            (understanding.IsTruncated ? " Some underlying analysis was bounded/truncated — this is not necessarily complete runtime coverage." : string.Empty);

        return new DocumentSection("sequence-diagram-overview", "Sequence Diagram Overview", 1, summary, [], [], []);
    }

    // 2. Participants
    private static (DocumentSection, bool Truncated) BuildParticipantsSection(IReadOnlyList<SequenceDiagram> diagrams, int maxClaims)
    {
        var allParticipants = diagrams.SelectMany(d => d.Participants)
            .GroupBy(p => p.Id, StringComparer.Ordinal)
            .Select(g => g.First())
            .ToList();

        var claims = allParticipants
            .Take(maxClaims)
            .Select((participant, index) =>
            {
                var statement = $"{participant.Label} (id: {participant.Id}). {participant.Conclusion.Statement}";
                return new DocumentClaim($"participants#{index + 1}", participant.Conclusion with { Statement = statement });
            })
            .ToList();

        return (new DocumentSection("participants", "Participants", 2, null, claims, [], []), allParticipants.Count > maxClaims);
    }

    // 3. Interaction Sequence (+ Mermaid sequenceDiagram artifacts)
    private static (DocumentSection, bool Truncated) BuildInteractionSequenceSection(IReadOnlyList<SequenceDiagram> diagrams, int maxClaims, int maxArtifacts)
    {
        var allMessages = diagrams.SelectMany(d => d.Messages.Select((m, index) => (Diagram: d, Message: m, Index: index))).ToList();

        var claims = allMessages
            .Take(maxClaims)
            .Select((entry, index) => new DocumentClaim($"interaction-sequence#{index + 1}", entry.Message.Conclusion))
            .ToList();

        var artifacts = diagrams.Take(maxArtifacts).Select(BuildMermaidArtifact).ToList();
        var truncated = allMessages.Count > maxClaims || diagrams.Count > maxArtifacts;

        return (new DocumentSection("interaction-sequence", "Interaction Sequence", 3, null, claims, [], artifacts), truncated);
    }

    // 4. Database Interactions
    private static (DocumentSection, bool Truncated) BuildDatabaseInteractionsSection(IReadOnlyList<SequenceDiagram> diagrams, int maxClaims)
    {
        var databaseMessages = diagrams
            .SelectMany(d => d.Messages.Where(m => d.Participants.FirstOrDefault(p => p.Id == m.ToParticipantId)?.Kind is KnowledgeNodeKind.Table or KnowledgeNodeKind.View))
            .ToList();

        var claims = databaseMessages
            .Take(maxClaims)
            .Select((message, index) => new DocumentClaim($"database-interactions#{index + 1}", message.Conclusion))
            .ToList();

        var summary = claims.Count == 0 ? "No database interaction was established for the available sequence diagrams." : null;
        return (new DocumentSection("database-interactions", "Database Interactions", 4, summary, claims, [], []), databaseMessages.Count > maxClaims);
    }

    // 5. Related Use Cases
    private static (DocumentSection, bool Truncated) BuildRelatedUseCasesSection(IReadOnlyList<SequenceDiagram> diagrams, int maxClaims)
    {
        var claims = diagrams
            .Take(maxClaims)
            .Select((diagram, index) => new DocumentClaim(
                $"related-use-cases#{index + 1}",
                new Conclusion($"Sequence diagram '{diagram.Id}' relates to Use Case '{diagram.UseCaseId}'.", ConclusionStatus.Confirmed, Confidence.High,
                    diagram.Evidence.Take(1).ToList(), null, ValidationStatus.Validated, [])))
            .ToList();

        return (new DocumentSection("related-use-cases", "Related Use Cases", 5, null, claims, [], []), diagrams.Count > maxClaims);
    }

    // 6. Related Business Processes
    private static (DocumentSection, bool Truncated) BuildRelatedBusinessProcessesSection(IReadOnlyList<SequenceDiagram> diagrams, int maxClaims)
    {
        var claims = diagrams
            .Take(maxClaims)
            .Select((diagram, index) => new DocumentClaim(
                $"related-business-processes#{index + 1}",
                new Conclusion($"Sequence diagram '{diagram.Id}' relates to Business Process '{diagram.BusinessProcessId}'.", ConclusionStatus.Confirmed, Confidence.High,
                    diagram.Evidence.Take(1).ToList(), null, ValidationStatus.Validated, [])))
            .ToList();

        return (new DocumentSection("related-business-processes", "Related Business Processes", 6, null, claims, [], []), diagrams.Count > maxClaims);
    }

    // 7. Execution Paths
    private static (DocumentSection, bool Truncated) BuildExecutionPathsSection(IReadOnlyList<SequenceDiagram> diagrams, int maxClaims)
    {
        var claims = diagrams
            .Take(maxClaims)
            .Select((diagram, index) =>
            {
                var pathText = string.Join(" -> ", diagram.Participants.Select(p => p.Label));
                return new DocumentClaim(
                    $"execution-paths#{index + 1}",
                    new Conclusion($"{diagram.Id}: {pathText}", ConclusionStatus.Confirmed, Confidence.High, diagram.Evidence, null, ValidationStatus.Validated, []));
            })
            .ToList();

        return (new DocumentSection("execution-paths", "Execution Paths", 7, null, claims, [], []), diagrams.Count > maxClaims);
    }

    // 8. Unknowns and Limitations
    private static (DocumentSection, bool Truncated) BuildUnknownsLimitationsSection(
        IReadOnlyList<SequenceDiagram> diagrams, BusinessProcessResult businessProcesses, SystemUnderstanding.SystemUnderstanding understanding, bool includeUnknowns, int maxClaims)
    {
        var unknownConclusions = new List<Conclusion>();
        if (includeUnknowns)
        {
            unknownConclusions.AddRange(diagrams.SelectMany(d => d.Messages).Select(m => m.Conclusion).Where(c => c.Status == ConclusionStatus.Unknown));
            unknownConclusions.AddRange(diagrams.SelectMany(d => d.Participants).Select(p => p.Conclusion).Where(c => c.Status == ConclusionStatus.Unknown));
        }

        var claims = unknownConclusions
            .Take(maxClaims)
            .Select((conclusion, index) => new DocumentClaim($"unknowns-limitations#{index + 1}", conclusion))
            .ToList();

        var warnings = businessProcesses.Warnings.Concat(understanding.Warnings).Distinct(StringComparer.Ordinal).ToList();
        var summary = warnings.Count == 0 ? null : "Additional limitations affecting these sequence diagrams:\n" + string.Join("\n", warnings.Select(w => $"- {w}"));

        return (new DocumentSection("unknowns-limitations", "Unknowns and Limitations", 8, summary, claims, [], []), unknownConclusions.Count > maxClaims);
    }

    // 9. Evidence and Traceability
    private static DocumentSection BuildEvidenceTraceabilitySection() =>
        new("evidence-traceability", "Evidence and Traceability", 9, EvidenceTraceabilitySummary, [], [], []);

    private static DocumentArtifact BuildMermaidArtifact(SequenceDiagram diagram)
    {
        var aliasById = diagram.Participants
            .Select((p, index) => (p.Id, Alias: $"p{index}"))
            .ToDictionary(x => x.Id, x => x.Alias, StringComparer.Ordinal);

        var lines = new List<string> { "sequenceDiagram" };
        lines.AddRange(diagram.Participants.Select(p => $"    participant {aliasById[p.Id]} as {Sanitize(p.Label)}"));
        lines.AddRange(diagram.Messages.Select(m => $"    {aliasById[m.FromParticipantId]}->>{aliasById[m.ToParticipantId]}: {Sanitize(m.Label)}"));

        var content = string.Join("\n", lines);

        var evidence = diagram.Participants.SelectMany(p => p.Conclusion.Evidence)
            .Concat(diagram.Messages.SelectMany(m => m.Conclusion.Evidence))
            .Select(reference => new DocumentEvidence(
                reference,
                reference.NodeId ?? $"{reference.EdgeSourceId} -> {reference.EdgeTargetId ?? "(unresolved)"}",
                null))
            .ToList();

        return new DocumentArtifact(diagram.Id, $"{diagram.Name} — Sequence Diagram", DocumentArtifactKind.Mermaid, content, evidence, []);
    }

    private static string Sanitize(string label) => label.Replace(':', '_').Replace('\n', ' ');
}
