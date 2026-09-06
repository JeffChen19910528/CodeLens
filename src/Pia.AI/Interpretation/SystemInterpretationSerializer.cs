using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pia.AI.Interpretation;

/// <summary>Deterministic JSON rendering of a <see cref="SystemInterpretation"/> (Phase 6-6-3 §49), mirroring the existing Reasoning/Explanation/Ask serializers. No AI provider configuration ever appears on this type, so there is no secret to redact.</summary>
public static class SystemInterpretationSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string ToJson(SystemInterpretation interpretation) => JsonSerializer.Serialize(interpretation, Options);

    public static SystemInterpretation? FromJson(string json) => JsonSerializer.Deserialize<SystemInterpretation>(json, Options);
}
