using Pia.AI.Documentation;
using Pia.AI.Documentation.SoftwareDesign;
using Pia.AI.Providers;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Analyzers.CSharp;
using Pia.Analysis.Knowledge;
using Pia.Core.Configuration;
using Pia.Core.Models;
using Pia.Scanner;
using Xunit;
using SqlAnalyzer = Pia.Analyzers.Sql.SqlAnalyzer;

namespace Pia.AI.Tests;

/// <summary>
/// The Phase 7-3 golden fixture: Software Design Document generation run against the real
/// samples/OrderSystem pipeline. The Controller→Service→Repository→SQL→Table chain and the
/// Customer foreign key must survive as Confirmed claims; the known unresolved SqlCommand call must
/// remain non-Confirmed; fabricated PaymentService/dbo.Payments/ERP/EmailService/PaymentGateway
/// claims must never appear as Confirmed; and the whole upstream pipeline must remain untouched.
/// </summary>
public class OrderSystemSoftwareDesignTests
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

    private static SystemUnderstanding.SystemUnderstanding StructuralOnlyUnderstanding(KnowledgeGraph graph) =>
        SystemUnderstanding.SystemUnderstanding.FromKnowledgeGraph(graph, new ProjectOverview(SampleRoot, ["C#", "SQL"], 3, 0, 3, []));

    private static DocumentGenerationResult GenerateSd(SystemUnderstanding.SystemUnderstanding understanding) =>
        DocumentGenerationService.Generate(understanding, new DocumentGenerationRequest(Type: DocumentType.SoftwareDesign), new SoftwareDesignDocumentGenerator());

    [Fact]
    public void GoldenChain_ControllerServiceRepositorySql_IsConfirmed_NoAIRequired()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());
        var result = GenerateSd(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "detailed-execution-design");
        var chain = section.Claims.First(c =>
            c.Conclusion.Statement.Contains(ControllerCreateOrder) &&
            c.Conclusion.Statement.Contains(ServiceCreateOrder) &&
            c.Conclusion.Statement.Contains(RepositoryInsert) &&
            c.Conclusion.Statement.Contains("dbo.Orders"));

        Assert.Equal(ConclusionStatus.Confirmed, chain.Conclusion.Status);
        Assert.Equal(ValidationStatus.Validated, chain.Conclusion.ValidationStatus);
    }

    [Fact]
    public void GoldenChain_CallRelationshipDesign_ShowsControllerCallsService()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());
        var result = GenerateSd(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "call-relationship-design");
        Assert.Contains(section.Claims, c =>
            c.Conclusion.Statement.Contains(ControllerCreateOrder) && c.Conclusion.Statement.Contains(ServiceCreateOrder) &&
            c.Conclusion.Status == ConclusionStatus.Confirmed);
    }

    [Fact]
    public void GoldenChain_MethodDesign_ShowsInsertExecutingSql()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());
        var result = GenerateSd(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "method-design");
        var claim = section.Claims.Single(c => c.Conclusion.Statement.Contains(RepositoryInsert));

        Assert.Contains("executes", claim.Conclusion.Statement);
        Assert.Contains(claim.Conclusion.Evidence, e => e.EdgeSourceId == RepositoryInsert && e.EdgeKind == KnowledgeEdgeKind.ExecutesSql);
    }

    [Fact]
    public void GoldenChain_DatabaseRelationships_PreservesCustomerForeignKey()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());
        var result = GenerateSd(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "database-relationships");
        Assert.Contains(section.Claims, c =>
            c.Conclusion.Statement.Contains("dbo.Orders.CustomerId") &&
            c.Conclusion.Statement.Contains("dbo.Customers.CustomerId") &&
            c.Conclusion.Status == ConclusionStatus.Confirmed);
    }

    [Fact]
    public void UnresolvedSqlCommandCall_RemainsNonConfirmed_InCallRelationshipDesign()
    {
        var graph = BuildKnowledgeGraph();
        Assert.Contains(graph.Edges, e => e.SourceId == RepositoryInsert && e.TargetId == null && e.ResolutionStatus == ResolutionStatus.Unresolved);

        var understanding = StructuralOnlyUnderstanding(graph);
        var result = GenerateSd(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "call-relationship-design");
        var claim = section.Claims.Single(c => c.Conclusion.Statement.Contains(RepositoryInsert) && c.Conclusion.Statement.Contains("(unresolved)"));

        Assert.NotEqual(ConclusionStatus.Confirmed, claim.Conclusion.Status);
    }

    [Fact]
    public void FieldsAndParameters_AreProjected_ForOrderSystemTypes()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());
        var result = GenerateSd(understanding);

        var fields = result.Document.Sections.Single(s => s.Id == "field-design");
        var parameters = result.Document.Sections.Single(s => s.Id == "parameter-design");

        Assert.NotEmpty(fields.Claims);
        Assert.NotEmpty(parameters.Claims);
        Assert.Contains(parameters.Claims, c => c.Conclusion.Statement.Contains(RepositoryInsert));

        // Phase 7-4 completion review: Field/Parameter node evidence must validate as Confirmed
        // through the FULL DocumentGenerationService pipeline (generation + DocumentValidator), not
        // just survive the generator's own raw output — a real field/parameter id must never be
        // downgraded to Unknown merely because DocumentValidationContext doesn't recognize it.
        Assert.All(fields.Claims, c => Assert.Equal(ConclusionStatus.Confirmed, c.Conclusion.Status));
        Assert.All(parameters.Claims, c => Assert.Equal(ConclusionStatus.Confirmed, c.Conclusion.Status));
    }

    [Theory]
    [InlineData("OrderSystem.PaymentService")]
    [InlineData("OrderSystem.PaymentRepository")]
    [InlineData("OrderSystem.PaymentController")]
    [InlineData("dbo.Payments")]
    [InlineData("OrderSystem.InventoryService")]
    [InlineData("OrderSystem.EmailService")]
    [InlineData("OrderSystem.PaymentGateway")]
    public async Task FabricatedEntity_NeverAppearsAsConfirmed_InTheSoftwareDesignDocument(string fabricatedId)
    {
        var graph = BuildKnowledgeGraph();
        var provider = new MockAIProvider(_ => $$"""
            { "purpose": { "statement": "The system integrates with {{fabricatedId}}.", "status": "Confirmed", "confidence": "High",
                "evidence": [ { "nodeId": "{{fabricatedId}}" } ] },
              "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }
            """);
        var understanding = await new SystemUnderstandingService(provider).UnderstandAsync(graph);

        var result = GenerateSd(understanding);

        Assert.DoesNotContain(result.Document.Sections.SelectMany(s => s.Claims),
            c => c.Conclusion.Statement.Contains(fabricatedId) && c.Conclusion.Status == ConclusionStatus.Confirmed);
        Assert.DoesNotContain(graph.Nodes, n => n.Id == fabricatedId);
    }

    [Fact]
    public void KnowledgeGraph_StructuralModel_AndSystemUnderstanding_AreNeverMutated_BySdGeneration()
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        var understanding = StructuralOnlyUnderstanding(graph);
        var typeCountBefore = understanding.Structure.Types.Count;
        var parameterCountBefore = understanding.Structure.Parameters.Count;
        var confirmedCountBefore = understanding.Confirmed.Count;

        GenerateSd(understanding);
        GenerateSd(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(typeCountBefore, understanding.Structure.Types.Count);
        Assert.Equal(parameterCountBefore, understanding.Structure.Parameters.Count);
        Assert.Equal(confirmedCountBefore, understanding.Confirmed.Count);
    }

    [Fact]
    public void RepeatedGeneration_ProducesIdenticalSerializedOutput()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());

        var result1 = GenerateSd(understanding);
        var result2 = GenerateSd(understanding);

        Assert.Equal(DocumentSerializer.ToJson(result1.Document), DocumentSerializer.ToJson(result2.Document));
    }

    [Fact]
    public void TextAndJsonFormats_BothRenderTheGoldenChain()
    {
        var understanding = StructuralOnlyUnderstanding(BuildKnowledgeGraph());
        var result = GenerateSd(understanding);

        var text = DocumentFormatter.Format(result.Document);
        var json = DocumentSerializer.ToJson(result.Document);

        Assert.Contains("dbo.Orders", text);
        Assert.Contains("Software Design Document", text);
        Assert.Contains("dbo.Orders", json);
        Assert.Contains("\"SoftwareDesign\"", json);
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
