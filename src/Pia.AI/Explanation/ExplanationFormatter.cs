using System.Text;
using Pia.Core.Models;

namespace Pia.AI.Explanation;

/// <summary>
/// Renders an <see cref="ExplanationResult"/> as engineer-readable terminal text (Phase 6-4 §16,
/// §43). Deterministic: given the same result it always produces the same text — no timestamps,
/// no random ids, no environment-specific paths, and every list is printed in the order the
/// result already carries it (never re-sorted here).
/// </summary>
public static class ExplanationFormatter
{
    public static string Format(ExplanationResult result)
    {
        var sb = new StringBuilder();
        sb.AppendLine("PIA — Software Explanation");
        sb.AppendLine();

        if (result.ResolutionStatus != TargetResolutionKind.Resolved)
        {
            FormatUnresolved(sb, result);
            return sb.ToString().TrimEnd() + "\n";
        }

        Section(sb, "Target", $"{result.TargetNodeId} ({result.TargetKind})");
        Section(sb, "Summary", result.Summary);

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

    private static void FormatUnresolved(StringBuilder sb, ExplanationResult result)
    {
        if (result.ResolutionStatus == TargetResolutionKind.NotFound)
        {
            sb.AppendLine("Target not found:");
            sb.AppendLine($"  \"{result.Target}\"");
            sb.AppendLine();
            sb.AppendLine("No Knowledge Graph node matches this target.");
            return;
        }

        sb.AppendLine("Target is ambiguous:");
        sb.AppendLine($"  \"{result.Target}\"");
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
