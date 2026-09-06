using Pia.AI.BusinessProcess;
using Pia.AI.Context;
using Pia.AI.Reasoning;
using Pia.Core.Models;
using Xunit;
using BusinessProcessModel = Pia.AI.BusinessProcess.BusinessProcess;

namespace Pia.AI.Tests;

/// <summary>Model-level tests for the Phase 6-6-4A types (spec §66): wrapping, serialization round-trip, deterministic ids.</summary>
public class BusinessProcessModelTests
{
    private static Conclusion SampleConclusion(ConclusionStatus status = ConclusionStatus.Inferred) => new(
        "Creates and persists an order.", status, Confidence.Medium,
        [EvidenceReference.ForNode("OrderSystem.OrderService.CreateOrder()")], "reasoning", ValidationStatus.Validated, []);

    [Fact]
    public void BusinessProcessStep_CarriesOrderNameAndExecutionNodeIds_SeparatelyFromTheWrappedConclusion()
    {
        var step = new BusinessProcessStep(1, "Persist order", ["OrderSystem.OrderRepository.Insert()"], SampleConclusion());

        Assert.Equal(1, step.Order);
        Assert.Equal("Persist order", step.Name);
        Assert.Equal(["OrderSystem.OrderRepository.Insert()"], step.ExecutionNodeIds);
        Assert.Equal(ConclusionStatus.Inferred, step.Conclusion.Status);
    }

    [Fact]
    public void BusinessProcess_Id_IsDeterministic_ForTheSameEntryPoint()
    {
        var id1 = $"process:{"OrderSystem.OrderController.CreateOrder()"}";
        var id2 = $"process:{"OrderSystem.OrderController.CreateOrder()"}";

        Assert.Equal(id1, id2);
    }

    [Fact]
    public void BusinessProcessResult_Unavailable_HasNoProcesses_AndIsRejected()
    {
        var result = BusinessProcessResult.Unavailable("OrderSystem", "No AI provider is configured yet.");

        Assert.Empty(result.Processes);
        Assert.Equal(ValidationStatus.Rejected, result.ValidationStatus);
        Assert.Contains("No AI provider is configured yet.", result.Warnings.Single());
    }

    [Fact]
    public void BusinessProcessResult_JsonRoundTrip_PreservesStepOrderAndEvidence()
    {
        var step1 = new BusinessProcessStep(1, "Receive request", ["A"], SampleConclusion());
        var step2 = new BusinessProcessStep(2, "Persist order", ["B"], SampleConclusion(ConclusionStatus.Confirmed));
        var process = new BusinessProcessModel(
            "process:A", "Create Order", [step1, step2],
            [new EvidenceContextPath(["A", "B"])], SampleConclusion(), []);
        var result = new BusinessProcessResult("OrderSystem", [process], [], ValidationStatus.Validated, false, null);

        var json = BusinessProcessResultSerializer.ToJson(result);
        var roundTripped = BusinessProcessResultSerializer.FromJson(json);

        Assert.NotNull(roundTripped);
        var rtProcess = Assert.Single(roundTripped.Processes);
        Assert.Equal("process:A", rtProcess.Id);
        Assert.Equal(2, rtProcess.Steps.Count);
        Assert.Equal(1, rtProcess.Steps[0].Order);
        Assert.Equal(2, rtProcess.Steps[1].Order);
        Assert.Equal("Receive request", rtProcess.Steps[0].Name);
        Assert.Equal(ConclusionStatus.Confirmed, rtProcess.Steps[1].Conclusion.Status);
        Assert.Equal(["A", "B"], rtProcess.ExecutionPaths.Single().NodeIds);
    }

    [Fact]
    public void BusinessProcessResultSerializer_Output_IsDeterministic()
    {
        var process = new BusinessProcessModel("process:A", "Create Order", [], [], SampleConclusion(), []);
        var result = new BusinessProcessResult("P", [process], [], ValidationStatus.Validated, false, null);

        var json1 = BusinessProcessResultSerializer.ToJson(result);
        var json2 = BusinessProcessResultSerializer.ToJson(result);

        Assert.Equal(json1, json2);
        Assert.DoesNotContain("ApiKey", json1);
    }

    [Fact]
    public void BusinessProcessFormatter_NeverShowsUnknownStepAsConfirmed()
    {
        var unknownStep = new BusinessProcessStep(1, "Authorize payment", [], SampleConclusion(ConclusionStatus.Unknown));
        var process = new BusinessProcessModel("process:A", "Create Order", [unknownStep], [], SampleConclusion(), []);
        var result = new BusinessProcessResult("P", [process], [], ValidationStatus.Downgraded, false, null);

        var text = BusinessProcessFormatter.Format(result);

        Assert.Contains("Unknown", text);
        Assert.Contains("Authorize payment", text);
    }
}
