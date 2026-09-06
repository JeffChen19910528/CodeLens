using Pia.AI.BusinessProcess;
using Pia.AI.Interpretation;

namespace Pia.AI.SystemUnderstanding;

/// <summary>
/// Bounded settings for <see cref="SystemUnderstandingService"/> (Phase 6-6-5 §25) — deliberately
/// just a pass-through composite of the three existing per-phase request types rather than a new,
/// fourth set of Max* knobs. All three sub-requests are optional; each defaults exactly like its
/// owning service already would if called directly.
/// </summary>
public sealed record SystemUnderstandingRequest(
    StructuralDiscoveryOptions? StructuralOptions = null,
    SystemInterpretationRequest? InterpretationRequest = null,
    BusinessProcessRequest? BusinessProcessRequest = null);
