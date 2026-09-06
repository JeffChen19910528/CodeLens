using Pia.AI.Context;
using Pia.AI.Prompts;
using Pia.AI.Reasoning;
using Pia.Core.Models;

namespace Pia.AI.Explanation;

/// <summary>
/// Thin orchestration layer composing Phase 6-2/6-3 (Phase 6-4 §4, §11): resolve target → build
/// context → reason → shape result. It performs no analysis of its own — no Roslyn, no ScriptDom,
/// no independent graph traversal, and no Knowledge Graph mutation.
/// </summary>
public sealed class SoftwareExplanationService(AIReasoningEngine engine)
{
    public async Task<ExplanationResult> ExplainAsync(
        KnowledgeGraph graph, string target, CancellationToken cancellationToken = default)
    {
        var resolution = TargetResolver.Resolve(graph, target);

        switch (resolution.Kind)
        {
            case TargetResolutionKind.NotFound:
                return ExplanationResult.NotFound(target);
            case TargetResolutionKind.Ambiguous:
                return ExplanationResult.Ambiguous(target, resolution.Candidates);
        }

        var node = resolution.Node!;
        var request = BuildRequest(node);
        var context = KnowledgeGraphContextBuilder.Build(graph, request.ContextOptions);

        var reasoningResult = await engine.ReasonAsync(
            new ReasoningRequest(request.Question, context),
            cancellationToken);

        return ExplanationResult.FromReasoning(target, node, context, reasoningResult);
    }

    /// <summary>Builds the resolved request for a target node — exposed for direct testing without needing a provider round-trip.</summary>
    public static ExplanationRequest BuildRequest(KnowledgeNode node) =>
        new(node.Id, node.Label, SoftwareExplanationQuestion.Text, ContextRequest.ForNode(node.Id));
}
