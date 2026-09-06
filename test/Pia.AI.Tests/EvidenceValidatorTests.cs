using Pia.AI.Reasoning;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;

namespace Pia.AI.Tests;

/// <summary>Covers Phase 6-3 §13-§15, §19: the evidence validator / hallucination guard.</summary>
public class EvidenceValidatorTests
{
    private static Pia.AI.Context.EvidenceContext BuildContext(
        IReadOnlyList<KnowledgeNode> nodes, IReadOnlyList<KnowledgeEdge> edges, string targetId = "A") =>
        Pia.AI.Context.KnowledgeGraphContextBuilder.Build(Graph(nodes, edges), Pia.AI.Context.ContextRequest.ForNode(targetId));

    [Fact]
    public void ConfirmedClaim_WithRealResolvedEdge_IsValidated()
    {
        var context = BuildContext(
            [Node("A", KnowledgeNodeKind.Method), Node("B", KnowledgeNodeKind.Method)],
            [Edge("A", "B", KnowledgeEdgeKind.Calls)]);

        var candidate = new CandidateConclusion("A calls B.", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForEdge("A", "B", KnowledgeEdgeKind.Calls)], "Direct CALLS edge.");

        var result = EvidenceValidator.Validate(candidate, context);

        Assert.Equal(ConclusionStatus.Confirmed, result.Status);
        Assert.Equal(ValidationStatus.Validated, result.ValidationStatus);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void UnsupportedConfirmedClaim_WithNoEvidence_IsRejectedToUnknown()
    {
        var context = BuildContext([Node("A", KnowledgeNodeKind.Method)], []);

        var candidate = new CandidateConclusion("A does something magical.", ConclusionStatus.Confirmed, Confidence.High, [], null);

        var result = EvidenceValidator.Validate(candidate, context);

        Assert.Equal(ConclusionStatus.Unknown, result.Status);
        Assert.Equal(Confidence.Unknown, result.Confidence);
        Assert.Equal(ValidationStatus.Rejected, result.ValidationStatus);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public void NonexistentNodeReference_IsRejected()
    {
        var context = BuildContext([Node("A", KnowledgeNodeKind.Method)], []);

        var candidate = new CandidateConclusion("A depends on PaymentService.", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForNode("PaymentService")], null);

        var result = EvidenceValidator.Validate(candidate, context);

        Assert.Equal(ConclusionStatus.Unknown, result.Status);
        Assert.Equal(ValidationStatus.Rejected, result.ValidationStatus);
    }

    [Fact]
    public void NonexistentEdgeReference_IsRejected()
    {
        var context = BuildContext([Node("A", KnowledgeNodeKind.Method), Node("B", KnowledgeNodeKind.Method)], []);

        var candidate = new CandidateConclusion("A writes to dbo.Payments.", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForEdge("A", "dbo.Payments", KnowledgeEdgeKind.Writes)], null);

        var result = EvidenceValidator.Validate(candidate, context);

        Assert.Equal(ConclusionStatus.Unknown, result.Status);
        Assert.Equal(ValidationStatus.Rejected, result.ValidationStatus);
    }

    [Fact]
    public void ConfirmedClaim_CitingAnUnresolvedEdge_IsDowngradedToUnknown()
    {
        // The real edge exists (A -Calls-> null, Unresolved) — AI cites it correctly but still
        // wrongly claims Confirmed resolution of a specific target.
        var context = BuildContext(
            [Node("A", KnowledgeNodeKind.Method)],
            [Edge("A", null, KnowledgeEdgeKind.Calls, status: ResolutionStatus.Unresolved)]);

        var candidate = new CandidateConclusion("A calls OrderRepository.", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForEdge("A", null, KnowledgeEdgeKind.Calls)], null);

        var result = EvidenceValidator.Validate(candidate, context);

        Assert.Equal(ConclusionStatus.Unknown, result.Status);
        Assert.Equal(ValidationStatus.Downgraded, result.ValidationStatus);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public void InferredClaim_WithRealSupportingEdges_IsValidated_NotPromotedToConfirmed()
    {
        var context = BuildContext(
            [Node("Controller", KnowledgeNodeKind.Class), Node("Service", KnowledgeNodeKind.Class), Node("Repository", KnowledgeNodeKind.Class)],
            [Edge("Controller", "Service", KnowledgeEdgeKind.DependsOn), Edge("Service", "Repository", KnowledgeEdgeKind.DependsOn)],
            targetId: "Controller");

        var candidate = new CandidateConclusion(
            "The application appears to use a layered architecture.", ConclusionStatus.Inferred, Confidence.Medium,
            [EvidenceReference.ForEdge("Controller", "Service", KnowledgeEdgeKind.DependsOn), EvidenceReference.ForEdge("Service", "Repository", KnowledgeEdgeKind.DependsOn)],
            "Controller depends on Service which depends on Repository.");

        var result = EvidenceValidator.Validate(candidate, context);

        Assert.Equal(ConclusionStatus.Inferred, result.Status);
        Assert.Equal(Confidence.Medium, result.Confidence);
        Assert.Equal(ValidationStatus.Validated, result.ValidationStatus);
    }

    [Fact]
    public void UnknownClaim_WithNoEvidenceCited_RemainsUnknown_NotAnError()
    {
        var context = BuildContext([Node("A", KnowledgeNodeKind.Method)], []);

        var candidate = new CandidateConclusion(
            "Insufficient evidence to determine whether payment authorization occurs.",
            ConclusionStatus.Unknown, Confidence.Unknown, [], "No payment-related evidence in context.");

        var result = EvidenceValidator.Validate(candidate, context);

        // Unknown with no cited evidence is still routed through the "no evidence" rejection path,
        // but the resulting Status/Confidence is unchanged (already Unknown/Unknown) — no harm done.
        Assert.Equal(ConclusionStatus.Unknown, result.Status);
        Assert.Equal(Confidence.Unknown, result.Confidence);
    }

    [Fact]
    public void PartiallyValidEvidence_StillRejectsTheWholeClaim()
    {
        var context = BuildContext(
            [Node("A", KnowledgeNodeKind.Method), Node("B", KnowledgeNodeKind.Method)],
            [Edge("A", "B", KnowledgeEdgeKind.Calls)]);

        var candidate = new CandidateConclusion("A calls B and writes to dbo.Fake.", ConclusionStatus.Confirmed, Confidence.High,
            [EvidenceReference.ForEdge("A", "B", KnowledgeEdgeKind.Calls), EvidenceReference.ForEdge("A", "dbo.Fake", KnowledgeEdgeKind.Writes)],
            null);

        var result = EvidenceValidator.Validate(candidate, context);

        Assert.Equal(ConclusionStatus.Unknown, result.Status);
        Assert.Equal(ValidationStatus.Rejected, result.ValidationStatus);
    }
}
