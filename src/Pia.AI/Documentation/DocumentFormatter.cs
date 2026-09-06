using System.Text;
using Pia.AI.Reasoning;

namespace Pia.AI.Documentation;

/// <summary>Renders a <see cref="Document"/> as deterministic Markdown (Phase 7-1 §10), mirroring every other <c>*Formatter</c> in <c>Pia.AI</c>. Every claim visibly carries its Status/Confidence — an Inferred or Unknown claim is never rendered as if it were confirmed fact.</summary>
public static class DocumentFormatter
{
    public static string Format(Document document)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# " + document.Title);
        sb.AppendLine();

        foreach (var section in document.Sections.OrderBy(s => s.Order))
        {
            AppendSection(sb, section, 2);
        }

        sb.AppendLine($"Overall validation status: {document.ValidationStatus}");
        if (document.IsTruncated)
        {
            sb.AppendLine();
            sb.AppendLine($"> TRUNCATED: {document.TruncationReason}");
        }

        return sb.ToString().TrimEnd() + "\n";
    }

    private static void AppendSection(StringBuilder sb, DocumentSection section, int headingLevel)
    {
        sb.AppendLine(new string('#', headingLevel) + " " + section.Title);
        sb.AppendLine();

        if (!string.IsNullOrWhiteSpace(section.Summary))
        {
            sb.AppendLine(section.Summary);
            sb.AppendLine();
        }

        if (section.Claims.Count == 0 && string.IsNullOrWhiteSpace(section.Summary))
        {
            sb.AppendLine("(none)");
            sb.AppendLine();
        }

        foreach (var claim in section.Claims)
        {
            sb.AppendLine($"- [{claim.Conclusion.Status} · {claim.Conclusion.Confidence}] {claim.Conclusion.Statement}");
            if (claim.Conclusion.Evidence.Count > 0)
            {
                sb.AppendLine($"  - Evidence: {FormatEvidence(claim.Conclusion.Evidence)}");
            }
        }

        if (section.Claims.Count > 0)
        {
            sb.AppendLine();
        }

        foreach (var artifact in section.Artifacts)
        {
            sb.AppendLine($"**{artifact.Title}** ({artifact.Kind})");
            sb.AppendLine();
            sb.AppendLine("```");
            sb.AppendLine(artifact.Content);
            sb.AppendLine("```");
            sb.AppendLine();
        }

        foreach (var child in section.ChildSections.OrderBy(c => c.Order))
        {
            AppendSection(sb, child, headingLevel + 1);
        }
    }

    private static string FormatEvidence(IReadOnlyList<EvidenceReference> evidence) =>
        string.Join(", ", evidence.Select(e => e.NodeId is not null
            ? e.NodeId
            : $"{e.EdgeSourceId} -{e.EdgeKind}-> {e.EdgeTargetId ?? "(unresolved)"}"));
}
