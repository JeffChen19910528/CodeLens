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
internal static class AiProviderFactory
{
    /// <summary>Selects the provider. Currently only "openai" is recognized; unset/"none"/"mock" means offline.</summary>
    public const string ProviderEnvVar = "PIA_AI_PROVIDER";

    /// <summary>The credential. Never read from a CLI argument, never logged, never echoed.</summary>
    public const string ApiKeyEnvVar = "PIA_AI_API_KEY";

    public const string ModelEnvVar = "PIA_AI_MODEL";

    /// <summary>Optional — overrides the default OpenAI endpoint so Azure OpenAI's OpenAI-compatible route or a local model server (Ollama, LM Studio, vLLM, ...) can be used instead.</summary>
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

        if (!providerName.Equals("openai", StringComparison.OrdinalIgnoreCase))
        {
            warning = $"Unknown {ProviderEnvVar} value '{providerName}' (expected 'openai'); continuing without a real AI provider.";
            return null;
        }

        var apiKey = Environment.GetEnvironmentVariable(ApiKeyEnvVar);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            warning = $"{ProviderEnvVar}=openai but {ApiKeyEnvVar} is not set; continuing without a real AI provider.";
            return null;
        }

        var model = Environment.GetEnvironmentVariable(ModelEnvVar);
        if (string.IsNullOrWhiteSpace(model))
        {
            warning = $"{ProviderEnvVar}=openai but {ModelEnvVar} is not set; continuing without a real AI provider.";
            return null;
        }

        var endpoint = Environment.GetEnvironmentVariable(EndpointEnvVar);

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

        var options = new AIModelOptions("OpenAI", model, endpoint, apiKey, TimeoutSeconds: timeoutSeconds);
        return new OpenAiCompatibleProvider(options);
    }
}
