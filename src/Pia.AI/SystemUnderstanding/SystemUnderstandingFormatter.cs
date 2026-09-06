using System.Text;
using Pia.AI.Reasoning;

namespace Pia.AI.SystemUnderstanding;

/// <summary>Renders a <see cref="SystemUnderstanding"/> as engineer-readable terminal text. Deterministic — same input always produces the same text.</summary>
public static class SystemUnderstandingFormatter
{
    /// <summary>The original Phase 6-6-2 structural-only rendering used by `pia structure` — unchanged by Phase 6-6-5 so that command's text output keeps its existing shape. Use <see cref="FormatUnified"/> for the full `pia understand` report.</summary>
    public static string Format(SystemUnderstanding understanding)
    {
        var sb = new StringBuilder();
        var s = understanding.Structure.Summary;

        sb.AppendLine("PIA — Structural System Model");
        sb.AppendLine();
        sb.AppendLine("Summary");
        sb.AppendLine("-------");
        sb.AppendLine($"Source files:           {s.SourceFileCount}");
        sb.AppendLine($"Namespaces:             {s.NamespaceCount}");
        sb.AppendLine($"Types:                  {s.TypeCount}");
        sb.AppendLine($"Methods:                {s.MethodCount}");
        sb.AppendLine($"Database objects:       {s.DatabaseObjectCount}");
        sb.AppendLine($"SQL statements:         {s.SqlStatementCount}");
        sb.AppendLine($"Dependencies:           {s.DependencyCount}");
        sb.AppendLine($"Calls:                  {s.CallCount}");
        sb.AppendLine($"Database access edges:  {s.DatabaseAccessCount}");
        sb.AppendLine($"Foreign keys:           {s.ForeignKeyCount}");
        sb.AppendLine($"Execution paths:        {s.ExecutionPathCount}");
        sb.AppendLine($"Candidate entry points: {s.CandidateEntryPointCount}");
        sb.AppendLine($"Unresolved relations:   {s.UnresolvedRelationshipCount}");
        sb.AppendLine($"Dynamic SQL candidates: {s.DynamicSqlStatementCandidateCount}");
        sb.AppendLine($"Evidence coverage:      {s.NodesWithEvidence}/{s.TotalNodes} nodes ({s.EvidenceCoveragePercentage}%)");
        sb.AppendLine();

        sb.AppendLine("Candidate Entry Points");
        sb.AppendLine("----------------------");
        if (understanding.Structure.CandidateEntryPoints.Count == 0)
        {
            sb.AppendLine("(none)");
        }
        else
        {
            foreach (var entryPoint in understanding.Structure.CandidateEntryPoints)
            {
                sb.AppendLine($"- {entryPoint.NodeId} (Confidence: {entryPoint.Confidence}) — {entryPoint.Reason}");
            }
        }

        sb.AppendLine();
        sb.AppendLine("Namespace Groups");
        sb.AppendLine("----------------");
        if (understanding.Structure.NamespaceGroups.Count == 0)
        {
            sb.AppendLine("(none)");
        }
        else
        {
            foreach (var group in understanding.Structure.NamespaceGroups)
            {
                sb.AppendLine($"- {group.GroupKey}: {group.MemberNodeIds.Count} member(s)");
            }
        }

        sb.AppendLine();
        sb.AppendLine("Database Schema Groups");
        sb.AppendLine("-----------------------");
        if (understanding.Structure.DatabaseSchemaGroups.Count == 0)
        {
            sb.AppendLine("(none)");
        }
        else
        {
            foreach (var group in understanding.Structure.DatabaseSchemaGroups)
            {
                sb.AppendLine($"- {group.GroupKey}: {group.MemberNodeIds.Count} member(s)");
            }
        }

        sb.AppendLine();
        sb.AppendLine("Execution Paths");
        sb.AppendLine("---------------");
        if (understanding.Structure.ExecutionPaths.Count == 0)
        {
            sb.AppendLine("(none found)");
        }
        else
        {
            foreach (var path in understanding.Structure.ExecutionPaths)
            {
                sb.AppendLine(string.Join("\n    -> ", path.NodeIds));
                sb.AppendLine();
            }
        }

        if (understanding.IsTruncated)
        {
            sb.AppendLine($"TRUNCATED: {understanding.TruncationReason}");
        }

        return sb.ToString().TrimEnd() + "\n";
    }

    /// <summary>The full Phase 6-6-5 report used by `pia understand` (§54): Project, System Purpose,
    /// Structural Summary, Functional Areas, Business Concepts, Architecture, Business Processes,
    /// Database, Execution Paths, Unknown/Unresolved, Evidence, Warnings — every semantic statement
    /// visibly carries its Status and Confidence, and an Unknown item is never rendered as if it
    /// were established fact.</summary>
    public static string FormatUnified(SystemUnderstanding understanding)
    {
        var sb = new StringBuilder();
        var s = understanding.Structure.Summary;

        sb.AppendLine("========================================");
        sb.AppendLine("PIA System Understanding");
        sb.AppendLine("========================================");
        sb.AppendLine();

        Section(sb, "Project", understanding.Project?.ProjectRoot ?? "(unknown)");
        Section(sb, "System Purpose", FormatConclusion(understanding.Interpretation.Purpose?.Conclusion));

        Section(sb, "Structural Summary",
            $"Source files: {s.SourceFileCount}, Namespaces: {s.NamespaceCount}, Types: {s.TypeCount}, Methods: {s.MethodCount}\n" +
            $"Database objects: {s.DatabaseObjectCount}, SQL statements: {s.SqlStatementCount}\n" +
            $"Candidate entry points: {s.CandidateEntryPointCount}, Execution paths: {s.ExecutionPathCount}\n" +
            $"Evidence coverage: {s.NodesWithEvidence}/{s.TotalNodes} nodes ({s.EvidenceCoveragePercentage}%)");

        Section(sb, "Functional Areas", understanding.Interpretation.FunctionalAreas.Count == 0
            ? "(none)"
            : string.Join("\n\n", understanding.Interpretation.FunctionalAreas.Select(fa => $"{fa.Name}\n{FormatConclusion(fa.Conclusion)}")));

        Section(sb, "Business Concepts", understanding.Interpretation.BusinessConcepts.Count == 0
            ? "(none)"
            : string.Join("\n\n", understanding.Interpretation.BusinessConcepts.Select(bc => $"{bc.Name}\n{FormatConclusion(bc.Conclusion)}")));

        Section(sb, "Architecture", understanding.Interpretation.ArchitecturalObservations.Count == 0
            ? "(none)"
            : string.Join("\n\n", understanding.Interpretation.ArchitecturalObservations.Select(a => FormatConclusion(a.Conclusion))));

        Section(sb, "Business Processes", understanding.BusinessProcesses.Processes.Count == 0
            ? "(none)"
            : string.Join("\n\n", understanding.BusinessProcesses.Processes.Select(FormatProcess)));

        Section(sb, "Database",
            $"Reads/Writes: {s.DatabaseAccessCount}, Foreign keys: {s.ForeignKeyCount}, " +
            $"Dynamic SQL candidates: {s.DynamicSqlStatementCandidateCount}, Unresolved relationships: {s.UnresolvedRelationshipCount}");

        Section(sb, "Execution Paths", understanding.Structure.ExecutionPaths.Count == 0
            ? "(none found)"
            : string.Join("\n\n", understanding.Structure.ExecutionPaths.Select(p => string.Join("\n    -> ", p.NodeIds))));

        Section(sb, "Unknown / Unresolved", understanding.Unknown.Count == 0
            ? "(none)"
            : string.Join("\n", understanding.Unknown.Select(c => $"- {c.Statement}")));

        Section(sb, "Evidence", understanding.Evidence.Count == 0
            ? "(none)"
            : string.Join(", ", understanding.Evidence.Select(FormatEvidenceReference)));

        Section(sb, "Warnings", understanding.Warnings.Count == 0
            ? "(none)"
            : string.Join("\n", understanding.Warnings.Select(w => $"- {w}")));

        sb.AppendLine($"Overall validation status: {understanding.ValidationStatus}");
        if (understanding.IsTruncated)
        {
            sb.AppendLine($"TRUNCATED: {understanding.TruncationReason}");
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

        return $"[{conclusion.Status} · {conclusion.Confidence}]\n\"{conclusion.Statement}\"";
    }

    private static string FormatProcess(BusinessProcess.BusinessProcess process)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{process.Name} [{process.Conclusion.Status} · {process.Conclusion.Confidence}]");
        sb.AppendLine($"  {process.Conclusion.Statement}");

        foreach (var step in process.Steps)
        {
            sb.AppendLine($"  {step.Order}. {step.Name} [{step.Conclusion.Status} · {step.Conclusion.Confidence}]");
        }

        return sb.ToString().TrimEnd();
    }

    private static string FormatEvidenceReference(EvidenceReference e) => e.NodeId is not null
        ? e.NodeId
        : $"{e.EdgeSourceId} -{e.EdgeKind}-> {e.EdgeTargetId ?? "(unresolved)"}";
}
