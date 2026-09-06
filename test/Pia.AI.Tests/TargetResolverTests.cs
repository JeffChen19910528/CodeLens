using Pia.AI.Explanation;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;

namespace Pia.AI.Tests;

/// <summary>Covers Phase 6-4 §25: target resolution.</summary>
public class TargetResolverTests
{
    private static Core.Models.KnowledgeGraph SampleGraph() => Graph(
        [
            Node("OrderSystem.OrderController", KnowledgeNodeKind.Class, "OrderController"),
            Node("OrderSystem.OrderController.CreateOrder(int, string)", KnowledgeNodeKind.Method, "CreateOrder"),
            Node("OrderSystem.OrderService.CreateOrder(int, string)", KnowledgeNodeKind.Method, "CreateOrder"),
            Node("dbo.Orders", KnowledgeNodeKind.Table, "Orders"),
        ],
        []);

    [Fact]
    public void ExactMethodTarget_ByStableId_Resolves()
    {
        var result = TargetResolver.Resolve(SampleGraph(), "OrderSystem.OrderController.CreateOrder(int, string)");

        Assert.Equal(TargetResolutionKind.Resolved, result.Kind);
        Assert.Equal("OrderSystem.OrderController.CreateOrder(int, string)", result.Node!.Id);
    }

    [Fact]
    public void ExactClassTarget_Resolves()
    {
        var result = TargetResolver.Resolve(SampleGraph(), "OrderSystem.OrderController");

        Assert.Equal(TargetResolutionKind.Resolved, result.Kind);
        Assert.Equal(KnowledgeNodeKind.Class, result.Node!.Kind);
    }

    [Fact]
    public void ExactTableTarget_Resolves()
    {
        var result = TargetResolver.Resolve(SampleGraph(), "dbo.Orders");

        Assert.Equal(TargetResolutionKind.Resolved, result.Kind);
        Assert.Equal(KnowledgeNodeKind.Table, result.Node!.Kind);
    }

    [Fact]
    public void StableNodeId_IsTriedBeforeAnyNameMatching()
    {
        // "dbo.Orders" is both a node id and could partial-match other things — id lookup must win outright.
        var result = TargetResolver.Resolve(SampleGraph(), "dbo.Orders");

        Assert.Equal("dbo.Orders", result.Node!.Id);
    }

    [Fact]
    public void MissingTarget_ReturnsNotFound()
    {
        var result = TargetResolver.Resolve(SampleGraph(), "OrderSystem.DoesNotExist");

        Assert.Equal(TargetResolutionKind.NotFound, result.Kind);
        Assert.Null(result.Node);
    }

    [Fact]
    public void AmbiguousTarget_ReturnsAllCandidates_NeverPicksOne()
    {
        var result = TargetResolver.Resolve(SampleGraph(), "CreateOrder");

        Assert.Equal(TargetResolutionKind.Ambiguous, result.Kind);
        Assert.Null(result.Node);
        Assert.Equal(2, result.Candidates.Count);
        Assert.Contains(result.Candidates, n => n.Id == "OrderSystem.OrderController.CreateOrder(int, string)");
        Assert.Contains(result.Candidates, n => n.Id == "OrderSystem.OrderService.CreateOrder(int, string)");
    }

    [Fact]
    public void EmptyTarget_ReturnsNotFound_NotAnException()
    {
        var result = TargetResolver.Resolve(SampleGraph(), "");

        Assert.Equal(TargetResolutionKind.NotFound, result.Kind);
    }

    [Fact]
    public void InvalidWhitespaceTarget_ReturnsNotFound()
    {
        var result = TargetResolver.Resolve(SampleGraph(), "   ");

        Assert.Equal(TargetResolutionKind.NotFound, result.Kind);
    }

    [Fact]
    public void PartialNameMatch_ResolvesWhenUnique()
    {
        // "Order" matches nothing by exact id or exact label, only via the broader FindNodes substring stage.
        var result = TargetResolver.Resolve(SampleGraph(), "dbo.Ord");

        Assert.Equal(TargetResolutionKind.Resolved, result.Kind);
        Assert.Equal("dbo.Orders", result.Node!.Id);
    }
}
