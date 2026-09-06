using Pia.AI.Reasoning;

namespace Pia.AI.Interpretation;

/// <summary>
/// An AI-interpreted business concept, e.g. "Order" or "Customer" (Phase 6-6-3 §9). This is
/// deliberately named "Candidate" — a business concept is always a semantic interpretation layered
/// on top of a confirmed structural fact (a class, a table), never the structural fact itself (Phase
/// 6-6-3 §10): <c>dbo.Orders</c> being a database table is Confirmed; "Order represents a business
/// concept" is, at best, Inferred, and is carried by the wrapped <see cref="Conclusion"/>.
/// </summary>
public sealed record BusinessConceptCandidate(string Name, Conclusion Conclusion);
