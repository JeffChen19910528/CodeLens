using System.Text;
using Pia.AI.Reasoning;

namespace Pia.AI.Interpretation;

/// <summary>Renders a <see cref="SystemInterpretation"/> as engineer-readable terminal text (Phase 6-6-3 §51), mirroring <see cref="Ask.AskFormatter"/>/<see cref="Explanation.ExplanationFormatter"/>. Always keeps Inferred statements visually distinct from fact — never presents them as confirmed truth. Deterministic.</summary>
public static class SystemInterpretationFormatter
{
    public static string Format(SystemInterpretation interpretation)
    {
        var sb = new StringBuilder();
        sb.AppendLine("PIA — System Interpretation");
        sb.AppendLine();

        Section(sb, "System Purpose", FormatConclusion(interpretation.Purpose?.Conclusion));

        Section(sb, "Functional Areas", interpretation.FunctionalAreas.Count == 0
            ? "(none)"
            : string.Join("\n\n", interpretation.FunctionalAreas.Select(fa => $"{fa.Name}\n{FormatConclusion(fa.Conclusion)}")));

        Section(sb, "Business Concepts", interpretation.BusinessConcepts.Count == 0
            ? "(none)"
            : string.Join("\n\n", interpretation.BusinessConcepts.Select(bc => $"{bc.Name}\n{FormatConclusion(bc.Conclusion)}")));

        Section(sb, "Architectural Observations", interpretation.ArchitecturalObservations.Count == 0
            ? "(none)"
            : string.Join("\n\n", interpretation.ArchitecturalObservations.Select(a => FormatConclusion(a.Conclusion))));

        Section(sb, "Confirmed", FormatConclusionList(interpretation.Confirmed));
        Section(sb, "Inferred", FormatConclusionList(interpretation.Inferred));
        Section(sb, "Unknown", FormatConclusionList(interpretation.Unknown));

        Section(sb, "Evidence", interpretation.Evidence.Count == 0
            ? "(none)"
            : string.Join(", ", interpretation.Evidence.Select(e => e.NodeId is not null
                ? e.NodeId
                : $"{e.EdgeSourceId} -{e.EdgeKind}-> {e.EdgeTargetId ?? "(unresolved)"}")));

        Section(sb, "Warnings", interpretation.Warnings.Count == 0 ? "(none)" : string.Join("\n", interpretation.Warnings.Select(w => $"- {w}")));

        if (interpretation.IsTruncated)
        {
            sb.AppendLine($"TRUNCATED: {interpretation.TruncationReason}");
        }

        return sb.ToString().TrimEnd() + "\n";
    }

    private static void Section(StringBuilder sb, string title, string body)
    {
        sb.AppendLine(title);
        sb.AppendLine(new string('-', title.Length));
        sb.AppendLine(body);
        sb.AppendLine();
    }

    private static string FormatConclusion(Conclusion? conclusion)
    {
        if (conclusion is null)
        {
            return "(no validated interpretation available)";
        }

        return $"{conclusion.Status} · {conclusion.Confidence}\n\n\"{conclusion.Statement}\"";
    }

    private static string FormatConclusionList(IReadOnlyList<Conclusion> conclusions) =>
        conclusions.Count == 0 ? "(none)" : string.Join("\n\n", conclusions.Select(c => $"- {c.Statement}"));
}
