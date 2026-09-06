namespace Pia.AI.Documentation;

/// <summary>
/// Extensible document kinds (Phase 7-1 §1). <see cref="Generic"/>/<see cref="SystemOverview"/> are
/// both produced by <see cref="GenericDocumentGenerator"/> (identically, today — the distinction is
/// only recorded on <see cref="Document"/> for a future phase to differentiate without a breaking
/// model change). <see cref="SoftwareArchitecture"/> (Phase 7-2), <see cref="SoftwareDesign"/>
/// (Phase 7-3), <see cref="BusinessFlow"/> (Phase 7-4A), <see cref="UseCase"/> (Phase 7-4B),
/// <see cref="BusinessRule"/> (Phase 7-4C), <see cref="SequenceDiagram"/> (Phase 7-4D-1),
/// <see cref="EntityRelationshipDiagram"/> (Phase 7-4D-2), and <see cref="ActivityDiagram"/> (Phase
/// 7-4D-3C) are each produced by their own, independent generator
/// (<see cref="SoftwareArchitecture.SoftwareArchitectureDocumentGenerator"/>/
/// <see cref="SoftwareDesign.SoftwareDesignDocumentGenerator"/>/
/// <see cref="BusinessFlow.BusinessFlowDocumentGenerator"/>/
/// <see cref="BusinessAnalysis.UseCaseDocumentGenerator"/>/
/// <see cref="BusinessAnalysis.BusinessRuleDocumentGenerator"/>/
/// <see cref="Diagrams.SequenceDiagramDocumentGenerator"/>/
/// <see cref="Diagrams.ErdDocumentGenerator"/>/
/// <see cref="Diagrams.ActivityDiagramDocumentGenerator"/>) — none is a variant of the generic one.
/// </summary>
public enum DocumentType
{
    Generic,
    SystemOverview,
    SoftwareArchitecture,
    SoftwareDesign,
    BusinessFlow,
    UseCase,
    BusinessRule,
    SequenceDiagram,
    EntityRelationshipDiagram,
    ActivityDiagram,
}
