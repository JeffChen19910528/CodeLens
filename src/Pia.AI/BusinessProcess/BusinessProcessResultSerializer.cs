using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pia.AI.BusinessProcess;

/// <summary>Deterministic JSON rendering of a <see cref="BusinessProcessResult"/> (Phase 6-6-4B §63), mirroring the existing Reasoning/Explanation/Ask/Interpretation serializers. No AI provider configuration ever appears on this type, so there is no secret to redact.</summary>
public static class BusinessProcessResultSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string ToJson(BusinessProcessResult result) => JsonSerializer.Serialize(result, Options);

    public static BusinessProcessResult? FromJson(string json) => JsonSerializer.Deserialize<BusinessProcessResult>(json, Options);
}
