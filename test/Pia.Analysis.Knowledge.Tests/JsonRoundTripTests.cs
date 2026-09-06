using System.Text.Json;
using System.Text.Json.Serialization;
using Pia.Core.Models;
using Xunit;
using static Pia.Analysis.Knowledge.Tests.KnowledgeTestHelpers;

namespace Pia.Analysis.Knowledge.Tests;

/// <summary>Covers Phase 5 spec §17 item 21 and §14: JSON round-trip without semantic loss.</summary>
public class JsonRoundTripTests
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() },
    };

    [Fact]
    public void KnowledgeGraph_RoundTripsThroughJson_WithoutLosingNodesOrEdges()
    {
        var code = CodeResult(
            types: [TypeDecl("Sample.Controller"), TypeDecl("Sample.Repo")],
            methods: [MethodDecl("Sample.Controller.Do()", "Sample.Controller"), MethodDecl("Sample.Repo.Insert()", "Sample.Repo")],
            invocations: [Invocation("Sample.Controller.Do()", "Sample.Repo.Insert()", "Insert", InvocationKind.InstanceMethod, file: "Controller.cs", line: 12)]);
        var sql = SqlResult(
            objects: [DbObject("dbo.Orders", DatabaseObjectKind.Table, "dbo", columns: ["OrderId"])],
            statements: [Sql("SQL-1", SqlOperationKind.Insert, tables: [new TableAccess("dbo.Orders", TableAccessKind.Write)], callerMethodId: "Sample.Repo.Insert()")]);

        var graphResult = Graph.GraphBuilder.Build(code, sql);
        var original = KnowledgeGraphBuilder.Build(Overview(), code, sql, graphResult);

        var json = JsonSerializer.Serialize(original, Options);
        var roundTripped = JsonSerializer.Deserialize<KnowledgeGraph>(json, Options);

        Assert.NotNull(roundTripped);
        Assert.Equal(original.Nodes.Count, roundTripped!.Nodes.Count);
        Assert.Equal(original.Edges.Count, roundTripped.Edges.Count);
        Assert.Equal(original.Nodes.OrderBy(n => n.Id), roundTripped.Nodes.OrderBy(n => n.Id));
        Assert.Equal(
            original.Edges.OrderBy(e => e.SourceId).ThenBy(e => e.Kind),
            roundTripped.Edges.OrderBy(e => e.SourceId).ThenBy(e => e.Kind));

        // Evidence and confidence specifically must survive, not just node/edge counts.
        var writeEdge = Assert.Single(roundTripped.Edges, e => e.Kind == KnowledgeEdgeKind.Writes);
        Assert.Equal(Confidence.High, writeEdge.Confidence);
        Assert.NotNull(writeEdge.Evidence);
    }
}
