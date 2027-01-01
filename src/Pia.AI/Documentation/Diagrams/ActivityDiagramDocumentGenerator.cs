using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;

namespace Pia.AI.Documentation.Diagrams;

/// <summary>
/// Phase 7-4D-3C's generator: a pure, no-AI, deterministic projection of already-existing
/// control-flow evidence (<see cref="StructuralSystemModel.ControlFlowNodes"/>/
/// <see cref="StructuralSystemModel.ControlFlowEdges"/>, established as the consumption boundary in
/// Phase 7-4D-3B-2C) into evidence-backed Activity Diagrams — a ninth, independent
/// <see cref="IDocumentGenerator"/> alongside <see cref="GenericDocumentGenerator"/>/
/// <see cref="SoftwareArchitecture.SoftwareArchitectureDocumentGenerator"/>/
/// <see cref="SoftwareDesign.SoftwareDesignDocumentGenerator"/>/
/// <see cref="BusinessFlow.BusinessFlowDocumentGenerator"/>/
/// <see cref="BusinessAnalysis.UseCaseDocumentGenerator"/>/
/// <see cref="BusinessAnalysis.BusinessRuleDocumentGenerator"/>/<see cref="SequenceDiagramDocumentGenerator"/>/
/// <see cref="ErdDocumentGenerator"/>, sharing only <see cref="DocumentEvidenceHelpers"/>.
///
/// THE CENTRAL PRINCIPLE: this class never touches <see cref="KnowledgeGraph"/>, Roslyn, or
/// <see cref="StructuralSystemModel.CallRelationships"/>/<c>ExecutionPaths</c> to reconstruct control
/// flow — every Decision/TrueBranch/FalseBranch/Merge/Return element comes exclusively from
/// <see cref="StructuralSystemModel.ControlFlowNodes"/>/<see cref="StructuralSystemModel.ControlFlowEdges"/>,
/// which are themselves a straight pass-through of whatever <c>ControlFlowExtractor</c> (Phase
/// 7-4D-3B-2A) actually found — currently <c>if</c>/<c>if-else</c>/nested-if/merge/return only. A
/// method with only <c>Return</c> evidence and no <c>Decision</c> (like every real method in
/// samples/OrderSystem) produces a diagram that honestly says so; a method with zero control-flow
/// evidence at all produces no diagram entry rather than a fabricated one.
///
/// Diagrams are grouped one-per-method by recovering the owning method id from
/// <c>ControlFlowExtractor</c>'s own <c>"{methodId}#cf:{sequence}"</c> id convention — a plain string
/// parse, never a new traversal. A control-flow *relationship* (Branch/Merge) is always cited as
/// evidence via its two real endpoint <see cref="ControlFlowNode"/> ids (see
/// <see cref="DocumentValidationContext"/>'s own remarks for why an edge-shaped
/// <see cref="EvidenceReference"/> cannot represent a <see cref="ControlFlowEdgeKind"/> at all).
/// </summary>
public sealed class ActivityDiagramDocumentGenerator : IDocumentGenerator
{
    private const string EvidenceTraceabilitySummary =
        "Every Confirmed claim in this document carries its own Evidence — one or more references " +
        "back to a specific control-flow node that SystemUnderstanding already exposes, and every " +
        "Mermaid diagram element is backed by the same evidence references named in its artifact's " +
        "evidence list.";

    private const string UnsupportedConstructsSummary =
        "This document reflects only the control-flow evidence currently extracted: if/if-else/nested-if, " +
        "provable merge points, return/throw statements, while/do-while/for/foreach loops (entry, " +
        "condition where the source has one, body, back-edge, and exit where the source proves one exists), " +
        "try/catch/finally (each catch represented independently with its exception type/filter when " +
        "explicitly declared, and finally correctly reachable from both the try body and every catch body " +
        "regardless of whether they return or throw), and switch statements/switch expressions (each case " +
        "section or arm represented independently with its exact case/pattern/guard text, default and " +
        "discard '_' included honestly, multiple labels sharing one section combined rather than " +
        "duplicated). break/continue/goto case/goto default are not specially recognized — a section ending " +
        "in break still converges correctly, but one ending in continue/goto is not, a narrow documented " +
        "limitation. Neither is a throw *expression* (as opposed to a throw *statement*), nor whether two " +
        "patterns overlap or a set of patterns is exhaustive — this document never attempts compiler-level " +
        "pattern semantics, only what the source literally says.";

    public Document Generate(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest request)
    {
        var maxClaims = Math.Max(1, request.MaximumClaims);
        var maxSections = Math.Max(1, request.MaximumSections);
        var maxArtifacts = Math.Max(0, request.MaximumArtifacts);
        var structure = understanding.Structure;

        var diagrams = ProjectActivityDiagrams(structure);

        var indexes = diagrams.ToDictionary(d => d.MethodId, d => new DiagramIndex(d), StringComparer.Ordinal);

        var built = new List<(DocumentSection Section, bool Truncated)>
        {
            (BuildOverviewSection(diagrams, understanding), false),
            BuildMethodsAnalyzedSection(diagrams, maxClaims, maxArtifacts),
            BuildDecisionsSection(diagrams, maxClaims),
            BuildBranchesSection(diagrams, indexes, maxClaims),
            BuildMergesSection(diagrams, indexes, maxClaims),
            BuildLoopsSection(diagrams, indexes, maxClaims),
            BuildReturnsSection(diagrams, maxClaims),
            BuildThrowsSection(diagrams, maxClaims),
            BuildExceptionHandlingSection(diagrams, indexes, maxClaims),
            BuildSwitchSection(diagrams, indexes, maxClaims),
            (BuildUnknownsLimitationsSection(diagrams, understanding), false),
            (BuildEvidenceTraceabilitySection(), false),
        };

        return DocumentAssembler.Assemble(
            "document:activity-diagrams", "Activity Diagram Document", DocumentType.ActivityDiagram,
            built, maxSections, maxClaims, maxArtifacts);
    }

    /// <summary>The only grouping logic in this class. See the class doc comment for why one diagram per method, recovered by string convention, is safe and sufficient.</summary>
    public static List<ActivityDiagram> ProjectActivityDiagrams(StructuralSystemModel structure)
    {
        // One pass over all edges: an edge belongs to a diagram only when both ends are in it.
        var methodIdByNodeId = structure.ControlFlowNodes
            .DistinctBy(n => n.Id, StringComparer.Ordinal)
            .ToDictionary(n => n.Id, OwningMethodId, StringComparer.Ordinal);
        var edgesByMethodId = structure.ControlFlowEdges
            .Select(e => (Edge: e, Source: methodIdByNodeId.GetValueOrDefault(e.SourceNodeId), Target: methodIdByNodeId.GetValueOrDefault(e.TargetNodeId)))
            .Where(x => x.Source is not null && x.Source == x.Target)
            .ToLookup(x => x.Source!, x => x.Edge, StringComparer.Ordinal);

        var diagrams = new List<ActivityDiagram>();
        foreach (var group in structure.ControlFlowNodes.GroupBy(OwningMethodId).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var nodes = group.OrderBy(n => n.Id, StringComparer.Ordinal).ToList();
            var edges = edgesByMethodId[group.Key]
                .OrderBy(e => e.SourceNodeId, StringComparer.Ordinal).ThenBy(e => e.TargetNodeId, StringComparer.Ordinal).ThenBy(e => e.Kind)
                .ToList();
            var hasBranching = nodes.Any(n => n.Kind == ControlFlowNodeKind.Decision);

            diagrams.Add(new ActivityDiagram(group.Key, nodes, edges, hasBranching));
        }

        return diagrams;
    }

    private static string OwningMethodId(ControlFlowNode node)
    {
        const string marker = "#cf:";
        var index = node.Id.IndexOf(marker, StringComparison.Ordinal);
        return index >= 0 ? node.Id[..index] : node.Id;
    }

    /// <summary>
    /// The real entry point(s) of a diagram — nodes with no incoming edge within this method's own
    /// scope, other than a <see cref="ControlFlowEdgeKind.LoopBack"/> repeat (Phase 8-2). A loop's
    /// own condition/entry node (<c>LoopStart</c> for while/for/foreach) or body
    /// (<c>LoopBody</c> for do-while) is targeted by its own back-edge, which would otherwise hide
    /// it from this purely structural in-degree check even though it is still the construct's real
    /// starting point — excluding only <c>LoopBack</c> specifically (never <c>Branch</c>/<c>Merge</c>)
    /// keeps this a precise fix for cycles, not a broader change to entry-point semantics. Still a
    /// pure fact over already-materialized edges, never a fabricated "Start" node.
    /// </summary>
    private static List<ControlFlowNode> FindEntryNodes(ActivityDiagram diagram)
    {
        var targetIds = diagram.Edges.Where(e => e.Kind != ControlFlowEdgeKind.LoopBack).Select(e => e.TargetNodeId).ToHashSet(StringComparer.Ordinal);
        return diagram.Nodes.Where(n => !targetIds.Contains(n.Id)).ToList();
    }

    // 1. Activity Diagram Overview
    private static DocumentSection BuildOverviewSection(IReadOnlyList<ActivityDiagram> diagrams, SystemUnderstanding.SystemUnderstanding understanding)
    {
        var decisionCount = diagrams.Sum(d => d.Nodes.Count(n => n.Kind == ControlFlowNodeKind.Decision));
        var branchCount = diagrams.Sum(d => d.Edges.Count(e => e.Kind == ControlFlowEdgeKind.Branch));
        var mergeCount = diagrams.Sum(d => d.Nodes.Count(n => n.Kind == ControlFlowNodeKind.Merge));
        // Every extracted loop (while/do-while/for/foreach) produces exactly one LoopBody node —
        // including the degenerate do-while whose body always returns/throws before any condition
        // check exists — so counting LoopBody nodes gives one count per real loop construct, never
        // double-counting the paired LoopStart.
        var loopCount = diagrams.Sum(d => d.Nodes.Count(n => n.Kind == ControlFlowNodeKind.LoopBody));
        var returnCount = diagrams.Sum(d => d.Nodes.Count(n => n.Kind == ControlFlowNodeKind.Return));
        var throwCount = diagrams.Sum(d => d.Nodes.Count(n => n.Kind == ControlFlowNodeKind.Throw));
        var tryCount = diagrams.Sum(d => d.Nodes.Count(n => n.Kind == ControlFlowNodeKind.TryBlock));
        var catchCount = diagrams.Sum(d => d.Nodes.Count(n => n.Kind == ControlFlowNodeKind.CatchBlock));
        var finallyCount = diagrams.Sum(d => d.Nodes.Count(n => n.Kind == ControlFlowNodeKind.Finally));
        var caseBranchCount = diagrams.Sum(d => d.Nodes.Count(n => n.Kind == ControlFlowNodeKind.CaseBranch));
        var noBranchingCount = diagrams.Count(d => !d.HasBranching);

        var summary =
            $"Activity diagrams generated: {diagrams.Count}\n" +
            $"Decisions: {decisionCount}, Branches: {branchCount}, Merges: {mergeCount}, Loops: {loopCount}, " +
            $"Returns: {returnCount}, Throws: {throwCount}, Try: {tryCount}, Catch: {catchCount}, Finally: {finallyCount}, " +
            $"Case branches: {caseBranchCount}\n" +
            $"Methods with control-flow evidence but no branching detected: {noBranchingCount}\n" +
            $"Structural evidence coverage: {understanding.Structure.Summary.NodesWithEvidence}/{understanding.Structure.Summary.TotalNodes} nodes " +
            $"({understanding.Structure.Summary.EvidenceCoveragePercentage}%)." +
            (understanding.IsTruncated ? " Some underlying analysis was bounded/truncated — this is not necessarily complete control-flow coverage." : string.Empty);

        return new DocumentSection("activity-diagram-overview", "Activity Diagram Overview", 1, summary, [], [], []);
    }

    // 2. Methods Analyzed (+ Mermaid flowchart artifacts)
    private static (DocumentSection, bool Truncated) BuildMethodsAnalyzedSection(IReadOnlyList<ActivityDiagram> diagrams, int maxClaims, int maxArtifacts)
    {
        var claims = diagrams
            .Take(maxClaims)
            .Select((diagram, index) =>
            {
                var entryNodes = FindEntryNodes(diagram);
                var entryText = entryNodes.Count > 0 ? string.Join(", ", entryNodes.Select(n => $"{n.Id} ({n.Kind})")) : "(none identified)";
                var branchingText = diagram.HasBranching ? "branching detected" : "no branching detected";
                var statement = $"{diagram.MethodId}: {diagram.Nodes.Count} control-flow node(s), {branchingText}. Entry point(s): {entryText}.";
                var evidence = diagram.Nodes.Select(n => EvidenceReference.ForNode(n.Id)).ToList();

                return new DocumentClaim(
                    $"methods-analyzed#{index + 1}",
                    new Conclusion(statement, ConclusionStatus.Confirmed, Confidence.High, evidence, null, ValidationStatus.Validated, []));
            })
            .ToList();

        var artifacts = diagrams.Take(maxArtifacts).Select(BuildMermaidArtifact).ToList();
        var truncated = diagrams.Count > maxClaims || diagrams.Count > maxArtifacts;

        return (new DocumentSection("methods-analyzed", "Methods Analyzed", 2, null, claims, [], artifacts), truncated);
    }

    // 3. Decisions
    private static (DocumentSection, bool Truncated) BuildDecisionsSection(IReadOnlyList<ActivityDiagram> diagrams, int maxClaims)
    {
        var decisions = diagrams.SelectMany(d => d.Nodes.Where(n => n.Kind == ControlFlowNodeKind.Decision).Select(n => (Diagram: d, Node: n))).ToList();

        var claims = decisions
            .Take(maxClaims)
            .Select((entry, index) =>
            {
                var expression = entry.Node.Condition?.Expression ?? "(condition unavailable)";
                var statement = $"{entry.Diagram.MethodId}: Decision '{entry.Node.Id}' — condition: {expression}";
                return new DocumentClaim(
                    $"decisions#{index + 1}",
                    new Conclusion(statement, ConclusionStatus.Confirmed, Confidence.High, [EvidenceReference.ForNode(entry.Node.Id)], null, ValidationStatus.Validated, []));
            })
            .ToList();

        return (new DocumentSection("decisions", "Decisions", 3, null, claims, [], []), decisions.Count > maxClaims);
    }

    // 4. Branches
    private static (DocumentSection, bool Truncated) BuildBranchesSection(
        IReadOnlyList<ActivityDiagram> diagrams, IReadOnlyDictionary<string, DiagramIndex> indexes, int maxClaims)
    {
        var branches = diagrams.SelectMany(d => d.Edges.Where(e => e.Kind == ControlFlowEdgeKind.Branch).Select(e => (Diagram: d, Edge: e))).ToList();

        var claims = branches
            .Take(maxClaims)
            .Select((entry, index) =>
            {
                var targetNode = indexes[entry.Diagram.MethodId].Node(entry.Edge.TargetNodeId);
                var branchLabel = targetNode?.Kind.ToString() ?? "Branch";
                var statement = $"{entry.Diagram.MethodId}: {entry.Edge.SourceNodeId} branches to {entry.Edge.TargetNodeId} ({branchLabel}).";
                return new DocumentClaim(
                    $"branches#{index + 1}",
                    new Conclusion(statement, ConclusionStatus.Confirmed, Confidence.High,
                        [EvidenceReference.ForNode(entry.Edge.SourceNodeId), EvidenceReference.ForNode(entry.Edge.TargetNodeId)], null, ValidationStatus.Validated, []));
            })
            .ToList();

        return (new DocumentSection("branches", "Branches", 4, null, claims, [], []), branches.Count > maxClaims);
    }

    // 5. Merges
    private static (DocumentSection, bool Truncated) BuildMergesSection(
        IReadOnlyList<ActivityDiagram> diagrams, IReadOnlyDictionary<string, DiagramIndex> indexes, int maxClaims)
    {
        var merges = diagrams.SelectMany(d => d.Nodes.Where(n => n.Kind == ControlFlowNodeKind.Merge).Select(n => (Diagram: d, Node: n))).ToList();

        var claims = merges
            .Take(maxClaims)
            .Select((entry, index) =>
            {
                var convergingEdges = indexes[entry.Diagram.MethodId].Incoming[entry.Node.Id].Where(e => e.Kind == ControlFlowEdgeKind.Merge).ToList();
                var sources = convergingEdges.Count > 0 ? string.Join(", ", convergingEdges.Select(e => e.SourceNodeId)) : "(none)";
                var statement = $"{entry.Diagram.MethodId}: Merge '{entry.Node.Id}' converges from: {sources}.";
                var evidence = new List<EvidenceReference> { EvidenceReference.ForNode(entry.Node.Id) }
                    .Concat(convergingEdges.Select(e => EvidenceReference.ForNode(e.SourceNodeId)))
                    .ToList();

                return new DocumentClaim($"merges#{index + 1}", new Conclusion(statement, ConclusionStatus.Confirmed, Confidence.High, evidence, null, ValidationStatus.Validated, []));
            })
            .ToList();

        return (new DocumentSection("merges", "Merges", 5, null, claims, [], []), merges.Count > maxClaims);
    }

    // 6. Loops
    private static (DocumentSection, bool Truncated) BuildLoopsSection(
        IReadOnlyList<ActivityDiagram> diagrams, IReadOnlyDictionary<string, DiagramIndex> indexes, int maxClaims)
    {
        var loops = diagrams.SelectMany(d => d.Nodes.Where(n => n.Kind == ControlFlowNodeKind.LoopBody).Select(n => (Diagram: d, Node: n))).ToList();

        var claims = loops
            .Take(maxClaims)
            .Select((entry, index) =>
            {
                var diagramIndex = indexes[entry.Diagram.MethodId];
                var outgoing = diagramIndex.Outgoing[entry.Node.Id];
                var incoming = diagramIndex.Incoming[entry.Node.Id];
                var hasBackEdge = outgoing.Concat(incoming).Any(e => e.Kind == ControlFlowEdgeKind.LoopBack);
                // Diagram nodes are ordered by id, so the smallest matching id is the first in diagram order.
                var loopStart = outgoing.Concat(incoming)
                    .Where(e => e.Kind is ControlFlowEdgeKind.Branch or ControlFlowEdgeKind.LoopBack)
                    .Select(e => diagramIndex.Node(e.SourceNodeId == entry.Node.Id ? e.TargetNodeId : e.SourceNodeId))
                    .Where(n => n?.Kind == ControlFlowNodeKind.LoopStart)
                    .MinBy(n => n!.Id, StringComparer.Ordinal);
                var conditionText = loopStart?.Condition?.Expression is { } expr ? $"condition: {expr}" : "no explicit source condition (e.g. foreach, or the body always terminates)";
                var backEdgeText = hasBackEdge ? "has a back-edge (may repeat)" : "no back-edge (the body always returns/throws, or the loop never repeats)";
                var statement = $"{entry.Diagram.MethodId}: Loop body '{entry.Node.Id}' — {conditionText}; {backEdgeText}.";

                var evidence = new List<EvidenceReference> { EvidenceReference.ForNode(entry.Node.Id) };
                if (loopStart is not null)
                {
                    evidence.Add(EvidenceReference.ForNode(loopStart.Id));
                }

                return new DocumentClaim($"loops#{index + 1}", new Conclusion(statement, ConclusionStatus.Confirmed, Confidence.High, evidence, null, ValidationStatus.Validated, []));
            })
            .ToList();

        return (new DocumentSection("loops", "Loops", 6, null, claims, [], []), loops.Count > maxClaims);
    }

    // 7. Returns
    private static (DocumentSection, bool Truncated) BuildReturnsSection(IReadOnlyList<ActivityDiagram> diagrams, int maxClaims)
    {
        var returns = diagrams.SelectMany(d => d.Nodes.Where(n => n.Kind == ControlFlowNodeKind.Return).Select(n => (Diagram: d, Node: n))).ToList();

        var claims = returns
            .Take(maxClaims)
            .Select((entry, index) => new DocumentClaim(
                $"returns#{index + 1}",
                new Conclusion($"{entry.Diagram.MethodId}: Return '{entry.Node.Id}' (terminal).", ConclusionStatus.Confirmed, Confidence.High,
                    [EvidenceReference.ForNode(entry.Node.Id)], null, ValidationStatus.Validated, [])))
            .ToList();

        return (new DocumentSection("returns", "Returns", 7, null, claims, [], []), returns.Count > maxClaims);
    }

    // 8. Throws
    private static (DocumentSection, bool Truncated) BuildThrowsSection(IReadOnlyList<ActivityDiagram> diagrams, int maxClaims)
    {
        var throwNodes = diagrams.SelectMany(d => d.Nodes.Where(n => n.Kind == ControlFlowNodeKind.Throw).Select(n => (Diagram: d, Node: n))).ToList();

        var claims = throwNodes
            .Take(maxClaims)
            .Select((entry, index) => new DocumentClaim(
                $"throws#{index + 1}",
                new Conclusion($"{entry.Diagram.MethodId}: Throw '{entry.Node.Id}' (terminal).", ConclusionStatus.Confirmed, Confidence.High,
                    [EvidenceReference.ForNode(entry.Node.Id)], null, ValidationStatus.Validated, [])))
            .ToList();

        return (new DocumentSection("throws", "Throws", 8, null, claims, [], []), throwNodes.Count > maxClaims);
    }

    // 9. Exception Handling (Phase 8-7) — TryBlock/CatchBlock/Finally, one claim per try region.
    private static (DocumentSection, bool Truncated) BuildExceptionHandlingSection(
        IReadOnlyList<ActivityDiagram> diagrams, IReadOnlyDictionary<string, DiagramIndex> indexes, int maxClaims)
    {
        var tryBlocks = diagrams.SelectMany(d => d.Nodes.Where(n => n.Kind == ControlFlowNodeKind.TryBlock).Select(n => (Diagram: d, Node: n))).ToList();

        var claims = tryBlocks
            .Take(maxClaims)
            .Select((entry, index) =>
            {
                var diagramIndex = indexes[entry.Diagram.MethodId];
                var exceptionEdges = diagramIndex.Outgoing[entry.Node.Id].Where(e => e.Kind == ControlFlowEdgeKind.ExceptionPath).ToList();
                var catchNodes = exceptionEdges
                    .Select(e => diagramIndex.Node(e.TargetNodeId))
                    .Where(n => n is not null)
                    .Select(n => n!)
                    .ToList();

                var catchText = catchNodes.Count > 0
                    ? string.Join(", ", catchNodes.Select(c => c.Condition?.Expression ?? "(unspecified exception type)"))
                    : "(none)";

                var finallyNode = diagramIndex.Outgoing[entry.Node.Id]
                    .Where(e => e.Kind == ControlFlowEdgeKind.Branch)
                    .Select(e => diagramIndex.Node(e.TargetNodeId))
                    .FirstOrDefault(n => n?.Kind == ControlFlowNodeKind.Finally);

                var finallyText = finallyNode is not null ? $"finally: {finallyNode.Id}" : "no finally clause";
                var statement = $"{entry.Diagram.MethodId}: Try '{entry.Node.Id}' — catch clause(s): {catchText}; {finallyText}.";

                var evidence = new List<EvidenceReference> { EvidenceReference.ForNode(entry.Node.Id) };
                evidence.AddRange(catchNodes.Select(c => EvidenceReference.ForNode(c.Id)));
                if (finallyNode is not null)
                {
                    evidence.Add(EvidenceReference.ForNode(finallyNode.Id));
                }

                return new DocumentClaim($"exception-handling#{index + 1}", new Conclusion(statement, ConclusionStatus.Confirmed, Confidence.High, evidence, null, ValidationStatus.Validated, []));
            })
            .ToList();

        return (new DocumentSection("exception-handling", "Exception Handling", 9, null, claims, [], []), tryBlocks.Count > maxClaims);
    }

    // 10. Switch / Pattern Matching (Phase 8-9) — one claim per switch Decision (a Decision with at
    // least one outgoing Branch edge to a CaseBranch, distinguishing it from an if's Decision, which
    // never has one).
    private static (DocumentSection, bool Truncated) BuildSwitchSection(
        IReadOnlyList<ActivityDiagram> diagrams, IReadOnlyDictionary<string, DiagramIndex> indexes, int maxClaims)
    {
        var switchDecisions = diagrams
            .SelectMany(d => d.Nodes.Where(n => n.Kind == ControlFlowNodeKind.Decision).Select(n => (Diagram: d, Node: n)))
            .Where(entry => indexes[entry.Diagram.MethodId].Outgoing[entry.Node.Id].Any(e => e.Kind == ControlFlowEdgeKind.Branch
                && indexes[entry.Diagram.MethodId].Node(e.TargetNodeId)?.Kind == ControlFlowNodeKind.CaseBranch))
            .ToList();

        var claims = switchDecisions
            .Take(maxClaims)
            .Select((entry, index) =>
            {
                var diagramIndex = indexes[entry.Diagram.MethodId];
                var caseBranches = diagramIndex.Outgoing[entry.Node.Id]
                    .Where(e => e.Kind == ControlFlowEdgeKind.Branch)
                    .Select(e => diagramIndex.Node(e.TargetNodeId))
                    .Where(n => n?.Kind == ControlFlowNodeKind.CaseBranch)
                    .Select(n => n!)
                    .ToList();

                var hasDefault = caseBranches.Any(c => c.Condition?.Expression is "default" or "_");
                var caseText = string.Join("; ", caseBranches.Select(c => c.Condition?.Expression ?? "(unspecified case)"));
                var statement = $"{entry.Diagram.MethodId}: Switch/pattern-match '{entry.Node.Id}' on {entry.Node.Condition?.Expression ?? "(expression unavailable)"} — " +
                    $"case(s): {caseText}; default/discard present: {(hasDefault ? "yes" : "no, not fabricated")}.";

                var evidence = new List<EvidenceReference> { EvidenceReference.ForNode(entry.Node.Id) };
                evidence.AddRange(caseBranches.Select(c => EvidenceReference.ForNode(c.Id)));

                return new DocumentClaim($"switch#{index + 1}", new Conclusion(statement, ConclusionStatus.Confirmed, Confidence.High, evidence, null, ValidationStatus.Validated, []));
            })
            .ToList();

        return (new DocumentSection("switch", "Switch / Pattern Matching", 10, null, claims, [], []), switchDecisions.Count > maxClaims);
    }

    // 11. Unknowns and Limitations
    private static DocumentSection BuildUnknownsLimitationsSection(IReadOnlyList<ActivityDiagram> diagrams, SystemUnderstanding.SystemUnderstanding understanding)
    {
        var noBranching = diagrams.Where(d => !d.HasBranching).ToList();
        var lines = new List<string> { UnsupportedConstructsSummary };

        if (noBranching.Count > 0)
        {
            lines.Add(
                $"{noBranching.Count} method(s) have control-flow evidence but no Decision was found — only Return " +
                $"(or otherwise non-branching) evidence exists for: {string.Join(", ", noBranching.Select(d => d.MethodId))}.");
        }

        if (diagrams.Count == 0)
        {
            lines.Add("No control-flow evidence was found in the analyzed scope — this reflects the current, limited extractor coverage, not proof the source contains no possible control flow.");
        }

        lines.AddRange(understanding.Warnings);
        var distinctLines = lines.Distinct(StringComparer.Ordinal).ToList();

        var summary = "Additional limitations affecting this Activity Diagram document:\n" + string.Join("\n", distinctLines.Select(w => $"- {w}"));
        return new DocumentSection("unknowns-limitations", "Unknowns and Limitations", 11, summary, [], [], []);
    }

    // 12. Evidence and Traceability
    private static DocumentSection BuildEvidenceTraceabilitySection() =>
        new("evidence-traceability", "Evidence and Traceability", 12, EvidenceTraceabilitySummary, [], [], []);

    private static DocumentArtifact BuildMermaidArtifact(ActivityDiagram diagram)
    {
        var aliasByNodeId = diagram.Nodes.Select((n, index) => (n.Id, Alias: $"N{index}")).ToDictionary(x => x.Id, x => x.Alias, StringComparer.Ordinal);

        var lines = new List<string> { "flowchart TD" };
        foreach (var node in diagram.Nodes)
        {
            var alias = aliasByNodeId[node.Id];
            var shape = node.Kind switch
            {
                ControlFlowNodeKind.Decision => $"{alias}{{\"{Sanitize(node.Condition?.Expression ?? "Decision")}\"}}",
                ControlFlowNodeKind.LoopStart => $"{alias}{{\"{Sanitize(node.Condition?.Expression ?? "Loop")}\"}}",
                ControlFlowNodeKind.Return => $"{alias}((Return))",
                ControlFlowNodeKind.Throw => $"{alias}((Throw))",
                ControlFlowNodeKind.CatchBlock => $"{alias}[[\"Catch: {Sanitize(node.Condition?.Expression ?? "any")}\"]]",
                ControlFlowNodeKind.CaseBranch => $"{alias}[/\"{Sanitize(node.Condition?.Expression ?? "case")}\"/]",
                _ => $"{alias}[{node.Kind}]",
            };
            lines.Add($"    {shape}");
        }

        var index = new DiagramIndex(diagram);
        foreach (var edge in diagram.Edges)
        {
            if (!aliasByNodeId.TryGetValue(edge.SourceNodeId, out var sourceAlias) || !aliasByNodeId.TryGetValue(edge.TargetNodeId, out var targetAlias))
            {
                continue;
            }

            var label = EdgeLabel(index, edge);
            lines.Add(label is not null ? $"    {sourceAlias} -->|{label}| {targetAlias}" : $"    {sourceAlias} --> {targetAlias}");
        }

        var content = string.Join("\n", lines);

        var evidence = diagram.Nodes
            .Select(n => new DocumentEvidence(EvidenceReference.ForNode(n.Id), n.Kind.ToString(), n.Evidence))
            .ToList();

        return new DocumentArtifact($"activity:{diagram.MethodId}", $"{diagram.MethodId} — Activity Diagram", DocumentArtifactKind.Mermaid, content, evidence, []);
    }

    /// <summary>
    /// Every label is derived mechanically from the edge's real <see cref="ControlFlowEdgeKind"/> or
    /// its target node's real <see cref="ControlFlowNodeKind"/> — never a guessed or
    /// business-interpreted label. "Yes"/"No" for a Branch landing on TrueBranch/FalseBranch;
    /// "Repeat"/"Exit" for a loop's LoopBack/LoopExit edge (Phase 8-2); "Exception" for a
    /// try-to-catch ExceptionPath edge (Phase 8-7) — a syntactic possibility the source structure
    /// proves, never a claim that the exception will actually occur; no label for an ordinary,
    /// unambiguous entry (e.g. a Branch into LoopBody, LoopStart, or Finally).
    /// </summary>
    private static string? EdgeLabel(DiagramIndex index, ControlFlowEdge edge)
    {
        if (edge.Kind == ControlFlowEdgeKind.LoopBack)
        {
            return "Repeat";
        }

        if (edge.Kind == ControlFlowEdgeKind.LoopExit)
        {
            return "Exit";
        }

        if (edge.Kind == ControlFlowEdgeKind.ExceptionPath)
        {
            return "Exception";
        }

        if (edge.Kind != ControlFlowEdgeKind.Branch)
        {
            return null;
        }

        var targetKind = index.Node(edge.TargetNodeId)?.Kind;
        return targetKind switch
        {
            ControlFlowNodeKind.TrueBranch => "Yes",
            ControlFlowNodeKind.FalseBranch => "No",
            _ => null,
        };
    }

    /// <summary>Constant-time node and adjacency lookups for one diagram; edge order within each bucket matches the diagram's.</summary>
    private sealed class DiagramIndex(ActivityDiagram diagram)
    {
        private readonly Dictionary<string, ControlFlowNode> _nodesById =
            diagram.Nodes.DistinctBy(n => n.Id, StringComparer.Ordinal).ToDictionary(n => n.Id, StringComparer.Ordinal);

        public ILookup<string, ControlFlowEdge> Outgoing { get; } = diagram.Edges.ToLookup(e => e.SourceNodeId, StringComparer.Ordinal);

        public ILookup<string, ControlFlowEdge> Incoming { get; } = diagram.Edges.ToLookup(e => e.TargetNodeId, StringComparer.Ordinal);

        public ControlFlowNode? Node(string id) => _nodesById.GetValueOrDefault(id);
    }

    private static string Sanitize(string label) => label.Replace('"', '\'').Replace('\n', ' ');
}
