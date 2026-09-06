using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Pia.AI.OpenAi;

/// <summary>
/// Phase 8-1: the first real, network-backed <see cref="IAIProvider"/>. Speaks the OpenAI Chat
/// Completions wire format (<c>POST {endpoint}</c> with a <c>{ model, messages, ... }</c> body and
/// an <c>Authorization: Bearer</c> header) — the same format OpenAI itself, Azure OpenAI's
/// OpenAI-compatible route, and most local model servers (Ollama, LM Studio, vLLM, ...) all accept,
/// so pointing <see cref="AIModelOptions.Endpoint"/> at a different URL is enough to reach any of
/// them without a second provider implementation. This class is the ENTIRE vendor-specific surface
/// in the solution — no HTTP/JSON-wire detail leaks past <see cref="CompleteAsync"/>, which returns
/// only the provider-neutral <see cref="AIResponse"/> the rest of <c>Pia.AI</c> already expects.
/// </summary>
public sealed class OpenAiCompatibleProvider : IAIProvider, IDisposable
{
    internal const string DefaultEndpoint = "https://api.openai.com/v1/chat/completions";
    private const int DefaultTimeoutSeconds = 60;

    /// <summary>1 initial attempt + up to 2 retries on a transient (5xx/429) failure — bounded, never unbounded (Phase 8-1 "Performance").</summary>
    internal const int MaxAttempts = 3;

    private readonly AIModelOptions _options;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;

    public string Name => "OpenAI";

    /// <param name="httpClient">
    /// Injected for testing (a fake handler simulates the wire without any network access); when
    /// omitted a real <see cref="HttpClient"/> is created and owned (disposed with this provider).
    /// </param>
    public OpenAiCompatibleProvider(AIModelOptions options, HttpClient? httpClient = null)
    {
        _options = options;
        _ownsHttpClient = httpClient is null;
        _httpClient = httpClient ?? new HttpClient();
        _httpClient.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds is > 0 ? options.TimeoutSeconds.Value : DefaultTimeoutSeconds);
    }

    public async Task<AIResponse> CompleteAsync(AIRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            // Never included in the message: only the fact that a key is missing, never its value.
            throw new AIProviderException(Name, "No API key configured for the OpenAI provider.");
        }

        var endpoint = string.IsNullOrWhiteSpace(_options.Endpoint) ? DefaultEndpoint : _options.Endpoint;
        var payload = BuildPayload(request, _options);

        Exception? lastTransientFailure = null;

        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            HttpResponseMessage httpResponse;
            try
            {
                using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint)
                {
                    Content = JsonContent.Create(payload),
                };
                httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);

                httpResponse = await _httpClient.SendAsync(httpRequest, cancellationToken).ConfigureAwait(false);
            }
            catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
            {
                // HttpClient surfaces its own configured timeout as a TaskCanceledException whose
                // token is NOT the caller's — distinguishes "we timed out" from "caller cancelled".
                lastTransientFailure = ex;
                if (attempt >= MaxAttempts)
                {
                    throw new AIProviderException(Name, "Request to the AI provider timed out.", ex);
                }

                await DelayBeforeRetryAsync(attempt, cancellationToken).ConfigureAwait(false);
                continue;
            }
            catch (HttpRequestException ex)
            {
                lastTransientFailure = ex;
                if (attempt >= MaxAttempts)
                {
                    throw new AIProviderException(Name, "Network error while contacting the AI provider.", ex);
                }

                await DelayBeforeRetryAsync(attempt, cancellationToken).ConfigureAwait(false);
                continue;
            }

            using (httpResponse)
            {
                if (httpResponse.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    // Never retryable — a bad/missing credential will not fix itself on retry, and
                    // the error text below never echoes the credential itself.
                    throw new AIProviderException(Name, $"Authentication with the AI provider failed (HTTP {(int)httpResponse.StatusCode}).");
                }

                if (!httpResponse.IsSuccessStatusCode)
                {
                    var isTransient = (int)httpResponse.StatusCode >= 500 || httpResponse.StatusCode == HttpStatusCode.TooManyRequests;
                    if (isTransient && attempt < MaxAttempts)
                    {
                        lastTransientFailure = new AIProviderException(Name, $"HTTP {(int)httpResponse.StatusCode} from the AI provider.");
                        await DelayBeforeRetryAsync(attempt, cancellationToken).ConfigureAwait(false);
                        continue;
                    }

                    throw new AIProviderException(Name, $"HTTP {(int)httpResponse.StatusCode} from the AI provider.");
                }

                var body = await httpResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                return ParseResponse(body, request.Model ?? _options.Model);
            }
        }

        throw new AIProviderException(Name, "Request to the AI provider failed after retries.", lastTransientFailure);
    }

    private static Task DelayBeforeRetryAsync(int attempt, CancellationToken cancellationToken) =>
        Task.Delay(TimeSpan.FromMilliseconds(150 * attempt), cancellationToken);

    internal static object BuildPayload(AIRequest request, AIModelOptions options) => new
    {
        model = request.Model ?? options.Model,
        messages = request.Messages.Select(m => new { role = RoleToken(m.Role), content = m.Content }).ToArray(),
        temperature = request.Temperature ?? options.Temperature,
        max_tokens = request.MaxOutputTokens ?? options.MaxOutputTokens,
    };

    private static string RoleToken(AIMessageRole role) => role switch
    {
        AIMessageRole.System => "system",
        AIMessageRole.Assistant => "assistant",
        _ => "user",
    };

    internal AIResponse ParseResponse(string body, string? modelFallback)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(body);
        }
        catch (JsonException ex)
        {
            throw new AIProviderException(Name, "The AI provider returned malformed JSON.", ex);
        }

        using (doc)
        {
            var root = doc.RootElement;

            if (!root.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0)
            {
                throw new AIProviderException(Name, "The AI provider returned an empty response (no choices).");
            }

            var firstChoice = choices[0];
            if (!firstChoice.TryGetProperty("message", out var message))
            {
                throw new AIProviderException(Name, "The AI provider response is missing the expected 'message' field.");
            }

            var content = message.TryGetProperty("content", out var contentEl) && contentEl.ValueKind == JsonValueKind.String
                ? contentEl.GetString() ?? string.Empty
                : string.Empty;

            var model = root.TryGetProperty("model", out var modelEl) && modelEl.ValueKind == JsonValueKind.String
                ? modelEl.GetString()
                : modelFallback;

            var finishReason = firstChoice.TryGetProperty("finish_reason", out var finishEl) && finishEl.ValueKind == JsonValueKind.String
                ? finishEl.GetString()
                : null;

            AIUsage? usage = null;
            if (root.TryGetProperty("usage", out var usageEl) && usageEl.ValueKind == JsonValueKind.Object)
            {
                usage = new AIUsage(
                    ReadOptionalInt(usageEl, "prompt_tokens"),
                    ReadOptionalInt(usageEl, "completion_tokens"),
                    ReadOptionalInt(usageEl, "total_tokens"));
            }

            return new AIResponse(content, model, Name, usage, finishReason);
        }
    }

    private static int? ReadOptionalInt(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : null;

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }
}
