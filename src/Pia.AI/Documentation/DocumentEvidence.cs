using Pia.AI.Reasoning;
using Pia.Core.Models;

namespace Pia.AI.Documentation;

/// <summary>
/// A rendering-friendly enrichment of an <see cref="EvidenceReference"/> (Phase 7-1 §4) — carries
/// the same identity (<see cref="Reference"/>, the only thing <see cref="DocumentValidator"/> ever
/// checks) plus a human-readable <see cref="Description"/> and, when resolvable, the underlying
/// <see cref="SourceEvidence"/> (file/line) so a rendered document can show "OrderController.cs:12"
/// rather than a bare node id. This never duplicates a full source-analysis object and never
/// fabricates evidence that doesn't already exist elsewhere in the validated
/// <see cref="SystemUnderstanding.SystemUnderstanding"/>.
/// </summary>
public sealed record DocumentEvidence(EvidenceReference Reference, string Description, SourceEvidence? Source);
