using Pia.Core.Models;
using Xunit;
using static Pia.Analysis.Knowledge.Tests.KnowledgeTestHelpers;

namespace Pia.Analysis.Knowledge.Tests;

/// <summary>
/// Phase 8-3: <see cref="KnowledgeGraphBuilder.Build"/> gained an optional
/// <see cref="SolutionMetadata"/> parameter — these tests cover Module node creation, project
/// reference edges, and file-to-module attribution, using hand-built fixtures (mirroring
/// <see cref="NodeCreationTests"/>'s own pattern). <see cref="OrderSystemKnowledgeGraphTests"/>
/// remains the real-pipeline regression guard proving the zero-project default is unchanged.
/// </summary>
public class MultiProjectKnowledgeGraphTests
{
    private static SourceEvidence CsprojEvidence(string path) => new(path, 1, 1, 1, 1);

    private static ProjectMetadata Project(string id, params string[] referenceIds) =>
        new(id, id[(id.LastIndexOf('/') + 1)..].Replace(".csproj", string.Empty), referenceIds, CsprojEvidence(id));

    private static KnowledgeGraph Build(CodeAnalysisResult code, SolutionMetadata solution)
    {
        var sql = SqlResult();
        var graphResult = Graph.GraphBuilder.Build(code, sql);
        return KnowledgeGraphBuilder.Build(Overview(), code, sql, graphResult, solution);
    }

    // ---- Module node creation ----

    [Fact]
    public void EachDiscoveredProject_ProducesAModuleNode()
    {
        var solution = new SolutionMetadata(null, null, [Project("Web/Web.csproj"), Project("Application/Application.csproj")], []);
        var graph = Build(CodeResult(), solution);

        var modules = graph.Nodes.Where(n => n.Kind == KnowledgeNodeKind.Module).ToList();
        Assert.Equal(2, modules.Count);
        Assert.Contains(modules, m => m.Label == "Web");
        Assert.Contains(modules, m => m.Label == "Application");
    }

    [Fact]
    public void ModuleNode_IsContainedByTheProjectRoot_NeverReplacingIt()
    {
        var solution = new SolutionMetadata(null, null, [Project("Web/Web.csproj")], []);
        var graph = Build(CodeResult(), solution);

        var project = Assert.Single(graph.Nodes, n => n.Kind == KnowledgeNodeKind.Project);
        var module = Assert.Single(graph.Nodes, n => n.Kind == KnowledgeNodeKind.Module);
        Assert.Contains(graph.Edges, e => e.Kind == KnowledgeEdgeKind.Contains && e.SourceId == project.Id && e.TargetId == module.Id);
    }

    [Fact]
    public void ModuleId_IsDeterministic_DerivedFromTheProjectFilePath()
    {
        var solution = new SolutionMetadata(null, null, [Project("Web/Web.csproj")], []);
        var graph1 = Build(CodeResult(), solution);
        var graph2 = Build(CodeResult(), solution);

        var id1 = graph1.Nodes.Single(n => n.Kind == KnowledgeNodeKind.Module).Id;
        var id2 = graph2.Nodes.Single(n => n.Kind == KnowledgeNodeKind.Module).Id;
        Assert.Equal(id1, id2);
        Assert.False(Guid.TryParse(id1, out _));
        Assert.Contains("Web/Web.csproj", id1);
    }

    // ---- Project references -> DependsOn ----

    [Fact]
    public void ProjectReference_BecomesADependsOnEdgeBetweenModules()
    {
        var solution = new SolutionMetadata(null, null,
            [Project("Web/Web.csproj", "Application/Application.csproj"), Project("Application/Application.csproj")], []);
        var graph = Build(CodeResult(), solution);

        var web = graph.Nodes.Single(n => n.Kind == KnowledgeNodeKind.Module && n.Label == "Web");
        var application = graph.Nodes.Single(n => n.Kind == KnowledgeNodeKind.Module && n.Label == "Application");

        Assert.Contains(graph.Edges, e => e.Kind == KnowledgeEdgeKind.DependsOn && e.SourceId == web.Id && e.TargetId == application.Id
            && e.ResolutionStatus == ResolutionStatus.Resolved);
    }

    [Fact]
    public void ThreeProjectChain_Web_Application_Infrastructure_AllReferencesPreserved()
    {
        var solution = new SolutionMetadata(null, null,
            [
                Project("Web/Web.csproj", "Application/Application.csproj"),
                Project("Application/Application.csproj", "Infrastructure/Infrastructure.csproj"),
                Project("Infrastructure/Infrastructure.csproj"),
            ], []);
        var graph = Build(CodeResult(), solution);

        var byLabel = graph.Nodes.Where(n => n.Kind == KnowledgeNodeKind.Module).ToDictionary(n => n.Label);
        var dependsOnEdges = graph.Edges.Where(e => e.Kind == KnowledgeEdgeKind.DependsOn).ToList();

        Assert.Contains(dependsOnEdges, e => e.SourceId == byLabel["Web"].Id && e.TargetId == byLabel["Application"].Id);
        Assert.Contains(dependsOnEdges, e => e.SourceId == byLabel["Application"].Id && e.TargetId == byLabel["Infrastructure"].Id);
        Assert.DoesNotContain(dependsOnEdges, e => e.SourceId == byLabel["Infrastructure"].Id);
    }

    [Fact]
    public void UnresolvedProjectReference_ProducesAnUnresolvedEdge_NeverFabricatesTheTarget()
    {
        var solution = new SolutionMetadata(null, null, [Project("Web/Web.csproj", "Ghost/Ghost.csproj")], []);
        var graph = Build(CodeResult(), solution);

        var web = graph.Nodes.Single(n => n.Kind == KnowledgeNodeKind.Module);
        var edge = Assert.Single(graph.Edges, e => e.Kind == KnowledgeEdgeKind.DependsOn && e.SourceId == web.Id);
        Assert.Null(edge.TargetId);
        Assert.Equal(ResolutionStatus.Unresolved, edge.ResolutionStatus);
        Assert.DoesNotContain(graph.Nodes, n => n.Label == "Ghost");
    }

    // ---- File-to-module attribution ----

    [Fact]
    public void SourceFile_UnderAProjectDirectory_IsContainedByThatModule_NotTheRoot()
    {
        var solution = new SolutionMetadata(null, null, [Project("Web/Web.csproj")], []);
        var code = CodeResult(types: [TypeDecl("Sample.Order", file: "Web/Order.cs")]);
        var graph = Build(code, solution);

        var module = graph.Nodes.Single(n => n.Kind == KnowledgeNodeKind.Module);
        Assert.Contains(graph.Edges, e => e.Kind == KnowledgeEdgeKind.Contains && e.SourceId == module.Id && e.TargetId == "Web/Order.cs");
        Assert.DoesNotContain(graph.Edges, e => e.Kind == KnowledgeEdgeKind.Contains && e.SourceId == "project" && e.TargetId == "Web/Order.cs");
    }

    [Fact]
    public void SourceFile_OutsideAnyProjectDirectory_FallsBackToTheProjectRoot()
    {
        var solution = new SolutionMetadata(null, null, [Project("Web/Web.csproj")], []);
        var code = CodeResult(types: [TypeDecl("Sample.Shared", file: "Shared/Common.cs")]);
        var graph = Build(code, solution);

        Assert.Contains(graph.Edges, e => e.Kind == KnowledgeEdgeKind.Contains && e.SourceId == "project" && e.TargetId == "Shared/Common.cs");
    }

    [Fact]
    public void NestedFile_ResolvesToTheNearestEnclosingProject_NotAnOuterOne()
    {
        var solution = new SolutionMetadata(null, null,
            [Project("src/Web/Web.csproj"), Project("src/Web/Nested/Nested.csproj")], []);
        var code = CodeResult(types: [TypeDecl("Sample.Inner", file: "src/Web/Nested/Inner.cs")]);
        var graph = Build(code, solution);

        var nestedModule = graph.Nodes.Single(n => n.Kind == KnowledgeNodeKind.Module && n.Label == "Nested");
        Assert.Contains(graph.Edges, e => e.Kind == KnowledgeEdgeKind.Contains && e.SourceId == nestedModule.Id && e.TargetId == "src/Web/Nested/Inner.cs");
    }

    // ---- Zero-project compatibility (the phase's own hard requirement) ----

    [Fact]
    public void NoProjectsDiscovered_ProducesNoModuleNodes_AndFilesAttachToTheRootExactlyAsBefore()
    {
        var code = CodeResult(types: [TypeDecl("Sample.Order", file: "Order.cs")]);
        var graphWithNullSolution = Build(code, SolutionMetadata.Empty);

        var withDefaultParam = KnowledgeGraphBuilder.Build(Overview(), code, SqlResult(), Graph.GraphBuilder.Build(code, SqlResult()));

        Assert.DoesNotContain(graphWithNullSolution.Nodes, n => n.Kind == KnowledgeNodeKind.Module);
        Assert.Contains(graphWithNullSolution.Edges, e => e.SourceId == "project" && e.TargetId == "Order.cs");

        // The overload that omits SolutionMetadata entirely must be byte-equivalent in shape.
        Assert.Equal(withDefaultParam.Nodes.Select(n => n.Id).OrderBy(x => x), graphWithNullSolution.Nodes.Select(n => n.Id).OrderBy(x => x));
    }

    // ---- Determinism ----

    [Fact]
    public void RepeatedBuild_WithTheSameSolutionMetadata_ProducesIdenticalGraphs()
    {
        var solution = new SolutionMetadata(null, null,
            [Project("Web/Web.csproj", "Application/Application.csproj"), Project("Application/Application.csproj")], []);
        var code = CodeResult(types: [TypeDecl("Sample.Order", file: "Web/Order.cs")]);

        var graph1 = Build(code, solution);
        var graph2 = Build(code, solution);

        Assert.Equal(graph1.Nodes.Select(n => n.Id).OrderBy(x => x), graph2.Nodes.Select(n => n.Id).OrderBy(x => x));
        Assert.Equal(
            graph1.Edges.Select(e => (e.SourceId, e.TargetId, e.Kind)).OrderBy(x => x.ToString()),
            graph2.Edges.Select(e => (e.SourceId, e.TargetId, e.Kind)).OrderBy(x => x.ToString()));
    }
}
