using Pia.Core.Models;
using Xunit;
using static Pia.Analysis.Graph.Tests.GraphTestHelpers;

namespace Pia.Analysis.Graph.Tests;

/// <summary>Covers Phase 4 spec §13 items 1-5, 13, 14, 15.</summary>
public class CallGraphBuilderTests
{
    [Fact]
    public void DirectMethodCall_IsClassifiedAsDirect_WithHighConfidence()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.A"), TypeDecl("Sample.B")],
            methods: [MethodDecl("Sample.A.Foo()", "Sample.A"), MethodDecl("Sample.B.Bar()", "Sample.B")],
            invocations: [Invocation("Sample.A.Foo()", "Sample.B.Bar()", "Bar", InvocationKind.InstanceMethod)]);

        var callGraph = GraphBuilder.Build(code, SqlResult()).CallGraph;

        var edge = Assert.Single(callGraph.Edges);
        Assert.Equal(CallType.Direct, edge.CallType);
        Assert.Equal(Confidence.High, edge.Confidence);
        Assert.Equal(ResolutionStatus.Resolved, edge.ResolutionStatus);
        Assert.Equal("Sample.B.Bar()", edge.TargetMethodId);
    }

    [Fact]
    public void CrossFileMethodCall_Resolves_RegardlessOfDeclaringFile()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.A", file: "A.cs"), TypeDecl("Sample.B", file: "B.cs")],
            methods:
            [
                MethodDecl("Sample.A.Foo()", "Sample.A", file: "A.cs"),
                MethodDecl("Sample.B.Bar()", "Sample.B", file: "B.cs"),
            ],
            invocations: [Invocation("Sample.A.Foo()", "Sample.B.Bar()", "Bar", InvocationKind.InstanceMethod, file: "A.cs")]);

        var callGraph = GraphBuilder.Build(code, SqlResult()).CallGraph;

        var edge = Assert.Single(callGraph.Edges);
        Assert.Equal("Sample.A.Foo()", edge.SourceMethodId);
        Assert.Equal("Sample.B.Bar()", edge.TargetMethodId);
    }

    [Fact]
    public void InterfaceMethodCall_WithSingleImplementation_BridgesToConcreteMethod()
    {
        var code = CodeResult(
            types:
            [
                TypeDecl("Sample.IRepo", TypeKind.Interface),
                TypeDecl("Sample.Repo", interfaces: ["Sample.IRepo"]),
            ],
            methods:
            [
                MethodDecl("Sample.IRepo.Save()", "Sample.IRepo"),
                MethodDecl("Sample.Repo.Save()", "Sample.Repo"),
                MethodDecl("Sample.Caller.Do()", "Sample.Caller"),
            ],
            invocations: [Invocation("Sample.Caller.Do()", "Sample.IRepo.Save()", "Save", InvocationKind.InterfaceMethod)]);

        var callGraph = GraphBuilder.Build(code, SqlResult()).CallGraph;

        var edge = Assert.Single(callGraph.Edges);
        Assert.Equal(CallType.Interface, edge.CallType);
        Assert.Equal("Sample.Repo.Save()", edge.TargetMethodId);
        Assert.Equal(ResolutionStatus.Resolved, edge.ResolutionStatus);
    }

    [Fact]
    public void InterfaceMethodCall_WithMultipleImplementations_StaysOnInterface_NotGuessed()
    {
        var code = CodeResult(
            types:
            [
                TypeDecl("Sample.IRepo", TypeKind.Interface),
                TypeDecl("Sample.RepoA", interfaces: ["Sample.IRepo"]),
                TypeDecl("Sample.RepoB", interfaces: ["Sample.IRepo"]),
            ],
            methods:
            [
                MethodDecl("Sample.IRepo.Save()", "Sample.IRepo"),
                MethodDecl("Sample.RepoA.Save()", "Sample.RepoA"),
                MethodDecl("Sample.RepoB.Save()", "Sample.RepoB"),
            ],
            invocations: [Invocation("Sample.Caller.Do()", "Sample.IRepo.Save()", "Save", InvocationKind.InterfaceMethod)]);

        var callGraph = GraphBuilder.Build(code, SqlResult()).CallGraph;

        var edge = Assert.Single(callGraph.Edges);
        Assert.Equal("Sample.IRepo.Save()", edge.TargetMethodId);
    }

    [Fact]
    public void ConstructorCall_IsClassifiedAsConstructor()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.Order")],
            methods: [MethodDecl("Sample.Order.Order()", "Sample.Order", isConstructor: true)],
            invocations: [Invocation("Sample.Caller.Build()", "Sample.Order.Order()", "Order", InvocationKind.Constructor)]);

        var edge = Assert.Single(GraphBuilder.Build(code, SqlResult()).CallGraph.Edges);
        Assert.Equal(CallType.Constructor, edge.CallType);
        Assert.Equal(Confidence.High, edge.Confidence);
    }

    [Fact]
    public void StaticMethodCall_IsClassifiedAsStatic()
    {
        var code = CodeResult(
            invocations: [Invocation("Sample.Caller.Do()", "Sample.Factory.Create()", "Create", InvocationKind.StaticMethod)]);

        var edge = Assert.Single(GraphBuilder.Build(code, SqlResult()).CallGraph.Edges);
        Assert.Equal(CallType.Static, edge.CallType);
    }

    [Fact]
    public void UnresolvedCall_IsUnknown_AndNeverInventsATarget()
    {
        var code = CodeResult(
            invocations: [Invocation("Sample.Caller.Do()", null, "DoSomething", InvocationKind.Unknown)]);

        var edge = Assert.Single(GraphBuilder.Build(code, SqlResult()).CallGraph.Edges);
        Assert.Equal(CallType.Unknown, edge.CallType);
        Assert.Equal(ResolutionStatus.Unresolved, edge.ResolutionStatus);
        Assert.Equal(Confidence.Low, edge.Confidence);
        Assert.Null(edge.TargetMethodId);
    }

    [Fact]
    public void CyclicCallGraph_DoesNotThrow_AndPreservesBothEdges()
    {
        var code = CodeResult(
            invocations:
            [
                Invocation("Sample.A.Foo()", "Sample.B.Bar()", "Bar", InvocationKind.InstanceMethod),
                Invocation("Sample.B.Bar()", "Sample.A.Foo()", "Foo", InvocationKind.InstanceMethod),
            ]);

        var callGraph = GraphBuilder.Build(code, SqlResult()).CallGraph;

        Assert.Equal(2, callGraph.Edges.Count);
        Assert.Contains(callGraph.Edges, e => e.SourceMethodId == "Sample.A.Foo()" && e.TargetMethodId == "Sample.B.Bar()");
        Assert.Contains(callGraph.Edges, e => e.SourceMethodId == "Sample.B.Bar()" && e.TargetMethodId == "Sample.A.Foo()");
    }

    [Fact]
    public void SameNamedMethodOnDifferentTypes_ProducesDistinctCallGraphNodes()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.Order"), TypeDecl("Sample.Customer")],
            methods: [MethodDecl("Sample.Order.Save()", "Sample.Order"), MethodDecl("Sample.Customer.Save()", "Sample.Customer")],
            invocations:
            [
                Invocation("Sample.Caller.Do()", "Sample.Order.Save()", "Save", InvocationKind.InstanceMethod),
                Invocation("Sample.Caller.Do()", "Sample.Customer.Save()", "Save", InvocationKind.InstanceMethod),
            ]);

        var callGraph = GraphBuilder.Build(code, SqlResult()).CallGraph;

        Assert.Contains(callGraph.Nodes, n => n.Id == "Sample.Order.Save()" && n.ContainingTypeId == "Sample.Order");
        Assert.Contains(callGraph.Nodes, n => n.Id == "Sample.Customer.Save()" && n.ContainingTypeId == "Sample.Customer");
        Assert.Equal(2, callGraph.Edges.Select(e => e.TargetMethodId).Distinct().Count());
    }
}
