using Pia.AI.Ask;
using Pia.Core.Models;
using Xunit;
using static Pia.AI.Tests.ContextTestHelpers;

namespace Pia.AI.Tests;

/// <summary>
/// Phase 8-4: <see cref="SystemOverviewContextBuilder"/> gained <see cref="KnowledgeNodeKind.Module"/>
/// to its structural node sample so discovered project structure (Phase 8-3) reaches every
/// whole-system AI question/interpretation (<c>pia interpret</c>, <c>pia ask</c> with no specific
/// target). These tests cover inclusion, absence, and determinism directly against the builder —
/// no AI provider involved.
/// </summary>
public class SystemOverviewContextBuilderTests
{
    [Fact]
    public void ModuleNodes_AreIncludedInTheStructuralSample()
    {
        var graph = Graph(
            [
                Node("module:Web/Web.csproj", KnowledgeNodeKind.Module, "Web"),
                Node("module:Application/Application.csproj", KnowledgeNodeKind.Module, "Application"),
            ],
            [
                Edge("module:Web/Web.csproj", "module:Application/Application.csproj", KnowledgeEdgeKind.DependsOn),
            ]);

        var context = SystemOverviewContextBuilder.Build(graph);

        Assert.Contains(context.Nodes, n => n.NodeId == "module:Web/Web.csproj" && n.Kind == KnowledgeNodeKind.Module);
        Assert.Contains(context.Nodes, n => n.NodeId == "module:Application/Application.csproj");
    }

    [Fact]
    public void ModuleToModuleDependsOnEdge_IsIncluded()
    {
        var graph = Graph(
            [
                Node("module:Web/Web.csproj", KnowledgeNodeKind.Module, "Web"),
                Node("module:Application/Application.csproj", KnowledgeNodeKind.Module, "Application"),
            ],
            [
                Edge("module:Web/Web.csproj", "module:Application/Application.csproj", KnowledgeEdgeKind.DependsOn),
            ]);

        var context = SystemOverviewContextBuilder.Build(graph);

        Assert.Contains(context.Edges, e => e.SourceId == "module:Web/Web.csproj"
            && e.TargetId == "module:Application/Application.csproj" && e.Kind == KnowledgeEdgeKind.DependsOn);
    }

    [Fact]
    public void UnresolvedProjectReference_StaysUnresolvedInContext_NeverFabricatesATarget()
    {
        var graph = Graph(
            [Node("module:Web/Web.csproj", KnowledgeNodeKind.Module, "Web")],
            [Edge("module:Web/Web.csproj", null, KnowledgeEdgeKind.DependsOn, status: ResolutionStatus.Unresolved)]);

        var context = SystemOverviewContextBuilder.Build(graph);

        var edge = Assert.Single(context.Edges, e => e.SourceId == "module:Web/Web.csproj");
        Assert.Null(edge.TargetId);
        Assert.Equal(ResolutionStatus.Unresolved, edge.ResolutionStatus);
    }

    [Fact]
    public void NoModuleNodes_ProducesNoModuleEvidence_SingleProjectScopeUnaffected()
    {
        var graph = Graph(
            [Node("Sample.Order", KnowledgeNodeKind.Class, "Order")],
            []);

        var context = SystemOverviewContextBuilder.Build(graph);

        Assert.DoesNotContain(context.Nodes, n => n.Kind == KnowledgeNodeKind.Module);
    }

    [Fact]
    public void ModuleEvidence_CarriesTheProjectFilesSourceEvidence()
    {
        var evidence = new SourceEvidence("Web/Web.csproj", 1, 1, 1, 1);
        var graph = Graph([Node("module:Web/Web.csproj", KnowledgeNodeKind.Module, "Web", evidence)], []);

        var context = SystemOverviewContextBuilder.Build(graph);

        Assert.Contains(context.Evidence, e => e.SymbolId == "module:Web/Web.csproj" && e.SourceFile == "Web/Web.csproj");
    }

    [Fact]
    public void RepeatedBuild_WithTheSameModuleGraph_ProducesIdenticalOrdering()
    {
        var graph = Graph(
            [
                Node("module:Z/Z.csproj", KnowledgeNodeKind.Module, "Z"),
                Node("module:A/A.csproj", KnowledgeNodeKind.Module, "A"),
            ],
            [Edge("module:Z/Z.csproj", "module:A/A.csproj", KnowledgeEdgeKind.DependsOn)]);

        var context1 = SystemOverviewContextBuilder.Build(graph);
        var context2 = SystemOverviewContextBuilder.Build(graph);

        Assert.Equal(context1.Nodes.Select(n => n.NodeId), context2.Nodes.Select(n => n.NodeId));
        Assert.Equal("module:A/A.csproj", context1.Nodes.First(n => n.Kind == KnowledgeNodeKind.Module).NodeId);
    }
}
