using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pia.AI.Ask;

/// <summary>Deterministic JSON rendering of an <see cref="AskResult"/> (Phase 6-5 §35), mirroring <see cref="Explanation.ExplanationResultSerializer"/>. No AI provider configuration ever appears on this type, so there is no secret to redact.</summary>
public static class AskResultSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string ToJson(AskResult result) => JsonSerializer.Serialize(result, Options);

    public static AskResult? FromJson(string json) => JsonSerializer.Deserialize<AskResult>(json, Options);
}
