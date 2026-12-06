using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Pia.AI.OpenAi;
using Xunit;

namespace Pia.AI.OpenAi.Tests;

/// <summary>
/// Phase 8-1: <see cref="OpenAiCompatibleProvider"/> is the only vendor-specific class in the
/// solution. These tests exercise its wire-handling behavior entirely through a fake
/// <see cref="HttpMessageHandler"/> — no live network access and no real credential is ever
/// required, matching the phase's own "normal `dotnet test` must not require network access" rule.
/// </summary>
public class OpenAiCompatibleProviderTests
{
    private const string FakeApiKey = "sk-test-not-a-real-key-0000000000000000";

    private sealed class FakeHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        public List<string> RequestBodies { get; } = [];
        public int CallCount { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            Requests.Add(request);
            if (request.Content is not null)
            {
                RequestBodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
            }

            return await respond(request);
        }
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) => new(status)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };

    private static OpenAiCompatibleProvider CreateProvider(FakeHandler handler, string? apiKey = FakeApiKey, int? timeoutSeconds = null) =>
        new(new AIModelOptions("OpenAI", "gpt-test", ApiKey: apiKey, TimeoutSeconds: timeoutSeconds), new HttpClient(handler));

    private static AIRequest SampleRequest() => new(
        [new AIMessage(AIMessageRole.System, "system prompt"), new AIMessage(AIMessageRole.User, "user question")]);

    private const string SuccessBody = """
        {
          "model": "gpt-test",
          "choices": [ { "message": { "role": "assistant", "content": "the answer" }, "finish_reason": "stop" } ],
          "usage": { "prompt_tokens": 10, "completion_tokens": 5, "total_tokens": 15 }
        }
        """;

    // ---- 1. Successful response ----

    [Fact]
    public async Task SuccessfulResponse_IsParsedIntoAProviderNeutralAIResponse()
    {
        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.OK, SuccessBody)));
        var provider = CreateProvider(handler);

        var response = await provider.CompleteAsync(SampleRequest());

        Assert.Equal("the answer", response.Content);
        Assert.Equal("gpt-test", response.Model);
        Assert.Equal("OpenAI", response.Provider);
        Assert.Equal("stop", response.FinishReason);
        Assert.Equal(10, response.Usage!.PromptTokens);
        Assert.Equal(5, response.Usage.CompletionTokens);
        Assert.Equal(15, response.Usage.TotalTokens);
        Assert.Equal(1, handler.CallCount);
    }

    // ---- 2. Authentication failure ----

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task AuthenticationFailure_ThrowsImmediately_NeverRetries(HttpStatusCode status)
    {
        var handler = new FakeHandler((_) => Task.FromResult(new HttpResponseMessage(status)));
        var provider = CreateProvider(handler);

        var ex = await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(SampleRequest()));

        Assert.Equal("OpenAI", ex.Provider);
        Assert.Contains("Authentication", ex.Message);
        Assert.Equal(1, handler.CallCount);
    }

    // ---- 3. HTTP failure (transient, retried up to the bound then fails) ----

    [Fact]
    public async Task RepeatedServerError_RetriesABoundedNumberOfTimes_ThenFails()
    {
        var handler = new FakeHandler((_) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)));
        var provider = CreateProvider(handler);

        var ex = await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(SampleRequest()));

        Assert.Contains("500", ex.Message);
        Assert.Equal(OpenAiCompatibleProvider.MaxAttempts, handler.CallCount);
    }

    [Fact]
    public async Task NonTransientClientError_FailsImmediately_NeverRetries()
    {
        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.BadRequest, """{ "error": "context_length_exceeded" }""")));
        var provider = CreateProvider(handler);

        await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(SampleRequest()));

        Assert.Equal(1, handler.CallCount);
    }

    [Fact]
    public async Task TransientFailure_ThenSuccess_RecoversWithoutSurfacingAnError()
    {
        var attempt = 0;
        var handler = new FakeHandler((_) =>
        {
            attempt++;
            return Task.FromResult(attempt == 1
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : JsonResponse(HttpStatusCode.OK, SuccessBody));
        });

        var provider = CreateProvider(handler);

        var response = await provider.CompleteAsync(SampleRequest());

        Assert.Equal("the answer", response.Content);
        Assert.Equal(2, handler.CallCount);
    }

    // ---- 4. Timeout ----

    [Fact]
    public async Task Timeout_ThrowsAIProviderException_AfterBoundedRetries()
    {
        var handler = new FakeHandler((_) => throw new TaskCanceledException("simulated HttpClient timeout"));
        var provider = CreateProvider(handler);

        var ex = await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(SampleRequest()));

        Assert.Contains("timed out", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(OpenAiCompatibleProvider.MaxAttempts, handler.CallCount);
    }

    [Fact]
    public async Task CallerCancellation_IsNotMisreportedAsAProviderTimeout()
    {
        var handler = new FakeHandler((_) => throw new TaskCanceledException("caller cancelled"));
        var provider = CreateProvider(handler);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<TaskCanceledException>(() => provider.CompleteAsync(SampleRequest(), cts.Token));
    }

    // ---- 5. Empty response ----

    [Fact]
    public async Task EmptyChoicesArray_FailsSafely_WithAnActionableMessage()
    {
        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.OK, """{ "choices": [] }""")));
        var provider = CreateProvider(handler);

        var ex = await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(SampleRequest()));

        Assert.Contains("empty response", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CompletelyEmptyBody_FailsSafely_AsMalformedJson()
    {
        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.OK, string.Empty)));
        var provider = CreateProvider(handler);

        var ex = await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(SampleRequest()));

        Assert.Contains("malformed", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    // ---- 6/7. Malformed / invalid structured response ----

    [Fact]
    public async Task MalformedJson_FailsSafely_NeverThrowsAnUnhandledJsonException()
    {
        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.OK, "{ not valid json ]")));
        var provider = CreateProvider(handler);

        var ex = await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(SampleRequest()));

        Assert.Contains("malformed", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MissingMessageField_FailsSafely_RatherThanCrashing()
    {
        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.OK, """{ "choices": [ { "finish_reason": "stop" } ] }""")));
        var provider = CreateProvider(handler);

        var ex = await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(SampleRequest()));

        Assert.Contains("message", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MissingContentField_ProducesEmptyContent_RatherThanCrashing()
    {
        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.OK, """{ "choices": [ { "message": { "role": "assistant" } } ] }""")));
        var provider = CreateProvider(handler);

        var response = await provider.CompleteAsync(SampleRequest());

        Assert.Equal(string.Empty, response.Content);
    }

    // ---- 8. Deterministic request construction ----

    [Fact]
    public async Task IdenticalRequests_ProduceByteIdenticalPayloads()
    {
        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.OK, SuccessBody)));
        var provider = CreateProvider(handler);

        await provider.CompleteAsync(SampleRequest());
        await provider.CompleteAsync(SampleRequest());

        Assert.Equal(2, handler.RequestBodies.Count);
        Assert.Equal(handler.RequestBodies[0], handler.RequestBodies[1]);
    }

    [Fact]
    public async Task RequestPayload_CarriesEveryMessageInOrder_WithTheExpectedRoleTokens()
    {
        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.OK, SuccessBody)));
        var provider = CreateProvider(handler);

        await provider.CompleteAsync(SampleRequest());

        using var doc = JsonDocument.Parse(handler.RequestBodies[0]);
        var messages = doc.RootElement.GetProperty("messages");
        Assert.Equal(2, messages.GetArrayLength());
        Assert.Equal("system", messages[0].GetProperty("role").GetString());
        Assert.Equal("system prompt", messages[0].GetProperty("content").GetString());
        Assert.Equal("user", messages[1].GetProperty("role").GetString());
        Assert.Equal("user question", messages[1].GetProperty("content").GetString());
    }

    // ---- 9/10/11. Security ----

    [Fact]
    public async Task ApiKey_IsSentOnlyAsABearerHeader_NeverInTheRequestBody()
    {
        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.OK, SuccessBody)));
        var provider = CreateProvider(handler);

        await provider.CompleteAsync(SampleRequest());

        Assert.DoesNotContain(FakeApiKey, handler.RequestBodies[0]);
        Assert.Equal("Bearer", handler.Requests[0].Headers.Authorization!.Scheme);
        Assert.Equal(FakeApiKey, handler.Requests[0].Headers.Authorization!.Parameter);
    }

    [Fact]
    public async Task MissingApiKey_ThrowsBeforeAnyNetworkCall_AndNeverMentionsTheKey()
    {
        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.OK, SuccessBody)));
        var provider = CreateProvider(handler, apiKey: null);

        var ex = await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(SampleRequest()));

        Assert.Equal(0, handler.CallCount);
        Assert.Contains("API key", ex.Message);
    }

    [Fact]
    public async Task AuthenticationFailure_ExceptionMessage_NeverContainsTheApiKey()
    {
        var handler = new FakeHandler((_) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)));
        var provider = CreateProvider(handler);

        var ex = await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(SampleRequest()));

        Assert.DoesNotContain(FakeApiKey, ex.Message);
        Assert.DoesNotContain(FakeApiKey, ex.ToString());
    }

    [Fact]
    public void OpenAiOptions_NeverExposeTheApiKey_ViaToStringOrSerialization()
    {
        var options = new AIModelOptions("OpenAI", "gpt-test", ApiKey: FakeApiKey);

        Assert.DoesNotContain(FakeApiKey, options.ToString());
        Assert.DoesNotContain(FakeApiKey, JsonSerializer.Serialize(options));
    }

    // ---- Phase 8-6: invalid endpoint ----

    [Fact]
    public async Task InvalidEndpoint_ConnectionRefused_FailsSafely_AfterBoundedRetries_NeverLeaksTheKey()
    {
        // A real HttpClient against an unroutable loopback port — connection-refused is local and
        // instantaneous, so this stays fully offline/deterministic while still exercising a genuine
        // "invalid endpoint" failure through the real network stack (never a fake handler).
        var options = new AIModelOptions("OpenAI", "gpt-test", Endpoint: "http://127.0.0.1:1/v1/chat/completions", ApiKey: FakeApiKey);
        using var provider = new OpenAiCompatibleProvider(options);

        var ex = await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(SampleRequest()));

        Assert.DoesNotContain(FakeApiKey, ex.Message);
        Assert.DoesNotContain(FakeApiKey, ex.ToString());
    }

    // ---- Phase 8-6: a realistic OpenAI-shaped response flows through interpretation + validation ----

    [Fact]
    public async Task RealisticProviderResponse_FlowsThroughSystemInterpretation_ConfirmedFactSurvives_FabricatedProjectRejected()
    {
        const string webModuleId = "module:Web/Web.csproj";
        const string applicationModuleId = "module:Application/Application.csproj";
        const string fabricatedModuleId = "module:Payments/Payments.csproj";

        var envelope = $$"""
            {
              "model": "gpt-test",
              "choices": [ { "message": { "role": "assistant", "content": "{ \"architecturalObservations\": [ { \"statement\": \"Web depends on Application.\", \"status\": \"Confirmed\", \"confidence\": \"High\", \"evidence\": [ { \"edgeSourceId\": \"{{webModuleId}}\", \"edgeTargetId\": \"{{applicationModuleId}}\", \"edgeKind\": \"DependsOn\" } ] }, { \"statement\": \"Web also depends on a Payments project.\", \"status\": \"Confirmed\", \"confidence\": \"High\", \"evidence\": [ { \"edgeSourceId\": \"{{webModuleId}}\", \"edgeTargetId\": \"{{fabricatedModuleId}}\", \"edgeKind\": \"DependsOn\" } ] } ], \"functionalAreas\": [], \"businessConcepts\": [] }" }, "finish_reason": "stop" } ]
            }
            """;

        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.OK, envelope)));
        var provider = CreateProvider(handler);

        var graph = new Pia.Core.Models.KnowledgeGraph(
            [
                new Pia.Core.Models.KnowledgeNode(webModuleId, Pia.Core.Models.KnowledgeNodeKind.Module, "Web", null),
                new Pia.Core.Models.KnowledgeNode(applicationModuleId, Pia.Core.Models.KnowledgeNodeKind.Module, "Application", null),
            ],
            [
                new Pia.Core.Models.KnowledgeEdge(webModuleId, applicationModuleId, Pia.Core.Models.KnowledgeEdgeKind.DependsOn,
                    Pia.Core.Models.Confidence.High, Pia.Core.Models.ResolutionStatus.Resolved, null),
            ],
            [], []);

        var interpretationService = new Pia.AI.Interpretation.SystemInterpretationService(provider);
        var result = await interpretationService.InterpretAsync(graph, "TestSolution");

        Assert.Contains(result.ArchitecturalObservations, o =>
            o.Conclusion.Statement.Contains("Web depends on Application") && o.Conclusion.Status == Pia.AI.Reasoning.ConclusionStatus.Confirmed);
        Assert.Contains(result.ArchitecturalObservations, o =>
            o.Conclusion.Statement.Contains("Payments") && o.Conclusion.Status == Pia.AI.Reasoning.ConclusionStatus.Unknown);
        Assert.DoesNotContain(result.Confirmed, c => c.Statement.Contains("Payments"));
    }

    // ---- Phase 9-1: local OpenAI-compatible provider mode ----
    //
    // "Local" reuses this exact class — only `providerName`/`requireApiKey` differ from "openai" mode.
    // Every transport/parsing/retry code path above is already covered; these tests exercise the two
    // behavioral differences (no API key required, Name surfaces as "Local") plus a representative
    // slice of the failure modes against a real (never mocked) local-shaped configuration.

    private static OpenAiCompatibleProvider CreateLocalProvider(FakeHandler handler, string? apiKey = null, string? endpoint = null) =>
        new(new AIModelOptions("Local", "local-model", Endpoint: endpoint, ApiKey: apiKey), new HttpClient(handler),
            providerName: "Local", requireApiKey: false);

    [Fact]
    public async Task LocalMode_NoApiKeyConfigured_SucceedsWithoutOne_AndSendsNoAuthorizationHeader()
    {
        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.OK, SuccessBody)));
        var provider = CreateLocalProvider(handler);

        var response = await provider.CompleteAsync(SampleRequest());

        Assert.Equal("the answer", response.Content);
        Assert.Equal("Local", response.Provider);
        Assert.Equal("Local", provider.Name);
        Assert.Null(handler.Requests[0].Headers.Authorization);
    }

    [Fact]
    public async Task LocalMode_WithOptionalApiKey_StillSendsItAsABearerHeader()
    {
        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.OK, SuccessBody)));
        var provider = CreateLocalProvider(handler, apiKey: "local-secret-token");

        await provider.CompleteAsync(SampleRequest());

        Assert.Equal("Bearer", handler.Requests[0].Headers.Authorization!.Scheme);
        Assert.Equal("local-secret-token", handler.Requests[0].Headers.Authorization!.Parameter);
    }

    [Fact]
    public async Task LocalMode_MalformedResponse_FailsSafely_NeverThrowsUnhandled()
    {
        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.OK, "{ not valid json ]")));
        var provider = CreateLocalProvider(handler);

        var ex = await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(SampleRequest()));

        Assert.Equal("Local", ex.Provider);
        Assert.Contains("malformed", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LocalMode_HttpError_FailsSafely_WithAnActionableMessage()
    {
        var handler = new FakeHandler((_) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)));
        var provider = CreateLocalProvider(handler);

        var ex = await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(SampleRequest()));

        Assert.Contains("400", ex.Message);
    }

    [Fact]
    public async Task LocalMode_Timeout_FailsSafely_AfterBoundedRetries()
    {
        var handler = new FakeHandler((_) => throw new TaskCanceledException("simulated local server hang"));
        var provider = CreateLocalProvider(handler);

        var ex = await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(SampleRequest()));

        Assert.Contains("timed out", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(OpenAiCompatibleProvider.MaxAttempts, handler.CallCount);
    }

    [Fact]
    public async Task LocalMode_ConnectionRefused_FailsSafely_NeverFabricatesAResponse()
    {
        // A real HttpClient (no fake handler) against a genuinely refused local loopback port —
        // fully offline/deterministic, no real local model server required.
        var options = new AIModelOptions("Local", "local-model", Endpoint: "http://127.0.0.1:1/v1/chat/completions");
        using var provider = new OpenAiCompatibleProvider(options, providerName: "Local", requireApiKey: false);

        var ex = await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(SampleRequest()));

        Assert.Equal("Local", ex.Provider);
    }

    [Fact]
    public async Task LocalMode_ResponseFlowsThroughSystemInterpretation_ConfirmedFactSurvives_FabricatedProjectRejected()
    {
        const string webModuleId = "module:Web/Web.csproj";
        const string applicationModuleId = "module:Application/Application.csproj";
        const string fabricatedModuleId = "module:Payments/Payments.csproj";

        var envelope = $$"""
            {
              "model": "local-model",
              "choices": [ { "message": { "role": "assistant", "content": "{ \"architecturalObservations\": [ { \"statement\": \"Web depends on Application.\", \"status\": \"Confirmed\", \"confidence\": \"High\", \"evidence\": [ { \"edgeSourceId\": \"{{webModuleId}}\", \"edgeTargetId\": \"{{applicationModuleId}}\", \"edgeKind\": \"DependsOn\" } ] }, { \"statement\": \"Web also depends on a Payments project.\", \"status\": \"Confirmed\", \"confidence\": \"High\", \"evidence\": [ { \"edgeSourceId\": \"{{webModuleId}}\", \"edgeTargetId\": \"{{fabricatedModuleId}}\", \"edgeKind\": \"DependsOn\" } ] } ], \"functionalAreas\": [], \"businessConcepts\": [] }" }, "finish_reason": "stop" } ]
            }
            """;

        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.OK, envelope)));
        var provider = CreateLocalProvider(handler);

        var graph = new Pia.Core.Models.KnowledgeGraph(
            [
                new Pia.Core.Models.KnowledgeNode(webModuleId, Pia.Core.Models.KnowledgeNodeKind.Module, "Web", null),
                new Pia.Core.Models.KnowledgeNode(applicationModuleId, Pia.Core.Models.KnowledgeNodeKind.Module, "Application", null),
            ],
            [
                new Pia.Core.Models.KnowledgeEdge(webModuleId, applicationModuleId, Pia.Core.Models.KnowledgeEdgeKind.DependsOn,
                    Pia.Core.Models.Confidence.High, Pia.Core.Models.ResolutionStatus.Resolved, null),
            ],
            [], []);

        var interpretationService = new Pia.AI.Interpretation.SystemInterpretationService(provider);
        var result = await interpretationService.InterpretAsync(graph, "TestSolution");

        Assert.Contains(result.ArchitecturalObservations, o =>
            o.Conclusion.Statement.Contains("Web depends on Application") && o.Conclusion.Status == Pia.AI.Reasoning.ConclusionStatus.Confirmed);
        Assert.Contains(result.ArchitecturalObservations, o =>
            o.Conclusion.Statement.Contains("Payments") && o.Conclusion.Status == Pia.AI.Reasoning.ConclusionStatus.Unknown);
        Assert.DoesNotContain(result.Confirmed, c => c.Statement.Contains("Payments"));
    }

    [Fact]
    public async Task LocalMode_ArchitectureAwareAsk_DistinguishesConfirmedFromInferred()
    {
        const string webModuleId = "module:Web/Web.csproj";
        const string applicationModuleId = "module:Application/Application.csproj";
        const string infrastructureModuleId = "module:Infrastructure/Infrastructure.csproj";

        var envelope = $$"""
            {
              "model": "local-model",
              "choices": [ { "message": { "role": "assistant", "content": "{ \"answer\": \"Web depends on Application, which depends on Infrastructure.\", \"conclusions\": [ { \"statement\": \"Web depends on Application.\", \"status\": \"Confirmed\", \"confidence\": \"High\", \"evidence\": [ { \"edgeSourceId\": \"{{webModuleId}}\", \"edgeTargetId\": \"{{applicationModuleId}}\", \"edgeKind\": \"DependsOn\" } ] }, { \"statement\": \"This dependency chain is consistent with a layered architecture.\", \"status\": \"Inferred\", \"confidence\": \"Medium\", \"evidence\": [ { \"edgeSourceId\": \"{{webModuleId}}\", \"edgeTargetId\": \"{{applicationModuleId}}\", \"edgeKind\": \"DependsOn\" } ] } ] }" }, "finish_reason": "stop" } ]
            }
            """;

        var handler = new FakeHandler((_) => Task.FromResult(JsonResponse(HttpStatusCode.OK, envelope)));
        var provider = CreateLocalProvider(handler);

        var graph = new Pia.Core.Models.KnowledgeGraph(
            [
                new Pia.Core.Models.KnowledgeNode(webModuleId, Pia.Core.Models.KnowledgeNodeKind.Module, "Web", null),
                new Pia.Core.Models.KnowledgeNode(applicationModuleId, Pia.Core.Models.KnowledgeNodeKind.Module, "Application", null),
                new Pia.Core.Models.KnowledgeNode(infrastructureModuleId, Pia.Core.Models.KnowledgeNodeKind.Module, "Infrastructure", null),
            ],
            [
                new Pia.Core.Models.KnowledgeEdge(webModuleId, applicationModuleId, Pia.Core.Models.KnowledgeEdgeKind.DependsOn,
                    Pia.Core.Models.Confidence.High, Pia.Core.Models.ResolutionStatus.Resolved, null),
                new Pia.Core.Models.KnowledgeEdge(applicationModuleId, infrastructureModuleId, Pia.Core.Models.KnowledgeEdgeKind.DependsOn,
                    Pia.Core.Models.Confidence.High, Pia.Core.Models.ResolutionStatus.Resolved, null),
            ],
            [], []);

        var askService = new Pia.AI.Ask.SoftwareAskService(provider);
        var result = await askService.AskAsync(graph, "What is the dependency direction?");

        Assert.Equal(Pia.AI.Question.QuestionIntent.SystemOverview, result.Intent);
        Assert.NotEqual(Pia.AI.Explanation.TargetResolutionKind.NotFound, result.ResolutionStatus);
        Assert.Contains(result.Confirmed, c => c.Statement.Contains("Web depends on Application"));
        Assert.Contains(result.Inferred, c => c.Statement.Contains("layered architecture"));
    }

    [Theory]
    [InlineData("http://api.example.com/v1/chat/completions")]
    [InlineData("ftp://api.example.com/v1")]
    [InlineData("file:///etc/passwd")]
    [InlineData("not a url")]
    public async Task CompleteAsync_RejectsUnsafeEndpoint_WithoutSendingAnything(string endpoint)
    {
        var handler = new FakeHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        using var provider = new OpenAiCompatibleProvider(
            new AIModelOptions("OpenAI", "m", endpoint, FakeApiKey), new HttpClient(handler));

        await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(
            new AIRequest([new AIMessage(AIMessageRole.User, "hi")])));

        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task CompleteAsync_RedirectResponse_IsNotFollowedAndNotRetried()
    {
        var handler = new FakeHandler(_ =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.Redirect);
            r.Headers.Location = new Uri("https://evil.example.com/");
            return Task.FromResult(r);
        });
        using var provider = new OpenAiCompatibleProvider(
            new AIModelOptions("OpenAI", "m", "https://api.example.com/v1", FakeApiKey), new HttpClient(handler));

        var ex = await Assert.ThrowsAsync<AIProviderException>(() => provider.CompleteAsync(
            new AIRequest([new AIMessage(AIMessageRole.User, "hi")])));

        Assert.Contains("redirect", ex.Message);
        Assert.Equal(1, handler.CallCount);
    }
}
