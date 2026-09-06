namespace Pia.Core.Models;

/// <summary>
/// One concrete, evidence-backed chain from a root method down through calls, an executed SQL
/// statement, and the database object it touches (Skill.md Phase 4 §7) — e.g. the acceptance
/// scenario: OrderController.CreateOrder() -&gt; OrderService.CreateOrder() -&gt;
/// OrderRepository.Insert() -&gt; INSERT dbo.Orders -&gt; dbo.Orders. A path never revisits a node
/// (that would require a cycle in the underlying graph, which is truncated here rather than
/// looped forever) — the graph itself still supports cycles (Phase 4 §10).
/// </summary>
public sealed record ExecutionPath(IReadOnlyList<ExecutionPathStep> Steps);
