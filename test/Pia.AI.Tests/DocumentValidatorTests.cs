using Pia.AI.BusinessProcess;
using Pia.AI.Documentation;
using Pia.AI.Interpretation;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;

namespace Pia.AI.Tests;

/// <summary>
/// Phase 7-1 validation tests (spec §19-B, §8's 10 rules): mirrors <see cref="EvidenceValidator"/>'s
/// exact decision rules against a <see cref="DocumentValidationContext"/> built from a
/// <see cref="SystemUnderstanding.SystemUnderstanding"/> — never promoting Inferred/Unknown to
/// Confirmed, never trusting a fabricated evidence id, and never treating an unresolved edge as
/// Confirmed.
/// </summary>
public class DocumentValidatorTests
{
    private static SystemUnderstanding.SystemUnderstanding BuildUnderstanding(KnowledgeGraph graph) =>
        SystemUnderstanding.SystemUnderstanding.Unify(
            null, StructuralDiscovery.Build(graph),
            new SystemInterpretation(null, null, [], [], [], [], [], [], [], [], ValidationStatus.Validated, false, null),
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

    private static KnowledgeGraph SampleGraph() => Graph(
        [
            Node("OrderSystem.OrderController", KnowledgeNodeKind.Class),
            Node("OrderSystem.OrderService", KnowledgeNodeKind.Class),
            Node("OrderSystem.OrderRepository.Insert()", KnowledgeNodeKind.Method),
        ],
        [
            Edge("OrderSystem.OrderController", "OrderSystem.OrderService", KnowledgeEdgeKind.DependsOn),
            Edge("OrderSystem.OrderRepository.Insert()", null, KnowledgeEdgeKind.Calls, status: ResolutionStatus.Unresolved),
        ]);

    private static DocumentClaim Claim(string statement, ConclusionStatus status, Confidence confidence, params EvidenceReference[] evidence) =>
        new("claim#1", new Conclusion(statement, status, confidence, evidence, null, ValidationStatus.Validated, []));

    [Fact]
    public void ConfirmedClaim_WithValidEvidence_RemainsConfirmed()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding(SampleGraph()));
        var claim = Claim("OrderController depends on OrderService.", ConclusionStatus.Confirmed, Confidence.High,
            EvidenceReference.ForEdge("OrderSystem.OrderController", "OrderSystem.OrderService", KnowledgeEdgeKind.DependsOn));

        var validated = DocumentValidator.ValidateClaim(claim, context);

        Assert.Equal(ConclusionStatus.Confirmed, validated.Conclusion.Status);
        Assert.Equal(ValidationStatus.Validated, validated.Conclusion.ValidationStatus);
    }

    [Fact]
    public void ConfirmedClaim_WithMissingEvidence_BecomesUnknownRejected()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding(SampleGraph()));
        var claim = Claim("OrderController does something.", ConclusionStatus.Confirmed, Confidence.High);

        var validated = DocumentValidator.ValidateClaim(claim, context);

        Assert.Equal(ConclusionStatus.Unknown, validated.Conclusion.Status);
        Assert.Equal(ValidationStatus.Rejected, validated.Conclusion.ValidationStatus);
    }

    [Fact]
    public void ConfirmedClaim_WithFabricatedEvidence_IsRejected_NeverBecomesConfirmed()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding(SampleGraph()));
        var claim = Claim("The system calls PaymentService.", ConclusionStatus.Confirmed, Confidence.High,
            EvidenceReference.ForNode("OrderSystem.PaymentService"));

        var validated = DocumentValidator.ValidateClaim(claim, context);

        Assert.Equal(ConclusionStatus.Unknown, validated.Conclusion.Status);
        Assert.Equal(ValidationStatus.Rejected, validated.Conclusion.ValidationStatus);
        Assert.NotEmpty(validated.Conclusion.Warnings);
    }

    [Fact]
    public void ConfirmedClaim_CitingUnresolvedEdge_IsDowngradedToUnknown()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding(SampleGraph()));
        var claim = Claim("OrderRepository.Insert resolves its dynamic call.", ConclusionStatus.Confirmed, Confidence.High,
            EvidenceReference.ForEdge("OrderSystem.OrderRepository.Insert()", null, KnowledgeEdgeKind.Calls));

        var validated = DocumentValidator.ValidateClaim(claim, context);

        Assert.NotEqual(ConclusionStatus.Confirmed, validated.Conclusion.Status);
        Assert.Equal(ValidationStatus.Downgraded, validated.Conclusion.ValidationStatus);
    }

    [Fact]
    public void InferredClaim_WithValidEvidence_RemainsInferred_NeverPromotedToConfirmed()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding(SampleGraph()));
        var claim = Claim("The system appears layered.", ConclusionStatus.Inferred, Confidence.Medium,
            EvidenceReference.ForEdge("OrderSystem.OrderController", "OrderSystem.OrderService", KnowledgeEdgeKind.DependsOn));

        var validated = DocumentValidator.ValidateClaim(claim, context);

        Assert.Equal(ConclusionStatus.Inferred, validated.Conclusion.Status);
        Assert.NotEqual(ConclusionStatus.Confirmed, validated.Conclusion.Status);
    }

    [Fact]
    public void UnknownClaim_RemainsUnknown_IsNotTreatedAsAnError()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding(SampleGraph()));
        var claim = Claim("Payment authorization cannot be established.", ConclusionStatus.Unknown, Confidence.Unknown);

        var validated = DocumentValidator.ValidateClaim(claim, context);

        Assert.Equal(ConclusionStatus.Unknown, validated.Conclusion.Status);
    }

    [Fact]
    public void FabricatedDatabaseObjectEvidence_IsRejected()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding(SampleGraph()));
        var claim = Claim("The system writes to dbo.Payments.", ConclusionStatus.Confirmed, Confidence.High,
            EvidenceReference.ForNode("dbo.Payments"));

        var validated = DocumentValidator.ValidateClaim(claim, context);

        Assert.Equal(ConclusionStatus.Unknown, validated.Conclusion.Status);
    }

    [Fact]
    public void PartiallyValidEvidence_RejectsTheWholeClaim_NeverSilentlyDropsTheBadReference()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding(SampleGraph()));
        var claim = Claim("OrderController depends on OrderService and PaymentService.", ConclusionStatus.Confirmed, Confidence.High,
            EvidenceReference.ForEdge("OrderSystem.OrderController", "OrderSystem.OrderService", KnowledgeEdgeKind.DependsOn),
            EvidenceReference.ForNode("OrderSystem.PaymentService"));

        var validated = DocumentValidator.ValidateClaim(claim, context);

        Assert.Equal(ConclusionStatus.Unknown, validated.Conclusion.Status);
        Assert.Equal(ValidationStatus.Rejected, validated.Conclusion.ValidationStatus);
        Assert.Single(validated.Conclusion.Evidence);
    }

    [Fact]
    public void ArtifactWithFabricatedEvidence_HasThatEvidenceRemoved_WithWarning()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding(SampleGraph()));
        var artifact = new DocumentArtifact(
            "artifact-1", "Sample", DocumentArtifactKind.Mermaid, "graph TD;",
            [
                new DocumentEvidence(EvidenceReference.ForNode("OrderSystem.OrderController"), "real", null),
                new DocumentEvidence(EvidenceReference.ForNode("OrderSystem.PaymentService"), "fake", null),
            ], []);
        var section = new DocumentSection("s1", "S", 1, null, [], [], [artifact]);
        var document = new Document("d", "T", DocumentType.Generic, [section], [], [], ValidationStatus.Validated, false, null);

        var (validated, warnings) = DocumentValidator.Validate(document, context);

        var validatedArtifact = validated.Sections.Single().Artifacts.Single();
        Assert.Single(validatedArtifact.Evidence);
        Assert.Equal("OrderSystem.OrderController", validatedArtifact.Evidence[0].Reference.NodeId);
        Assert.NotEmpty(warnings);
    }

    [Fact]
    public void ArtifactWithAllValidEvidence_IsUnchanged()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding(SampleGraph()));
        var artifact = new DocumentArtifact(
            "artifact-1", "Sample", DocumentArtifactKind.Mermaid, "graph TD;",
            [new DocumentEvidence(EvidenceReference.ForNode("OrderSystem.OrderController"), "real", null)], []);
        var section = new DocumentSection("s1", "S", 1, null, [], [], [artifact]);
        var document = new Document("d", "T", DocumentType.Generic, [section], [], [], ValidationStatus.Validated, false, null);

        var (validated, warnings) = DocumentValidator.Validate(document, context);

        Assert.Single(validated.Sections.Single().Artifacts.Single().Evidence);
        Assert.Empty(warnings);
    }

    [Fact]
    public void Validate_IsDeterministic_ForIdenticalInput()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding(SampleGraph()));
        var claim = Claim("OrderController depends on OrderService.", ConclusionStatus.Confirmed, Confidence.High,
            EvidenceReference.ForEdge("OrderSystem.OrderController", "OrderSystem.OrderService", KnowledgeEdgeKind.DependsOn));
        var section = new DocumentSection("s1", "S", 1, null, [claim], [], []);
        var document = new Document("d", "T", DocumentType.Generic, [section], [], [], ValidationStatus.Validated, false, null);

        var (validated1, _) = DocumentValidator.Validate(document, context);
        var (validated2, _) = DocumentValidator.Validate(document, context);

        Assert.Equal(DocumentSerializer.ToJson(validated1), DocumentSerializer.ToJson(validated2));
    }

    [Fact]
    public void Validate_RecomputesDocumentEvidence_FromFinalValidatedClaims_NotAStaleField()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding(SampleGraph()));
        var rejectedClaim = Claim("Fabricated.", ConclusionStatus.Confirmed, Confidence.High, EvidenceReference.ForNode("Fake"));
        var section = new DocumentSection("s1", "S", 1, null, [rejectedClaim], [], []);
        var document = new Document("d", "T", DocumentType.Generic, [section], [EvidenceReference.ForNode("Fake")], [], ValidationStatus.Validated, false, null);

        var (validated, _) = DocumentValidator.Validate(document, context);

        Assert.Empty(validated.Evidence);
    }

    [Fact]
    public void Validate_AggregateValidationStatus_DowngradedWhenMixed()
    {
        var context = DocumentValidationContext.From(BuildUnderstanding(SampleGraph()));
        var goodClaim = Claim("OrderController depends on OrderService.", ConclusionStatus.Confirmed, Confidence.High,
            EvidenceReference.ForEdge("OrderSystem.OrderController", "OrderSystem.OrderService", KnowledgeEdgeKind.DependsOn));
        var badClaim = Claim("Fabricated.", ConclusionStatus.Confirmed, Confidence.High, EvidenceReference.ForNode("Fake"));
        var section = new DocumentSection("s1", "S", 1, null, [goodClaim, badClaim], [], []);
        var document = new Document("d", "T", DocumentType.Generic, [section], [], [], ValidationStatus.Validated, false, null);

        var (validated, _) = DocumentValidator.Validate(document, context);

        Assert.Equal(ValidationStatus.Downgraded, validated.ValidationStatus);
    }

    [Fact]
    public void DocumentValidationContext_UnionsStructuralFactsAndAggregatedEvidence()
    {
        var understanding = BuildUnderstanding(SampleGraph());
        var context = DocumentValidationContext.From(understanding);

        Assert.True(context.Exists(EvidenceReference.ForNode("OrderSystem.OrderController")));
        Assert.False(context.Exists(EvidenceReference.ForNode("OrderSystem.PaymentService")));
    }

    [Fact]
    public void KnowledgeGraph_IsNeverTouched_ByDocumentValidation()
    {
        var graph = SampleGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;
        var understanding = BuildUnderstanding(graph);
        var context = DocumentValidationContext.From(understanding);

        var claim = Claim("Fabricated.", ConclusionStatus.Confirmed, Confidence.High, EvidenceReference.ForNode("Fake"));
        var section = new DocumentSection("s1", "S", 1, null, [claim], [], []);
        var document = new Document("d", "T", DocumentType.Generic, [section], [], [], ValidationStatus.Validated, false, null);

        DocumentValidator.Validate(document, context);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.DoesNotContain(graph.Nodes, n => n.Id == "Fake");
    }
}
