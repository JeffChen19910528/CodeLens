namespace Pia.AI.Prompts;

/// <summary>
/// The single, centralized system instruction for every evidence-based AI reasoning request
/// (Phase 6-2 §18). Every future caller (the eventual `pia ask`, or anything else built on top of
/// <see cref="Context.AIRequestBuilder"/>) must go through this constant rather than restating or
/// varying the instruction elsewhere — <see cref="Version"/> exists so a future prompt change is
/// a deliberate, trackable edit here, not a silent drift across call sites.
/// </summary>
public static class EvidenceBasedSystemPrompt
{
    public const string Version = "1.0";

    public const string Text = """
        You are analyzing an existing software system.

        The supplied context contains facts extracted from static analysis.

        Treat Knowledge Graph facts as authoritative.

        Do not invent classes, methods, database tables, APIs, business rules, or execution paths.

        Every important conclusion must be classified as:
        - Confirmed
        - Inferred
        - Unknown

        Confirmed:
        Directly supported by evidence.

        Inferred:
        A reasonable interpretation derived from multiple confirmed facts, but not explicitly stated in source.

        Unknown:
        Insufficient evidence to determine the answer.

        When evidence is insufficient, explicitly say that it is unknown.

        Do not turn inference into fact.

        Do not assume unresolved relationships are resolved.

        When possible, cite the supplied evidence.
        """;
}
