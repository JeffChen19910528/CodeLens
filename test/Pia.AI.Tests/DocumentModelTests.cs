using Pia.AI.Documentation;
using Pia.AI.Reasoning;
using Pia.Core.Models;
using Xunit;

namespace Pia.AI.Tests;

/// <summary>Phase 7-1 model-level tests (spec §19-A): construction, deterministic ordering, and JSON round-trip for every new Documentation/ type.</summary>
public class DocumentModelTests
{
    private static Conclusion Conclusion(string statement, ConclusionStatus status = ConclusionStatus.Confirmed, params EvidenceReference[] evidence) =>
        new(statement, status, Confidence.High, evidence, "reasoning", ValidationStatus.Validated, []);

    [Fact]
    public void DocumentClaim_WrapsAConclusion_WithoutDuplicatingItsFields()
    {
        var conclusion = Conclusion("OrderController exists.");
        var claim = new DocumentClaim("components-types#1", conclusion);

        Assert.Equal("components-types#1", claim.Id);
        Assert.Same(conclusion, claim.Conclusion);
        Assert.Equal(ConclusionStatus.Confirmed, claim.Conclusion.Status);
    }

    [Fact]
    public void DocumentSection_PreservesExplicitOrder_NotInsertionOrDictionaryOrder()
    {
        var sections = new[]
        {
            new DocumentSection("b", "B", 2, null, [], [], []),
            new DocumentSection("a", "A", 1, null, [], [], []),
        };

        var ordered = sections.OrderBy(s => s.Order).Select(s => s.Id).ToArray();

        Assert.Equal(["a", "b"], ordered);
    }

    [Fact]
    public void DocumentArtifact_CarriesItsOwnEvidence_SeparatelyFromClaims()
    {
        var evidence = new DocumentEvidence(EvidenceReference.ForNode("A"), "Node A", null);
        var artifact = new DocumentArtifact("artifact-1", "Sample", DocumentArtifactKind.Mermaid, "graph TD; A-->B;", [evidence], []);

        Assert.Single(artifact.Evidence);
        Assert.Equal("A", artifact.Evidence[0].Reference.NodeId);
    }

    [Fact]
    public void DocumentEvidence_CarriesReferenceDescriptionAndOptionalSource()
    {
        var source = new SourceEvidence("OrderController.cs", 12, 12, 1, 1);
        var evidence = new DocumentEvidence(EvidenceReference.ForNode("OrderSystem.OrderController"), "OrderController class", source);

        Assert.Equal("OrderSystem.OrderController", evidence.Reference.NodeId);
        Assert.Equal("OrderController.cs", evidence.Source!.FilePath);
    }

    [Fact]
    public void Document_Construction_ExposesAllRequiredFields()
    {
        var section = new DocumentSection("s1", "Section", 1, null, [new DocumentClaim("s1#1", Conclusion("x"))], [], []);
        var document = new Document(
            "document:generic", "System Documentation", DocumentType.Generic,
            [section], [EvidenceReference.ForNode("x")], ["warn"], ValidationStatus.Validated, false, null);

        Assert.Equal(DocumentType.Generic, document.DocumentType);
        Assert.Single(document.Sections);
        Assert.Single(document.Evidence);
        Assert.Single(document.Warnings);
    }

    [Fact]
    public void DocumentGenerationRequest_DefaultsAreSaneAndBounded()
    {
        var request = new DocumentGenerationRequest();

        Assert.Equal(DocumentType.Generic, request.Type);
        Assert.True(request.MaximumSections > 0);
        Assert.True(request.MaximumClaims > 0);
        Assert.True(request.MaximumArtifacts >= 0);
    }

    [Fact]
    public void DocumentGenerationResult_Failed_ReturnsAnHonestDocument_NeverThrows()
    {
        var result = DocumentGenerationResult.Failed("boom");

        Assert.Equal(ValidationStatus.Rejected, result.ValidationStatus);
        Assert.Contains("boom", result.Errors.Single());
        Assert.NotNull(result.Document);
        Assert.Empty(result.Document.Sections);
    }

    [Fact]
    public void Document_JsonRoundTrip_PreservesSectionsClaimsAndEvidence()
    {
        var claim = new DocumentClaim("s1#1", Conclusion("OrderController exists.", ConclusionStatus.Confirmed, EvidenceReference.ForNode("OrderSystem.OrderController")));
        var section = new DocumentSection("s1", "Section One", 1, "summary text", [claim], [], []);
        var document = new Document("document:generic", "Title", DocumentType.Generic, [section], [EvidenceReference.ForNode("OrderSystem.OrderController")], [], ValidationStatus.Validated, false, null);

        var json = DocumentSerializer.ToJson(document);
        var roundTripped = DocumentSerializer.FromJson(json);

        Assert.NotNull(roundTripped);
        var rtSection = Assert.Single(roundTripped.Sections);
        Assert.Equal("summary text", rtSection.Summary);
        var rtClaim = Assert.Single(rtSection.Claims);
        Assert.Equal("OrderController exists.", rtClaim.Conclusion.Statement);
        Assert.Equal(ConclusionStatus.Confirmed, rtClaim.Conclusion.Status);
    }

    [Fact]
    public void DocumentSerializer_Output_IsDeterministic_AndCarriesNoSecrets()
    {
        var claim = new DocumentClaim("s1#1", Conclusion("x"));
        var section = new DocumentSection("s1", "S", 1, null, [claim], [], []);
        var document = new Document("document:generic", "Title", DocumentType.Generic, [section], [], [], ValidationStatus.Validated, false, null);

        var json1 = DocumentSerializer.ToJson(document);
        var json2 = DocumentSerializer.ToJson(document);

        Assert.Equal(json1, json2);
        Assert.DoesNotContain("ApiKey", json1);
    }
}
