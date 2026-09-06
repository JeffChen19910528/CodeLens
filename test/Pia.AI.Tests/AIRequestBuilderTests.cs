using Pia.AI.Context;
using Pia.AI.Prompts;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;

namespace Pia.AI.Tests;

public class AIRequestBuilderTests
{
    [Fact]
    public void Build_CombinesSystemPrompt_Context_AndQuestion_InOrder()
    {
        var graph = Graph([Node("A", KnowledgeNodeKind.Method)], []);
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("A"));

        var request = AIRequestBuilder.Build("What does A do?", context, model: "test-model");

        Assert.Equal(3, request.Messages.Count);
        Assert.Equal(AIMessageRole.System, request.Messages[0].Role);
        Assert.Equal(EvidenceBasedSystemPrompt.Text, request.Messages[0].Content);
        Assert.Equal(AIMessageRole.User, request.Messages[1].Role);
        Assert.Contains("\"Query\"", request.Messages[1].Content);
        Assert.Equal(AIMessageRole.User, request.Messages[2].Role);
        Assert.Equal("What does A do?", request.Messages[2].Content);
        Assert.Equal("test-model", request.Model);
    }

    [Fact]
    public void Build_IsDeterministic()
    {
        var graph = Graph([Node("A", KnowledgeNodeKind.Method)], []);
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("A"));

        var request1 = AIRequestBuilder.Build("Q", context);
        var request2 = AIRequestBuilder.Build("Q", context);

        Assert.Equal(request1.Messages[1].Content, request2.Messages[1].Content);
    }
}
