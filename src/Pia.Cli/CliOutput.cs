using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pia.Cli;

/// <summary>Every file the CLI writes goes through here.</summary>
internal static class CliOutput
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static void WriteJson<T>(string path, T value) =>
        File.WriteAllText(path, JsonSerializer.Serialize(value, JsonOptions));

    public static void Wrote(string path)
    {
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    /// <summary>Writes one text artifact under <paramref name="directory"/>, creating it first.</summary>
    public static void WriteArtifact(string directory, string fileName, string content)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, fileName);
        File.WriteAllText(path, content);
        Wrote(path);
    }

    public static string Extension(string format) => format == "json" ? ".json" : ".txt";

    public static string SafeFileName(string value) =>
        string.Concat(value.Select(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_'));
}
