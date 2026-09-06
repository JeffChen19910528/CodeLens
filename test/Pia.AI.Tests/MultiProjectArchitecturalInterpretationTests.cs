using Pia.AI.BusinessProcess;
using Pia.AI.Documentation;
using Pia.AI.Documentation.SoftwareArchitecture;
using Pia.AI.Interpretation;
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
/// Phase 8-4 golden fixture: a real three-project solution (Web -&gt; Application -&gt;
/// Infrastructure, mirroring <c>Pia.Cli.Tests.MultiProjectCliTests</c>' fixture) run through the
/// real pipeline (scan → analyze → SolutionDiscovery → KnowledgeGraph → SystemInterpretationService
/// with a scoped MockAIProvider) end to end, verifying AI architectural interpretation of
/// project/module evidence flows correctly into SystemUnderstanding, the Software Architecture
/// document (in "Architecture Overview", distinct from the deterministic "Project Structure"
/// section), and DocumentationPackage.
/// </summary>
public class MultiProjectArchitecturalInterpretationTests : IDisposable
{
    private readonly string _root;

    public MultiProjectArchitecturalInterpretationTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "pia-arch-interp-" + Guid.NewGuid());
        BuildFixture(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static void BuildFixture(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, "Web"));
        Directory.CreateDirectory(Path.Combine(root, "Application"));
        Directory.CreateDirectory(Path.Combine(root, "Infrastructure"));

        File.WriteAllText(Path.Combine(root, "Web", "Web.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup><ProjectReference Include="..\Application\Application.csproj" /></ItemGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(root, "Web", "OrderController.cs"), """
            namespace TestSolution.Web;
            using TestSolution.Application;

            public class OrderController
            {
                private readonly OrderService _service;
                public OrderController(OrderService service) { _service = service; }
                public void CreateOrder(int customerId) { _service.PlaceOrder(customerId); }
            }
            """);

        File.WriteAllText(Path.Combine(root, "Application", "Application.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup><ProjectReference Include="..\Infrastructure\Infrastructure.csproj" /></ItemGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(root, "Application", "OrderService.cs"), """
            namespace TestSolution.Application;
            using TestSolution.Infrastructure;

            public class OrderService
            {
                private readonly OrderRepository _repository;
                public OrderService(OrderRepository repository) { _repository = repository; }
                public void PlaceOrder(int customerId) { _repository.Insert(customerId); }
            }
            """);

        File.WriteAllText(Path.Combine(root, "Infrastructure", "Infrastructure.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk"></Project>
            """);
        File.WriteAllText(Path.Combine(root, "Infrastructure", "OrderRepository.cs"), """
            namespace TestSolution.Infrastructure;

            public class OrderRepository
            {
                public void Insert(int customerId) { }
            }
            """);
    }

    private KnowledgeGraph BuildKnowledgeGraph()
    {
        var overview = new ProjectScanner().Scan(_root, new ScanOptions());
        var csharpFiles = overview.Files.Where(f => f.Language == "C#").Select(f => f.RelativePath).ToList();
        var csharpResult = new CSharpAnalyzer().Analyze(_root, csharpFiles);
        var sqlResult = new SqlAnalyzer().Analyze(_root, [], csharpFiles);
        var graphResult = Analysis.Graph.GraphBuilder.Build(csharpResult, sqlResult);
        var solution = SolutionDiscovery.Discover(overview.Files, relativePath => File.ReadAllText(Path.Combine(_root, relativePath)));

        return KnowledgeGraphBuilder.Build(overview, csharpResult, sqlResult, graphResult, solution);
    }

    private const string WebModuleId = "module:Web/Web.csproj";
    private const string ApplicationModuleId = "module:Application/Application.csproj";
    private const string InfrastructureModuleId = "module:Infrastructure/Infrastructure.csproj";

    private static MockAIProvider ArchitecturalObservationProvider() => new(request =>
    {
        var systemText = request.Messages[0].Content;
        if (systemText.Contains("architecturalObservations", StringComparison.Ordinal))
        {
            return $$"""
                { "architecturalObservations": [
                    { "statement": "The Web project depends on the Application project.", "status": "Confirmed", "confidence": "High",
                      "evidence": [ { "edgeSourceId": "{{WebModuleId}}", "edgeTargetId": "{{ApplicationModuleId}}", "edgeKind": "DependsOn" } ] },
                    { "statement": "The Application project depends on the Infrastructure project.", "status": "Confirmed", "confidence": "High",
                      "evidence": [ { "edgeSourceId": "{{ApplicationModuleId}}", "edgeTargetId": "{{InfrastructureModuleId}}", "edgeKind": "DependsOn" } ] },
                    { "statement": "The Web -> Application -> Infrastructure dependency chain is consistent with a layered architecture.", "status": "Inferred", "confidence": "Medium",
                      "evidence": [
                        { "edgeSourceId": "{{WebModuleId}}", "edgeTargetId": "{{ApplicationModuleId}}", "edgeKind": "DependsOn" },
                        { "edgeSourceId": "{{ApplicationModuleId}}", "edgeTargetId": "{{InfrastructureModuleId}}", "edgeKind": "DependsOn" }
                      ] }
                  ], "functionalAreas": [], "businessConcepts": [] }
                """;
        }

        return "{}";
    });

    [Fact]
    public void Pipeline_DiscoversThreeModules_AndTheirDependsOnChain()
    {
        var graph = BuildKnowledgeGraph();

        var modules = graph.Nodes.Where(n => n.Kind == KnowledgeNodeKind.Module).ToList();
        Assert.Equal(3, modules.Count);

        var dependsOnEdges = graph.Edges.Where(e => e.Kind == KnowledgeEdgeKind.DependsOn
            && (e.SourceId == WebModuleId || e.SourceId == ApplicationModuleId)).ToList();
        Assert.Contains(dependsOnEdges, e => e.SourceId == WebModuleId && e.TargetId == ApplicationModuleId);
        Assert.Contains(dependsOnEdges, e => e.SourceId == ApplicationModuleId && e.TargetId == InfrastructureModuleId);
    }

    [Fact]
    public void Pipeline_ResolvesTheCrossProjectCallChain()
    {
        var graph = BuildKnowledgeGraph();
        var callEdges = graph.Edges.Where(e => e.Kind == KnowledgeEdgeKind.Calls).ToList();

        Assert.Equal(2, callEdges.Count);
        Assert.All(callEdges, e => Assert.NotNull(e.TargetId));
    }

    [Fact]
    public async Task ArchitecturalInterpretation_ProducesConfirmedDependencyObservations_AndOneInferredPatternObservation()
    {
        var graph = BuildKnowledgeGraph();
        var service = new SystemInterpretationService(ArchitecturalObservationProvider());

        var interpretation = await service.InterpretAsync(graph, "TestSolution");

        Assert.Equal(3, interpretation.ArchitecturalObservations.Count);
        var confirmedCount = interpretation.ArchitecturalObservations.Count(o => o.Conclusion.Status == ConclusionStatus.Confirmed);
        var inferredCount = interpretation.ArchitecturalObservations.Count(o => o.Conclusion.Status == ConclusionStatus.Inferred);
        Assert.Equal(2, confirmedCount);
        Assert.Equal(1, inferredCount);
        Assert.Equal(ValidationStatus.Validated, interpretation.ValidationStatus);
    }

    [Fact]
    public async Task SoftwareArchitectureDocument_SeparatesDeterministicProjectStructure_FromAIArchitecturalInterpretation()
    {
        var graph = BuildKnowledgeGraph();
        var interpretation = await new SystemInterpretationService(ArchitecturalObservationProvider()).InterpretAsync(graph, "TestSolution");

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            new ProjectOverview(_root, ["C#"], 3, 0, 3, []),
            StructuralDiscovery.Build(graph),
            interpretation,
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

        var document = new SoftwareArchitectureDocumentGenerator().Generate(understanding, new DocumentGenerationRequest(Type: DocumentType.SoftwareArchitecture));

        var projectStructure = document.Sections.Single(s => s.Id == "project-structure");
        var architectureOverview = document.Sections.Single(s => s.Id == "architecture-overview");

        // Deterministic facts (Phase 8-3) live in Project Structure...
        Assert.Contains(projectStructure.Claims, c => c.Conclusion.Statement.Contains("Web") && c.Conclusion.Status == ConclusionStatus.Confirmed);
        Assert.DoesNotContain(projectStructure.Claims, c => c.Conclusion.Statement.Contains("layered architecture"));

        // ...while the AI's architectural interpretation lives in Architecture Overview, never duplicated.
        Assert.Contains(architectureOverview.Claims, c => c.Conclusion.Statement.Contains("layered architecture") && c.Conclusion.Status == ConclusionStatus.Inferred);
        Assert.Contains(architectureOverview.Claims, c => c.Conclusion.Statement.Contains("Web project depends on the Application project") && c.Conclusion.Status == ConclusionStatus.Confirmed);
    }

    [Fact]
    public async Task DocumentationPackage_RemainsValid_WithArchitecturalInterpretationIncluded()
    {
        var graph = BuildKnowledgeGraph();
        var interpretation = await new SystemInterpretationService(ArchitecturalObservationProvider()).InterpretAsync(graph, "TestSolution");

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            new ProjectOverview(_root, ["C#"], 3, 0, 3, []),
            StructuralDiscovery.Build(graph),
            interpretation,
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

        var package = DocumentationPackageBuilder.Build(understanding);

        Assert.Equal(9, package.Documents.Count);
        var sa = package.Documents.Single(d => d.DocumentType == DocumentType.SoftwareArchitecture);
        Assert.Contains(sa.Sections.Single(s => s.Id == "architecture-overview").Claims, c => c.Conclusion.Statement.Contains("layered architecture"));

        // Byte-identical to the standalone generator's own output — packaging never re-derives anything.
        var solo = DocumentGenerationService.Generate(understanding, new DocumentGenerationRequest(Type: DocumentType.SoftwareArchitecture), new SoftwareArchitectureDocumentGenerator());
        Assert.Equal(DocumentSerializer.ToJson(solo.Document), DocumentSerializer.ToJson(sa));
    }

    [Fact]
    public async Task SingleProjectScope_NoModules_ProducesNoFabricatedProjectStructure()
    {
        // Delete the .csproj files to simulate a flat, non-multi-project scan of the same source.
        File.Delete(Path.Combine(_root, "Web", "Web.csproj"));
        File.Delete(Path.Combine(_root, "Application", "Application.csproj"));
        File.Delete(Path.Combine(_root, "Infrastructure", "Infrastructure.csproj"));

        var graph = BuildKnowledgeGraph();
        Assert.DoesNotContain(graph.Nodes, n => n.Kind == KnowledgeNodeKind.Module);

        var interpretation = await new SystemInterpretationService(new MockAIProvider(_ => "{}")).InterpretAsync(graph, "TestSolution");
        Assert.Empty(interpretation.ArchitecturalObservations);

        var understanding = SystemUnderstanding.SystemUnderstanding.Unify(
            new ProjectOverview(_root, ["C#"], 3, 0, 3, []),
            StructuralDiscovery.Build(graph),
            interpretation,
            new BusinessProcessResult(null, [], [], ValidationStatus.Validated, false, null));

        var document = new SoftwareArchitectureDocumentGenerator().Generate(understanding, new DocumentGenerationRequest(Type: DocumentType.SoftwareArchitecture));
        var projectStructure = document.Sections.Single(s => s.Id == "project-structure");
        Assert.Empty(projectStructure.Claims);
        Assert.Contains("Single analyzed project", projectStructure.Summary);
    }

    [Fact]
    public async Task RepeatedInterpretation_OfTheSameFixture_IsByteIdentical()
    {
        var graph = BuildKnowledgeGraph();
        var result1 = await new SystemInterpretationService(ArchitecturalObservationProvider()).InterpretAsync(graph, "TestSolution");
        var result2 = await new SystemInterpretationService(ArchitecturalObservationProvider()).InterpretAsync(graph, "TestSolution");

        Assert.Equal(SystemInterpretationSerializer.ToJson(result1), SystemInterpretationSerializer.ToJson(result2));
    }
}
