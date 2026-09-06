using Pia.Analyzers.CSharp;
using Pia.Core.Models;
using Xunit;
using SqlAnalyzer = Pia.Analyzers.Sql.SqlAnalyzer;

namespace Pia.Analysis.Graph.Tests;

/// <summary>
/// The primary end-to-end acceptance fixture (Phase 4 spec §13 item 10, §15): runs the real C#
/// and SQL analyzers (no hand-built fixtures) against samples/OrderSystem — spanning four files,
/// covering §13 item 16 (multiple files) too — and verifies the exact acceptance chain:
/// OrderController.CreateOrder() -&gt; OrderService.CreateOrder() -&gt; OrderRepository.Insert()
/// -&gt; INSERT dbo.Orders -&gt; dbo.Orders
/// </summary>
public class OrderSystemIntegrationTests
{
    private static readonly string SampleRoot = FindSampleRoot();

    private static GraphAnalysisResult BuildGraph()
    {
        var csharpFiles = new[] { "OrderController.cs", "OrderService.cs", "OrderRepository.cs" };
        var sqlFiles = new[] { "Schema.sql" };

        var csharpResult = new CSharpAnalyzer().Analyze(SampleRoot, csharpFiles);
        var sqlResult = new SqlAnalyzer().Analyze(SampleRoot, sqlFiles, csharpFiles);

        return GraphBuilder.Build(csharpResult, sqlResult);
    }

    [Fact]
    public void CompleteChain_ControllerToServiceToRepositoryToSqlToTable_IsTraceable()
    {
        var graph = BuildGraph();

        const string controllerCreateOrder = "OrderSystem.OrderController.CreateOrder(int, string)";
        const string serviceCreateOrder = "OrderSystem.OrderService.CreateOrder(int, string)";
        const string repositoryInsert = "OrderSystem.OrderRepository.Insert(int, string)";

        var matchingPath = Assert.Single(graph.ExecutionPaths, path =>
            path.Steps.Count >= 5 &&
            path.Steps[0].NodeId == controllerCreateOrder &&
            path.Steps[1].NodeId == serviceCreateOrder &&
            path.Steps[2].NodeId == repositoryInsert &&
            path.Steps[3].Kind == ExecutionNodeKind.SqlStatement &&
            path.Steps[4].NodeId == "dbo.Orders");

        Assert.Equal(ExecutionNodeKind.Method, matchingPath.Steps[0].Kind);
        Assert.Null(matchingPath.Steps[0].RelationshipFromPrevious);
        Assert.Equal("CALLS", matchingPath.Steps[1].RelationshipFromPrevious);
        Assert.Equal("CALLS", matchingPath.Steps[2].RelationshipFromPrevious);
        Assert.Equal("EXECUTES_SQL", matchingPath.Steps[3].RelationshipFromPrevious);
        Assert.Equal("WRITES", matchingPath.Steps[4].RelationshipFromPrevious);
        Assert.Equal(ExecutionNodeKind.DatabaseObject, matchingPath.Steps[4].Kind);
    }

    [Fact]
    public void EveryNodeAndEdgeInTheChain_IsPresentInTheUnderlyingGraphs()
    {
        var graph = BuildGraph();

        const string controllerCreateOrder = "OrderSystem.OrderController.CreateOrder(int, string)";
        const string serviceCreateOrder = "OrderSystem.OrderService.CreateOrder(int, string)";
        const string repositoryInsert = "OrderSystem.OrderRepository.Insert(int, string)";

        Assert.Contains(graph.CallGraph.Nodes, n => n.Id == controllerCreateOrder);
        Assert.Contains(graph.CallGraph.Nodes, n => n.Id == serviceCreateOrder);
        Assert.Contains(graph.CallGraph.Nodes, n => n.Id == repositoryInsert);

        Assert.Contains(graph.CallGraph.Edges, e =>
            e.SourceMethodId == controllerCreateOrder && e.TargetMethodId == serviceCreateOrder && e.CallType == CallType.Direct);
        Assert.Contains(graph.CallGraph.Edges, e =>
            e.SourceMethodId == serviceCreateOrder && e.TargetMethodId == repositoryInsert);

        var executesSql = Assert.Single(graph.References, r =>
            r.Kind == AnalysisRelationshipKind.ExecutesSql && r.FromId == repositoryInsert);

        Assert.Contains(graph.References, r =>
            r.Kind == AnalysisRelationshipKind.Writes && r.FromId == executesSql.ToId && r.ToId == "dbo.Orders");
    }

    [Fact]
    public void DependencyGraph_ShowsControllerAndServiceDependOnTheirCollaboratorTypes()
    {
        var graph = BuildGraph();

        Assert.Contains(graph.Dependencies.Edges, e =>
            e.FromTypeId == "OrderSystem.OrderController" && e.ToTypeId == "OrderSystem.OrderService" &&
            e.Kind == DependencyKind.ConstructorInjection);

        Assert.Contains(graph.Dependencies.Edges, e =>
            e.FromTypeId == "OrderSystem.OrderService" && e.ToTypeId == "OrderSystem.IOrderRepository" &&
            e.Kind == DependencyKind.ConstructorInjection);

        Assert.Contains(graph.Dependencies.Edges, e =>
            e.FromTypeId == "OrderSystem.OrderRepository" && e.ToTypeId == "OrderSystem.IOrderRepository" &&
            e.Kind == DependencyKind.InterfaceImplementation);
    }

    private static string FindSampleRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "samples", "OrderSystem");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate samples/OrderSystem relative to the test run directory.");
    }
}
