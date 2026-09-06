using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pia.AI.Documentation;

/// <summary>Deterministic JSON rendering of a <see cref="Document"/> (Phase 7-1 §11), mirroring every other <c>*Serializer</c> in <c>Pia.AI</c>. No AI provider configuration ever appears on this type, so there is no secret to redact.</summary>
public static class DocumentSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string ToJson(Document document) => JsonSerializer.Serialize(document, Options);

    public static Document? FromJson(string json) => JsonSerializer.Deserialize<Document>(json, Options);
}
