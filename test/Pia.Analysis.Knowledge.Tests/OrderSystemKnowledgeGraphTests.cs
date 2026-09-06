using Pia.Analyzers.CSharp;
using Pia.Core.Configuration;
using Pia.Core.Models;
using Pia.Scanner;
using Xunit;
using SqlAnalyzer = Pia.Analyzers.Sql.SqlAnalyzer;

namespace Pia.Analysis.Knowledge.Tests;

/// <summary>
/// The golden fixture (Phase 5 spec §18, §22): runs the real Scanner + C# + SQL + Phase 4 graph
/// pipeline against samples/OrderSystem, then verifies the Knowledge Graph contains the complete,
/// evidence-backed chain node-by-node and edge-by-edge:
/// OrderController.CreateOrder() -CALLS-&gt; OrderService.CreateOrder() -CALLS-&gt;
/// OrderRepository.Insert() -EXECUTES_SQL-&gt; (INSERT statement) -WRITES-&gt; dbo.Orders
/// plus the explicit FK from Phase 3.
/// </summary>
public class OrderSystemKnowledgeGraphTests
{
    private static readonly string SampleRoot = FindSampleRoot();

    private const string ControllerCreateOrder = "OrderSystem.OrderController.CreateOrder(int, string)";
    private const string ServiceCreateOrder = "OrderSystem.OrderService.CreateOrder(int, string)";
    private const string RepositoryInsert = "OrderSystem.OrderRepository.Insert(int, string)";

    private static KnowledgeGraph BuildGraph()
    {
        var overview = new ProjectScanner().Scan(SampleRoot, new ScanOptions());
        var csharpFiles = overview.Files.Where(f => f.Language == "C#").Select(f => f.RelativePath).ToList();
        var sqlFiles = overview.Files.Where(f => f.Language == "SQL").Select(f => f.RelativePath).ToList();

        var csharpResult = new CSharpAnalyzer().Analyze(SampleRoot, csharpFiles);
        var sqlResult = new SqlAnalyzer().Analyze(SampleRoot, sqlFiles, csharpFiles);
        var graphResult = Graph.GraphBuilder.Build(csharpResult, sqlResult);

        return KnowledgeGraphBuilder.Build(overview, csharpResult, sqlResult, graphResult);
    }

    [Fact]
    public void CompleteChain_ExistsNodeByNodeAndEdgeByEdge()
    {
        var graph = BuildGraph();
        var query = new KnowledgeGraphQuery(graph);

        Assert.Equal(KnowledgeNodeKind.Method, query.GetNode(ControllerCreateOrder)?.Kind);
        Assert.Equal(KnowledgeNodeKind.Method, query.GetNode(ServiceCreateOrder)?.Kind);
        Assert.Equal(KnowledgeNodeKind.Method, query.GetNode(RepositoryInsert)?.Kind);
        Assert.Equal(KnowledgeNodeKind.Table, query.GetNode("dbo.Orders")?.Kind);

        Assert.Contains(query.GetOutgoing(ControllerCreateOrder), e => e.Kind == KnowledgeEdgeKind.Calls && e.TargetId == ServiceCreateOrder);
        Assert.Contains(query.GetOutgoing(ServiceCreateOrder), e => e.Kind == KnowledgeEdgeKind.Calls && e.TargetId == RepositoryInsert);

        var executesSql = Assert.Single(query.GetOutgoing(RepositoryInsert), e => e.Kind == KnowledgeEdgeKind.ExecutesSql);
        Assert.NotNull(executesSql.TargetId);
        Assert.Equal(KnowledgeNodeKind.SqlStatement, query.GetNode(executesSql.TargetId!)?.Kind);

        var writes = Assert.Single(query.GetOutgoing(executesSql.TargetId!), e => e.Kind == KnowledgeEdgeKind.Writes);
        Assert.Equal("dbo.Orders", writes.TargetId);
    }

    [Fact]
    public void FindPath_TracesTheCompleteChain()
    {
        var graph = BuildGraph();
        var query = new KnowledgeGraphQuery(graph);

        var path = query.FindPath(ControllerCreateOrder, "dbo.Orders");

        Assert.NotNull(path);
        Assert.Equal(ControllerCreateOrder, path![0]);
        Assert.Equal(ServiceCreateOrder, path[1]);
        Assert.Equal(RepositoryInsert, path[2]);
        Assert.Equal(KnowledgeNodeKind.SqlStatement, query.GetNode(path[3])?.Kind);
        Assert.Equal("dbo.Orders", path[4]);
    }

    [Fact]
    public void ExplicitForeignKey_FromPhase3_IsPresentInTheGraph()
    {
        var graph = BuildGraph();

        Assert.Contains(graph.Edges, e =>
            e.Kind == KnowledgeEdgeKind.ForeignKey &&
            e.SourceId == "dbo.Orders.CustomerId" &&
            e.TargetId == "dbo.Customers.CustomerId" &&
            e.Confidence == Confidence.High);
    }

    [Fact]
    public void DynamicSqlStatement_NeverProducesAFabricatedTableEdge()
    {
        var graph = BuildGraph();
        var query = new KnowledgeGraphQuery(graph);

        // samples/OrderSystem/OrderRepository.cs's BuildDynamicReport() builds a query via string
        // concatenation with a runtime table name — Phase 3 correctly leaves its table unresolved
        // (null), and the Knowledge Graph must not invent a Reads/Writes edge to compensate.
        const string dynamicReportMethod = "OrderSystem.OrderRepository.BuildDynamicReport(string)";
        var executesSql = Assert.Single(query.GetOutgoing(dynamicReportMethod), e => e.Kind == KnowledgeEdgeKind.ExecutesSql);

        Assert.DoesNotContain(graph.Edges, e => e.SourceId == executesSql.TargetId && e.Kind is KnowledgeEdgeKind.Reads or KnowledgeEdgeKind.Writes);
    }

    [Fact]
    public void UnresolvedSqlCommandConstructorCall_IsKeptAsUnresolved_NotDropped()
    {
        var graph = BuildGraph();

        Assert.Contains(graph.Edges, e =>
            e.SourceId == RepositoryInsert &&
            e.Kind == KnowledgeEdgeKind.Calls &&
            e.TargetId == null &&
            e.ResolutionStatus == ResolutionStatus.Unresolved);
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
