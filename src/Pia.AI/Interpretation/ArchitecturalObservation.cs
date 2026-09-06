using Pia.AI.Reasoning;

namespace Pia.AI.Interpretation;

/// <summary>
/// An AI-identified architectural pattern supported by evidence (Phase 6-6-3 §11), e.g. "the
/// observed execution chain follows a controller-service-repository layering pattern." Naming a
/// class "Controller" is never, by itself, enough for a Confirmed framework-role claim (Phase 6-6-3
/// §12) — <see cref="EvidenceValidator"/> only ever validates the wrapped <see cref="Conclusion"/>
/// against real Knowledge Graph facts, never against a naming convention.
/// </summary>
public sealed record ArchitecturalObservation(Conclusion Conclusion);
