using Pia.AI.Context;
using Pia.Analyzers.CSharp;
using Pia.Analysis.Knowledge;
using Pia.Core.Configuration;
using Pia.Core.Models;
using Pia.Scanner;
using Xunit;
using SqlAnalyzer = Pia.Analyzers.Sql.SqlAnalyzer;

namespace Pia.AI.Tests;

/// <summary>
/// The golden fixture (Phase 6-2 spec §23 "OrderSystem golden test" + "Negative tests"): runs the
/// real Scanner + C# + SQL + Phase 4 graph + Phase 5 knowledge-graph pipeline against
/// samples/OrderSystem, then verifies the evidence context built for
/// <c>OrderController.CreateOrder()</c> preserves the exact chain and never fabricates anything.
/// </summary>
public class OrderSystemContextTests
{
    private static readonly string SampleRoot = FindSampleRoot();

    private const string ControllerCreateOrder = "OrderSystem.OrderController.CreateOrder(int, string)";
    private const string ServiceCreateOrder = "OrderSystem.OrderService.CreateOrder(int, string)";
    private const string RepositoryInsert = "OrderSystem.OrderRepository.Insert(int, string)";

    private static KnowledgeGraph BuildKnowledgeGraph()
    {
        var overview = new ProjectScanner().Scan(SampleRoot, new ScanOptions());
        var csharpFiles = overview.Files.Where(f => f.Language == "C#").Select(f => f.RelativePath).ToList();
        var sqlFiles = overview.Files.Where(f => f.Language == "SQL").Select(f => f.RelativePath).ToList();

        var csharpResult = new CSharpAnalyzer().Analyze(SampleRoot, csharpFiles);
        var sqlResult = new SqlAnalyzer().Analyze(SampleRoot, sqlFiles, csharpFiles);
        var graphResult = Analysis.Graph.GraphBuilder.Build(csharpResult, sqlResult);

        return KnowledgeGraphBuilder.Build(overview, csharpResult, sqlResult, graphResult);
    }

    [Fact]
    public void EvidenceContext_PreservesTheCompleteChain()
    {
        var graph = BuildKnowledgeGraph();
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode(ControllerCreateOrder));

        var nodeIds = context.Nodes.Select(n => n.NodeId).ToHashSet();
        Assert.Contains(ControllerCreateOrder, nodeIds);
        Assert.Contains(ServiceCreateOrder, nodeIds);
        Assert.Contains(RepositoryInsert, nodeIds);
        Assert.Contains("dbo.Orders", nodeIds);

        Assert.Contains(context.Edges, e => e.SourceId == ControllerCreateOrder && e.TargetId == ServiceCreateOrder && e.Kind == KnowledgeEdgeKind.Calls);
        Assert.Contains(context.Edges, e => e.SourceId == ServiceCreateOrder && e.TargetId == RepositoryInsert && e.Kind == KnowledgeEdgeKind.Calls);

        var executesSql = Assert.Single(context.Edges, e => e.SourceId == RepositoryInsert && e.Kind == KnowledgeEdgeKind.ExecutesSql);
        Assert.NotNull(executesSql.TargetId);
        Assert.Contains(context.Edges, e => e.SourceId == executesSql.TargetId && e.TargetId == "dbo.Orders" && e.Kind == KnowledgeEdgeKind.Writes);
    }

    [Fact]
    public void EvidenceContext_ContainsThePathAsOnePath()
    {
        var graph = BuildKnowledgeGraph();
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode(ControllerCreateOrder));

        Assert.Contains(context.Paths, p =>
            p.NodeIds.Count == 5 &&
            p.NodeIds[0] == ControllerCreateOrder &&
            p.NodeIds[1] == ServiceCreateOrder &&
            p.NodeIds[2] == RepositoryInsert &&
            p.NodeIds[4] == "dbo.Orders");
    }

    [Fact]
    public void EvidenceContext_PreservesTheExplicitForeignKey_WhenReachable()
    {
        var graph = BuildKnowledgeGraph();
        // Ask directly from the table, whose outgoing HAS_COLUMN/FK-adjacent edges are one hop away.
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode("dbo.Orders"));

        Assert.Contains(context.Edges, e =>
            e.Kind == KnowledgeEdgeKind.ForeignKey &&
            e.SourceId == "dbo.Orders.CustomerId" &&
            e.TargetId == "dbo.Customers.CustomerId");
    }

    [Fact]
    public void EvidenceContext_NeverFabricatesATarget_ForTheUnresolvedSqlCommandConstructorCall()
    {
        var graph = BuildKnowledgeGraph();
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode(RepositoryInsert));

        Assert.Contains(context.Edges, e =>
            e.SourceId == RepositoryInsert && e.Kind == KnowledgeEdgeKind.Calls &&
            e.TargetId == null && e.ResolutionStatus == ResolutionStatus.Unresolved);
    }

    [Fact]
    public void EvidenceContext_NeverFabricatesATableTarget_ForTheDynamicSqlQuery()
    {
        var graph = BuildKnowledgeGraph();
        const string dynamicReportMethod = "OrderSystem.OrderRepository.BuildDynamicReport(string)";

        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode(dynamicReportMethod));

        var executesSql = Assert.Single(context.Edges, e => e.SourceId == dynamicReportMethod && e.Kind == KnowledgeEdgeKind.ExecutesSql);
        Assert.DoesNotContain(context.Edges, e => e.SourceId == executesSql.TargetId && e.Kind is KnowledgeEdgeKind.Reads or KnowledgeEdgeKind.Writes);
    }

    [Fact]
    public void EvidenceContext_ContainsNoNodeOrEdge_NotPresentInTheKnowledgeGraph()
    {
        var graph = BuildKnowledgeGraph();
        var context = KnowledgeGraphContextBuilder.Build(graph, ContextRequest.ForNode(ControllerCreateOrder));

        var graphNodeIds = graph.Nodes.Select(n => n.Id).ToHashSet();
        Assert.All(context.Nodes, n => Assert.Contains(n.NodeId, graphNodeIds));

        // Every context edge must be traceable back to an actual KnowledgeEdge (same source/target/kind).
        var graphEdgeKeys = graph.Edges.Select(e => (e.SourceId, e.TargetId, e.Kind)).ToHashSet();
        Assert.All(context.Edges, e => Assert.Contains((e.SourceId, e.TargetId, e.Kind), graphEdgeKeys));

        // No fabricated nonexistent class/method/table should ever appear.
        Assert.DoesNotContain(context.Nodes, n => n.NodeId is "OrderSystem.NonExistentClass" or "dbo.NonExistentTable");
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
