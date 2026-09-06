using Pia.AI.BusinessProcess;
using Pia.AI.Interpretation;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;
using BusinessProcessModel = Pia.AI.BusinessProcess.BusinessProcess;

namespace Pia.AI.Tests;

/// <summary>
/// Phase 6-6-5 model/composition tests (spec §68): <see cref="SystemUnderstanding.SystemUnderstanding.Unify"/>
/// combines already-validated <see cref="StructuralSystemModel"/>/<see cref="SystemInterpretation"/>/
/// <see cref="BusinessProcessResult"/> results with no new inference — Confirmed/Inferred/Unknown,
/// Evidence, and Warnings are always a deterministic function of the three inputs.
/// </summary>
public class SystemUnderstandingUnificationTests
{
    private static Conclusion Conclusion(string statement, ConclusionStatus status, params EvidenceReference[] evidence) =>
        new(statement, status, Confidence.Medium, evidence, "reasoning", ValidationStatus.Validated, []);

    private static StructuralSystemModel EmptyStructure() => StructuralDiscovery.Build(Graph([], []));

    private static SystemInterpretation EmptyInterpretation(ValidationStatus status = ValidationStatus.Validated) =>
        new(null, null, [], [], [], [], [], [], [], [], status, false, null);

    private static BusinessProcessResult EmptyProcesses(ValidationStatus status = ValidationStatus.Validated) =>
        new(null, [], [], status, false, null);

    [Fact]
    public void Unify_ComposesStructureInterpretationAndProcesses_WithoutCopyingTheirInternals()
    {
        var structure = EmptyStructure();
        var interpretation = EmptyInterpretation();
        var processes = EmptyProcesses();

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(null, structure, interpretation, processes);

        Assert.Same(structure, understanding.Structure);
        Assert.Same(interpretation, understanding.Interpretation);
        Assert.Same(processes, understanding.BusinessProcesses);
    }

    [Fact]
    public void Unify_Confirmed_IsAPartitionOfInterpretationAndProcessConclusions_NoIndependentList()
    {
        var confirmedFromInterpretation = Conclusion("dbo.Orders is a table.", ConclusionStatus.Confirmed);
        var interpretation = new SystemInterpretation(null, null, [], [], [], [confirmedFromInterpretation], [], [], [], [], ValidationStatus.Validated, false, null);

        var step = new BusinessProcessStep(1, "Persist order", ["A"], Conclusion("Persists the order.", ConclusionStatus.Confirmed));
        var process = new BusinessProcessModel("process:A", "Create Order", [step], [], Conclusion("x", ConclusionStatus.Inferred), []);
        var processes = new BusinessProcessResult(null, [process], [], ValidationStatus.Validated, false, null);

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(null, EmptyStructure(), interpretation, processes);

        Assert.Contains(confirmedFromInterpretation, understanding.Confirmed);
        Assert.Contains(step.Conclusion, understanding.Confirmed);
        Assert.Contains(process.Conclusion, understanding.Inferred);
        Assert.DoesNotContain(confirmedFromInterpretation, understanding.Inferred);
    }

    [Fact]
    public void Unify_Unknown_PreservesUnsupportedClaims_FromBothLayers()
    {
        var unknownFromInterpretation = Conclusion("Payment authorization is required.", ConclusionStatus.Unknown);
        var interpretation = new SystemInterpretation(null, null, [], [], [], [], [], [unknownFromInterpretation], [], [], ValidationStatus.Rejected, false, null);

        var step = new BusinessProcessStep(1, "Authorize payment", [], Conclusion("Authorizes payment.", ConclusionStatus.Unknown));
        var process = new BusinessProcessModel("process:A", "Create Order", [step], [], Conclusion("x", ConclusionStatus.Unknown), []);
        var processes = new BusinessProcessResult(null, [process], [], ValidationStatus.Rejected, false, null);

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(null, EmptyStructure(), interpretation, processes);

        Assert.Contains(unknownFromInterpretation, understanding.Unknown);
        Assert.Contains(step.Conclusion, understanding.Unknown);
        Assert.Contains(process.Conclusion, understanding.Unknown);
    }

    [Fact]
    public void Unify_Evidence_AggregatesAndDeduplicates_AcrossAllThreeLayers()
    {
        var sharedEvidence = EvidenceReference.ForNode("OrderSystem.OrderService");
        var interpretation = new SystemInterpretation(
            null, null, [], [], [],
            [Conclusion("x", ConclusionStatus.Confirmed, sharedEvidence)], [], [], [sharedEvidence], [], ValidationStatus.Validated, false, null);

        var process = new BusinessProcessModel("process:A", "Create Order", [], [], Conclusion("y", ConclusionStatus.Inferred, sharedEvidence), []);
        var processes = new BusinessProcessResult(null, [process], [], ValidationStatus.Validated, false, null);

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(null, EmptyStructure(), interpretation, processes);

        Assert.Single(understanding.Evidence, e => e == sharedEvidence);
    }

    [Fact]
    public void Unify_Warnings_AggregatesFromAllThreeLayers_AndDeduplicates()
    {
        var duplicateWarning = "Some execution paths were truncated.";
        var interpretation = EmptyInterpretation() with { Warnings = [duplicateWarning] };
        var processes = EmptyProcesses() with { Warnings = [duplicateWarning] };

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(null, EmptyStructure(), interpretation, processes);

        Assert.Single(understanding.Warnings, w => w == duplicateWarning);
    }

    [Fact]
    public void Unify_EmptyInterpretation_AddsAnHonestUnavailableWarning()
    {
        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(null, EmptyStructure(), EmptyInterpretation(), EmptyProcesses());

        Assert.Contains(understanding.Warnings, w => w.Contains("System interpretation produced no validated"));
        Assert.Contains(understanding.Warnings, w => w.Contains("Business process interpretation produced no validated"));
    }

    [Fact]
    public void Unify_ValidationStatus_ValidatedOnlyWhenBothLayersValidated()
    {
        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(null, EmptyStructure(), EmptyInterpretation(), EmptyProcesses());
        Assert.Equal(ValidationStatus.Validated, understanding.ValidationStatus);
    }

    [Fact]
    public void Unify_ValidationStatus_RejectedOnlyWhenBothLayersRejected()
    {
        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, EmptyStructure(), EmptyInterpretation(ValidationStatus.Rejected), EmptyProcesses(ValidationStatus.Rejected));
        Assert.Equal(ValidationStatus.Rejected, understanding.ValidationStatus);
    }

    [Fact]
    public void Unify_ValidationStatus_DowngradedWhenLayersDisagree()
    {
        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            null, EmptyStructure(), EmptyInterpretation(ValidationStatus.Validated), EmptyProcesses(ValidationStatus.Rejected));
        Assert.Equal(ValidationStatus.Downgraded, understanding.ValidationStatus);
    }

    [Fact]
    public void Unify_IsTruncated_TrueIfAnyLayerIsTruncated()
    {
        var truncatedInterpretation = EmptyInterpretation() with { IsTruncated = true, TruncationReason = "context capped" };

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(null, EmptyStructure(), truncatedInterpretation, EmptyProcesses());

        Assert.True(understanding.IsTruncated);
        Assert.Contains("context capped", understanding.TruncationReason);
    }

    [Fact]
    public void Unify_DoesNotClaimAbsenceAsProof_WhenTruncated()
    {
        // Truncation must surface as a fact the caller can see, never be silently absorbed.
        var truncatedProcesses = EmptyProcesses() with { IsTruncated = true, TruncationReason = "process context capped" };

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(null, EmptyStructure(), EmptyInterpretation(), truncatedProcesses);

        Assert.True(understanding.IsTruncated);
        Assert.NotNull(understanding.TruncationReason);
    }

    [Fact]
    public void JsonRoundTrip_PreservesInterpretationAndBusinessProcessSections()
    {
        var interpretation = EmptyInterpretation() with
        {
            Purpose = new SystemPurpose(Conclusion("The system supports order creation.", ConclusionStatus.Inferred)),
        };
        var process = new BusinessProcessModel("process:A", "Create Order", [], [], Conclusion("x", ConclusionStatus.Inferred), []);
        var processes = EmptyProcesses() with { Processes = [process] };

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(null, EmptyStructure(), interpretation, processes);

        var json = SystemUnderstandingSerializer.ToJson(understanding);
        var roundTripped = SystemUnderstandingSerializer.FromJson(json);

        Assert.NotNull(roundTripped);
        Assert.Equal("The system supports order creation.", roundTripped.Interpretation.Purpose?.Conclusion.Statement);
        Assert.Single(roundTripped.BusinessProcesses.Processes);
        Assert.Equal("Create Order", roundTripped.BusinessProcesses.Processes[0].Name);
    }

    [Fact]
    public void Unify_IsDeterministic_ForIdenticalInputs()
    {
        var interpretation = EmptyInterpretation() with { Purpose = new SystemPurpose(Conclusion("x", ConclusionStatus.Inferred)) };
        var processes = EmptyProcesses();

        var u1 = SystemUnderstanding.SystemUnderstanding.Unify(null, EmptyStructure(), interpretation, processes);
        var u2 = SystemUnderstanding.SystemUnderstanding.Unify(null, EmptyStructure(), interpretation, processes);

        Assert.Equal(SystemUnderstandingSerializer.ToJson(u1), SystemUnderstandingSerializer.ToJson(u2));
    }

    [Fact]
    public void FromKnowledgeGraph_StructuralOnlyMode_HasEmptyButPresentInterpretationAndProcesses_NeverNull()
    {
        var understanding = SystemUnderstanding.SystemUnderstanding.FromKnowledgeGraph(Graph([], []));

        Assert.NotNull(understanding.Interpretation);
        Assert.NotNull(understanding.BusinessProcesses);
        Assert.Null(understanding.Interpretation.Purpose);
        Assert.Empty(understanding.BusinessProcesses.Processes);
        Assert.Equal(ValidationStatus.Validated, understanding.ValidationStatus);
    }

    [Fact]
    public void FromKnowledgeGraph_StructuralOnlyMode_NeverCallsAIProvider_AndReportsWhyLayersAreEmpty()
    {
        var understanding = SystemUnderstanding.SystemUnderstanding.FromKnowledgeGraph(Graph([], []));

        Assert.Contains(understanding.Warnings, w => w.Contains("AI system interpretation was not requested"));
        Assert.Contains(understanding.Warnings, w => w.Contains("business process interpretation was not requested"));
    }
}
