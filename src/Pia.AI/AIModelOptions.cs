using System.Text.Json.Serialization;

namespace Pia.AI;

/// <summary>
/// Provider-independent model/connection configuration (Phase 6-1 §8). This is a plain
/// configuration record, not a provider implementation — nothing here talks to a network.
/// <see cref="ApiKey"/> is deliberately excluded from JSON serialization
/// (<see cref="JsonIgnoreAttribute"/>) and from the auto-generated record <c>ToString()</c> (via
/// the manual override below), so an accidental <c>Serialize(options)</c> or log line can never
/// leak it — this must never end up in analysis output or logs.
/// </summary>
public sealed record AIModelOptions(
    string Provider,
    string Model,
    string? Endpoint = null,
    [property: JsonIgnore] string? ApiKey = null,
    double? Temperature = null,
    int? MaxOutputTokens = null,
    int? TimeoutSeconds = null)
{
    public override string ToString() =>
        $"AIModelOptions {{ Provider = {Provider}, Model = {Model}, Endpoint = {Endpoint}, " +
        $"ApiKey = {(string.IsNullOrEmpty(ApiKey) ? "(none)" : "[REDACTED]")}, " +
        $"Temperature = {Temperature}, MaxOutputTokens = {MaxOutputTokens}, TimeoutSeconds = {TimeoutSeconds} }}";
}
