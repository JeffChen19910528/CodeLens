using Pia.AI.Reasoning;

namespace Pia.AI.Documentation;

/// <summary>
/// The section-capping, truncation-reason and evidence-aggregation step shared by every
/// <see cref="IDocumentGenerator"/>. Generators only decide which sections exist; this decides how
/// they are bounded and assembled into a <see cref="Document"/>.
/// </summary>
internal static class DocumentAssembler
{
    /// <param name="maxArtifacts">Null for documents that never emit artifacts: their evidence comes from claims only.</param>
    public static Document Assemble(
        string id, string title, DocumentType type,
        IReadOnlyList<(DocumentSection Section, bool Truncated)> built,
        int maxSections, int maxClaims, int? maxArtifacts = null)
    {
        var kept = built.Take(maxSections).ToList();
        var sections = kept.Select(k => k.Section).ToList();
        var sectionsTruncated = built.Count > maxSections;
        var claimsTruncated = kept.Any(k => k.Truncated);

        var reasons = new List<string>();
        if (sectionsTruncated)
        {
            reasons.Add($"sections truncated to {sections.Count} of {built.Count}");
        }

        if (claimsTruncated)
        {
            var truncatedTitles = string.Join(", ", kept.Where(k => k.Truncated).Select(k => k.Section.Title));
            var cap = maxArtifacts is null ? $"claims capped at {maxClaims}" : $"claims/artifacts capped at {maxClaims}/{maxArtifacts}";
            reasons.Add($"{cap} in: {truncatedTitles}");
        }

        var evidence = sections
            .SelectMany(s => s.Claims.SelectMany(c => c.Conclusion.Evidence)
                .Concat(maxArtifacts is null ? [] : s.Artifacts.SelectMany(a => a.Evidence.Select(e => e.Reference))))
            .Distinct()
            .ToList();

        return new Document(
            id, title, type, sections, evidence, [], ValidationStatus.Validated,
            sectionsTruncated || claimsTruncated, reasons.Count > 0 ? string.Join("; ", reasons) : null);
    }
}
