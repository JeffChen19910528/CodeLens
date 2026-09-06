namespace Pia.AI.SystemUnderstanding;

/// <summary>
/// A structural grouping of existing Knowledge Graph nodes along one <see cref="ComponentGroupingDimension"/>
/// (Phase 6-6-2 §9, §15, §16) — e.g. every type declared under namespace "OrderSystem.Services". This
/// is a fact projected from existing <c>CONTAINS</c> edges, never a new relationship, and
/// <paramref name="GroupKey"/> is always an existing node's own <c>Label</c> (e.g. the namespace or
/// schema name) — never an invented name like "Order Management Module".
/// </summary>
public sealed record ComponentGroup(ComponentGroupingDimension Dimension, string GroupKey, IReadOnlyList<string> MemberNodeIds);
