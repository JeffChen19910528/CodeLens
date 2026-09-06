using Pia.AI.BusinessProcess;
using Pia.AI.Context;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using BusinessProcessModel = Pia.AI.BusinessProcess.BusinessProcess;

namespace Pia.AI.Documentation.BusinessFlow;

/// <summary>
/// Phase 7-4A's generator: a pure, no-AI projection of already-validated
/// <see cref="BusinessProcessResult"/> information into an 8-section <see cref="Document"/> plus one
/// Mermaid <see cref="DocumentArtifact"/> per process — a user-facing documentation representation of
/// <see cref="BusinessProcessModel"/>, never a second business-process analysis engine. A fourth,
/// independent <see cref="IDocumentGenerator"/> alongside <see cref="GenericDocumentGenerator"/>/
/// <see cref="SoftwareArchitecture.SoftwareArchitectureDocumentGenerator"/>/
/// <see cref="SoftwareDesign.SoftwareDesignDocumentGenerator"/>, sharing only
/// <see cref="DocumentEvidenceHelpers"/>.
///
/// This phase deliberately establishes no <c>Actor</c>, <c>UseCase</c>, or <c>BusinessRule</c> model
/// — an entry point like <c>OrderController.CreateOrder</c> is shown exactly as that method id, never
/// promoted into "the customer creates an order." <see cref="BusinessProcessStep.Order"/> is never
/// re-sorted; <see cref="BusinessProcess.ExecutionPaths"/> (already-computed
/// <see cref="EvidenceContextPath"/>s) drive the "System Interaction" section and the Mermaid diagram
/// — no new graph traversal exists anywhere in this class.
/// </summary>
public sealed class BusinessFlowDocumentGenerator : IDocumentGenerator
{
    private const string ProcessInputOutputSummary =
        "No process input or output (e.g. an HTTP request, an API response, or user-supplied data) is " +
        "modeled as a distinct fact in the current Knowledge Graph vocabulary, so none is established " +
        "here. This is reported as not established rather than as a negative claim.";

    private const string EvidenceTraceabilitySummary =
        "Every Confirmed/Inferred/Unknown claim in this document carries its own Evidence — one or more " +
        "references back to a specific Knowledge Graph node or edge that SystemUnderstanding already " +
        "validated, and every Mermaid diagram node is backed by the same evidence references named in " +
        "its artifact's evidence list.";

    public Document Generate(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest request)
    {
        var maxClaims = Math.Max(1, request.MaximumClaims);
        var maxSections = Math.Max(1, request.MaximumSections);
        var maxArtifacts = Math.Max(0, request.MaximumArtifacts);
        var structure = understanding.Structure;
        var businessProcesses = understanding.BusinessProcesses;

        var knownStructuralNodeIds = DocumentEvidenceHelpers.KnownStructuralNodeIds(structure);
        var labelByNodeId = DocumentEvidenceHelpers.BuildLabelLookup(structure);
        var evidenceByNodeId = DocumentEvidenceHelpers.BuildNodeEvidenceLookup(structure);

        var built = new List<(DocumentSection Section, bool Truncated)>
        {
            (BuildOverviewSection(businessProcesses), false),
            BuildBusinessProcessesSection(businessProcesses, maxClaims),
            BuildProcessFlowSection(businessProcesses, maxClaims, maxArtifacts, knownStructuralNodeIds, labelByNodeId, evidenceByNodeId),
            BuildSystemInteractionSection(businessProcesses, knownStructuralNodeIds, maxClaims),
            BuildDataEffectsSection(structure, businessProcesses, maxClaims),
            (BuildProcessInputOutputSection(), false),
            BuildProcessLimitationsSection(businessProcesses, understanding, request.IncludeUnknowns, maxClaims),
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
            "document:business-flow", "Business Flow Document", DocumentType.BusinessFlow,
            sections, evidence, [], ValidationStatus.Validated, isTruncated, reasons.Count > 0 ? string.Join("; ", reasons) : null);
    }

    // 1. Business Flow Overview — documentation metadata, count-derived, never a hardcoded process name.
    private static DocumentSection BuildOverviewSection(BusinessProcessResult businessProcesses)
    {
        var summary = businessProcesses.Processes.Count == 0
            ? "No validated business process is currently available to describe. This document contains no new business-process discovery of its own."
            : $"This document describes {businessProcesses.Processes.Count} validated business process(es), " +
              "derived entirely from existing execution-path evidence, in the order and steps SystemUnderstanding already established.";

        return new DocumentSection("business-flow-overview", "Business Flow Overview", 1, summary, [], [], []);
    }

    // 2. Business Processes — process-level overview: name, entry point (derived from the existing
    // deterministic "process:<entryId>" id, never guessed), status, confidence, evidence.
    private static (DocumentSection, bool Truncated) BuildBusinessProcessesSection(BusinessProcessResult businessProcesses, int maxClaims)
    {
        var claims = businessProcesses.Processes
            .Take(maxClaims)
            .Select((process, index) =>
            {
                var entryPoint = DocumentEvidenceHelpers.ExtractEntryPoint(process.Id);
                var conclusion = process.Conclusion;
                var statement = $"{process.Name} (entry point: {entryPoint}). {conclusion.Statement}";

                return new DocumentClaim(
                    $"business-processes#{index + 1}",
                    new Conclusion(statement, conclusion.Status, conclusion.Confidence, conclusion.Evidence, conclusion.Reasoning, conclusion.ValidationStatus, conclusion.Warnings));
            })
            .ToList();

        return (new DocumentSection("business-processes", "Business Processes", 2, null, claims, [], []), businessProcesses.Processes.Count > maxClaims);
    }

    // 3. Process Flow — every step, in the exact authoritative Order BusinessProcessStep already
    // carries; never sorted alphabetically, never discarded for being Unknown. Also attaches one
    // Mermaid flowchart artifact per process with at least one execution path.
    private static (DocumentSection, bool Truncated) BuildProcessFlowSection(
        BusinessProcessResult businessProcesses, int maxClaims, int maxArtifacts,
        IReadOnlySet<string> knownStructuralNodeIds, IReadOnlyDictionary<string, string> labelByNodeId,
        IReadOnlyDictionary<string, SourceEvidence?> evidenceByNodeId)
    {
        var stepClaims = new List<DocumentClaim>();
        var totalSteps = businessProcesses.Processes.Sum(p => p.Steps.Count);

        foreach (var process in businessProcesses.Processes)
        {
            foreach (var step in process.Steps)
            {
                if (stepClaims.Count >= maxClaims)
                {
                    break;
                }

                var statement = $"{process.Name} step {step.Order}: {step.Name}. {step.Conclusion.Statement}";
                var conclusion = step.Conclusion with { Statement = statement };
                stepClaims.Add(new DocumentClaim($"process-flow#{process.Id}-{step.Order}", conclusion));
            }
        }

        var artifacts = new List<DocumentArtifact>();
        foreach (var process in businessProcesses.Processes)
        {
            if (artifacts.Count >= maxArtifacts)
            {
                break;
            }

            var artifact = BuildMermaidArtifact(process, knownStructuralNodeIds, labelByNodeId, evidenceByNodeId);
            if (artifact is not null)
            {
                artifacts.Add(artifact);
            }
        }

        var truncated = totalSteps > maxClaims || businessProcesses.Processes.Count(p => p.ExecutionPaths.Count > 0) > maxArtifacts;
        return (new DocumentSection("process-flow", "Process Flow", 3, null, stepClaims, [], artifacts), truncated);
    }

    // 4. System Interaction — the literal method/SQL/table chain per process, reusing the exact
    // BusinessProcess.ExecutionPaths already computed (no new traversal), same evidence-filtering
    // fix Phase 7-1/7-2/7-3 already established for a path terminating at an uncaptured node kind.
    private static (DocumentSection, bool Truncated) BuildSystemInteractionSection(
        BusinessProcessResult businessProcesses, IReadOnlySet<string> knownStructuralNodeIds, int maxClaims)
    {
        var claims = new List<DocumentClaim>();
        var totalPaths = businessProcesses.Processes.Sum(p => p.ExecutionPaths.Count);

        foreach (var process in businessProcesses.Processes)
        {
            foreach (var path in process.ExecutionPaths)
            {
                if (claims.Count >= maxClaims)
                {
                    break;
                }

                claims.Add(DocumentEvidenceHelpers.BuildExecutionPathClaim($"system-interaction#{process.Id}-{claims.Count + 1}", path, knownStructuralNodeIds));
            }
        }

        return (new DocumentSection("system-interaction", "System Interaction", 4, null, claims, [], []), totalPaths > maxClaims);
    }

    // 5. Data Effects — database access/foreign-key facts touching any process's own execution
    // nodes; a pure set-intersection filter over already-materialized edge lists, never new correlation.
    private static (DocumentSection, bool Truncated) BuildDataEffectsSection(
        StructuralSystemModel structure, BusinessProcessResult businessProcesses, int maxClaims)
    {
        var processNodeIds = businessProcesses.Processes
            .SelectMany(p => p.ExecutionPaths.SelectMany(path => path.NodeIds))
            .ToHashSet(StringComparer.Ordinal);

        var (claims, truncated) = DocumentEvidenceHelpers.BuildProcessScopedDataEffectClaims("data-effects", structure, processNodeIds, maxClaims);
        var summary = claims.Count == 0 ? "No data effects were established for the available business processes." : null;

        return (new DocumentSection("data-effects", "Data Effects", 5, summary, claims, [], []), truncated);
    }

    // 6. Process Input / Output — deliberately conservative; the schema has no input/output fact kind.
    private static DocumentSection BuildProcessInputOutputSection() =>
        new("process-input-output", "Process Input / Output", 6, ProcessInputOutputSummary, [], [], []);

    // 7. Process Limitations and Unknowns — every Unknown process/step conclusion, plus relevant warnings.
    private static (DocumentSection, bool Truncated) BuildProcessLimitationsSection(
        BusinessProcessResult businessProcesses, SystemUnderstanding.SystemUnderstanding understanding, bool includeUnknowns, int maxClaims)
    {
        var unknownConclusions = includeUnknowns
            ? businessProcesses.Processes
                .SelectMany(p => new[] { p.Conclusion }.Concat(p.Steps.Select(s => s.Conclusion)))
                .Where(c => c.Status == ConclusionStatus.Unknown)
                .ToList()
            : [];

        var claims = unknownConclusions
            .Take(maxClaims)
            .Select((conclusion, index) => new DocumentClaim($"process-limitations#{index + 1}", conclusion))
            .ToList();

        var warnings = businessProcesses.Warnings.Concat(understanding.Warnings).Distinct(StringComparer.Ordinal).ToList();
        var summary = warnings.Count == 0 ? null : "Additional limitations affecting this business flow:\n" + string.Join("\n", warnings.Select(w => $"- {w}"));

        return (new DocumentSection("process-limitations-unknowns", "Process Limitations and Unknowns", 7, summary, claims, [], []), unknownConclusions.Count > maxClaims);
    }

    // 8. Evidence and Traceability — explanatory only.
    private static DocumentSection BuildEvidenceTraceabilitySection() =>
        new("evidence-traceability", "Evidence and Traceability", 8, EvidenceTraceabilitySummary, [], [], []);

    /// <summary>
    /// Builds one Mermaid flowchart from the longest already-computed <see cref="EvidenceContextPath"/>
    /// on the process — "longest path" is a trivial <c>OrderByDescending</c> over an already-materialized
    /// list (mirroring the exact selection <c>BusinessProcessInterpretationService</c> already performs
    /// for step ordering), never a new traversal. Node labels come from real captured
    /// <see cref="KnowledgeNode.Label"/> values (falling back to the raw id, never a nicer invented
    /// name); every node's evidence is attached when it is one Structure actually captured.
    /// </summary>
    private static DocumentArtifact? BuildMermaidArtifact(
        BusinessProcessModel process, IReadOnlySet<string> knownStructuralNodeIds,
        IReadOnlyDictionary<string, string> labelByNodeId, IReadOnlyDictionary<string, SourceEvidence?> evidenceByNodeId)
    {
        var primaryPath = process.ExecutionPaths.OrderByDescending(p => p.NodeIds.Count).FirstOrDefault();
        if (primaryPath is null || primaryPath.NodeIds.Count == 0)
        {
            return null;
        }

        var lines = new List<string> { "flowchart TD" };
        for (var i = 0; i < primaryPath.NodeIds.Count; i++)
        {
            var label = labelByNodeId.GetValueOrDefault(primaryPath.NodeIds[i], primaryPath.NodeIds[i]).Replace('"', '\'');
            lines.Add($"    n{i}[\"{label}\"]");
            if (i > 0)
            {
                lines.Add($"    n{i - 1} --> n{i}");
            }
        }

        var evidence = primaryPath.NodeIds
            .Where(knownStructuralNodeIds.Contains)
            .Distinct()
            .Select(id => new DocumentEvidence(EvidenceReference.ForNode(id), labelByNodeId.GetValueOrDefault(id, id), evidenceByNodeId.GetValueOrDefault(id)))
            .ToList();

        return new DocumentArtifact($"business-flow:{process.Id}", $"{process.Name} — Flow Diagram", DocumentArtifactKind.Mermaid, string.Join("\n", lines), evidence, []);
    }

}
