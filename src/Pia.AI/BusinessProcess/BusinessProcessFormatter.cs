using System.Text;
using Pia.AI.Reasoning;

namespace Pia.AI.BusinessProcess;

/// <summary>Renders a <see cref="BusinessProcessResult"/> as engineer-readable terminal text (Phase 6-6-4B §64). Never visually presents an Unknown step/process as confirmed behavior — status and confidence are always shown alongside every claim. Deterministic.</summary>
public static class BusinessProcessFormatter
{
    public static string Format(BusinessProcessResult result)
    {
        var sb = new StringBuilder();
        sb.AppendLine("PIA — Business Processes");
        sb.AppendLine();

        if (result.Processes.Count == 0)
        {
            sb.AppendLine("(no validated business process interpretation available)");
        }

        foreach (var process in result.Processes)
        {
            sb.AppendLine(process.Name);
            sb.AppendLine(new string('=', process.Name.Length));
            sb.AppendLine($"Status:      {process.Conclusion.Status}");
            sb.AppendLine($"Confidence:  {process.Conclusion.Confidence}");
            sb.AppendLine($"Description: {process.Conclusion.Statement}");
            sb.AppendLine();

            sb.AppendLine("Steps");
            sb.AppendLine("-----");
            if (process.Steps.Count == 0)
            {
                sb.AppendLine("(none)");
            }
            else
            {
                foreach (var step in process.Steps)
                {
                    sb.AppendLine($"{step.Order}. {step.Name} [{step.Conclusion.Status} · {step.Conclusion.Confidence}]");
                    sb.AppendLine($"   {step.Conclusion.Statement}");
                    sb.AppendLine($"   Evidence: {FormatEvidence(step.Conclusion.Evidence)}");
                }
            }

            sb.AppendLine();
            sb.AppendLine("Execution Path");
            sb.AppendLine("--------------");
            if (process.ExecutionPaths.Count == 0)
            {
                sb.AppendLine("(none)");
            }
            else
            {
                foreach (var path in process.ExecutionPaths)
                {
                    sb.AppendLine(string.Join("\n    -> ", path.NodeIds));
                }
            }

            sb.AppendLine();
            sb.AppendLine($"Evidence: {FormatEvidence(process.Conclusion.Evidence)}");

            if (process.Warnings.Count > 0)
            {
                sb.AppendLine("Warnings:");
                foreach (var warning in process.Warnings)
                {
                    sb.AppendLine($"  - {warning}");
                }
            }

            sb.AppendLine();
        }

        if (result.Warnings.Count > 0)
        {
            sb.AppendLine("Overall Warnings");
            sb.AppendLine("----------------");
            foreach (var warning in result.Warnings)
            {
                sb.AppendLine($"- {warning}");
            }

            sb.AppendLine();
        }

        if (result.IsTruncated)
        {
            sb.AppendLine($"TRUNCATED: {result.TruncationReason}");
        }

        return sb.ToString().TrimEnd() + "\n";
    }

    private static string FormatEvidence(IReadOnlyList<EvidenceReference> evidence)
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
