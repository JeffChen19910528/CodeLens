namespace Pia.AI.Question;

/// <summary>Output of deterministic question analysis (Phase 6-5 §4) — before any Knowledge Graph validation.</summary>
public sealed record QuestionAnalysis(QuestionIntent Intent, IReadOnlyList<QuestionEntity> Entities);
