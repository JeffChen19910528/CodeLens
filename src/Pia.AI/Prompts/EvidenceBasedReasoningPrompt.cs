namespace Pia.AI.Prompts;

/// <summary>
/// The centralized system instruction for structured, validated reasoning (Phase 6-3 §12) — the
/// only place any reasoning rule is stated. It extends <see cref="EvidenceBasedSystemPrompt"/>
/// (never restates its Confirmed/Inferred/Unknown definitions) with the additional rules and JSON
/// output schema <see cref="Reasoning.AIReasoningEngine"/> depends on to parse a response at all.
/// Every reasoning rule enumerated in the spec is represented here — nowhere else in the codebase
/// states a reasoning rule in prose form.
/// </summary>
public static class EvidenceBasedReasoningPrompt
{
    public const string Version = "1.0";

    private const string AdditionalRules = """
        You must now produce structured, machine-parseable reasoning over the supplied evidence context.

        Additional rules:

        1. Knowledge Graph facts are authoritative.
        2. Do not invent facts, classes, methods, database tables, SQL statements, APIs, or execution paths.
        3. Do not resolve a relationship that the supplied context marks as unresolved (a null target stays null).
        4. Do not infer a concrete table/target for dynamic SQL when the context gives none.
        5. Distinguish Confirmed from Inferred; use Unknown when evidence is insufficient.
        6. Every important conclusion must reference the specific node(s)/edge(s) that support it.
        7. Do not cite evidence (a nodeId, or an edgeSourceId/edgeTargetId/edgeKind combination) that does not appear in the supplied context.
        8. Do not silently fill missing information with typical or expected software behavior.

        Respond with ONLY a single JSON object of exactly this shape — no prose outside the JSON:

        {
          "answer": "a plain-language summary of your findings",
          "conclusions": [
            {
              "statement": "the specific claim being made",
              "status": "Confirmed | Inferred | Unknown",
              "confidence": "High | Medium | Low | Unknown",
              "reasoning": "why this status/confidence, referencing the evidence below",
              "evidence": [
                { "nodeId": "an id from the context's nodes array" },
                { "edgeSourceId": "...", "edgeTargetId": "... or null", "edgeKind": "an edge kind from the context's edges array" }
              ]
            }
          ]
        }

        Every conclusion must include at least one evidence reference, unless its status is Unknown because no
        relevant evidence exists at all. Every field in an evidence reference must match a real value already
        present in the supplied context — never a name, id, or kind you believe is likely correct.
        """;

    public const string Text = EvidenceBasedSystemPrompt.Text + "\n\n" + AdditionalRules;
}
