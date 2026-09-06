using Pia.Core.Models;
using Xunit;
using static Pia.Analysis.Graph.Tests.GraphTestHelpers;

namespace Pia.Analysis.Graph.Tests;

/// <summary>Covers Phase 4 spec §13 items 8, 9, and evidence/confidence propagation (11, 12).</summary>
public class AnalysisReferenceBuilderTests
{
    [Fact]
    public void MethodExecutesSql_IsMaterialized()
    {
        var sql = SqlResult([Sql("SQL-001", SqlOperationKind.Insert, callerMethodId: "Sample.OrderRepository.Insert()")]);

        var references = GraphBuilder.Build(CodeResult(), sql).References;

        var reference = Assert.Single(references, r => r.Kind == AnalysisRelationshipKind.ExecutesSql);
        Assert.Equal("Sample.OrderRepository.Insert()", reference.FromId);
        Assert.Equal("SQL-001", reference.ToId);
    }

    [Fact]
    public void SqlStatementWithNullCaller_ProducesNoExecutesSqlReference_NeverFabricated()
    {
        var sql = SqlResult([Sql("SQL-001", SqlOperationKind.Select, callerMethodId: null)]);

        var references = GraphBuilder.Build(CodeResult(), sql).References;

        Assert.DoesNotContain(references, r => r.Kind == AnalysisRelationshipKind.ExecutesSql);
    }

    [Fact]
    public void SqlWrite_IsMaterializedAsWritesReference()
    {
        var sql = SqlResult([Sql("SQL-001", SqlOperationKind.Insert, tables: [new TableAccess("dbo.Orders", TableAccessKind.Write)])]);

        var reference = Assert.Single(GraphBuilder.Build(CodeResult(), sql).References, r => r.Kind == AnalysisRelationshipKind.Writes);
        Assert.Equal("SQL-001", reference.FromId);
        Assert.Equal("dbo.Orders", reference.ToId);
    }

    [Fact]
    public void SqlRead_IsMaterializedAsReadsReference()
    {
        var sql = SqlResult([Sql("SQL-001", SqlOperationKind.Select, tables: [new TableAccess("dbo.Orders", TableAccessKind.Read)])]);

        var reference = Assert.Single(GraphBuilder.Build(CodeResult(), sql).References, r => r.Kind == AnalysisRelationshipKind.Reads);
        Assert.Equal("dbo.Orders", reference.ToId);
    }

    [Fact]
    public void DynamicUnresolvedTable_ProducesNoTableReference_NeverFabricated()
    {
        var sql = SqlResult([Sql("SQL-001", SqlOperationKind.Select, tables: [new TableAccess(null, TableAccessKind.Read)], isDynamic: true, confidence: Confidence.Low)]);

        var references = GraphBuilder.Build(CodeResult(), sql).References;

        Assert.DoesNotContain(references, r => r.Kind is AnalysisRelationshipKind.Reads or AnalysisRelationshipKind.Writes);
    }

    [Fact]
    public void ConfidenceAndEvidence_ArePropagatedVerbatim_FromTheSqlStatement()
    {
        var statement = Sql("SQL-001", SqlOperationKind.Update,
            tables: [new TableAccess("dbo.Orders", TableAccessKind.Write)],
            callerMethodId: "Sample.OrderRepository.Update()",
            confidence: Confidence.Medium,
            file: "OrderRepository.cs",
            line: 42);

        var references = GraphBuilder.Build(CodeResult(), SqlResult([statement])).References;

        Assert.All(references, r =>
        {
            Assert.Equal(Confidence.Medium, r.Confidence);
            Assert.Equal("OrderRepository.cs", r.Evidence.FilePath);
            Assert.Equal(42, r.Evidence.StartLine);
        });
    }
}
