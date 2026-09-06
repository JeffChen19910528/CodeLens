using Pia.AI;
using Pia.AI.OpenAi;

namespace Pia.Cli;

/// <summary>
/// Phase 8-1: the smallest configuration mechanism that lets a user opt into a real AI provider —
/// environment variables, read once per command. There is no config file and no secret is ever
/// accepted as a command-line argument (which would leak into shell history/process listings).
/// When nothing is configured, every caller falls back to its own existing, honest offline
/// <c>MockAIProvider</c> placeholder exactly as before this phase: real AI is additive, never
/// mandatory, and every static-analysis-only command (<c>scan</c>/<c>analyze</c>/<c>graph</c>/
/// <c>structure</c>/<c>context</c>) never calls this factory at all.
/// </summary>
/// <remarks>
/// Phase 9-1 adds a third mode, "local" — a local OpenAI-compatible model server (Ollama, LM Studio,
/// vLLM, llama.cpp's server, ...), reached through the exact same <see cref="OpenAiCompatibleProvider"/>
/// class as "openai", only with <c>requireApiKey: false</c> and no default endpoint. No runtime name
/// is ever referenced anywhere in this file or in <see cref="OpenAiCompatibleProvider"/> — the user's
/// own <see cref="EndpointEnvVar"/> value is the only thing that determines which server is actually
/// contacted, so this factory stays coupled to a wire format, never to a vendor.
/// </remarks>
internal static class AiProviderFactory
{
    /// <summary>Selects the provider: "openai", "local", or unset/"none"/"mock" for offline.</summary>
    public const string ProviderEnvVar = "PIA_AI_PROVIDER";

    /// <summary>The credential. Never read from a CLI argument, never logged, never echoed. Required for "openai"; optional for "local".</summary>
    public const string ApiKeyEnvVar = "PIA_AI_API_KEY";

    public const string ModelEnvVar = "PIA_AI_MODEL";

    /// <summary>
    /// For "openai": optional, overrides the default OpenAI endpoint (e.g. for Azure OpenAI's
    /// OpenAI-compatible route). For "local": REQUIRED — deliberately no default is provided, since
    /// any single default port/path would implicitly couple PIA to one specific local model runtime
    /// (Ollama, LM Studio, vLLM, ...); the user always states explicitly which local server to use.
    /// </summary>
    public const string EndpointEnvVar = "PIA_AI_ENDPOINT";

    /// <summary>Optional, in seconds. Defaults to 60 when unset or invalid.</summary>
    public const string TimeoutEnvVar = "PIA_AI_TIMEOUT_SECONDS";

    /// <summary>
    /// Returns a real, network-backed <see cref="IAIProvider"/> when <see cref="ProviderEnvVar"/>
    /// selects one and its required configuration is present; otherwise <c>null</c>. Never throws —
    /// a misconfiguration is reported via <paramref name="warning"/> so the caller can print it and
    /// continue in offline mode, exactly like a genuinely unconfigured environment.
    /// </summary>
    public static IAIProvider? TryCreateConfiguredProvider(out string? warning)
    {
        warning = null;
        var providerName = Environment.GetEnvironmentVariable(ProviderEnvVar);

        if (string.IsNullOrWhiteSpace(providerName)
            || providerName.Equals("none", StringComparison.OrdinalIgnoreCase)
            || providerName.Equals("mock", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var isLocal = providerName.Equals("local", StringComparison.OrdinalIgnoreCase);
        if (!isLocal && !providerName.Equals("openai", StringComparison.OrdinalIgnoreCase))
        {
            warning = $"Unknown {ProviderEnvVar} value '{providerName}' (expected 'openai' or 'local'); continuing without a real AI provider.";
            return null;
        }

        var apiKey = Environment.GetEnvironmentVariable(ApiKeyEnvVar);
        if (!isLocal && string.IsNullOrWhiteSpace(apiKey))
        {
            warning = $"{ProviderEnvVar}=openai but {ApiKeyEnvVar} is not set; continuing without a real AI provider.";
            return null;
        }

        var model = Environment.GetEnvironmentVariable(ModelEnvVar);
        if (string.IsNullOrWhiteSpace(model))
        {
            warning = $"{ProviderEnvVar}={providerName} but {ModelEnvVar} is not set; continuing without a real AI provider.";
            return null;
        }

        var endpoint = Environment.GetEnvironmentVariable(EndpointEnvVar);
        if (isLocal && string.IsNullOrWhiteSpace(endpoint))
        {
            // No default for local mode — see EndpointEnvVar's doc comment for why one is never
            // guessed on the user's behalf.
            warning = $"{ProviderEnvVar}=local but {EndpointEnvVar} is not set; continuing without a real AI provider.";
            return null;
        }

        int? timeoutSeconds = null;
        var timeoutText = Environment.GetEnvironmentVariable(TimeoutEnvVar);
        if (!string.IsNullOrWhiteSpace(timeoutText))
        {
            if (int.TryParse(timeoutText, out var parsed) && parsed > 0)
            {
                timeoutSeconds = parsed;
            }
            else
            {
                warning = $"Ignoring invalid {TimeoutEnvVar} value '{timeoutText}'; using the default timeout.";
            }
        }

        var options = new AIModelOptions(isLocal ? "Local" : "OpenAI", model, endpoint, apiKey, TimeoutSeconds: timeoutSeconds);
        return new OpenAiCompatibleProvider(options, providerName: isLocal ? "Local" : "OpenAI", requireApiKey: !isLocal);
    }
}
