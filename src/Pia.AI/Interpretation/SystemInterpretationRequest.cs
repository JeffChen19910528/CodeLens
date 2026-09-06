namespace Pia.AI.Interpretation;

/// <summary>
/// Bounded settings for <see cref="SystemInterpretationService"/> (Phase 6-6-3 §43) — deliberately
/// minimal, mirroring the defaults <see cref="Ask.SystemOverviewContextBuilder"/> already uses so a
/// caller does not have to think about tuning this unless it wants a tighter/looser context.
/// </summary>
public sealed record SystemInterpretationRequest(
    int MaxNodes = 200,
    int MaxEdges = 400,
    string? Model = null,
    double? Temperature = null,
    int? MaxOutputTokens = null);
