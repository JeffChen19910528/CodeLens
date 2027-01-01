using Pia.AI;
using Pia.AI.Providers;

namespace Pia.Cli;

/// <summary>The single choke point through which every AI-assisted command obtains its provider.</summary>
internal static class AiProviders
{
    /// <summary>The configured real provider, or an offline one answering with <paramref name="offlineResponse"/> — an honest empty placeholder, never fabricated insight.</summary>
    public static IAIProvider Create(string offlineResponse)
    {
        var configured = AiProviderFactory.TryCreateConfiguredProvider(out var warning);
        if (warning is not null)
        {
            Console.Error.WriteLine(Localization.Warning(warning));
        }

        return configured ?? new MockAIProvider(_ => offlineResponse);
    }
}
