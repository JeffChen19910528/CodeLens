using Pia.AI.Context;
using Pia.AI.Interpretation;
using Pia.AI.Reasoning;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;

namespace Pia.AI.Tests;

/// <summary>Model-level tests for the Phase 6-6-3 types (spec §54): wrapping, serialization round-trip, honest fallbacks.</summary>
public class SystemInterpretationModelTests
{
    private static Conclusion SampleConclusion(ConclusionStatus status = ConclusionStatus.Inferred) => new(
        "The system appears to support order creation.", status, Confidence.Medium,
        [EvidenceReference.ForNode("OrderSystem.OrderService")], "reasoning", ValidationStatus.Validated, []);

    [Fact]
    public void SystemPurpose_Wraps_TheGivenConclusion_WithoutDuplicatingFields()
    {
        var conclusion = SampleConclusion();
        var purpose = new SystemPurpose(conclusion);

        Assert.Same(conclusion, purpose.Conclusion);
        Assert.Equal(ConclusionStatus.Inferred, purpose.Conclusion.Status);
    }

    [Fact]
    public void SystemPurpose_Unavailable_IsUnknown_AndNeverConfirmed()
    {
        var purpose = SystemPurpose.Unavailable("no provider configured");

        Assert.Equal(ConclusionStatus.Unknown, purpose.Conclusion.Status);
        Assert.Equal(ValidationStatus.Rejected, purpose.Conclusion.ValidationStatus);
        Assert.Contains("no provider configured", purpose.Conclusion.Warnings.Single());
    }

    [Fact]
    public void FunctionalArea_CarriesNameSeparatelyFromTheWrappedConclusion()
    {
        var area = new FunctionalArea("Order Creation", SampleConclusion());

        Assert.Equal("Order Creation", area.Name);
        Assert.Equal("The system appears to support order creation.", area.Conclusion.Statement);
    }

    [Fact]
    public void BusinessConceptCandidate_CarriesNameSeparatelyFromTheWrappedConclusion()
    {
        var concept = new BusinessConceptCandidate("Order", SampleConclusion());

        Assert.Equal("Order", concept.Name);
    }

    [Fact]
    public void SystemInterpretation_Unavailable_HasNoPurposeAndNoConclusions()
    {
        var result = SystemInterpretation.Unavailable("MyProject", "No AI provider is configured yet.");

        Assert.Null(result.Purpose);
        Assert.Empty(result.FunctionalAreas);
        Assert.Empty(result.BusinessConcepts);
        Assert.Empty(result.ArchitecturalObservations);
        Assert.Empty(result.Confirmed);
        Assert.Empty(result.Inferred);
        Assert.Empty(result.Unknown);
        Assert.Equal(ValidationStatus.Rejected, result.ValidationStatus);
        Assert.Contains("No AI provider is configured yet.", result.Warnings.Single());
    }

    [Fact]
    public void SystemInterpretation_JsonRoundTrip_PreservesEveryField()
    {
        var context = KnowledgeGraphContextBuilder.Build(
            Graph([Node("OrderSystem.OrderService", KnowledgeNodeKind.Class)], []),
            ContextRequest.ForNode("OrderSystem.OrderService"));

        const string mockJson = """
            { "purpose": { "statement": "Order management.", "status": "Inferred", "confidence": "Medium",
                "reasoning": "r", "evidence": [ { "nodeId": "OrderSystem.OrderService" } ] },
              "functionalAreas": [
                { "name": "Order Creation", "description": "Creates orders.", "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "nodeId": "OrderSystem.OrderService" } ] }
              ],
              "businessConcepts": [
                { "name": "Order", "description": "Represents an order.", "status": "Inferred", "confidence": "Low",
                  "evidence": [ { "nodeId": "OrderSystem.OrderService" } ] }
              ],
              "architecturalObservations": []
            }
            """;

        var result = SystemInterpretationService.BuildResult("MyProject", mockJson, context);
        var json = SystemInterpretationSerializer.ToJson(result);
        var roundTripped = SystemInterpretationSerializer.FromJson(json);

        Assert.NotNull(roundTripped);
        Assert.Equal(result.Project, roundTripped.Project);
        Assert.Equal(result.Purpose?.Conclusion.Statement, roundTripped.Purpose?.Conclusion.Statement);
        Assert.Equal(result.FunctionalAreas.Count, roundTripped.FunctionalAreas.Count);
        Assert.Equal(result.BusinessConcepts.Count, roundTripped.BusinessConcepts.Count);
        Assert.Equal(result.Confirmed.Count, roundTripped.Confirmed.Count);
        Assert.Equal(result.Inferred.Count, roundTripped.Inferred.Count);
        Assert.Equal(result.Unknown.Count, roundTripped.Unknown.Count);
        Assert.Equal(result.ValidationStatus, roundTripped.ValidationStatus);
        Assert.Equal(result.IsTruncated, roundTripped.IsTruncated);
    }

    [Fact]
    public void SystemInterpretationSerializer_Output_IsDeterministic()
    {
        var context = KnowledgeGraphContextBuilder.Build(
            Graph([Node("A", KnowledgeNodeKind.Class)], []), ContextRequest.ForNode("A"));

        var result = SystemInterpretationService.BuildResult("P", """{ "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }""", context);

        var json1 = SystemInterpretationSerializer.ToJson(result);
        var json2 = SystemInterpretationSerializer.ToJson(result);

        Assert.Equal(json1, json2);
        Assert.DoesNotContain("ApiKey", json1);
    }
}
