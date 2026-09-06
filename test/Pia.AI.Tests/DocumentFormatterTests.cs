using Pia.AI.Documentation;
using Pia.AI.Reasoning;
using Pia.Core.Models;
using Xunit;

namespace Pia.AI.Tests;

/// <summary>Phase 7-1 formatter tests (spec §19-D): Markdown/JSON rendering, deterministic repeated output, stable ordering, and honest Unknown/Inferred rendering.</summary>
public class DocumentFormatterTests
{
    private static Conclusion Conclusion(string statement, ConclusionStatus status, Confidence confidence = Confidence.Medium, params EvidenceReference[] evidence) =>
        new(statement, status, confidence, evidence, null, ValidationStatus.Validated, []);

    private static Document SampleDocument()
    {
        var confirmed = new DocumentClaim("s1#1", Conclusion("OrderController exists.", ConclusionStatus.Confirmed, Confidence.High, EvidenceReference.ForNode("OrderSystem.OrderController")));
        var inferred = new DocumentClaim("s1#2", Conclusion("The system appears layered.", ConclusionStatus.Inferred, Confidence.Medium, EvidenceReference.ForNode("OrderSystem.OrderController")));
        var unknown = new DocumentClaim("s1#3", Conclusion("Payment authorization cannot be established.", ConclusionStatus.Unknown, Confidence.Unknown));

        var sectionB = new DocumentSection("b", "B Section", 2, null, [inferred], [], []);
        var sectionA = new DocumentSection("a", "A Section", 1, "A summary.", [confirmed, unknown], [], []);

        return new Document("document:generic", "System Documentation", DocumentType.Generic, [sectionB, sectionA], [], [], ValidationStatus.Downgraded, false, null);
    }

    [Fact]
    public void Format_RendersSectionsInOrder_NotListOrder()
    {
        var text = DocumentFormatter.Format(SampleDocument());

        Assert.True(text.IndexOf("A Section", StringComparison.Ordinal) < text.IndexOf("B Section", StringComparison.Ordinal));
    }

    [Fact]
    public void Format_NeverRendersUnknownOrInferredAsConfirmed()
    {
        var text = DocumentFormatter.Format(SampleDocument());

        Assert.Contains("[Confirmed · High] OrderController exists.", text);
        Assert.Contains("[Inferred · Medium] The system appears layered.", text);
        Assert.Contains("[Unknown · Unknown] Payment authorization cannot be established.", text);
    }

    [Fact]
    public void Format_RendersEvidence_ForClaimsThatHaveIt()
    {
        var text = DocumentFormatter.Format(SampleDocument());

        Assert.Contains("Evidence: OrderSystem.OrderController", text);
    }

    [Fact]
    public void Format_ShowsSummaryText_ForSectionsWithoutClaims()
    {
        var text = DocumentFormatter.Format(SampleDocument());

        Assert.Contains("A summary.", text);
    }

    [Fact]
    public void Format_ShowsOverallValidationStatus()
    {
        var text = DocumentFormatter.Format(SampleDocument());

        Assert.Contains("Overall validation status: Downgraded", text);
    }

    [Fact]
    public void Format_ShowsTruncationNotice_WhenTruncated()
    {
        var truncated = SampleDocument() with { IsTruncated = true, TruncationReason = "capped at 5" };

        var text = DocumentFormatter.Format(truncated);

        Assert.Contains("TRUNCATED: capped at 5", text);
    }

    [Fact]
    public void Format_IsDeterministic_ForRepeatedCalls()
    {
        var document = SampleDocument();

        Assert.Equal(DocumentFormatter.Format(document), DocumentFormatter.Format(document));
    }

    [Fact]
    public void Json_RoundTrips_AndPreservesSectionOrderField()
    {
        var document = SampleDocument();
        var json = DocumentSerializer.ToJson(document);
        var roundTripped = DocumentSerializer.FromJson(json);

        Assert.NotNull(roundTripped);
        Assert.Equal(document.Sections.Select(s => s.Order), roundTripped.Sections.Select(s => s.Order));
    }

    [Fact]
    public void Json_IsDeterministic_ForRepeatedSerialization()
    {
        var document = SampleDocument();

        Assert.Equal(DocumentSerializer.ToJson(document), DocumentSerializer.ToJson(document));
    }

    [Fact]
    public void Json_ContainsStatusAsString_NotAnInteger()
    {
        var json = DocumentSerializer.ToJson(SampleDocument());

        Assert.Contains("\"Confirmed\"", json);
        Assert.Contains("\"Inferred\"", json);
        Assert.Contains("\"Unknown\"", json);
    }
}
