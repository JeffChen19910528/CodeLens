namespace Pia.Core.Models;

/// <summary>A column mentioned in a WHERE/JOIN/ORDER BY/GROUP BY clause. <paramref name="Table"/> is null when unqualified.</summary>
public sealed record ColumnReference(string? Table, string Column);
