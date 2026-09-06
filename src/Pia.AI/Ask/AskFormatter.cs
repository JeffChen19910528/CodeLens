using System.Text;
using Pia.AI.Explanation;
using Pia.Core.Models;

namespace Pia.AI.Ask;

/// <summary>Renders an <see cref="AskResult"/> as engineer-readable terminal text (Phase 6-5 §34), mirroring <see cref="Explanation.ExplanationFormatter"/>. Deterministic — same result always produces the same text.</summary>
public static class AskFormatter
{
    public static string Format(AskResult result)
    {
        var sb = new StringBuilder();
        sb.AppendLine("PIA — Software Analysis");
        sb.AppendLine();

        Section(sb, "Question", result.Question);
        Section(sb, "Intent", result.Intent.ToString());

        if (result.ResolutionStatus != TargetResolutionKind.Resolved)
        {
            FormatUnresolved(sb, result);
            return sb.ToString().TrimEnd() + "\n";
        }

        Section(sb, "Answer", result.Summary);

        FormatConclusions(sb, "Confirmed Findings", result.Confirmed);
        FormatConclusions(sb, "Inferred Findings", result.Inferred);
        FormatConclusions(sb, "Unknown / Undetermined", result.Unknown);

        Section(sb, "Execution Flow", FormatExecutionPaths(result.ExecutionPaths));
        Section(sb, "Dependencies", result.Dependencies.Count == 0 ? "(none found)" : string.Join("\n", result.Dependencies.Select(d => $"- {d}")));
        Section(sb, "Database Access", FormatDatabaseAccess(result.DatabaseAccess));
        Section(sb, "Evidence", FormatEvidence(result.Evidence));
        Section(sb, "Warnings", result.Warnings.Count == 0 ? "(none)" : string.Join("\n", result.Warnings.Select(w => $"- {w}")));

        return sb.ToString().TrimEnd() + "\n";
    }

    private static void FormatUnresolved(StringBuilder sb, AskResult result)
    {
        if (result.ResolutionStatus == TargetResolutionKind.NotFound)
        {
            sb.AppendLine(result.Summary);
            return;
        }

        sb.AppendLine(result.Summary);
        sb.AppendLine();
        sb.AppendLine("Candidates:");
        foreach (var candidate in result.Candidates)
        {
            sb.AppendLine($"  - {candidate.Id} ({candidate.Kind})");
        }
    }

    private static void Section(StringBuilder sb, string title, string body)
    {
        sb.AppendLine(title);
        sb.AppendLine(new string('-', title.Length));
        sb.AppendLine(body);
        sb.AppendLine();
    }

    private static void FormatConclusions(StringBuilder sb, string title, IReadOnlyList<Reasoning.Conclusion> conclusions)
    {
        var body = conclusions.Count == 0
            ? "(none)"
            : string.Join("\n\n", conclusions.Select(c =>
                $"- {c.Statement}\n  Confidence: {c.Confidence}\n  Evidence: {FormatEvidence(c.Evidence)}"));

        Section(sb, title, body);
    }

    private static string FormatExecutionPaths(IReadOnlyList<Context.EvidenceContextPath> paths)
    {
        if (paths.Count == 0)
        {
            return "(no execution paths found)";
        }

        return string.Join("\n\n", paths.Select(p => string.Join("\n    -> ", p.NodeIds)));
    }

    private static string FormatDatabaseAccess(IReadOnlyList<DatabaseAccessEntry> access)
    {
        if (access.Count == 0)
        {
            return "(none found)";
        }

        var writes = access.Where(a => a.AccessKind == TableAccessKind.Write).Select(a => a.Table).Distinct().ToList();
        var reads = access.Where(a => a.AccessKind == TableAccessKind.Read).Select(a => a.Table).Distinct().ToList();

        var sb = new StringBuilder();
        if (writes.Count > 0)
        {
            sb.AppendLine("WRITE");
            foreach (var table in writes) sb.AppendLine($"  {table}");
        }

        if (reads.Count > 0)
        {
            sb.AppendLine("READ");
            foreach (var table in reads) sb.AppendLine($"  {table}");
        }

        return sb.ToString().TrimEnd();
    }

    private static string FormatEvidence(IReadOnlyList<Reasoning.EvidenceReference> evidence)
    {
        if (evidence.Count == 0)
        {
            return "(none)";
        }

        return string.Join(", ", evidence.Select(e => e.NodeId is not null
            ? e.NodeId
            : $"{e.EdgeSourceId} -{e.EdgeKind}-> {e.EdgeTargetId ?? "(unresolved)"}"));
    }
}
