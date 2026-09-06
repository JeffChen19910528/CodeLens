using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pia.AI.Reasoning;

/// <summary>
/// Deterministic JSON rendering of a <see cref="ReasoningResult"/> (Phase 6-3 §32), mirroring
/// <see cref="Context.EvidenceContextSerializer"/>. Carries no AI provider configuration, so there
/// is no secret to redact here — <see cref="AIModelOptions"/> never appears inside a
/// <see cref="ReasoningResult"/>.
/// </summary>
public static class ReasoningResultSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string ToJson(ReasoningResult result) => JsonSerializer.Serialize(result, Options);
}
