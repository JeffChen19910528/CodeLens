namespace Pia.AI.Documentation;

/// <summary>
/// A document generator projects an already-validated <see cref="SystemUnderstanding.SystemUnderstanding"/>
/// into a <see cref="Document"/> (Phase 7-1 §9) — synchronous and deterministic, since this layer
/// never calls an <see cref="IAIProvider"/>, reparses source, or touches the Knowledge Graph.
/// Implementations propose claim statuses; only <see cref="DocumentValidator"/>'s subsequent pass is
/// authoritative over what survives as Confirmed/Inferred/Unknown.
/// </summary>
public interface IDocumentGenerator
{
    Document Generate(SystemUnderstanding.SystemUnderstanding understanding, DocumentGenerationRequest request);
}
