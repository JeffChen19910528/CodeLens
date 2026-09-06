namespace Pia.AI.Question;

/// <summary>
/// A small, controlled set of question intents (Phase 6-5 §5) — deliberately not an attempt at a
/// full natural-language ontology. Classification is deterministic keyword matching wherever
/// possible; nothing here requires an AI call.
/// </summary>
public enum QuestionIntent
{
    SystemOverview,
    ComponentExplanation,
    ExecutionFlow,
    DatabaseImpact,
    DependencyAnalysis,
    GeneralUnderstanding,
}
