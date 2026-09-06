using System.Text.Json;
using Pia.AI.Context;
using Pia.AI.Explanation;
using Pia.AI.Prompts;
using Pia.AI.Question;
using Pia.AI.Reasoning;
using Pia.Core.Models;

namespace Pia.AI.Ask;

/// <summary>
/// Orchestrates a natural-language question end to end (Phase 6-5 §2, §19):
/// <see cref="Question.QuestionAnalyzer"/> (deterministic) → optional AI-assisted entity
/// discovery (only when deterministic extraction finds nothing) → <see cref="TargetResolver"/>
/// (Knowledge Graph validation — the trust boundary) → <see cref="KnowledgeGraphContextBuilder"/>
/// or <see cref="SystemOverviewContextBuilder"/> → <see cref="AIReasoningEngine"/> (which itself
/// applies <see cref="EvidenceValidator"/>) → <see cref="AskResult"/>. This class adds no new
/// traversal, no new hallucination guard, and no new identity scheme — it only composes what
/// Phase 6-1 through 6-4 already provide.
/// </summary>
public sealed class SoftwareAskService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly IAIProvider _provider;
    private readonly AIReasoningEngine _engine;

    public SoftwareAskService(IAIProvider provider)
    {
        _provider = provider;
        _engine = new AIReasoningEngine(provider);
    }

    public async Task<AskResult> AskAsync(KnowledgeGraph graph, string? rawQuestion, CancellationToken cancellationToken = default)
    {
        var question = UserQuestion.TryCreate(rawQuestion);
        if (question is null)
        {
            return AskResult.InvalidQuestion(rawQuestion ?? string.Empty);
        }

        var analysis = QuestionAnalyzer.Analyze(question.Text);

        if (analysis.Intent == QuestionIntent.SystemOverview)
        {
            return await AnswerWithContextAsync(question.Text, QuestionIntent.SystemOverview, [],
                SystemOverviewContextBuilder.Build(graph), cancellationToken);
        }

        var resolved = ResolveEntities(graph, analysis.Entities);

        if (resolved.Count == 0)
        {
            // No deterministic candidate at all (common for a question with no Latin identifier
            // token) — ask the AI to pick from an actual list of names that exist in the graph.
            var suggestions = await SuggestEntitiesAsync(graph, question.Text, cancellationToken);
            resolved = ResolveEntities(graph, suggestions.Select(s => new QuestionEntity(s, null, Confidence.Low)).ToList());
        }

        var ambiguous = resolved.Find(r => r.Resolution.Kind == TargetResolutionKind.Ambiguous);
        if (ambiguous.Resolution is not null)
        {
            return AskResult.Ambiguous(question.Text, analysis.Intent, ambiguous.Resolution.Candidates);
        }

        var targets = resolved
            .Where(r => r.Resolution.Kind == TargetResolutionKind.Resolved)
            .Select(r => r.Resolution.Node!)
            .GroupBy(n => n.Id)
            .Select(g => g.First())
            .ToList();

        if (targets.Count == 0)
        {
            if (analysis.Intent == QuestionIntent.GeneralUnderstanding)
            {
                // No specific entity found, but the question wasn't clearly about one either —
                // fall back to a system-level answer rather than a hard failure.
                return await AnswerWithContextAsync(question.Text, QuestionIntent.SystemOverview, [],
                    SystemOverviewContextBuilder.Build(graph), cancellationToken);
            }

            return AskResult.NotFound(question.Text, analysis.Intent);
        }

        var primary = targets[0];
        var contextRequest = BuildContextRequest(analysis.Intent, primary, question.Text);
        var context = KnowledgeGraphContextBuilder.Build(graph, contextRequest);

        return await AnswerWithContextAsync(question.Text, analysis.Intent, targets, context, cancellationToken);
    }

    private async Task<AskResult> AnswerWithContextAsync(
        string questionText, QuestionIntent intent, IReadOnlyList<KnowledgeNode> targets, EvidenceContext context, CancellationToken cancellationToken)
    {
        var reasoningRequest = new ReasoningRequest(questionText, context, AdditionalInstructions: IntentGuidance(intent));
        var reasoningResult = await _engine.ReasonAsync(reasoningRequest, cancellationToken);
        return BuildAskResult(questionText, intent, targets, context, reasoningResult);
    }

    private static List<(QuestionEntity Entity, TargetResolution Resolution)> ResolveEntities(
        KnowledgeGraph graph, IReadOnlyList<QuestionEntity> entities)
    {
        var results = new List<(QuestionEntity, TargetResolution)>();
        foreach (var entity in entities)
        {
            var resolution = TargetResolver.Resolve(graph, entity.Text);
            if (resolution.Kind != TargetResolutionKind.NotFound)
            {
                results.Add((entity, resolution));
            }
        }

        return results;
    }

    private static ContextRequest BuildContextRequest(QuestionIntent intent, KnowledgeNode target, string questionText) => intent switch
    {
        // A class-level (rather than method-level) execution-flow target has many shallow
        // structural "terminals" (constructor parameters, fields, interfaces) that would
        // otherwise exhaust the default MaxPaths budget before ever reaching the deep
        // call -> SQL -> table chain a flow question actually wants — raise it here rather than
        // touching KnowledgeGraphContextBuilder's general-purpose default (Phase 6-5 §13).
        QuestionIntent.ExecutionFlow => ContextRequest.ForNode(target.Id) with { IncludeIncoming = false, MaxPaths = 30 },
        QuestionIntent.DatabaseImpact => IsDatabaseKind(target.Kind)
            ? ContextRequest.ForNode(target.Id) with { IncludeIncoming = true, IncludeOutgoing = false }
            : ContextRequest.ForNode(target.Id) with { IncludeIncoming = false, IncludeOutgoing = true },
        QuestionIntent.DependencyAnalysis => QuestionAnalyzer.IsIncomingDependencyQuestion(questionText)
            ? ContextRequest.ForNode(target.Id) with { IncludeIncoming = true, IncludeOutgoing = false }
            : ContextRequest.ForNode(target.Id) with { IncludeIncoming = false, IncludeOutgoing = true },
        _ => ContextRequest.ForNode(target.Id),
    };

    private static bool IsDatabaseKind(KnowledgeNodeKind kind) => kind is
        KnowledgeNodeKind.Table or KnowledgeNodeKind.View or KnowledgeNodeKind.Column or
        KnowledgeNodeKind.StoredProcedure or KnowledgeNodeKind.Function or
        KnowledgeNodeKind.Database or KnowledgeNodeKind.Schema;

    /// <summary>
    /// Fixed, code-controlled guidance selected from the classified intent — never raw user text.
    /// Passed as <see cref="ReasoningRequest.AdditionalInstructions"/>, which
    /// <see cref="AIReasoningEngine"/> appends to the system prompt; the user's actual question
    /// always travels separately as a plain user-role message (Phase 6-5 §52).
    /// </summary>
    private static string IntentGuidance(QuestionIntent intent) => intent switch
    {
        QuestionIntent.SystemOverview => "Focus on the overall purpose and structure of the system based on the sampled classes, database objects, execution paths, and — when present in the supplied context — discovered project (Module) nodes and their DependsOn references, which represent real multi-project structure. If no Module nodes are present, do not describe any multi-project layering; the analyzed scope is a single project or flat directory.",
        QuestionIntent.ExecutionFlow => "Focus specifically on the execution flow: the sequence of calls and SQL statements reachable from the target.",
        QuestionIntent.DatabaseImpact => "Focus specifically on which methods or statements read or write the specified database object.",
        QuestionIntent.DependencyAnalysis => "Focus specifically on dependency relationships (DEPENDS_ON/IMPLEMENTS/INHERITS) to or from the target.",
        QuestionIntent.ComponentExplanation => "Focus on explaining the role and behavior of the target component.",
        _ => "Answer using only the supplied evidence.",
    };

    private static AskResult BuildAskResult(
        string question, QuestionIntent intent, IReadOnlyList<KnowledgeNode> targets, EvidenceContext context, ReasoningResult reasoning)
    {
        var confirmed = reasoning.Conclusions.Where(c => c.Status == ConclusionStatus.Confirmed).ToList();
        var inferred = reasoning.Conclusions.Where(c => c.Status == ConclusionStatus.Inferred).ToList();
        var unknown = reasoning.Conclusions.Where(c => c.Status == ConclusionStatus.Unknown).ToList();

        var access = context.Edges
            .Where(e => e.Kind is KnowledgeEdgeKind.Reads or KnowledgeEdgeKind.Writes && e.TargetId is not null)
            .Select(e => new DatabaseAccessEntry(e.TargetId!, e.Kind == KnowledgeEdgeKind.Writes ? TableAccessKind.Write : TableAccessKind.Read))
            .Distinct()
            .ToList();

        var targetIds = targets.Select(t => t.Id).ToHashSet();
        var dependencies = context.Edges
            .Where(e => targetIds.Contains(e.SourceId) && e.Kind is KnowledgeEdgeKind.DependsOn or KnowledgeEdgeKind.Implements or KnowledgeEdgeKind.Inherits && e.TargetId is not null)
            .Select(e => e.TargetId!)
            .Distinct()
            .ToList();

        var summary = reasoning.ValidationStatus == ValidationStatus.Validated
            ? reasoning.Answer
            : BuildFallbackSummary(confirmed);

        return new AskResult(
            question, intent, TargetResolutionKind.Resolved, targets, summary,
            confirmed, inferred, unknown,
            context.Paths, dependencies, access, reasoning.Evidence,
            [], reasoning.Warnings, reasoning.ValidationStatus);
    }

    private static string BuildFallbackSummary(IReadOnlyList<Conclusion> confirmed) =>
        confirmed.Count == 0
            ? "The AI-provided summary could not be fully validated against the available evidence, and no conclusion could be confirmed. See Warnings for details."
            : $"The AI-provided summary could not be fully validated against the available evidence. Confirmed findings: {string.Join(" ", confirmed.Select(c => c.Statement))}";

    private async Task<List<string>> SuggestEntitiesAsync(KnowledgeGraph graph, string questionText, CancellationToken cancellationToken)
    {
        var candidateLabels = graph.Nodes
            .Select(n => n.Label)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(l => l, StringComparer.Ordinal)
            .Take(300)
            .ToList();

        if (candidateLabels.Count == 0)
        {
            return [];
        }

        var request = new AIRequest(
        [
            new AIMessage(AIMessageRole.System, EntityDiscoveryPrompt.Text),
            new AIMessage(AIMessageRole.User, JsonSerializer.Serialize(new { candidates = candidateLabels })),
            new AIMessage(AIMessageRole.User, questionText),
        ]);

        AIResponse response;
        try
        {
            response = await _provider.CompleteAsync(request, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return [];
        }

        try
        {
            var payload = JsonSerializer.Deserialize<EntitySuggestionPayload>(response.Content, JsonOptions);
            return payload?.Entities?.Where(e => !string.IsNullOrWhiteSpace(e)).ToList() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private sealed record EntitySuggestionPayload(List<string>? Entities);
}
