namespace Pia.Core.Models;

/// <summary>
/// Raw source-code condition text for a <see cref="ControlFlowNodeKind.Decision"/>
/// <see cref="ControlFlowNode"/> (Phase 7-4D-3B-1). <paramref name="Expression"/> is preserved
/// verbatim exactly as written in source — it is never evaluated, interpreted, simplified,
/// translated, or classified as true/false, and it never receives an invented business-meaning
/// label. For example, <c>"order.Amount &gt; 10000"</c> must remain exactly
/// <c>"order.Amount &gt; 10000"</c>; it must never become <c>"High Value Order"</c> or any other
/// paraphrase (Phase 7-4D-3A's own evidence-first principle, carried into this model). This phase
/// establishes the type only — no analyzer yet produces an instance of it.
/// </summary>
public sealed record BranchCondition(string Expression, SourceEvidence Evidence);
