using System.Text;

namespace Pia.AI.Documentation;

/// <summary>
/// Renders a <see cref="DocumentationPackage"/> as deterministic Markdown — a thin header/table-of-
/// contents/shared-evidence wrapper around each contained <see cref="Document"/>'s own, completely
/// unmodified <see cref="DocumentFormatter.Format"/> output. No individual document's rendering is
/// redesigned or reinterpreted here.
/// </summary>
public static class DocumentationPackageFormatter
{
    public static string Format(DocumentationPackage package)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Documentation Package");
        sb.AppendLine();

        if (package.ProjectRoot is not null)
        {
            sb.AppendLine($"Project: {package.ProjectRoot}");
        }

        sb.AppendLine($"Overall validation status: {package.ValidationStatus}");
        if (package.IsTruncated)
        {
            sb.AppendLine($"Truncated: {package.TruncationReason}");
        }

        sb.AppendLine();
        sb.AppendLine("## Contents");
        sb.AppendLine();
        foreach (var document in package.Documents)
        {
            sb.AppendLine($"- {document.Title} (`{document.DocumentType}`) — {document.ValidationStatus}{(document.IsTruncated ? ", truncated" : string.Empty)}");
        }

        sb.AppendLine();
        sb.AppendLine("## Shared Evidence");
        sb.AppendLine();
        if (package.SharedEvidence.Count == 0)
        {
            sb.AppendLine("(no evidence is currently cited by more than one document)");
        }
        else
        {
            foreach (var shared in package.SharedEvidence)
            {
                var referenceText = shared.Reference.NodeId
                    ?? $"{shared.Reference.EdgeSourceId} -{shared.Reference.EdgeKind}-> {shared.Reference.EdgeTargetId ?? "(unresolved)"}";
                sb.AppendLine($"- {referenceText} — cited by: {string.Join(", ", shared.DocumentIds)}");
            }
        }

        if (package.Warnings.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Warnings");
            sb.AppendLine();
            foreach (var warning in package.Warnings)
            {
                sb.AppendLine($"- {warning}");
            }
        }

        sb.AppendLine();

        foreach (var document in package.Documents)
        {
            sb.AppendLine("---");
            sb.AppendLine();
            sb.Append(DocumentFormatter.Format(document));
            sb.AppendLine();
        }

        return sb.ToString().TrimEnd() + "\n";
    }
}
