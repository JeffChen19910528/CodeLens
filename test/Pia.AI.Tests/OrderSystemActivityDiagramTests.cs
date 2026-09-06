using Pia.AI.Documentation;
using Pia.AI.Documentation.Diagrams;
using Pia.AI.Providers;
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
/// The Phase 7-4D-3C golden fixture: Activity Diagram Document generation run against the real
/// samples/OrderSystem pipeline. Like ERD, this needs no AI provider — Activity Diagram content
/// depends only on <see cref="StructuralSystemModel.ControlFlowNodes"/>/<see cref="StructuralSystemModel.ControlFlowEdges"/>,
/// which exist regardless of BusinessProcessResult. OrderSystem's real source contains no if/switch/
/// loop/try-catch construct (Phase 7-4D-3A) but does contain two plain "return ...;" statements
/// (Phase 7-4D-3B-2B/2C) — the generated document must honestly reflect exactly that: two Return-only
/// diagrams, zero Decisions, zero Branches, zero Merges.
/// </summary>
public class OrderSystemActivityDiagramTests
{
    private static readonly string SampleRoot = FindSampleRoot();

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

    private static async Task<SystemUnderstanding.SystemUnderstanding> BuildUnderstandingAsync(KnowledgeGraph graph) =>
        await new SystemUnderstandingService(new MockAIProvider(_ => "{}")).UnderstandAsync(graph, new ProjectOverview(SampleRoot, ["C#", "SQL"], 3, 0, 3, []));

    private static DocumentGenerationResult GenerateActivity(SystemUnderstanding.SystemUnderstanding understanding) =>
        DocumentGenerationService.Generate(understanding, new DocumentGenerationRequest(Type: DocumentType.ActivityDiagram), new ActivityDiagramDocumentGenerator());

    [Fact]
    public async Task GoldenActivity_ProducesTwoReturnOnlyDiagrams_NoBranchingEvidenceExists()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var diagrams = ActivityDiagramDocumentGenerator.ProjectActivityDiagrams(understanding.Structure);

        Assert.Equal(2, diagrams.Count);
        Assert.All(diagrams, d => Assert.False(d.HasBranching));
        Assert.All(diagrams, d => Assert.All(d.Nodes, n => Assert.Equal(ControlFlowNodeKind.Return, n.Kind)));
    }

    [Fact]
    public async Task GoldenActivity_MethodIdsMatchTheRealAnalyzedMethods()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var diagrams = ActivityDiagramDocumentGenerator.ProjectActivityDiagrams(understanding.Structure);

        Assert.Contains(diagrams, d => d.MethodId == "OrderSystem.OrderRepository.BuildActiveOrdersQuery(int)");
        Assert.Contains(diagrams, d => d.MethodId == "OrderSystem.OrderRepository.BuildDynamicReport(string)");
    }

    [Fact]
    public async Task GoldenActivity_NoDecisionBranchOrMergeAnywhereInTheDocument()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateActivity(understanding);

        Assert.Empty(result.Document.Sections.Single(s => s.Id == "decisions").Claims);
        Assert.Empty(result.Document.Sections.Single(s => s.Id == "branches").Claims);
        Assert.Empty(result.Document.Sections.Single(s => s.Id == "merges").Claims);
        Assert.Equal(2, result.Document.Sections.Single(s => s.Id == "returns").Claims.Count);
    }

    [Fact]
    public async Task GoldenActivity_OverviewHonestlyReportsNoBranching()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateActivity(understanding);

        var overview = result.Document.Sections.Single(s => s.Id == "activity-diagram-overview").Summary!;
        Assert.Contains("Activity diagrams generated: 2", overview);
        Assert.Contains("Decisions: 0", overview);
        Assert.Contains("Methods with control-flow evidence but no branching detected: 2", overview);
    }

    [Fact]
    public async Task GoldenActivity_ClaimsValidateAsConfirmed_ThroughTheFullPipeline()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateActivity(understanding);

        var returnClaims = result.Document.Sections.Single(s => s.Id == "returns").Claims;
        Assert.All(returnClaims, c => Assert.Equal(Reasoning.ConclusionStatus.Confirmed, c.Conclusion.Status));
        Assert.NotEqual(Reasoning.ValidationStatus.Rejected, result.Document.ValidationStatus);
    }

    [Fact]
    public async Task GoldenActivity_MermaidDiagramsAreValidAndEvidenceBacked()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateActivity(understanding);

        var artifacts = result.Document.Sections.Single(s => s.Id == "methods-analyzed").Artifacts;
        Assert.Equal(2, artifacts.Count);
        Assert.All(artifacts, a =>
        {
            Assert.StartsWith("flowchart TD", a.Content);
            Assert.Contains("((Return))", a.Content);
            Assert.NotEmpty(a.Evidence);
        });
    }

    [Fact]
    public async Task KnowledgeGraph_AndSystemUnderstanding_AreNeverMutated_ByActivityGeneration()
    {
        var graph = BuildKnowledgeGraph();
        var cfNodeCountBefore = graph.ControlFlowNodes.Count;

        var understanding = await BuildUnderstandingAsync(graph);
        GenerateActivity(understanding);
        GenerateActivity(understanding);

        Assert.Equal(cfNodeCountBefore, graph.ControlFlowNodes.Count);
    }

    [Fact]
    public async Task RepeatedGeneration_ProducesIdenticalSerializedOutput()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());

        var result1 = GenerateActivity(understanding);
        var result2 = GenerateActivity(understanding);

        Assert.Equal(DocumentSerializer.ToJson(result1.Document), DocumentSerializer.ToJson(result2.Document));
    }

    [Fact]
    public async Task TextAndJsonFormats_BothRenderTheGoldenActivityDiagram()
    {
        var understanding = await BuildUnderstandingAsync(BuildKnowledgeGraph());
        var result = GenerateActivity(understanding);

        var text = DocumentFormatter.Format(result.Document);
        var json = DocumentSerializer.ToJson(result.Document);

        Assert.Contains("flowchart TD", text);
        Assert.Contains("\"ActivityDiagram\"", json);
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
