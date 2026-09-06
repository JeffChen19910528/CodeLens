namespace Pia.AI.Prompts;

/// <summary>
/// Centralized instruction for the optional AI-assisted entity-discovery step (Phase 6-5 §17,
/// §18) — used only when deterministic extraction (<see cref="Question.QuestionAnalyzer"/>) finds
/// no candidate at all (e.g. a question written entirely in a language with no Latin identifier
/// token to anchor on). The AI is given a bounded list of names that actually exist in the
/// Knowledge Graph and asked to pick from it — it is never asked to invent a name, and whatever
/// it returns is still validated against the graph afterward, never trusted directly.
/// </summary>
public static class EntityDiscoveryPrompt
{
    public const string Text = """
        You are helping identify which parts of an already-analyzed software project a question
        refers to. You will be given a list of names that actually exist in the project's
        Knowledge Graph (classes, methods, tables, procedures, ...) and a natural-language
        question, which may be in any language.

        Pick only names from the supplied list that are plausibly relevant to the question. Do
        not invent a name that is not in the supplied list — if nothing in the list seems
        relevant, return an empty list.

        Respond with ONLY a single JSON object of exactly this shape, no prose outside it:

        { "entities": ["ExactNameFromTheSuppliedList", "..."] }
        """;
}
