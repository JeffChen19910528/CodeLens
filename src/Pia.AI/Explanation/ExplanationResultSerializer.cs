using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pia.AI.Explanation;

/// <summary>Deterministic JSON rendering of an <see cref="ExplanationResult"/> (Phase 6-4 §20, §34), mirroring the existing Evidence/Reasoning serializers. Carries no AI provider configuration, so there is no secret to redact.</summary>
public static class ExplanationResultSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string ToJson(ExplanationResult result) => JsonSerializer.Serialize(result, Options);

    public static ExplanationResult? FromJson(string json) => JsonSerializer.Deserialize<ExplanationResult>(json, Options);
}
