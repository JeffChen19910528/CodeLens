namespace Pia.AI.BusinessProcess;

/// <summary>
/// Bounded settings for <see cref="BusinessProcessInterpretationService"/> (Phase 6-6-4B §21) —
/// deliberately minimal, mirroring <see cref="Interpretation.SystemInterpretationRequest"/>'s style.
/// <see cref="MaxProcesses"/> bounds how many distinct candidate entry points get an AI call at all;
/// <see cref="MaxStepsPerProcess"/> caps how many validated steps one process keeps.
/// </summary>
public sealed record BusinessProcessRequest(
    int MaxProcesses = 10,
    int MaxStepsPerProcess = 20,
    int MaxPaths = 10,
    int MaxNodes = 200,
    int MaxEdges = 400,
    int MaxEvidence = 200,
    string? Model = null,
    double? Temperature = null,
    int? MaxOutputTokens = null);
