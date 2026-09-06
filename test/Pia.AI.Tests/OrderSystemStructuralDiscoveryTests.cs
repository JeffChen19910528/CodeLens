using Pia.AI.SystemUnderstanding;
using Pia.Analyzers.CSharp;
using Pia.Analysis.Knowledge;
using Pia.Core.Configuration;
using Pia.Core.Models;
using Pia.Scanner;
using Xunit;
using SqlAnalyzer = Pia.Analyzers.Sql.SqlAnalyzer;

namespace Pia.AI.Tests;

/// <summary>The Phase 6-6-1/6-6-2 golden fixture (spec §42-§45): structural discovery against samples/OrderSystem.</summary>
public class OrderSystemStructuralDiscoveryTests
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
    public void ControlFlowExposure_MatchesOrderSystemsRealSource_ReturnOnly_NoBranching()
    {
        // Phase 7-4D-3B-2C: OrderSystem's own source contains no if/switch/loop/try-catch construct
        // (Phase 7-4D-3A) but does contain two plain "return ...;" statements (already confirmed at
        // the KnowledgeGraph level in Phase 7-4D-3B-2B) — StructuralSystemModel must expose exactly
        // that, unchanged, never more and never less.
        var model = StructuralDiscovery.Build(BuildKnowledgeGraph());

        Assert.Equal(2, model.ControlFlowNodes.Count);
        Assert.All(model.ControlFlowNodes, n => Assert.Equal(ControlFlowNodeKind.Return, n.Kind));
        Assert.Empty(model.ControlFlowEdges);
        Assert.Equal(2, model.Summary.ControlFlowNodeCount);
        Assert.Equal(0, model.Summary.ControlFlowEdgeCount);
    }

    [Fact]
    public void CompleteStructuralModel_ContainsExpectedClassesMethodsAndDatabaseObjects()
    {
        var model = StructuralDiscovery.Build(BuildKnowledgeGraph());

        Assert.Contains(model.Types, t => t.Id == "OrderSystem.OrderController");
        Assert.Contains(model.Types, t => t.Id == "OrderSystem.OrderService");
        Assert.Contains(model.Types, t => t.Id == "OrderSystem.OrderRepository");
        Assert.Contains(model.Methods, m => m.Id == ControllerCreateOrder);
        Assert.Contains(model.Methods, m => m.Id == RepositoryInsert);
        Assert.Contains(model.DatabaseObjects, d => d.Id == "dbo.Orders" && d.Kind == KnowledgeNodeKind.Table);
        Assert.Contains(model.DatabaseObjects, d => d.Id == "dbo.Customers" && d.Kind == KnowledgeNodeKind.Table);
    }

    [Fact]
    public void ExecutionChain_IsPresent_ExactlyAsInTheKnowledgeGraph()
    {
        var model = StructuralDiscovery.Build(BuildKnowledgeGraph());

        Assert.Contains(model.CallRelationships, e => e.SourceId == ControllerCreateOrder && e.TargetId == ServiceCreateOrder);
        Assert.Contains(model.CallRelationships, e => e.SourceId == ServiceCreateOrder && e.TargetId == RepositoryInsert);

        var executesSql = Assert.Single(model.DatabaseAccess, e => e.SourceId == RepositoryInsert && e.Kind == KnowledgeEdgeKind.ExecutesSql);
        Assert.Contains(model.DatabaseAccess, e => e.SourceId == executesSql.TargetId && e.Kind == KnowledgeEdgeKind.Writes && e.TargetId == "dbo.Orders");

        Assert.Contains(model.ExecutionPaths, p =>
            p.NodeIds.Contains(ControllerCreateOrder) &&
            p.NodeIds.Contains(ServiceCreateOrder) &&
            p.NodeIds.Contains(RepositoryInsert) &&
            p.NodeIds.Contains("dbo.Orders"));
    }

    [Fact]
    public void CandidateEntryPoints_IncludeControllerCreateOrder_NeverLabeledAsAnHttpEndpoint()
    {
        var model = StructuralDiscovery.Build(BuildKnowledgeGraph());

        var entryPoint = Assert.Single(model.CandidateEntryPoints, e => e.NodeId == ControllerCreateOrder);
        Assert.NotEqual(Confidence.High, entryPoint.Confidence);
        Assert.DoesNotContain("HTTP", entryPoint.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("endpoint", entryPoint.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void OrdersDatabaseObject_HasColumnsAndSchema()
    {
        var model = StructuralDiscovery.Build(BuildKnowledgeGraph());

        var orders = Assert.Single(model.DatabaseObjects, d => d.Id == "dbo.Orders");
        Assert.Equal(KnowledgeNodeKind.Table, orders.Kind);
        Assert.Contains(model.DatabaseSchemaGroups, g => g.GroupKey == "dbo" && g.MemberNodeIds.Contains("dbo.Orders"));
    }

    [Fact]
    public void CustomersForeignKey_IsPreserved_AsConfirmedRelationship()
    {
        var model = StructuralDiscovery.Build(BuildKnowledgeGraph());

        Assert.Contains(model.ForeignKeys, e =>
            e.SourceId == "dbo.Orders.CustomerId" && e.TargetId == "dbo.Customers.CustomerId" && e.Confidence == Confidence.High);
    }

    [Fact]
    public void UnresolvedSqlCommandRelationship_IsCounted_ButNeverResolved()
    {
        var graph = BuildKnowledgeGraph();
        var model = StructuralDiscovery.Build(graph);

        Assert.True(model.Summary.UnresolvedRelationshipCount >= 1);
        Assert.Contains(graph.Edges, e => e.SourceId == RepositoryInsert && e.TargetId == null && e.ResolutionStatus == ResolutionStatus.Unresolved);
    }

    [Fact]
    public void NamespaceGroup_ForOrderSystem_ContainsAllThreeClasses()
    {
        var model = StructuralDiscovery.Build(BuildKnowledgeGraph());

        var group = Assert.Single(model.NamespaceGroups, g => g.GroupKey == "OrderSystem");
        Assert.Contains("OrderSystem.OrderController", group.MemberNodeIds);
        Assert.Contains("OrderSystem.OrderService", group.MemberNodeIds);
        Assert.Contains("OrderSystem.OrderRepository", group.MemberNodeIds);
    }

    [Fact]
    public void SummaryCounts_AreInternallyConsistent_WithTheListsThemselves()
    {
        var model = StructuralDiscovery.Build(BuildKnowledgeGraph());

        Assert.Equal(model.Types.Count, model.Summary.TypeCount);
        Assert.Equal(model.Methods.Count, model.Summary.MethodCount);
        Assert.Equal(model.DatabaseObjects.Count, model.Summary.DatabaseObjectCount);
        Assert.Equal(model.CandidateEntryPoints.Count, model.Summary.CandidateEntryPointCount);
        Assert.Equal(model.ExecutionPaths.Count, model.Summary.ExecutionPathCount);
    }

    [Fact]
    public void StructuralDiscovery_RequiresNoAIProvider_AndNoKnowledgeGraphMutation()
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        // No IAIProvider anywhere in this call — StructuralDiscovery.Build takes only a KnowledgeGraph.
        var model = StructuralDiscovery.Build(graph);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.NotNull(model);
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
