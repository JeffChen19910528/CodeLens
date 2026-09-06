namespace Pia.Core.Models;

/// <summary>
/// One method-shaped node in the <see cref="CallGraph"/>. <paramref name="ContainingTypeId"/> is
/// null when <paramref name="Id"/> does not correspond to a method declared in the analyzed
/// project (e.g. a resolved call into the BCL) — it is still a legitimate node, just external.
/// </summary>
public sealed record CallGraphNode(string Id, string? ContainingTypeId);
