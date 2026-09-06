using Pia.Core.Models;

namespace Pia.AI.Explanation;

/// <summary>One READS/WRITES fact surfaced in an explanation (Phase 6-4 §18) — reuses <see cref="TableAccessKind"/> from Phase 3 rather than a new kind enum.</summary>
public sealed record DatabaseAccessEntry(string Table, TableAccessKind AccessKind);
