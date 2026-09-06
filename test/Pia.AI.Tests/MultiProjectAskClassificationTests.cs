using Pia.AI.Ask;
using Pia.AI.Explanation;
using Pia.AI.Providers;
using Pia.AI.Reasoning;
using Pia.Analyzers.CSharp;
using Pia.Analysis.Knowledge;
using Pia.Core.Configuration;
using Pia.Core.Models;
using Pia.Scanner;
using Xunit;
using SqlAnalyzer = Pia.Analyzers.Sql.SqlAnalyzer;

namespace Pia.AI.Tests;

/// <summary>
/// Phase 8-5 golden fixture: the real three-project solution (Web -&gt; Application -&gt;
/// Infrastructure, the same fixture used by <c>Pia.Cli.Tests.MultiProjectCliTests</c> and
/// <c>MultiProjectArchitecturalInterpretationTests</c>) run through <see cref="SoftwareAskService"/>
/// end to end, proving a targetless architecture/dependency-direction question reaches the
/// whole-system path (never <see cref="TargetResolutionKind.NotFound"/>) while a targeted
/// dependency question against a real class still resolves that class and follows the existing
/// DependencyAnalysis path.
/// </summary>
public class MultiProjectAskClassificationTests : IDisposable
{
    private readonly string _root;

    public MultiProjectAskClassificationTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "pia-ask-classification-" + Guid.NewGuid());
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

    private const string WebModuleId = "module:Web/Web.csproj";
    private const string ApplicationModuleId = "module:Application/Application.csproj";
    private const string InfrastructureModuleId = "module:Infrastructure/Infrastructure.csproj";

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

    private static MockAIProvider ArchitectureAnswerProvider() => new(request =>
    {
        var systemText = request.Messages[0].Content;
        if (systemText.Contains("helping identify", StringComparison.Ordinal))
        {
            // Should never be reached for a correctly-classified SystemOverview question — the
            // entity-discovery detour is only for GeneralUnderstanding/DependencyAnalysis with zero
            // deterministic candidates.
            return """{ "entities": [] }""";
        }

        return $$"""
            { "answer": "Web depends on Application, which depends on Infrastructure; this is consistent with a layered architecture.",
              "conclusions": [
                { "statement": "Web depends on Application.", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "edgeSourceId": "{{WebModuleId}}", "edgeTargetId": "{{ApplicationModuleId}}", "edgeKind": "DependsOn" } ] },
                { "statement": "Application depends on Infrastructure.", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "edgeSourceId": "{{ApplicationModuleId}}", "edgeTargetId": "{{InfrastructureModuleId}}", "edgeKind": "DependsOn" } ] },
                { "statement": "This dependency chain is consistent with a layered architecture.", "status": "Inferred", "confidence": "Medium",
                  "evidence": [ { "edgeSourceId": "{{WebModuleId}}", "edgeTargetId": "{{ApplicationModuleId}}", "edgeKind": "DependsOn" } ] }
              ] }
            """;
    });

    [Theory]
    [InlineData("What is the dependency direction?")]
    [InlineData("How are the projects related?")]
    [InlineData("What are the architectural layers?")]
    [InlineData("Is this a layered architecture?")]
    public async Task ArchitectureQuestion_NeverReturnsNotFound_ReachesTheWholeSystemPath(string question)
    {
        var graph = BuildKnowledgeGraph();
        var result = await new SoftwareAskService(ArchitectureAnswerProvider()).AskAsync(graph, question);

        Assert.Equal(Pia.AI.Question.QuestionIntent.SystemOverview, result.Intent);
        Assert.Equal(TargetResolutionKind.Resolved, result.ResolutionStatus);
        Assert.NotEqual(TargetResolutionKind.NotFound, result.ResolutionStatus);
    }

    [Fact]
    public async Task ArchitectureQuestion_DistinguishesConfirmedDependencyFacts_FromInferredPattern()
    {
        var graph = BuildKnowledgeGraph();
        var result = await new SoftwareAskService(ArchitectureAnswerProvider()).AskAsync(graph, "What is the dependency direction?");

        Assert.Equal(2, result.Confirmed.Count);
        Assert.Single(result.Inferred);
        Assert.Contains(result.Confirmed, c => c.Statement.Contains("Web depends on Application"));
        Assert.Contains(result.Inferred, c => c.Statement.Contains("layered architecture"));
    }

    [Fact]
    public async Task ArchitectureQuestion_WithNoAIResponse_IsStillHonestlyUnknown_NeverFabricated()
    {
        var graph = BuildKnowledgeGraph();
        var result = await new SoftwareAskService(new MockAIProvider(_ => "{}")).AskAsync(graph, "What is the dependency direction?");

        Assert.Equal(TargetResolutionKind.Resolved, result.ResolutionStatus);
        Assert.Empty(result.Confirmed);
        Assert.Empty(result.Inferred);
    }

    [Fact]
    public async Task TargetedDependencyQuestion_AgainstARealClass_StillResolvesTheTarget()
    {
        var graph = BuildKnowledgeGraph();
        var mock = new MockAIProvider(_ => """
            { "answer": "OrderService depends on OrderRepository.",
              "conclusions": [
                { "statement": "OrderService depends on OrderRepository.", "status": "Confirmed", "confidence": "High",
                  "evidence": [ { "edgeSourceId": "TestSolution.Application.OrderService", "edgeTargetId": "TestSolution.Infrastructure.OrderRepository", "edgeKind": "DependsOn" } ] }
              ] }
            """);

        var result = await new SoftwareAskService(mock).AskAsync(graph, "What does OrderService depend on?");

        Assert.Equal(Pia.AI.Question.QuestionIntent.DependencyAnalysis, result.Intent);
        Assert.Equal(TargetResolutionKind.Resolved, result.ResolutionStatus);
        Assert.Contains(result.Targets, t => t.Id == "TestSolution.Application.OrderService");
    }

    [Fact]
    public async Task SingleProjectScope_ArchitectureQuestion_StillReachesSystemOverview_HonestlyEmpty()
    {
        File.Delete(Path.Combine(_root, "Web", "Web.csproj"));
        File.Delete(Path.Combine(_root, "Application", "Application.csproj"));
        File.Delete(Path.Combine(_root, "Infrastructure", "Infrastructure.csproj"));

        var graph = BuildKnowledgeGraph();
        Assert.DoesNotContain(graph.Nodes, n => n.Kind == KnowledgeNodeKind.Module);

        var result = await new SoftwareAskService(new MockAIProvider(_ => "{}")).AskAsync(graph, "What is the dependency direction?");

        Assert.Equal(TargetResolutionKind.Resolved, result.ResolutionStatus);
        Assert.Empty(result.Confirmed);
    }

    [Fact]
    public async Task RepeatedArchitectureQuestion_ProducesIdenticalClassification()
    {
        var graph = BuildKnowledgeGraph();
        var service = new SoftwareAskService(ArchitectureAnswerProvider());

        var result1 = await service.AskAsync(graph, "What is the dependency direction?");
        var result2 = await service.AskAsync(graph, "What is the dependency direction?");

        Assert.Equal(result1.Intent, result2.Intent);
        Assert.Equal(result1.ResolutionStatus, result2.ResolutionStatus);
        Assert.Equal(result1.Confirmed.Select(c => c.Statement), result2.Confirmed.Select(c => c.Statement));
    }
}
