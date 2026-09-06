using Pia.AI.Explanation;
using Pia.AI.Reasoning;
using Pia.Core.Models;
using Xunit;

namespace Pia.AI.Tests;

/// <summary>Covers Phase 6-4 §16, §35, §43: text formatting, determinism, and Confirmed/Inferred/Unknown separation.</summary>
public class ExplanationFormatterTests
{
    private static ExplanationResult SampleResult() => new(
        "A",
        TargetResolutionKind.Resolved,
        "A",
        KnowledgeNodeKind.Method,
        "A calls B.",
        [new Conclusion("A calls B.", ConclusionStatus.Confirmed, Confidence.High, [EvidenceReference.ForEdge("A", "B", KnowledgeEdgeKind.Calls)], null, ValidationStatus.Validated, [])],
        [new Conclusion("Layered design.", ConclusionStatus.Inferred, Confidence.Medium, [EvidenceReference.ForNode("A")], null, ValidationStatus.Validated, [])],
        [new Conclusion("Unclear.", ConclusionStatus.Unknown, Confidence.Unknown, [], null, ValidationStatus.Rejected, ["no evidence"])],
        [new Pia.AI.Context.EvidenceContextPath(["A", "B", "dbo.Orders"])],
        [new DatabaseAccessEntry("dbo.Orders", TableAccessKind.Write)],
        ["OrderSystem.IOrderRepository"],
        [EvidenceReference.ForEdge("A", "B", KnowledgeEdgeKind.Calls)],
        [],
        ["a warning"],
        ValidationStatus.Downgraded);

    [Fact]
    public void Format_IsDeterministic()
    {
        var result = SampleResult();

        Assert.Equal(ExplanationFormatter.Format(result), ExplanationFormatter.Format(result));
    }

    [Fact]
    public void Format_SeparatesConfirmedInferredAndUnknown_IntoDistinctSections()
    {
        var text = ExplanationFormatter.Format(SampleResult());

        var confirmedIndex = text.IndexOf("Confirmed Findings", StringComparison.Ordinal);
        var inferredIndex = text.IndexOf("Inferred Findings", StringComparison.Ordinal);
        var unknownIndex = text.IndexOf("Unknown / Undetermined", StringComparison.Ordinal);

        Assert.True(confirmedIndex >= 0 && inferredIndex > confirmedIndex && unknownIndex > inferredIndex);
        Assert.Contains("A calls B.", text);
        Assert.Contains("Layered design.", text);
        Assert.Contains("Unclear.", text);
    }

    [Fact]
    public void Format_ShowsExecutionFlow_FromExistingPaths()
    {
        var text = ExplanationFormatter.Format(SampleResult());

        Assert.Contains("A\n    -> B\n    -> dbo.Orders", text);
    }

    [Fact]
    public void Format_ShowsDatabaseWrites()
    {
        var text = ExplanationFormatter.Format(SampleResult());

        Assert.Contains("WRITE", text);
        Assert.Contains("dbo.Orders", text);
    }

    [Fact]
    public void Format_NotFound_ProducesClearMessage()
    {
        var text = ExplanationFormatter.Format(ExplanationResult.NotFound("Missing.Thing"));

        Assert.Contains("Target not found", text);
        Assert.Contains("Missing.Thing", text);
    }

    [Fact]
    public void Format_Ambiguous_ListsCandidates()
    {
        var candidates = new[]
        {
            new KnowledgeNode("A.CreateOrder()", KnowledgeNodeKind.Method, "CreateOrder", null),
            new KnowledgeNode("B.CreateOrder()", KnowledgeNodeKind.Method, "CreateOrder", null),
        };

        var text = ExplanationFormatter.Format(ExplanationResult.Ambiguous("CreateOrder", candidates));

        Assert.Contains("ambiguous", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("A.CreateOrder()", text);
        Assert.Contains("B.CreateOrder()", text);
    }

    [Fact]
    public void JsonSerialization_RoundTrips()
    {
        var original = SampleResult();

        var json = ExplanationResultSerializer.ToJson(original);
        var roundTripped = ExplanationResultSerializer.FromJson(json);

        Assert.NotNull(roundTripped);
        Assert.Equal(original.TargetNodeId, roundTripped!.TargetNodeId);
        Assert.Equal(original.Confirmed.Count, roundTripped.Confirmed.Count);
        Assert.Equal(original.Confirmed[0].Statement, roundTripped.Confirmed[0].Statement);
        Assert.Equal(original.DatabaseAccess, roundTripped.DatabaseAccess);
        Assert.Equal(original.ExecutionPaths.Count, roundTripped.ExecutionPaths.Count);
    }

    [Fact]
    public void JsonOutput_NeverContainsApiKeyField()
    {
        var json = ExplanationResultSerializer.ToJson(SampleResult());

        Assert.DoesNotContain("ApiKey", json);
    }
}
