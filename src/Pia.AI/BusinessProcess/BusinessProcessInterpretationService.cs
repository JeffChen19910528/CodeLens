using Pia.AI.Context;
using Pia.AI.Prompts;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;

namespace Pia.AI.BusinessProcess;

/// <summary>
/// Orchestrates Phase 6-6-4B: <see cref="StructuralDiscovery"/> (Phase 6-6-2, reused) supplies
/// candidate entry points and their execution paths → one bounded per-entry-point
/// <see cref="KnowledgeGraphContextBuilder"/> context → <see cref="BusinessProcessInterpretationPrompt"/>
/// → <see cref="IAIProvider"/> → untrusted candidates (<see cref="BusinessProcessResponseParser"/>)
/// → <see cref="EvidenceValidator"/> (reused as-is) → <see cref="BusinessProcess"/>, with step order
/// always taken from the authoritative execution path (Phase 6-6-4B §41). Thin orchestration only —
/// no new graph traversal, no new evidence validation, no Knowledge Graph mutation.
/// </summary>
public sealed class BusinessProcessInterpretationService(IAIProvider provider)
{
    public async Task<BusinessProcessResult> InterpretAsync(
        KnowledgeGraph graph, string? projectName = null, BusinessProcessRequest? request = null, CancellationToken cancellationToken = default)
    {
        request ??= new BusinessProcessRequest();

        var structural = StructuralDiscovery.Build(
            graph,
            new StructuralDiscoveryOptions(MaxEntryPoints: request.MaxProcesses, MaxExecutionPaths: Math.Max(request.MaxProcesses * request.MaxPaths, request.MaxPaths)));

        var groups = structural.ExecutionPaths
            .Where(p => p.NodeIds.Count > 0)
            .GroupBy(p => p.NodeIds[0])
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .Take(request.MaxProcesses)
            .ToList();

        var processes = new List<BusinessProcess>();
        var warnings = new List<string>();
        var isTruncated = structural.IsTruncated;

        foreach (var group in groups)
        {
            var entryId = group.Key;
            var paths = group
                .OrderBy(p => string.Join(">", p.NodeIds), StringComparer.Ordinal)
                .Take(request.MaxPaths)
                .ToList();

            var context = KnowledgeGraphContextBuilder.Build(
                graph,
                ContextRequest.ForNode(entryId) with
                {
                    IncludeIncoming = false,
                    MaxPaths = request.MaxPaths,
                    MaxNodes = request.MaxNodes,
                    MaxEdges = request.MaxEdges,
                    MaxEvidenceItems = request.MaxEvidence,
                });

            var systemPrompt = BusinessProcessInterpretationPrompt.Text;
            if (context.IsTruncated)
            {
                isTruncated = true;
                systemPrompt += "\n\nNote: the supplied context below is truncated (" + context.TruncationReason +
                                 "). Absence from this context does not prove that the corresponding fact does not exist in the complete system.";
            }

            var aiRequest = AIRequestBuilder.Build(
                BuildQuestion(entryId), context,
                model: request.Model, temperature: request.Temperature, maxOutputTokens: request.MaxOutputTokens,
                systemPrompt: systemPrompt);

            AIResponse response;
            try
            {
                response = await provider.CompleteAsync(aiRequest, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                warnings.Add($"AI provider call failed while interpreting the process starting at '{entryId}': {ex.Message}");
                continue;
            }

            var (builtProcesses, buildWarnings) = BuildProcessesFromResponse(entryId, paths, response.Content, context, request.MaxStepsPerProcess);
            processes.AddRange(builtProcesses);
            warnings.AddRange(buildWarnings);
        }

        var allConclusions = processes.SelectMany(p => new[] { p.Conclusion }.Concat(p.Steps.Select(s => s.Conclusion))).ToList();
        var overallStatus = allConclusions.Count == 0
            ? (warnings.Count == 0 ? ValidationStatus.Validated : ValidationStatus.Rejected)
            : allConclusions.All(c => c.ValidationStatus == ValidationStatus.Validated)
                ? ValidationStatus.Validated
                : allConclusions.Any(c => c.ValidationStatus == ValidationStatus.Validated)
                    ? ValidationStatus.Downgraded
                    : ValidationStatus.Rejected;

        return new BusinessProcessResult(
            projectName, processes, warnings, overallStatus,
            isTruncated, isTruncated ? "One or more process contexts were truncated; individual warnings name which." : null);
    }

    /// <summary>Parses and validates a raw AI response for one entry point's context — split out from <see cref="InterpretAsync"/> so it is directly testable without a provider round-trip.</summary>
    public static (IReadOnlyList<BusinessProcess> Processes, IReadOnlyList<string> Warnings) BuildProcessesFromResponse(
        string entryId, IReadOnlyList<EvidenceContextPath> paths, string rawContent, EvidenceContext context, int maxStepsPerProcess = 20)
    {
        var (candidates, parseWarnings) = BusinessProcessResponseParser.Parse(rawContent);
        var warnings = new List<string>(parseWarnings);

        if (candidates.Count == 0)
        {
            return ([], warnings);
        }

        if (candidates.Count > 1)
        {
            warnings.Add($"AI returned {candidates.Count} processes for entry point '{entryId}'; only the first was used (one bounded context per entry point).");
        }

        var process = BuildProcess(entryId, paths, candidates[0], context, maxStepsPerProcess);
        warnings.AddRange(process.Warnings);

        return ([process], warnings);
    }

    private static BusinessProcess BuildProcess(
        string entryId, IReadOnlyList<EvidenceContextPath> paths, CandidateBusinessProcess candidate, EvidenceContext context, int maxStepsPerProcess)
    {
        var processConclusion = EvidenceValidator.Validate(candidate.Conclusion, context);
        var warnings = new List<string>(processConclusion.Warnings);

        // The longest available path is the most complete authoritative execution order for this
        // entry point (Phase 6-6-4B §9, §41) — AI-provided step numbers are never trusted for order.
        var primaryPath = paths.OrderByDescending(p => p.NodeIds.Count).FirstOrDefault() ?? new EvidenceContextPath([entryId]);
        var pathIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < primaryPath.NodeIds.Count; i++)
        {
            pathIndex.TryAdd(primaryPath.NodeIds[i], i);
        }

        var validatedSteps = candidate.Steps
            .Select(s => (Raw: s, Conclusion: EvidenceValidator.Validate(s.Conclusion, context)))
            .Select(x =>
            {
                var executionNodeIds = x.Conclusion.Evidence
                    .Where(e => e.NodeId is not null && pathIndex.ContainsKey(e.NodeId))
                    .Select(e => e.NodeId!)
                    .Distinct()
                    .OrderBy(id => pathIndex[id])
                    .ToList();

                var sortKey = executionNodeIds.Count > 0 ? pathIndex[executionNodeIds[0]] : int.MaxValue;
                return (x.Raw, x.Conclusion, ExecutionNodeIds: executionNodeIds, SortKey: sortKey);
            })
            .OrderBy(x => x.SortKey)
            .ThenBy(x => x.Raw.Order)
            .ThenBy(x => x.Raw.Name, StringComparer.Ordinal)
            .ToList();

        var stepsTruncated = validatedSteps.Count > maxStepsPerProcess;
        if (stepsTruncated)
        {
            warnings.Add($"Steps truncated to {maxStepsPerProcess} of {validatedSteps.Count} for process '{candidate.Name}'.");
        }

        var steps = validatedSteps
            .Take(maxStepsPerProcess)
            .Select((x, i) => new BusinessProcessStep(i + 1, x.Raw.Name, x.ExecutionNodeIds, x.Conclusion))
            .ToList();

        foreach (var step in steps)
        {
            warnings.AddRange(step.Conclusion.Warnings);
        }

        return new BusinessProcess($"process:{entryId}", candidate.Name, steps, paths, processConclusion, warnings);
    }

    private static string BuildQuestion(string entryId) =>
        $"Starting from '{entryId}', what business process (if any) does this execution path appear to implement, and what does each step of it do?";
}
