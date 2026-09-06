using Pia.AI.Reasoning;

namespace Pia.AI.BusinessProcess;

/// <summary>
/// The final output of Phase 6-6-4B: every <see cref="BusinessProcess"/> interpretation
/// (Phase 6-6-4A §5) produced for one <see cref="Pia.Core.Models.KnowledgeGraph"/>, deliberately
/// kept separate from <see cref="Interpretation.SystemInterpretation"/> (Phase 6-6-3 §52) — a
/// system-level semantic observation and a process-level one are different questions, and mixing
/// them here would force one context/prompt/validation pass to answer both badly. A future phase
/// may unify the two; this phase does not.
/// </summary>
public sealed record BusinessProcessResult(
    string? Project,
    IReadOnlyList<BusinessProcess> Processes,
    IReadOnlyList<string> Warnings,
    ValidationStatus ValidationStatus,
    bool IsTruncated,
    string? TruncationReason)
{
    /// <summary>The honest fallback (Phase 6-6-4B §62) for "no processes could be interpreted at all" — never fabricates a process.</summary>
    public static BusinessProcessResult Unavailable(string? project, string warning) =>
        new(project, [], [warning], ValidationStatus.Rejected, false, null);
}
