namespace Pia.Core.Models;

/// <summary>Kind of node along a unified <see cref="ExecutionPath"/> (Phase 4 §7).</summary>
public enum ExecutionNodeKind
{
    Method,
    SqlStatement,
    DatabaseObject,
}
