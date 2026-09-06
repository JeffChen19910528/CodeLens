using Pia.AI.Reasoning;

namespace Pia.AI.Documentation;

/// <summary>
/// One factual statement inside a <see cref="DocumentSection"/> (Phase 7-1 §3) — wraps an existing
/// <see cref="Conclusion"/> rather than duplicating Statement/Status/Confidence/Evidence/Reasoning/
/// ValidationStatus/Warnings fields, exactly like <see cref="Interpretation.FunctionalArea"/>/
/// <see cref="BusinessProcess.BusinessProcessStep"/> already do for their own layers. <see cref="Id"/>
/// is a deterministic, generator-assigned identifier (e.g. <c>"components-types#3"</c>) — never a
/// random GUID. <see cref="Conclusion.Status"/> here is always subject to re-validation by
/// <see cref="DocumentValidator"/> before a <see cref="Document"/> is considered final; a generator
/// may propose a status, but only the validator's output is authoritative.
/// </summary>
public sealed record DocumentClaim(string Id, Conclusion Conclusion);
