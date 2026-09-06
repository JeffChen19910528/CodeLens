using Pia.AI.Documentation;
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
/// Phase 7-5 golden fixture: the Documentation Package built against the real samples/OrderSystem
/// pipeline via the same "Create Order"-scoped mock AI provider every prior phase's golden fixture
/// uses. Verifies all 9 documents are present, cross-document evidence identity is real (never name
/// based), fabricated evidence never survives, Unknown status is never upgraded, and the package is
/// fully deterministic.
/// </summary>
public class OrderSystemDocumentationPackageTests
{
    private static readonly string SampleRoot = FindSampleRoot();

    private const string ControllerCreateOrder = "OrderSystem.OrderController.CreateOrder(int, string)";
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

    private static bool IsProcessPrompt(string systemText) =>
        systemText.Contains("business process", StringComparison.OrdinalIgnoreCase) &&
        systemText.Contains("execution-path", StringComparison.OrdinalIgnoreCase);

    private static MockAIProvider CreateOrderOnlyProvider() => new(request =>
    {
        var systemText = request.Messages[0].Content;
        if (IsProcessPrompt(systemText) && request.Messages[^1].Content.Contains(ControllerCreateOrder))
        {
            return """
                { "processes": [
                    { "name": "Create Order", "description": "Creates and persists an order.", "status": "Inferred", "confidence": "Medium",
                      "evidence": [ { "nodeId": "OrderSystem.OrderController.CreateOrder(int, string)" } ],
                      "steps": [
                        { "order": 1, "name": "Process order creation request", "status": "Inferred", "confidence": "Medium", "evidence": [ { "nodeId": "OrderSystem.OrderController.CreateOrder(int, string)" } ] },
                        { "order": 2, "name": "Persist order", "status": "Inferred", "confidence": "Medium", "evidence": [ { "nodeId": "OrderSystem.OrderRepository.Insert(int, string)" } ] }
                      ] }
                  ] }
                """;
        }

        return "{}";
    });

    private static async Task<SystemUnderstanding.SystemUnderstanding> BuildUnderstandingAsync(KnowledgeGraph graph) =>
        await new SystemUnderstandingService(CreateOrderOnlyProvider()).UnderstandAsync(graph, new ProjectOverview(SampleRoot, ["C#", "SQL"], 3, 0, 3, []));

    [Fact]
    public async Task Package_ContainsAllNineDocumentTypes()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var package = DocumentationPackageBuilder.Build(understanding);

        var types = package.Documents.Select(d => d.DocumentType).ToList();
        Assert.Equal(9, types.Count);
        Assert.Equal(9, types.Distinct().Count());
        Assert.DoesNotContain(DocumentType.Generic, types);
    }

    [Fact]
    public async Task Package_ProjectRoot_MatchesUnderstandingProject()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var package = DocumentationPackageBuilder.Build(understanding);

        Assert.Equal(understanding.Project?.ProjectRoot, package.ProjectRoot);
    }

    [Fact]
    public async Task Package_SharedEvidence_ContainsTheRealEntryPointNode_CitedByMultipleDocuments()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var package = DocumentationPackageBuilder.Build(understanding);

        var shared = package.SharedEvidence.SingleOrDefault(s => s.Reference.NodeId == ControllerCreateOrder);
        Assert.NotNull(shared);
        Assert.True(shared!.DocumentIds.Count > 1);

        foreach (var docId in shared.DocumentIds)
        {
            var document = package.Documents.Single(d => d.Id == docId);
            Assert.Contains(document.Evidence, e => e.NodeId == ControllerCreateOrder);
        }
    }

    [Fact]
    public async Task Package_SharedEvidence_NeverInventsAReferenceThatNoDocumentActuallyCites()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var package = DocumentationPackageBuilder.Build(understanding);

        foreach (var shared in package.SharedEvidence)
        {
            foreach (var docId in shared.DocumentIds)
            {
                var document = package.Documents.Single(d => d.Id == docId);
                Assert.Contains(document.Evidence, e => e == shared.Reference);
            }
        }
    }

    [Fact]
    public async Task Package_SharedEvidence_OnlyIncludesReferencesCitedByTwoOrMoreDocuments()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var package = DocumentationPackageBuilder.Build(understanding);

        foreach (var shared in package.SharedEvidence)
        {
            Assert.True(shared.DocumentIds.Count > 1);
        }
    }

    [Fact]
    public async Task Package_ControlFlowEvidence_StillDerivedOnlyFromControlFlowNodesAndEdges()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var package = DocumentationPackageBuilder.Build(understanding);

        var activityDocument = package.Documents.Single(d => d.DocumentType == DocumentType.ActivityDiagram);
        var soloResult = DocumentGenerationService.Generate(
            understanding, new DocumentGenerationRequest(Type: DocumentType.ActivityDiagram),
            new Documentation.Diagrams.ActivityDiagramDocumentGenerator());

        Assert.Equal(DocumentSerializer.ToJson(soloResult.Document), DocumentSerializer.ToJson(activityDocument));
    }

    [Fact]
    public async Task Package_BusinessProcessDocuments_MatchStandaloneGeneratorOutput()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var package = DocumentationPackageBuilder.Build(understanding);

        var packagedFlow = package.Documents.Single(d => d.DocumentType == DocumentType.BusinessFlow);
        var soloFlow = DocumentGenerationService.Generate(
            understanding, new DocumentGenerationRequest(Type: DocumentType.BusinessFlow),
            new Documentation.BusinessFlow.BusinessFlowDocumentGenerator());

        Assert.Equal(DocumentSerializer.ToJson(soloFlow.Document), DocumentSerializer.ToJson(packagedFlow));

        var packagedUseCase = package.Documents.Single(d => d.DocumentType == DocumentType.UseCase);
        var soloUseCase = DocumentGenerationService.Generate(
            understanding, new DocumentGenerationRequest(Type: DocumentType.UseCase),
            new Documentation.BusinessAnalysis.UseCaseDocumentGenerator());

        Assert.Equal(DocumentSerializer.ToJson(soloUseCase.Document), DocumentSerializer.ToJson(packagedUseCase));
    }

    [Fact]
    public async Task Package_DatabaseEvidence_IsConsistentAcrossErdAndSoftwareDesign()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var package = DocumentationPackageBuilder.Build(understanding);

        var erd = package.Documents.Single(d => d.DocumentType == DocumentType.EntityRelationshipDiagram);
        var sd = package.Documents.Single(d => d.DocumentType == DocumentType.SoftwareDesign);

        Assert.Contains(erd.Evidence, e => e.NodeId == "dbo.Orders");
        Assert.Contains(sd.Evidence, e => e.NodeId == "dbo.Orders" || e.EdgeTargetId == "dbo.Orders");
    }

    [Theory]
    [InlineData("OrderSystem.PaymentService")]
    [InlineData("OrderSystem.PaymentRepository")]
    [InlineData("dbo.Payments")]
    [InlineData("OrderSystem.InventoryService")]
    [InlineData("OrderSystem.EmailService")]
    [InlineData("OrderSystem.PaymentGateway")]
    [InlineData("ExternalErpSystem")]
    public async Task FabricatedEntity_NeverAppearsAsConfirmed_AnywhereInThePackage(string fabricatedId)
    {
        var graph = BuildKnowledgeGraph();
        var provider = new MockAIProvider(request =>
        {
            var systemText = request.Messages[0].Content;
            if (IsProcessPrompt(systemText) && request.Messages[^1].Content.Contains(ControllerCreateOrder))
            {
                return $$"""
                    { "processes": [
                        { "name": "Create Order", "description": "x", "status": "Confirmed", "confidence": "High",
                          "evidence": [ { "nodeId": "{{fabricatedId}}" } ], "steps": [] }
                      ] }
                    """;
            }

            return "{}";
        });

        var understanding = await new SystemUnderstandingService(provider).UnderstandAsync(graph, new ProjectOverview(SampleRoot, ["C#", "SQL"], 3, 0, 3, []));
        var package = DocumentationPackageBuilder.Build(understanding);

        foreach (var document in package.Documents)
        {
            Assert.DoesNotContain(document.Sections.SelectMany(s => s.Claims),
                c => c.Conclusion.Statement.Contains(fabricatedId) && c.Conclusion.Status == ConclusionStatus.Confirmed);
        }

        Assert.DoesNotContain(package.SharedEvidence, s => s.Reference.NodeId == fabricatedId);
        Assert.DoesNotContain(graph.Nodes, n => n.Id == fabricatedId);
    }

    [Fact]
    public async Task UnknownConclusions_AreNeverUpgradedByPackaging()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var package = DocumentationPackageBuilder.Build(understanding);

        var useCase = package.Documents.Single(d => d.DocumentType == DocumentType.UseCase);
        var actorClaim = useCase.Sections.Single(s => s.Id == "actors").Claims.Single();

        Assert.Equal(ConclusionStatus.Unknown, actorClaim.Conclusion.Status);
    }

    [Fact]
    public async Task RepeatedBuild_ProducesIdenticalSerializedOutput()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());

        var package1 = DocumentationPackageBuilder.Build(understanding);
        var package2 = DocumentationPackageBuilder.Build(understanding);

        Assert.Equal(DocumentationPackageSerializer.ToJson(package1), DocumentationPackageSerializer.ToJson(package2));
    }

    [Fact]
    public async Task KnowledgeGraph_AndSystemUnderstanding_AreNeverMutated_ByPackageBuilding()
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        var understanding = await BuildUnderstandingAsync(graph);
        var processCountBefore = understanding.BusinessProcesses.Processes.Count;

        DocumentationPackageBuilder.Build(understanding);
        DocumentationPackageBuilder.Build(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(processCountBefore, understanding.BusinessProcesses.Processes.Count);
    }

    [Fact]
    public async Task TextAndJsonFormats_BothRenderEveryDocument()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var package = DocumentationPackageBuilder.Build(understanding);

        var text = DocumentationPackageFormatter.Format(package);
        var json = DocumentationPackageSerializer.ToJson(package);

        Assert.Contains("# Documentation Package", text);
        Assert.Contains("Create Order", text);
        foreach (var document in package.Documents)
        {
            Assert.Contains(document.Title, text);
        }

        Assert.Contains("\"Documents\"", json);
        Assert.Contains("\"SharedEvidence\"", json);
    }

    [Fact]
    public async Task EmptyAnalysis_ProducesAnHonestPackage_NotAFailure()
    {
        var emptyGraph = new KnowledgeGraph([], [], [], []);
        var understanding = await new SystemUnderstandingService(new MockAIProvider(_ => "{}"))
            .UnderstandAsync(emptyGraph, new ProjectOverview("empty", [], 0, 0, 0, []));

        var package = DocumentationPackageBuilder.Build(understanding);

        Assert.Equal(9, package.Documents.Count);
        Assert.All(package.Documents, d => Assert.DoesNotContain(d.Sections.SelectMany(s => s.Claims),
            c => c.Conclusion.Status == ConclusionStatus.Confirmed));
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
