using Pia.Core.Models;
using Xunit;
using static Pia.Analysis.Graph.Tests.GraphTestHelpers;

namespace Pia.Analysis.Graph.Tests;

/// <summary>Covers Phase 4 spec §13 items 6, 7 (dependency injection, inheritance) plus the other §1 dependency kinds.</summary>
public class DependencyGraphBuilderTests
{
    [Fact]
    public void ConstructorInjection_ProducesDependsOnEdge()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.OrderService"), TypeDecl("Sample.IOrderRepository", TypeKind.Interface)],
            methods:
            [
                MethodDecl("Sample.OrderService.OrderService(Sample.IOrderRepository)", "Sample.OrderService",
                    parameters: [new ParameterInfo("repository", "Sample.IOrderRepository")], isConstructor: true),
            ]);

        var graph = GraphBuilder.Build(code, SqlResult()).Dependencies;

        var edge = Assert.Single(graph.Edges);
        Assert.Equal("Sample.OrderService", edge.FromTypeId);
        Assert.Equal("Sample.IOrderRepository", edge.ToTypeId);
        Assert.Equal(DependencyKind.ConstructorInjection, edge.Kind);
    }

    [Fact]
    public void Inheritance_ProducesDependsOnEdge()
    {
        var code = CodeResult(types: [TypeDecl("Sample.Base"), TypeDecl("Sample.Derived", baseType: "Sample.Base")]);

        var graph = GraphBuilder.Build(code, SqlResult()).Dependencies;

        var edge = Assert.Single(graph.Edges);
        Assert.Equal("Sample.Derived", edge.FromTypeId);
        Assert.Equal("Sample.Base", edge.ToTypeId);
        Assert.Equal(DependencyKind.Inheritance, edge.Kind);
    }

    [Fact]
    public void InterfaceImplementation_ProducesDependsOnEdge()
    {
        var code = CodeResult(types: [TypeDecl("Sample.IShape", TypeKind.Interface), TypeDecl("Sample.Circle", interfaces: ["Sample.IShape"])]);

        var graph = GraphBuilder.Build(code, SqlResult()).Dependencies;

        Assert.Contains(graph.Edges, e => e.FromTypeId == "Sample.Circle" && e.ToTypeId == "Sample.IShape" && e.Kind == DependencyKind.InterfaceImplementation);
    }

    [Fact]
    public void FieldDependency_ProducesDependsOnEdge()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.OrderService"), TypeDecl("Sample.IOrderRepository", TypeKind.Interface)],
            fields: [FieldDecl("Sample.OrderService._repository", "Sample.OrderService", "Sample.IOrderRepository")]);

        var graph = GraphBuilder.Build(code, SqlResult()).Dependencies;

        var edge = Assert.Single(graph.Edges);
        Assert.Equal(DependencyKind.FieldDependency, edge.Kind);
    }

    [Fact]
    public void ObjectCreation_ProducesDependsOnEdge_DistinctFromMethodInvocation()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.Bootstrap"), TypeDecl("Sample.OrderService")],
            methods:
            [
                MethodDecl("Sample.OrderService.OrderService()", "Sample.OrderService", isConstructor: true),
                MethodDecl("Sample.Bootstrap.Build()", "Sample.Bootstrap"),
            ],
            invocations: [Invocation("Sample.Bootstrap.Build()", "Sample.OrderService.OrderService()", "OrderService", InvocationKind.Constructor)]);

        var graph = GraphBuilder.Build(code, SqlResult()).Dependencies;

        var edge = Assert.Single(graph.Edges);
        Assert.Equal(DependencyKind.ObjectCreation, edge.Kind);
        Assert.Equal("Sample.Bootstrap", edge.FromTypeId);
        Assert.Equal("Sample.OrderService", edge.ToTypeId);
    }

    [Fact]
    public void UnknownTypesAreNotAddedAsDependencyNodes()
    {
        // A parameter/field typed as a BCL primitive we never declared must not pollute the graph.
        var code = CodeResult(
            types: [TypeDecl("Sample.Order")],
            fields: [FieldDecl("Sample.Order._id", "Sample.Order", "int")]);

        var graph = GraphBuilder.Build(code, SqlResult()).Dependencies;

        Assert.Empty(graph.Edges);
        Assert.DoesNotContain("int", graph.Nodes);
    }
}
