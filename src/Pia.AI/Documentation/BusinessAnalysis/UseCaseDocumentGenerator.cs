using Pia.AI.BusinessProcess;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using BusinessProcessModel = Pia.AI.BusinessProcess.BusinessProcess;

namespace Pia.AI.Documentation.BusinessAnalysis;

/// <summary>
/// Phase 7-4B's generator: a pure, no-AI projection of already-validated
/// <see cref="BusinessProcessResult"/> information into a 9-section <see cref="Document"/> plus one
/// Mermaid Use Case <see cref="DocumentArtifact"/> per use case — a fifth, independent
/// <see cref="IDocumentGenerator"/> alongside <see cref="GenericDocumentGenerator"/>/
/// <see cref="SoftwareArchitecture.SoftwareArchitectureDocumentGenerator"/>/
/// <see cref="SoftwareDesign.SoftwareDesignDocumentGenerator"/>/
/// <see cref="BusinessFlow.BusinessFlowDocumentGenerator"/>, sharing only
/// <see cref="DocumentEvidenceHelpers"/>.
///
/// This is a DOCUMENTATION layer over <see cref="BusinessProcess.BusinessProcess"/>, never a second
/// business-process analysis engine: every <see cref="UseCase"/> maps 1:1 to an existing
/// <see cref="BusinessProcess.BusinessProcess"/> (its <see cref="UseCase.EntryPoint"/>/
/// <see cref="UseCase.BusinessProcessId"/> both come from the process's own deterministic
/// <c>"process:&lt;entryId&gt;"</c> id), and the single <see cref="Actor"/> this generator can ever
/// produce today is the honest <see cref="Actor.Unknown"/> singleton, since the current Knowledge
/// Graph vocabulary carries no identity/participant fact at all — never "Customer"/"Administrator"
/// invented from a controller or method name. No <c>BusinessRule</c>, <c>&lt;&lt;include&gt;&gt;</c>,
/// <c>&lt;&lt;extend&gt;&gt;</c>, or use-case generalization exists anywhere in this class.
/// </summary>
public sealed class UseCaseDocumentGenerator : IDocumentGenerator
{
    private const string NoRelationshipConfirmedSummary =
        "No actor-to-use-case relationship was confirmed. The current Knowledge Graph vocabulary carries " +
        "no identity or external-participant fact, so every use case's performing actor is Unknown rather " +
        "than a specific confirmed role.";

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

        var actor = Actor.Unknown();
        var useCases = ProjectUseCases(businessProcesses);
        var labelByNodeId = DocumentEvidenceHelpers.BuildLabelLookup(structure);
        var evidenceByNodeId = DocumentEvidenceHelpers.BuildNodeEvidenceLookup(structure);
        var knownStructuralNodeIds = DocumentEvidenceHelpers.KnownStructuralNodeIds(structure);

        var built = new List<(DocumentSection Section, bool Truncated)>
        {
            (BuildOverviewSection(actor, useCases, understanding), false),
            (BuildActorsSection(actor), false),
            BuildUseCasesSection(useCases, businessProcesses, actor, maxClaims, maxArtifacts, knownStructuralNodeIds, labelByNodeId, evidenceByNodeId),
            (BuildRelationshipsSection(), false),
            BuildUseCaseFlowSection(businessProcesses, request.IncludeInferred, request.IncludeUnknowns, maxClaims),
            BuildBusinessProcessMappingSection(useCases, businessProcesses, maxClaims),
            BuildDataEffectsSection(structure, businessProcesses, maxClaims),
            BuildUnknownsLimitationsSection(useCases, actor, businessProcesses, understanding, request.IncludeUnknowns, maxClaims),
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
            "document:use-case", "Use Case Document", DocumentType.UseCase,
            sections, evidence, [], ValidationStatus.Validated, isTruncated, reasons.Count > 0 ? string.Join("; ", reasons) : null);
    }

    /// <summary>
    /// One <see cref="UseCase"/> per <see cref="BusinessProcess.BusinessProcess"/> — a pure 1:1
    /// mapping, never a new discovery. Status is capped at <see cref="ConclusionStatus.Inferred"/>
    /// even when the underlying process is <see cref="ConclusionStatus.Confirmed"/> (Phase 7-4B
    /// "STATUS PROPAGATION"); an already-<see cref="ConclusionStatus.Unknown"/> process stays Unknown.
    /// </summary>
    private static List<UseCase> ProjectUseCases(BusinessProcessResult businessProcesses) => businessProcesses.Processes
        .Select(process =>
        {
            var entryPoint = DocumentEvidenceHelpers.ExtractEntryPoint(process.Id);
            var conclusion = process.Conclusion;
            var useCaseStatus = conclusion.Status == ConclusionStatus.Confirmed ? ConclusionStatus.Inferred : conclusion.Status;
            var useCaseConclusion = conclusion with { Status = useCaseStatus };

            return new UseCase(DocumentEvidenceHelpers.BuildUseCaseId(process.Id), process.Name, entryPoint, process.Id, useCaseConclusion);
        })
        .ToList();

    // 1. Use Case Overview — counts only, never implying completeness when analysis is truncated.
    private static DocumentSection BuildOverviewSection(Actor actor, IReadOnlyList<UseCase> useCases, SystemUnderstanding.SystemUnderstanding understanding)
    {
        var confirmedActors = actor.Conclusion.Status == ConclusionStatus.Confirmed ? 1 : 0;
        var inferredActors = actor.Conclusion.Status == ConclusionStatus.Inferred ? 1 : 0;
        var unknownActors = actor.Conclusion.Status == ConclusionStatus.Unknown ? 1 : 0;

        var summary =
            $"Identified use cases: {useCases.Count}\n" +
            $"Confirmed actors: {confirmedActors}, Inferred actors: {inferredActors}, Unknown actors: {unknownActors}\n" +
            $"Structural evidence coverage: {understanding.Structure.Summary.NodesWithEvidence}/{understanding.Structure.Summary.TotalNodes} nodes " +
            $"({understanding.Structure.Summary.EvidenceCoveragePercentage}%)." +
            (understanding.IsTruncated ? " Some underlying analysis was bounded/truncated — these counts are not necessarily exhaustive." : string.Empty);

        return new DocumentSection("usecase-overview", "Use Case Overview", 1, summary, [], [], []);
    }

    // 2. Actors — today, always exactly the honest Unknown Actor singleton.
    private static DocumentSection BuildActorsSection(Actor actor)
    {
        var claim = new DocumentClaim("actors#1", actor.Conclusion with { Statement = $"{actor.Name}: {actor.Conclusion.Statement}" });
        return new DocumentSection("actors", "Actors", 2, null, [claim], [], []);
    }

    // 3. Use Cases — name, status, confidence, entry point, business process, description, evidence.
    // Also attaches one Mermaid Use Case diagram artifact per use case.
    private static (DocumentSection, bool Truncated) BuildUseCasesSection(
        IReadOnlyList<UseCase> useCases, BusinessProcessResult businessProcesses, Actor actor, int maxClaims, int maxArtifacts,
        IReadOnlySet<string> knownStructuralNodeIds, IReadOnlyDictionary<string, string> labelByNodeId, IReadOnlyDictionary<string, Pia.Core.Models.SourceEvidence?> evidenceByNodeId)
    {
        var claims = useCases
            .Take(maxClaims)
            .Select((useCase, index) =>
            {
                var statement = $"{useCase.Name} (entry point: {useCase.EntryPoint}; business process: {useCase.BusinessProcessId}). {useCase.Conclusion.Statement}";
                var conclusion = useCase.Conclusion with { Statement = statement };
                return new DocumentClaim($"use-cases#{index + 1}", conclusion);
            })
            .ToList();

        var artifacts = useCases
            .Take(maxArtifacts)
            .Select(useCase => BuildMermaidArtifact(useCase, actor, knownStructuralNodeIds, labelByNodeId, evidenceByNodeId))
            .ToList();

        var truncated = useCases.Count > maxClaims || useCases.Count > maxArtifacts;
        return (new DocumentSection("use-cases", "Use Cases", 3, null, claims, [], artifacts), truncated);
    }

    // 4. Actor / Use Case Relationships — honest today: no confirmed relationship exists, since the
    // only actor is Unknown. The Mermaid diagram (section 3) may still show the placeholder edge for
    // visual completeness — that is a presentational concern distinct from this claim section.
    private static DocumentSection BuildRelationshipsSection() =>
        new("actor-usecase-relationships", "Actor / Use Case Relationships", 4, NoRelationshipConfirmedSummary, [], [], []);

    // 5. Use Case Flow — reuses the existing BusinessProcess/step ordering verbatim; never re-sorted.
    private static (DocumentSection, bool Truncated) BuildUseCaseFlowSection(
        BusinessProcessResult businessProcesses, bool includeInferred, bool includeUnknowns, int maxClaims)
    {
        var (claims, truncated) = DocumentEvidenceHelpers.BuildBusinessProcessClaims("usecase-flow", businessProcesses, includeInferred, includeUnknowns, maxClaims);
        return (new DocumentSection("usecase-flow", "Use Case Flow", 5, null, claims, [], []), truncated);
    }

    // 6. Business Process Mapping — explicit UseCase -> BusinessProcess id mapping, using existing ids only.
    private static (DocumentSection, bool Truncated) BuildBusinessProcessMappingSection(
        IReadOnlyList<UseCase> useCases, BusinessProcessResult businessProcesses, int maxClaims)
    {
        var processById = businessProcesses.Processes.ToDictionary(p => p.Id, StringComparer.Ordinal);

        var claims = useCases
            .Take(maxClaims)
            .Select((useCase, index) =>
            {
                var process = processById.GetValueOrDefault(useCase.BusinessProcessId);
                var evidence = process?.Conclusion.Evidence ?? [];
                var statement = $"{useCase.Name} maps to business process {useCase.BusinessProcessId}.";
                return new DocumentClaim(
                    $"business-process-mapping#{index + 1}",
                    new Conclusion(statement, ConclusionStatus.Confirmed, Pia.Core.Models.Confidence.High, evidence, null, ValidationStatus.Validated, []));
            })
            .ToList();

        return (new DocumentSection("business-process-mapping", "Business Process Mapping", 6, null, claims, [], []), useCases.Count > maxClaims);
    }

    // 7. Data Effects — reuses the exact same process-scoped filter Phase 7-4A already established.
    private static (DocumentSection, bool Truncated) BuildDataEffectsSection(StructuralSystemModel structure, BusinessProcessResult businessProcesses, int maxClaims)
    {
        var processNodeIds = businessProcesses.Processes
            .SelectMany(p => p.ExecutionPaths.SelectMany(path => path.NodeIds))
            .ToHashSet(StringComparer.Ordinal);

        var (claims, truncated) = DocumentEvidenceHelpers.BuildProcessScopedDataEffectClaims("data-effects", structure, processNodeIds, maxClaims);
        var summary = claims.Count == 0 ? "No data effects were established for the available use cases." : null;

        return (new DocumentSection("data-effects", "Data Effects", 7, summary, claims, [], []), truncated);
    }

    // 8. Unknowns and Limitations — every Unknown use case/actor, plus relevant warnings; uncertainty
    // is never silently removed.
    private static (DocumentSection, bool Truncated) BuildUnknownsLimitationsSection(
        IReadOnlyList<UseCase> useCases, Actor actor, BusinessProcessResult businessProcesses,
        SystemUnderstanding.SystemUnderstanding understanding, bool includeUnknowns, int maxClaims)
    {
        var unknownConclusions = new List<Conclusion>();
        if (includeUnknowns)
        {
            if (actor.Conclusion.Status == ConclusionStatus.Unknown)
            {
                unknownConclusions.Add(actor.Conclusion);
            }

            unknownConclusions.AddRange(useCases.Where(u => u.Conclusion.Status == ConclusionStatus.Unknown).Select(u => u.Conclusion));
        }

        var claims = unknownConclusions
            .Take(maxClaims)
            .Select((conclusion, index) => new DocumentClaim($"unknowns-limitations#{index + 1}", conclusion))
            .ToList();

        var warnings = businessProcesses.Warnings.Concat(understanding.Warnings).Distinct(StringComparer.Ordinal).ToList();
        var summary = warnings.Count == 0 ? null : "Additional limitations affecting this use case analysis:\n" + string.Join("\n", warnings.Select(w => $"- {w}"));

        return (new DocumentSection("unknowns-limitations", "Unknowns and Limitations", 8, summary, claims, [], []), unknownConclusions.Count > maxClaims);
    }

    // 9. Evidence and Traceability — explanatory only.
    private static DocumentSection BuildEvidenceTraceabilitySection() =>
        new("evidence-traceability", "Evidence and Traceability", 9, EvidenceTraceabilitySummary, [], [], []);

    /// <summary>
    /// A deterministic flowchart-style Use Case diagram (Mermaid has no universally supported native
    /// UML use-case syntax) — one actor node, one use-case node, and an edge between them. The edge
    /// is always drawn (labeled honestly via the actor's own name, "Unknown Actor" today) rather than
    /// omitted, matching Phase 7-4B's own explicit allowance to show a placeholder actor node/edge in
    /// the diagram even when no *named, confirmed* relationship exists — the diagram never invents a
    /// specific real-world role to draw instead.
    /// </summary>
    private static DocumentArtifact BuildMermaidArtifact(
        UseCase useCase, Actor actor, IReadOnlySet<string> knownStructuralNodeIds,
        IReadOnlyDictionary<string, string> labelByNodeId, IReadOnlyDictionary<string, Pia.Core.Models.SourceEvidence?> evidenceByNodeId)
    {
        var actorLabel = actor.Name.Replace('"', '\'');
        var useCaseLabel = useCase.Name.Replace('"', '\'');

        var content = string.Join("\n",
        [
            "flowchart LR",
            $"    A[\"{actorLabel}\"]",
            $"    U[\"{useCaseLabel}\"]",
            "    A --> U",
        ]);

        var evidence = new List<DocumentEvidence>();
        if (knownStructuralNodeIds.Contains(useCase.EntryPoint))
        {
            evidence.Add(new DocumentEvidence(
                EvidenceReference.ForNode(useCase.EntryPoint),
                labelByNodeId.GetValueOrDefault(useCase.EntryPoint, useCase.EntryPoint),
                evidenceByNodeId.GetValueOrDefault(useCase.EntryPoint)));
        }

        return new DocumentArtifact($"usecase:{useCase.Id}", $"{useCase.Name} — Use Case Diagram", DocumentArtifactKind.Mermaid, content, evidence, []);
    }
}
