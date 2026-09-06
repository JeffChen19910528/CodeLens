using Pia.AI.Reasoning;

namespace Pia.AI.Interpretation;

/// <summary>
/// An AI-interpreted grouping of related system behavior (Phase 6-6-3 §8), e.g. "Order Creation".
/// <see cref="Name"/> is a short label distinct from the underlying <see cref="Conclusion.Statement"/>
/// (its description); everything else — Status/Confidence/Evidence/Reasoning/ValidationStatus/
/// Warnings — is the wrapped, already-validated <see cref="Reasoning.Conclusion"/>, not duplicated
/// here. A functional area with no evidence never survives validation as anything but Unknown.
/// </summary>
public sealed record FunctionalArea(string Name, Conclusion Conclusion);
