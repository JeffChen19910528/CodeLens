using Pia.AI.BusinessProcess;
using Pia.AI.Interpretation;
using Pia.Core.Models;

namespace Pia.AI.SystemUnderstanding;

/// <summary>
/// Orchestrates Phase 6-6-5: runs the existing, unmodified <see cref="SystemInterpretationService"/>
/// (Phase 6-6-3) and <see cref="BusinessProcessInterpretationService"/> (Phase 6-6-4B) once each
/// against the same <see cref="KnowledgeGraph"/>, then composes their results via
/// <see cref="SystemUnderstanding.Unify"/> — no new AI reasoning, no second
/// <see cref="Reasoning.EvidenceValidator"/>, no repeated or duplicate graph traversal (Phase
/// 6-6-5 §2, §65, §82: at most one interpretation call and one process-interpretation workflow).
/// Each sub-call is independently guarded so a single unexpected failure never discards an
/// otherwise-successful layer (Phase 6-6-5 §61/§62) — though in practice neither sub-service ever
/// throws for an ordinary provider failure; they already return an honest, empty/Unavailable result
/// themselves (Phase 6-6-3/6-6-4B), so this is a defensive backstop, not the primary error path.
/// </summary>
public sealed class SystemUnderstandingService(IAIProvider provider)
{
    private readonly SystemInterpretationService _interpretationService = new(provider);
    private readonly BusinessProcessInterpretationService _processService = new(provider);

    public async Task<SystemUnderstanding> UnderstandAsync(
        KnowledgeGraph graph, ProjectOverview? project = null, SystemUnderstandingRequest? request = null, CancellationToken cancellationToken = default)
    {
        request ??= new SystemUnderstandingRequest();

        var structure = StructuralDiscovery.Build(graph, request.StructuralOptions);
        var interpretation = await SafeInterpretAsync(graph, project, request.InterpretationRequest, cancellationToken);
        var businessProcesses = await SafeInterpretProcessesAsync(graph, project, request.BusinessProcessRequest, cancellationToken);

        return SystemUnderstanding.Unify(project, structure, interpretation, businessProcesses);
    }

    private async Task<SystemInterpretation> SafeInterpretAsync(
        KnowledgeGraph graph, ProjectOverview? project, SystemInterpretationRequest? request, CancellationToken cancellationToken)
    {
        try
        {
            return await _interpretationService.InterpretAsync(graph, project?.ProjectRoot, request, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return SystemInterpretation.Unavailable(project?.ProjectRoot, $"System interpretation failed unexpectedly: {ex.Message}");
        }
    }

    private async Task<BusinessProcessResult> SafeInterpretProcessesAsync(
        KnowledgeGraph graph, ProjectOverview? project, BusinessProcessRequest? request, CancellationToken cancellationToken)
    {
        try
        {
            return await _processService.InterpretAsync(graph, project?.ProjectRoot, request, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return BusinessProcessResult.Unavailable(project?.ProjectRoot, $"Business process interpretation failed unexpectedly: {ex.Message}");
        }
    }
}
