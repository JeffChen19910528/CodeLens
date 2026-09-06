using Pia.Core.Models;
using Xunit;
using static Pia.Analysis.Knowledge.Tests.KnowledgeTestHelpers;

namespace Pia.Analysis.Knowledge.Tests;

/// <summary>Covers Phase 5 spec §17 items 1-8: node creation for each required kind.</summary>
public class NodeCreationTests
{
    private static KnowledgeGraph Build(CodeAnalysisResult? code = null, SqlAnalysisResult? sql = null, ProjectOverview? overview = null)
    {
        code ??= CodeResult();
        sql ??= SqlResult();
        var graphResult = Graph.GraphBuilder.Build(code, sql);
        return KnowledgeGraphBuilder.Build(overview ?? Overview(), code, sql, graphResult);
    }

    [Fact]
    public void ProjectNode_IsCreated()
    {
        var graph = Build(overview: Overview("OrderSystem"));

        var project = Assert.Single(graph.Nodes, n => n.Kind == KnowledgeNodeKind.Project);
        Assert.Equal("OrderSystem", project.Label);
        Assert.Equal("project", project.Id);
    }

    [Fact]
    public void SourceFileNode_IsCreated_ForFilesWithAnalyzedFacts()
    {
        var code = CodeResult(types: [TypeDecl("Sample.Order", file: "Order.cs")]);

        var graph = Build(code: code);

        Assert.Contains(graph.Nodes, n => n.Kind == KnowledgeNodeKind.SourceFile && n.Id == "Order.cs");
        Assert.Contains(graph.Edges, e => e.Kind == KnowledgeEdgeKind.Contains && e.SourceId == "project" && e.TargetId == "Order.cs");
    }

    [Fact]
    public void ClassNode_IsCreated()
    {
        var code = CodeResult(types: [TypeDecl("Sample.Order", TypeKind.Class)]);

        var graph = Build(code: code);

        var node = Assert.Single(graph.Nodes, n => n.Id == "Sample.Order");
        Assert.Equal(KnowledgeNodeKind.Class, node.Kind);
        Assert.Equal("Order", node.Label);
    }

    [Fact]
    public void MethodNode_IsCreated()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.Order")],
            methods: [MethodDecl("Sample.Order.Save()", "Sample.Order")]);

        var graph = Build(code: code);

        var node = Assert.Single(graph.Nodes, n => n.Id == "Sample.Order.Save()");
        Assert.Equal(KnowledgeNodeKind.Method, node.Kind);
    }

    [Fact]
    public void InterfaceNode_IsCreated()
    {
        var code = CodeResult(types: [TypeDecl("Sample.IOrderRepository", TypeKind.Interface)]);

        var graph = Build(code: code);

        var node = Assert.Single(graph.Nodes, n => n.Id == "Sample.IOrderRepository");
        Assert.Equal(KnowledgeNodeKind.Interface, node.Kind);
    }

    [Fact]
    public void TableNode_IsCreated()
    {
        var sql = SqlResult(objects: [DbObject("dbo.Orders", DatabaseObjectKind.Table, schema: "dbo", columns: ["OrderId"])]);

        var graph = Build(sql: sql);

        var node = Assert.Single(graph.Nodes, n => n.Id == "dbo.Orders");
        Assert.Equal(KnowledgeNodeKind.Table, node.Kind);
    }

    [Fact]
    public void ColumnNode_IsCreated()
    {
        var sql = SqlResult(objects: [DbObject("dbo.Orders", DatabaseObjectKind.Table, schema: "dbo", columns: ["OrderId", "Status"])]);

        var graph = Build(sql: sql);

        Assert.Contains(graph.Nodes, n => n.Id == "dbo.Orders.OrderId" && n.Kind == KnowledgeNodeKind.Column);
        Assert.Contains(graph.Nodes, n => n.Id == "dbo.Orders.Status" && n.Kind == KnowledgeNodeKind.Column);
        Assert.Contains(graph.Edges, e => e.Kind == KnowledgeEdgeKind.HasColumn && e.SourceId == "dbo.Orders" && e.TargetId == "dbo.Orders.OrderId");
    }

    [Fact]
    public void StoredProcedureNode_IsCreated()
    {
        var sql = SqlResult(objects: [DbObject("dbo.CreateOrder", DatabaseObjectKind.StoredProcedure, schema: "dbo", parameters: ["CustomerId"])]);

        var graph = Build(sql: sql);

        var node = Assert.Single(graph.Nodes, n => n.Id == "dbo.CreateOrder");
        Assert.Equal(KnowledgeNodeKind.StoredProcedure, node.Kind);
        Assert.Contains(graph.Nodes, n => n.Id == "dbo.CreateOrder#param:CustomerId" && n.Kind == KnowledgeNodeKind.Parameter);
    }
}
