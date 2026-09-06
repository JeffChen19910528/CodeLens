using Pia.AI.Documentation;
using Pia.AI.Documentation.BusinessAnalysis;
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
/// The Phase 7-4C golden fixture: Business Rule Document generation run against the real
/// samples/OrderSystem pipeline via a mock AI provider that only answers richly for the real
/// "Create Order" entry point (mirroring <see cref="OrderSystemUseCaseTests"/>). OrderSystem's one
/// real foreign key (dbo.Orders.CustomerId -> dbo.Customers.CustomerId) paired with its one real
/// write (OrderRepository.Insert -> dbo.Orders) must survive as exactly one Inferred candidate
/// business rule; no fabricated Customer/Manager/Payment/Inventory/ERP/Email/Approval-Policy entity
/// or business statement may ever appear as Confirmed.
/// </summary>
public class OrderSystemBusinessRuleTests
{
    private static readonly string SampleRoot = FindSampleRoot();

    private const string ControllerCreateOrder = "OrderSystem.OrderController.CreateOrder(int, string)";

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

    private static DocumentGenerationResult GenerateRules(SystemUnderstanding.SystemUnderstanding understanding) =>
        DocumentGenerationService.Generate(understanding, new DocumentGenerationRequest(Type: DocumentType.BusinessRule), new BusinessRuleDocumentGenerator());

    [Fact]
    public async Task GoldenRule_ForeignKeyAndWrite_ProduceExactlyOneInferredRule()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var rules = BusinessRuleDocumentGenerator.ProjectBusinessRules(understanding.Structure, understanding.BusinessProcesses);

        var rule = Assert.Single(rules);
        Assert.Equal(ConclusionStatus.Inferred, rule.Conclusion.Status);
        Assert.Single(rule.Conditions);
        Assert.Single(rule.Actions);
    }

    [Fact]
    public async Task GoldenRule_ConditionAndAction_AreRealAndConfirmed()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var rule = BusinessRuleDocumentGenerator.ProjectBusinessRules(understanding.Structure, understanding.BusinessProcesses).Single();

        Assert.Equal(ConclusionStatus.Confirmed, rule.Conditions[0].Conclusion.Status);
        Assert.Contains("dbo.Orders.CustomerId", rule.Conditions[0].Expression);
        Assert.Contains("dbo.Customers.CustomerId", rule.Conditions[0].Expression);

        Assert.Equal(ConclusionStatus.Confirmed, rule.Actions[0].Conclusion.Status);
        // The action's evidence is the real Writes edge, whose source is the embedded SQL statement
        // node (reached from OrderRepository.Insert via a real ExecutesSql edge) — not the calling
        // method id directly; this is the genuine Method -> SqlStatement -> Table chain, never rewritten.
        Assert.Contains("dbo.Orders", rule.Actions[0].Description);
        Assert.Contains("WRITES", rule.Actions[0].Description);
    }

    [Fact]
    public async Task GoldenRule_MapsToTheRealUseCaseAndBusinessProcess()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var rule = BusinessRuleDocumentGenerator.ProjectBusinessRules(understanding.Structure, understanding.BusinessProcesses).Single();

        Assert.Equal($"process:{ControllerCreateOrder}", rule.BusinessProcessId);
        Assert.Equal($"usecase:process:{ControllerCreateOrder}", rule.UseCaseId);
    }

    [Fact]
    public async Task GoldenDocument_BusinessRulesSection_ShowsTheRuleAndItsMermaidDiagram()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateRules(understanding);

        var section = result.Document.Sections.Single(s => s.Id == "business-rules");
        var claim = Assert.Single(section.Claims);
        Assert.Equal(ConclusionStatus.Inferred, claim.Conclusion.Status);
        Assert.Contains($"process:{ControllerCreateOrder}", claim.Conclusion.Statement);

        var artifact = Assert.Single(section.Artifacts);
        Assert.Contains("flowchart TD", artifact.Content);
        Assert.Contains("C --> A", artifact.Content);
    }

    [Theory]
    [InlineData("OrderSystem.PaymentService")]
    [InlineData("OrderSystem.PaymentRepository")]
    [InlineData("dbo.Payments")]
    [InlineData("OrderSystem.InventoryService")]
    [InlineData("OrderSystem.EmailService")]
    [InlineData("OrderSystem.PaymentGateway")]
    [InlineData("ExternalErpSystem")]
    [InlineData("OrderSystem.CustomerActor")]
    [InlineData("OrderSystem.AdministratorActor")]
    public async Task FabricatedEntity_NeverAppearsAsConfirmed_InTheBusinessRuleDocument(string fabricatedId)
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateRules(understanding);

        Assert.DoesNotContain(result.Document.Sections.SelectMany(s => s.Claims),
            c => c.Conclusion.Statement.Contains(fabricatedId) && c.Conclusion.Status == ConclusionStatus.Confirmed);
        Assert.DoesNotContain(result.Document.Sections.SelectMany(s => s.Artifacts).SelectMany(a => a.Content.Split('\n')),
            line => line.Contains(fabricatedId));
    }

    [Theory]
    [InlineData("Orders over $10,000 require approval")]
    [InlineData("Customers must exist before ordering")]
    [InlineData("Only administrators may approve orders")]
    [InlineData("Orders require at least one item")]
    [InlineData("Managers approve high-value orders")]
    public async Task ForbiddenBusinessStatement_NeverAppearsInTheGoldenDocument(string forbiddenStatement)
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateRules(understanding);
        var text = DocumentFormatter.Format(result.Document);

        Assert.DoesNotContain(forbiddenStatement, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task KnowledgeGraph_SystemUnderstanding_AndBusinessProcessResult_AreNeverMutated_ByRuleGeneration()
    {
        var graph = BuildKnowledgeGraph();
        var nodeCountBefore = graph.Nodes.Count;
        var edgeCountBefore = graph.Edges.Count;

        var understanding = await BuildUnderstandingAsync(graph);
        var processCountBefore = understanding.BusinessProcesses.Processes.Count;

        GenerateRules(understanding);
        GenerateRules(understanding);

        Assert.Equal(nodeCountBefore, graph.Nodes.Count);
        Assert.Equal(edgeCountBefore, graph.Edges.Count);
        Assert.Equal(processCountBefore, understanding.BusinessProcesses.Processes.Count);
    }

    [Fact]
    public async Task RepeatedGeneration_ProducesIdenticalSerializedOutput()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());

        var result1 = GenerateRules(understanding);
        var result2 = GenerateRules(understanding);

        Assert.Equal(DocumentSerializer.ToJson(result1.Document), DocumentSerializer.ToJson(result2.Document));
    }

    [Fact]
    public async Task TextAndJsonFormats_BothRenderTheGoldenRule()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateRules(understanding);

        var text = DocumentFormatter.Format(result.Document);
        var json = DocumentSerializer.ToJson(result.Document);

        Assert.Contains("Business Rule", text);
        Assert.Contains("flowchart TD", text);
        Assert.Contains("\"BusinessRule\"", json);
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
