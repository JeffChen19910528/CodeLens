using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pia.AI.Documentation;

/// <summary>Deterministic JSON rendering of a <see cref="DocumentationPackage"/>, mirroring every other <c>*Serializer</c> in <c>Pia.AI</c> (identical <see cref="JsonSerializerOptions"/> to <see cref="DocumentSerializer"/>).</summary>
public static class DocumentationPackageSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string ToJson(DocumentationPackage package) => JsonSerializer.Serialize(package, Options);

    public static DocumentationPackage? FromJson(string json) => JsonSerializer.Deserialize<DocumentationPackage>(json, Options);
}
