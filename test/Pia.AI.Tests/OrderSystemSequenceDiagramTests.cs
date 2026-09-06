using Pia.AI.Documentation;
using Pia.AI.Documentation.Diagrams;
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
/// The Phase 7-4D-1 golden fixture: Sequence Diagram Document generation run against the real
/// samples/OrderSystem pipeline via a mock AI provider that only answers richly for the real
/// "Create Order" entry point (mirroring <see cref="OrderSystemBusinessRuleTests"/>). The real
/// Controller -> Service -> Repository -> INSERT dbo.Orders chain must survive as one sequence
/// diagram; the real unresolved <c>new SqlCommand()</c> constructor call must surface as an "Unknown"
/// interaction, never a guessed target; no fabricated Customer/PaymentService/PaymentGateway/
/// InventoryService/EmailService/ERP/Administrator participant may ever appear.
/// </summary>
public class OrderSystemSequenceDiagramTests
{
    private static readonly string SampleRoot = FindSampleRoot();

    private const string ControllerCreateOrder = "OrderSystem.OrderController.CreateOrder(int, string)";
    private const string ControllerType = "OrderSystem.OrderController";
    private const string ServiceType = "OrderSystem.OrderService";
    private const string RepositoryType = "OrderSystem.OrderRepository";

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

    private static DocumentGenerationResult GenerateSequence(SystemUnderstanding.SystemUnderstanding understanding) =>
        DocumentGenerationService.Generate(understanding, new DocumentGenerationRequest(Type: DocumentType.SequenceDiagram), new SequenceDiagramDocumentGenerator());

    [Fact]
    public async Task GoldenSequence_MainChain_ProducesControllerServiceRepositoryDatabaseDiagram()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var diagrams = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(understanding.Structure, understanding.BusinessProcesses);

        var mainDiagram = Assert.Single(diagrams, d => d.Participants.Any(p => p.Id == "dbo.Orders"));
        Assert.Equal([ControllerType, ServiceType, RepositoryType, "dbo.Orders"], mainDiagram.Participants.Select(p => p.Id).ToArray());
    }

    [Fact]
    public async Task GoldenSequence_Messages_PreserveRealCallOrderAndRealOperation()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var diagrams = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(understanding.Structure, understanding.BusinessProcesses);
        var mainDiagram = diagrams.Single(d => d.Participants.Any(p => p.Id == "dbo.Orders"));

        Assert.Equal(ControllerType, mainDiagram.Messages[0].FromParticipantId);
        Assert.Equal(ServiceType, mainDiagram.Messages[0].ToParticipantId);
        Assert.Equal("CreateOrder()", mainDiagram.Messages[0].Label);

        Assert.Equal(ServiceType, mainDiagram.Messages[1].FromParticipantId);
        Assert.Equal(RepositoryType, mainDiagram.Messages[1].ToParticipantId);
        Assert.Equal("Insert()", mainDiagram.Messages[1].Label);

        Assert.Equal(RepositoryType, mainDiagram.Messages[2].FromParticipantId);
        Assert.Equal("dbo.Orders", mainDiagram.Messages[2].ToParticipantId);
        Assert.Equal("INSERT", mainDiagram.Messages[2].Label);
        Assert.Equal(ConclusionStatus.Confirmed, mainDiagram.Messages[2].Conclusion.Status);
    }

    [Fact]
    public async Task GoldenSequence_UnresolvedSqlCommandConstructorCall_SurfacesAsUnknown_NeverGuessed()
    {
        // samples/OrderSystem/OrderRepository.cs's `new SqlCommand()` is a real, already-known
        // unresolved Calls edge (CLAUDE.md's own reference example) — it must surface as an Unknown
        // interaction here, never as a fabricated target.
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var diagrams = SequenceDiagramDocumentGenerator.ProjectSequenceDiagrams(understanding.Structure, understanding.BusinessProcesses);

        var unresolvedDiagram = diagrams.FirstOrDefault(d => d.Participants.Any(p => p.Id == "unknown"));
        Assert.NotNull(unresolvedDiagram);

        var message = unresolvedDiagram.Messages.Single(m => m.ToParticipantId == "unknown");
        Assert.Equal(ConclusionStatus.Unknown, message.Conclusion.Status);
        Assert.Equal("unresolved call", message.Label);
    }

    [Theory]
    [InlineData("Customer")]
    [InlineData("PaymentService")]
    [InlineData("PaymentGateway")]
    [InlineData("InventoryService")]
    [InlineData("EmailService")]
    [InlineData("ERP")]
    [InlineData("Administrator")]
    public async Task FabricatedParticipant_NeverAppearsInTheSequenceDiagramDocument(string fabricatedName)
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateSequence(understanding);
        var text = DocumentFormatter.Format(result.Document);

        Assert.DoesNotContain(fabricatedName, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task KnowledgeGraph_SystemUnderstanding_AndBusinessProcessResult_AreNeverMutated_BySequenceGeneration()
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        var understanding = await BuildUnderstandingAsync(graph);
        var processCountBefore = understanding.BusinessProcesses.Processes.Count;

        GenerateSequence(understanding);
        GenerateSequence(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(processCountBefore, understanding.BusinessProcesses.Processes.Count);
    }

    [Fact]
    public async Task RepeatedGeneration_ProducesIdenticalSerializedOutput()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());

        var result1 = GenerateSequence(understanding);
        var result2 = GenerateSequence(understanding);

        Assert.Equal(DocumentSerializer.ToJson(result1.Document), DocumentSerializer.ToJson(result2.Document));
    }

    [Fact]
    public async Task TextAndJsonFormats_BothRenderTheGoldenSequence()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateSequence(understanding);

        var text = DocumentFormatter.Format(result.Document);
        var json = DocumentSerializer.ToJson(result.Document);

        Assert.Contains("sequenceDiagram", text);
        Assert.Contains("\"SequenceDiagram\"", json);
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
