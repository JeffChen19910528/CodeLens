using System.Text.Json;
using System.Text.Json.Serialization;

namespace Pia.AI.Context;

/// <summary>
/// Deterministic JSON rendering of an <see cref="EvidenceContext"/> (Phase 6-2 §19) — suitable
/// both for the AI request body and for `pia context` debug output. Determinism comes from
/// <see cref="KnowledgeGraphContextBuilder"/> always producing its node/edge/path lists in a
/// stable (BFS) order; this serializer just writes that order out without re-sorting or
/// otherwise varying by call.
/// </summary>
public static class EvidenceContextSerializer
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string ToJson(EvidenceContext context) => JsonSerializer.Serialize(context, Options);
}
