using Pia.AI.BusinessProcess;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using BusinessProcessModel = Pia.AI.BusinessProcess.BusinessProcess;

namespace Pia.AI.Documentation.BusinessAnalysis;

/// <summary>
/// Phase 7-4C's generator: a pure, no-AI, deterministic projection of already-validated
/// <see cref="StructuralSystemModel"/>/<see cref="BusinessProcessResult"/> data into a 10-section
/// <see cref="Document"/> plus one Mermaid Condition/Action <see cref="DocumentArtifact"/> per fully
/// evidenced rule candidate — a sixth, independent <see cref="IDocumentGenerator"/> alongside
/// <see cref="GenericDocumentGenerator"/>/<see cref="SoftwareArchitecture.SoftwareArchitectureDocumentGenerator"/>/
/// <see cref="SoftwareDesign.SoftwareDesignDocumentGenerator"/>/
/// <see cref="BusinessFlow.BusinessFlowDocumentGenerator"/>/<see cref="UseCaseDocumentGenerator"/>,
/// sharing only <see cref="DocumentEvidenceHelpers"/>.
///
/// THE CENTRAL PRINCIPLE — PROGRAM CONDITION != BUSINESS RULE: the current Knowledge Graph vocabulary
/// (<see cref="KnowledgeNodeKind"/>/<see cref="KnowledgeEdgeKind"/>) has no if-statement, branch,
/// switch, validation, authorization, exception, or loop node/edge kind at all — no analyzer in this
/// codebase ever extracts a source-level condition expression. So the only kind of "condition" this
/// generator can ever honestly derive is a real, already-captured <c>ForeignKey</c> edge (a genuine
/// database constraint), and the only kind of "action" is a real, already-captured <c>Writes</c> edge
/// (a genuine database write) — both already used by <see cref="BusinessFlow.BusinessFlowDocumentGenerator"/>/
/// <see cref="UseCaseDocumentGenerator"/>'s own Data Effects sections. Pairing a table's inbound
/// <c>ForeignKey</c> with a <c>Writes</c> edge that targets the same table within one
/// <see cref="BusinessProcess.BusinessProcess"/>'s execution-path node ids is real, deterministic
/// correlation over already-materialized edge lists — never a new graph traversal, never Roslyn/
/// ScriptDom, never an invented condition/action. A fully evidenced pair (Condition Confirmed +
/// Action Confirmed) still never promotes the owning <see cref="BusinessRule"/> above
/// <see cref="ConclusionStatus.Inferred"/> (see <see cref="BuildFullRule"/>) — this codebase's current
/// evidence never explicitly states a business rule's wording, so <see cref="ConclusionStatus.Confirmed"/>
/// business semantics is structurally unreachable here, exactly like <see cref="Actor.Unknown"/> is
/// the only actor <see cref="UseCaseDocumentGenerator"/> can ever honestly produce. Only one side of
/// evidence (a condition with no matching write, or a write with no matching foreign key) yields a
/// <see cref="ConclusionStatus.Unknown"/> rule (Phase 7-4C "PARTIAL EVIDENCE") — the condition/action
/// itself still keeps its own real <see cref="ConclusionStatus.Confirmed"/> status. No
/// method-name-derived, authorization-derived, validation-derived, state-transition-derived,
/// exception-derived, or loop-derived natural-language business statement is ever synthesized by this
/// class — every <see cref="Conclusion.Statement"/> this generator writes is a fixed, mechanical
/// template over real edge ids, never text interpolated from a suggestive method/class/parameter name.
/// </summary>
public sealed class BusinessRuleDocumentGenerator : IDocumentGenerator
{
    private const string RuleConfidenceAndStatusSummary =
        "A Business Rule's own Confirmed/Inferred/Unknown status is independent of its Conditions'/Actions' " +
        "status: a Condition or Action may be Confirmed (the underlying implementation fact — a foreign key " +
        "or a database write — is real and validated) while the Business Rule itself stays Inferred or Unknown " +
        "(the business *meaning* of that implementation fact was never explicitly established by any " +
        "validated evidence). This document never marks a Business Rule Confirmed on the strength of code " +
        "structure alone.";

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

        var rules = ProjectBusinessRules(structure, businessProcesses);

        var built = new List<(DocumentSection Section, bool Truncated)>
        {
            (BuildOverviewSection(rules, understanding), false),
            BuildBusinessRulesSection(rules, maxClaims, maxArtifacts),
            BuildConditionsSection(rules, maxClaims),
            BuildActionsSection(rules, maxClaims),
            BuildRelatedUseCasesSection(rules, businessProcesses, maxClaims),
            BuildRelatedBusinessProcessesSection(rules, businessProcesses, maxClaims),
            BuildDataEffectsSection(structure, businessProcesses, maxClaims),
            (BuildConfidenceStatusSection(rules), false),
            BuildUnknownsLimitationsSection(rules, businessProcesses, understanding, request.IncludeUnknowns, maxClaims),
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
            "document:business-rules", "Business Rule Document", DocumentType.BusinessRule,
            sections, evidence, [], ValidationStatus.Validated, isTruncated, reasons.Count > 0 ? string.Join("; ", reasons) : null);
    }

    /// <summary>
    /// The only rule-derivation logic in this class — see the class doc comment for why a
    /// <c>ForeignKey</c>/<c>Writes</c> pair, scoped to one process's execution-path node ids, is the
    /// sole evidence source this codebase's Knowledge Graph vocabulary can honestly support today.
    /// </summary>
    public static List<BusinessRule> ProjectBusinessRules(StructuralSystemModel structure, BusinessProcessResult businessProcesses)
    {
        // StructuralSystemModel.DatabaseObjects lumps every database node kind together (tables,
        // views, stored procedures, functions, triggers, AND columns) — narrow to just the
        // table/view "container" kinds a foreign key can actually reference, so a column node
        // (e.g. "dbo.Orders.CustomerId", itself present as its own execution-path node via a
        // HasColumn terminal) is never mistaken for its own owning table.
        var tableIds = structure.DatabaseObjects
            .Where(d => d.Kind is KnowledgeNodeKind.Table or KnowledgeNodeKind.View)
            .Select(d => d.Id)
            .ToHashSet(StringComparer.Ordinal);
        var rules = new List<BusinessRule>();

        foreach (var process in businessProcesses.Processes)
        {
            var processNodeIds = process.ExecutionPaths.SelectMany(p => p.NodeIds).ToHashSet(StringComparer.Ordinal);
            var processTableIds = processNodeIds.Intersect(tableIds).ToHashSet(StringComparer.Ordinal);
            if (processTableIds.Count == 0)
            {
                continue;
            }

            var writes = structure.DatabaseAccess
                .Where(e => e.Kind == KnowledgeEdgeKind.Writes && processNodeIds.Contains(e.SourceId) && e.TargetId is not null && processTableIds.Contains(e.TargetId))
                .OrderBy(e => e.SourceId, StringComparer.Ordinal).ThenBy(e => e.TargetId, StringComparer.Ordinal)
                .ToList();

            var foreignKeysWithOwner = structure.ForeignKeys
                .Select(fk => (Edge: fk, OwnerTable: DocumentEvidenceHelpers.OwningTableId(fk.SourceId, tableIds)))
                .Where(x => x.OwnerTable is not null && processTableIds.Contains(x.OwnerTable))
                .OrderBy(x => x.Edge.SourceId, StringComparer.Ordinal).ThenBy(x => x.Edge.TargetId, StringComparer.Ordinal)
                .ToList();

            var usedForeignKeys = new HashSet<KnowledgeEdge>();
            var usedWrites = new HashSet<KnowledgeEdge>();
            var index = 0;

            foreach (var (fk, ownerTable) in foreignKeysWithOwner)
            {
                foreach (var write in writes.Where(w => w.TargetId == ownerTable))
                {
                    index++;
                    rules.Add(BuildFullRule(process, index, fk, write));
                    usedForeignKeys.Add(fk);
                    usedWrites.Add(write);
                }
            }

            foreach (var (fk, _) in foreignKeysWithOwner.Where(x => !usedForeignKeys.Contains(x.Edge)))
            {
                index++;
                rules.Add(BuildConditionOnlyRule(process, index, fk));
            }

            foreach (var write in writes.Where(w => !usedWrites.Contains(w)))
            {
                index++;
                rules.Add(BuildActionOnlyRule(process, index, write));
            }
        }

        return rules;
    }

    public static BusinessRuleCondition BuildCondition(KnowledgeEdge fk)
    {
        var expression = $"{fk.SourceId} REFERENCES {fk.TargetId ?? "(unresolved)"}";
        return new BusinessRuleCondition(
            expression,
            new Conclusion(expression, ConclusionStatus.Confirmed, fk.Confidence,
                [EvidenceReference.ForEdge(fk.SourceId, fk.TargetId, KnowledgeEdgeKind.ForeignKey)], null, ValidationStatus.Validated, []));
    }

    public static BusinessRuleAction BuildAction(KnowledgeEdge write)
    {
        var description = $"{write.SourceId} WRITES {write.TargetId ?? "(unresolved)"}";
        return new BusinessRuleAction(
            description,
            new Conclusion(description, ConclusionStatus.Confirmed, write.Confidence,
                [EvidenceReference.ForEdge(write.SourceId, write.TargetId, KnowledgeEdgeKind.Writes)], null, ValidationStatus.Validated, []));
    }

    public static BusinessRule BuildFullRule(BusinessProcessModel process, int index, KnowledgeEdge fk, KnowledgeEdge write)
    {
        var condition = BuildCondition(fk);
        var action = BuildAction(write);
        var statement = $"Data written via {write.SourceId} to {write.TargetId} may be constrained by the foreign key relationship {fk.SourceId} -> {fk.TargetId}.";
        var conclusion = new Conclusion(
            statement, ConclusionStatus.Inferred, Confidence.Medium,
            [.. condition.Conclusion.Evidence, .. action.Conclusion.Evidence], null, ValidationStatus.Validated, []);

        return new BusinessRule(
            $"rule:{process.Id}:{index}", [condition], [action],
            DocumentEvidenceHelpers.BuildUseCaseId(process.Id), process.Id, conclusion);
    }

    public static BusinessRule BuildConditionOnlyRule(BusinessProcessModel process, int index, KnowledgeEdge fk)
    {
        var condition = BuildCondition(fk);
        var statement = $"A foreign key constraint exists ({fk.SourceId} -> {fk.TargetId}) but no related write action was found within this process's execution evidence.";
        var conclusion = new Conclusion(statement, ConclusionStatus.Unknown, Confidence.Unknown, condition.Conclusion.Evidence, null, ValidationStatus.Validated, []);

        return new BusinessRule(
            $"rule:{process.Id}:{index}", [condition], [],
            DocumentEvidenceHelpers.BuildUseCaseId(process.Id), process.Id, conclusion);
    }

    public static BusinessRule BuildActionOnlyRule(BusinessProcessModel process, int index, KnowledgeEdge write)
    {
        var action = BuildAction(write);
        var statement = $"A write action exists ({write.SourceId} -> {write.TargetId}) but no related foreign key constraint was found within this process's execution evidence.";
        var conclusion = new Conclusion(statement, ConclusionStatus.Unknown, Confidence.Unknown, action.Conclusion.Evidence, null, ValidationStatus.Validated, []);

        return new BusinessRule(
            $"rule:{process.Id}:{index}", [], [action],
            DocumentEvidenceHelpers.BuildUseCaseId(process.Id), process.Id, conclusion);
    }

    // 1. Business Rule Overview
    private static DocumentSection BuildOverviewSection(IReadOnlyList<BusinessRule> rules, SystemUnderstanding.SystemUnderstanding understanding)
    {
        var confirmed = rules.Count(r => r.Conclusion.Status == ConclusionStatus.Confirmed);
        var inferred = rules.Count(r => r.Conclusion.Status == ConclusionStatus.Inferred);
        var unknown = rules.Count(r => r.Conclusion.Status == ConclusionStatus.Unknown);

        var summary =
            $"Total business rule candidates: {rules.Count}\n" +
            $"Confirmed: {confirmed}, Inferred: {inferred}, Unknown: {unknown}\n" +
            $"Structural evidence coverage: {understanding.Structure.Summary.NodesWithEvidence}/{understanding.Structure.Summary.TotalNodes} nodes " +
            $"({understanding.Structure.Summary.EvidenceCoveragePercentage}%)." +
            (understanding.IsTruncated ? " Some underlying analysis was bounded/truncated — this is not necessarily a complete rule set." : string.Empty);

        return new DocumentSection("business-rule-overview", "Business Rule Overview", 1, summary, [], [], []);
    }

    // 2. Business Rules (+ Mermaid artifacts for fully evidenced rules)
    private static (DocumentSection, bool Truncated) BuildBusinessRulesSection(IReadOnlyList<BusinessRule> rules, int maxClaims, int maxArtifacts)
    {
        var claims = rules
            .Take(maxClaims)
            .Select((rule, index) =>
            {
                var statement = $"{rule.Conclusion.Statement} (use case: {rule.UseCaseId}; business process: {rule.BusinessProcessId})";
                return new DocumentClaim($"business-rules#{index + 1}", rule.Conclusion with { Statement = statement });
            })
            .ToList();

        var fullRules = rules.Where(r => r.Conditions.Count > 0 && r.Actions.Count > 0).ToList();
        var artifacts = fullRules.Take(maxArtifacts).Select(BuildMermaidArtifact).ToList();

        var truncated = rules.Count > maxClaims || fullRules.Count > maxArtifacts;
        return (new DocumentSection("business-rules", "Business Rules", 2, null, claims, [], artifacts), truncated);
    }

    // 3. Rule Conditions
    private static (DocumentSection, bool Truncated) BuildConditionsSection(IReadOnlyList<BusinessRule> rules, int maxClaims)
    {
        var allConditions = rules.SelectMany(r => r.Conditions).ToList();
        var claims = allConditions
            .Take(maxClaims)
            .Select((condition, index) => new DocumentClaim($"rule-conditions#{index + 1}", condition.Conclusion))
            .ToList();

        return (new DocumentSection("rule-conditions", "Rule Conditions", 3, null, claims, [], []), allConditions.Count > maxClaims);
    }

    // 4. Rule Actions
    private static (DocumentSection, bool Truncated) BuildActionsSection(IReadOnlyList<BusinessRule> rules, int maxClaims)
    {
        var allActions = rules.SelectMany(r => r.Actions).ToList();
        var claims = allActions
            .Take(maxClaims)
            .Select((action, index) => new DocumentClaim($"rule-actions#{index + 1}", action.Conclusion))
            .ToList();

        return (new DocumentSection("rule-actions", "Rule Actions", 4, null, claims, [], []), allActions.Count > maxClaims);
    }

    // 5. Related Use Cases
    private static (DocumentSection, bool Truncated) BuildRelatedUseCasesSection(IReadOnlyList<BusinessRule> rules, BusinessProcessResult businessProcesses, int maxClaims)
    {
        var processById = businessProcesses.Processes.ToDictionary(p => p.Id, StringComparer.Ordinal);

        var claims = rules
            .Take(maxClaims)
            .Select((rule, index) =>
            {
                var process = rule.BusinessProcessId is not null ? processById.GetValueOrDefault(rule.BusinessProcessId) : null;
                var evidence = process?.Conclusion.Evidence ?? [];
                var statement = $"Business rule '{rule.Id}' relates to Use Case '{rule.UseCaseId}'.";
                return new DocumentClaim(
                    $"related-use-cases#{index + 1}",
                    new Conclusion(statement, ConclusionStatus.Confirmed, Confidence.High, evidence, null, ValidationStatus.Validated, []));
            })
            .ToList();

        return (new DocumentSection("related-use-cases", "Related Use Cases", 5, null, claims, [], []), rules.Count > maxClaims);
    }

    // 6. Related Business Processes
    private static (DocumentSection, bool Truncated) BuildRelatedBusinessProcessesSection(IReadOnlyList<BusinessRule> rules, BusinessProcessResult businessProcesses, int maxClaims)
    {
        var processById = businessProcesses.Processes.ToDictionary(p => p.Id, StringComparer.Ordinal);

        var claims = rules
            .Take(maxClaims)
            .Select((rule, index) =>
            {
                var process = rule.BusinessProcessId is not null ? processById.GetValueOrDefault(rule.BusinessProcessId) : null;
                var evidence = process?.Conclusion.Evidence ?? [];
                var statement = $"Business rule '{rule.Id}' relates to Business Process '{rule.BusinessProcessId}'.";
                return new DocumentClaim(
                    $"related-business-processes#{index + 1}",
                    new Conclusion(statement, ConclusionStatus.Confirmed, Confidence.High, evidence, null, ValidationStatus.Validated, []));
            })
            .ToList();

        return (new DocumentSection("related-business-processes", "Related Business Processes", 6, null, claims, [], []), rules.Count > maxClaims);
    }

    // 7. Data Effects
    private static (DocumentSection, bool Truncated) BuildDataEffectsSection(StructuralSystemModel structure, BusinessProcessResult businessProcesses, int maxClaims)
    {
        var processNodeIds = businessProcesses.Processes
            .SelectMany(p => p.ExecutionPaths.SelectMany(path => path.NodeIds))
            .ToHashSet(StringComparer.Ordinal);

        var (claims, truncated) = DocumentEvidenceHelpers.BuildProcessScopedDataEffectClaims("data-effects", structure, processNodeIds, maxClaims);
        var summary = claims.Count == 0 ? "No data effects were established for the available business rule candidates." : null;

        return (new DocumentSection("data-effects", "Data Effects", 7, summary, claims, [], []), truncated);
    }

    // 8. Rule Confidence and Status
    private static DocumentSection BuildConfidenceStatusSection(IReadOnlyList<BusinessRule> rules)
    {
        var confirmed = rules.Count(r => r.Conclusion.Status == ConclusionStatus.Confirmed);
        var inferred = rules.Count(r => r.Conclusion.Status == ConclusionStatus.Inferred);
        var unknown = rules.Count(r => r.Conclusion.Status == ConclusionStatus.Unknown);

        var summary =
            $"Confirmed: {confirmed} (directly supported by validated evidence)\n" +
            $"Inferred: {inferred} (a reasonable interpretation of existing evidence, not an explicitly stated rule)\n" +
            $"Unknown: {unknown} (insufficient evidence — only one side of a condition/action pair was found)\n\n" +
            RuleConfidenceAndStatusSummary;

        return new DocumentSection("rule-confidence-and-status", "Rule Confidence and Status", 8, summary, [], [], []);
    }

    // 9. Unknowns and Limitations
    private static (DocumentSection, bool Truncated) BuildUnknownsLimitationsSection(
        IReadOnlyList<BusinessRule> rules, BusinessProcessResult businessProcesses, SystemUnderstanding.SystemUnderstanding understanding, bool includeUnknowns, int maxClaims)
    {
        var unknownConclusions = new List<Conclusion>();
        if (includeUnknowns)
        {
            unknownConclusions.AddRange(rules.Where(r => r.Conclusion.Status == ConclusionStatus.Unknown).Select(r => r.Conclusion));
            unknownConclusions.AddRange(rules.SelectMany(r => r.Conditions).Select(c => c.Conclusion).Where(c => c.Status == ConclusionStatus.Unknown));
            unknownConclusions.AddRange(rules.SelectMany(r => r.Actions).Select(a => a.Conclusion).Where(a => a.Status == ConclusionStatus.Unknown));
        }

        var claims = unknownConclusions
            .Take(maxClaims)
            .Select((conclusion, index) => new DocumentClaim($"unknowns-limitations#{index + 1}", conclusion))
            .ToList();

        var warnings = businessProcesses.Warnings.Concat(understanding.Warnings).Distinct(StringComparer.Ordinal).ToList();
        var summary = warnings.Count == 0 ? null : "Additional limitations affecting this business rule analysis:\n" + string.Join("\n", warnings.Select(w => $"- {w}"));

        return (new DocumentSection("unknowns-limitations", "Unknowns and Limitations", 9, summary, claims, [], []), unknownConclusions.Count > maxClaims);
    }

    // 10. Evidence and Traceability
    private static DocumentSection BuildEvidenceTraceabilitySection() =>
        new("evidence-traceability", "Evidence and Traceability", 10, EvidenceTraceabilitySummary, [], [], []);

    private static DocumentArtifact BuildMermaidArtifact(BusinessRule rule)
    {
        var condition = rule.Conditions[0];
        var action = rule.Actions[0];
        var conditionLabel = condition.Expression.Replace('"', '\'');
        var actionLabel = action.Description.Replace('"', '\'');

        var content = string.Join("\n",
        [
            "flowchart TD",
            $"    C[\"{conditionLabel}\"]",
            $"    A[\"{actionLabel}\"]",
            "    C --> A",
        ]);

        var evidence = condition.Conclusion.Evidence.Concat(action.Conclusion.Evidence)
            .Select(reference => new DocumentEvidence(
                reference,
                reference.NodeId ?? $"{reference.EdgeSourceId} -> {reference.EdgeTargetId ?? "(unresolved)"}",
                null))
            .ToList();

        return new DocumentArtifact($"businessrule:{rule.Id}", $"{rule.Id} — Condition/Action Diagram", DocumentArtifactKind.Mermaid, content, evidence, []);
    }
}
