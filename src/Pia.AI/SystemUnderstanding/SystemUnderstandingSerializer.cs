using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pia.AI.SystemUnderstanding;

/// <summary>Deterministic JSON rendering of a <see cref="SystemUnderstanding"/> (Phase 6-6-1 §38), mirroring the existing Evidence/Reasoning/Explanation/Ask serializers.</summary>
public static class SystemUnderstandingSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string ToJson(SystemUnderstanding understanding) => JsonSerializer.Serialize(understanding, Options);

    public static SystemUnderstanding? FromJson(string json) => JsonSerializer.Deserialize<SystemUnderstanding>(json, Options);
}
