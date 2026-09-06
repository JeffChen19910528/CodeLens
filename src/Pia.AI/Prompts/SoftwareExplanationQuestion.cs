namespace Pia.AI.Prompts;

/// <summary>The single, centralized question `pia explain` asks for every target (Phase 6-4 §12) — never constructed ad hoc by the CLI or the service.</summary>
public static class SoftwareExplanationQuestion
{
    public const string Text =
        "Explain the role and behavior of this software component using only the supplied evidence. " +
        "Describe its execution flow, dependencies, database interactions, and important observations. " +
        "Clearly distinguish confirmed facts, reasonable inferences, and unknown information.";
}
