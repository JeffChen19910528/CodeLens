namespace Pia.AI;

/// <summary>Thrown by an <see cref="IAIProvider"/> when a completion fails. Never include request secrets (e.g. an API key) in <see cref="Exception.Message"/>.</summary>
public sealed class AIProviderException(string provider, string message, Exception? innerException = null)
    : Exception(message, innerException)
{
    public string Provider { get; } = provider;
}
