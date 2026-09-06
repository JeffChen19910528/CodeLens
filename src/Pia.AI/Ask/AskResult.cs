using Pia.AI.Context;
using Pia.AI.Explanation;
using Pia.AI.Question;
using Pia.AI.Reasoning;
using Pia.Core.Models;

namespace Pia.AI.Ask;

/// <summary>
/// Output of <see cref="SoftwareAskService"/> (Phase 6-5 §20) — reuses
/// <see cref="Conclusion"/>/<see cref="EvidenceReference"/>/<see cref="ValidationStatus"/> from
/// Phase 6-3 and <see cref="TargetResolutionKind"/>/<see cref="DatabaseAccessEntry"/> from Phase
/// 6-4 rather than duplicating them, exactly like <see cref="ExplanationResult"/> does. Also
/// doubles as the not-found/ambiguous outcome (<see cref="Candidates"/> populated only when
/// <see cref="ResolutionStatus"/> is <see cref="TargetResolutionKind.Ambiguous"/>) — no separate
/// wrapper type.
/// </summary>
public sealed record AskResult(
    string Question,
    QuestionIntent Intent,
    TargetResolutionKind ResolutionStatus,
    IReadOnlyList<KnowledgeNode> Targets,
    string Summary,
    IReadOnlyList<Conclusion> Confirmed,
    IReadOnlyList<Conclusion> Inferred,
    IReadOnlyList<Conclusion> Unknown,
    IReadOnlyList<EvidenceContextPath> ExecutionPaths,
    IReadOnlyList<string> Dependencies,
    IReadOnlyList<DatabaseAccessEntry> DatabaseAccess,
    IReadOnlyList<EvidenceReference> Evidence,
    IReadOnlyList<KnowledgeNode> Candidates,
    IReadOnlyList<string> Warnings,
    ValidationStatus ValidationStatus)
{
    public static AskResult InvalidQuestion(string rawQuestion) => new(
        rawQuestion, QuestionIntent.GeneralUnderstanding, TargetResolutionKind.NotFound,
        [], "The question was empty, whitespace-only, or too long to process.",
        [], [], [], [], [], [], [], [], [], ValidationStatus.Rejected);

    public static AskResult NotFound(string question, QuestionIntent intent) => new(
        question, intent, TargetResolutionKind.NotFound,
        [], "No matching class, method, table, or other component was found in the analyzed project for this question.",
        [], [], [], [], [], [], [], [], [], ValidationStatus.Rejected);

    public static AskResult Ambiguous(string question, QuestionIntent intent, IReadOnlyList<KnowledgeNode> candidates) => new(
        question, intent, TargetResolutionKind.Ambiguous,
        [], $"The question matches {candidates.Count} different components. Please specify which one you mean.",
        [], [], [], [], [], [], [], candidates, [], ValidationStatus.Rejected);
}
