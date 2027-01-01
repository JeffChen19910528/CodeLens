using Pia.AI.Documentation;
using Pia.AI.Documentation.BusinessAnalysis;
using Pia.AI.Documentation.BusinessFlow;
using Pia.AI.Documentation.Diagrams;
using Pia.AI.Documentation.SoftwareArchitecture;
using Pia.AI.Documentation.SoftwareDesign;

namespace Pia.Cli.Commands;

/// <summary>
/// The documentation commands. The generators never call an AI provider themselves; a provider only
/// affects what the underlying system understanding contains. Adding a document type is one entry here.
/// </summary>
internal static class DocumentCommands
{
    public static ReportCommand Document { get; } = For("documentation", "Generating document...", null, null);

    public static ReportCommand SoftwareArchitecture { get; } = For(
        "software-architecture", "Generating Software Architecture Document...",
        DocumentType.SoftwareArchitecture, new SoftwareArchitectureDocumentGenerator());

    public static ReportCommand SoftwareDesign { get; } = For(
        "software-design", "Generating Software Design Document...",
        DocumentType.SoftwareDesign, new SoftwareDesignDocumentGenerator());

    public static ReportCommand BusinessFlow { get; } = For(
        "business-flow", "Generating Business Flow Document...",
        DocumentType.BusinessFlow, new BusinessFlowDocumentGenerator());

    public static ReportCommand UseCase { get; } = For(
        "use-cases", "Generating Use Case Document...",
        DocumentType.UseCase, new UseCaseDocumentGenerator());

    public static ReportCommand BusinessRules { get; } = For(
        "business-rules", "Generating Business Rule Document...",
        DocumentType.BusinessRule, new BusinessRuleDocumentGenerator());

    public static ReportCommand SequenceDiagrams { get; } = For(
        "sequence-diagrams", "Generating Sequence Diagram Document...",
        DocumentType.SequenceDiagram, new SequenceDiagramDocumentGenerator());

    public static ReportCommand Erd { get; } = For(
        "erd", "Generating Entity Relationship Diagram Document...",
        DocumentType.EntityRelationshipDiagram, new ErdDocumentGenerator());

    public static ReportCommand Activity { get; } = For(
        "activity-diagrams", "Generating Activity Diagram Document...",
        DocumentType.ActivityDiagram, new ActivityDiagramDocumentGenerator());

    public static ReportCommand Package { get; } = new("documentation-package", (analysis, json) =>
    {
        var understanding = Understand(analysis);
        UnderstandingCommands.Banner("Generating Documentation Package...");
        var package = DocumentationPackageBuilder.Build(understanding);
        return json ? DocumentationPackageSerializer.ToJson(package) : DocumentationPackageFormatter.Format(package);
    });

    private static ReportCommand For(string artifactName, string banner, DocumentType? type, IDocumentGenerator? generator) =>
        new(artifactName, (analysis, json) =>
        {
            var understanding = Understand(analysis);
            UnderstandingCommands.Banner(banner);
            var request = type is { } t ? new DocumentGenerationRequest(Type: t) : null;
            var document = DocumentGenerationService.Generate(understanding, request, generator).Document;
            return json ? DocumentSerializer.ToJson(document) : DocumentFormatter.Format(document);
        });

    private static Pia.AI.SystemUnderstanding.SystemUnderstanding Understand(PipelineResult analysis)
    {
        UnderstandingCommands.Banner("Building unified system understanding...");
        return UnderstandingCommands.Unify(analysis);
    }
}
