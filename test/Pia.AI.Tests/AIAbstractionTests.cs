using Pia.AI.Providers;
using Xunit;

namespace Pia.AI.Tests;

/// <summary>Covers Phase 6-1 spec §23 items 1-6.</summary>
public class AIAbstractionTests
{
    [Fact]
    public async Task IAIProvider_Contract_ReturnsAResponse()
    {
        IAIProvider provider = new MockAIProvider();
        var request = new AIRequest([new AIMessage(AIMessageRole.User, "hello")]);

        var response = await provider.CompleteAsync(request);

        Assert.NotNull(response.Content);
        Assert.Equal("Mock", response.Provider);
    }

    [Fact]
    public async Task MockProvider_DoesNotThrow_AndRecordsReceivedRequest()
    {
        var provider = new MockAIProvider();
        var request = new AIRequest([new AIMessage(AIMessageRole.User, "hello")]);

        await provider.CompleteAsync(request);

        var received = Assert.Single(provider.ReceivedRequests);
        Assert.Same(request, received);
    }

    [Fact]
    public async Task MockProvider_DeterministicResponder_ProducesStableContent()
    {
        var provider = new MockAIProvider(req => $"echo:{req.Messages[0].Content}");

        var response1 = await provider.CompleteAsync(new AIRequest([new AIMessage(AIMessageRole.User, "abc")]));
        var response2 = await provider.CompleteAsync(new AIRequest([new AIMessage(AIMessageRole.User, "abc")]));

        Assert.Equal("echo:abc", response1.Content);
        Assert.Equal(response1.Content, response2.Content);
    }

    [Fact]
    public void AIRequest_PreservesMessageOrdering()
    {
        var messages = new List<AIMessage>
        {
            new(AIMessageRole.System, "system"),
            new(AIMessageRole.User, "user-1"),
            new(AIMessageRole.Assistant, "assistant-1"),
            new(AIMessageRole.User, "user-2"),
        };

        var request = new AIRequest(messages);

        Assert.Equal(AIMessageRole.System, request.Messages[0].Role);
        Assert.Equal(AIMessageRole.User, request.Messages[1].Role);
        Assert.Equal(AIMessageRole.Assistant, request.Messages[2].Role);
        Assert.Equal(AIMessageRole.User, request.Messages[3].Role);
        Assert.Equal("user-2", request.Messages[3].Content);
    }

    [Fact]
    public async Task AIResponse_PreservesGeneratedContent()
    {
        var provider = new MockAIProvider(_ => "the generated text");

        var response = await provider.CompleteAsync(new AIRequest([new AIMessage(AIMessageRole.User, "q")]));

        Assert.Equal("the generated text", response.Content);
    }

    [Fact]
    public void AIResponse_UsageIsOptional_AndCanBeFullyOrPartiallyPresent()
    {
        var noUsage = new AIResponse("text", "model-x", "Mock");
        var partialUsage = new AIResponse("text", "model-x", "Mock", new AIUsage(PromptTokens: 10, CompletionTokens: null, TotalTokens: null));
        var fullUsage = new AIResponse("text", "model-x", "Mock", new AIUsage(10, 5, 15));

        Assert.Null(noUsage.Usage);
        Assert.Equal(10, partialUsage.Usage!.PromptTokens);
        Assert.Null(partialUsage.Usage.CompletionTokens);
        Assert.Equal(15, fullUsage.Usage!.TotalTokens);
    }

    [Fact]
    public void AIModelOptions_NeverExposesApiKey_ViaToStringOrJsonSerialization()
    {
        var options = new AIModelOptions("OpenAI", "gpt-x", ApiKey: "sk-super-secret-value");

        var text = options.ToString();
        var json = System.Text.Json.JsonSerializer.Serialize(options);

        Assert.DoesNotContain("sk-super-secret-value", text);
        Assert.DoesNotContain("sk-super-secret-value", json);
        Assert.Contains("[REDACTED]", text);
    }
}
