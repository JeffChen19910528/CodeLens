using Pia.Core.Models;
using Xunit;

namespace Pia.Scanner.Tests;

/// <summary>
/// Phase 8-3: <see cref="SolutionDiscovery"/> is a pure function over already-scanned files and
/// their content — no disk I/O of its own, no filesystem-order dependence, no inference from
/// folder names/namespaces. These tests supply content via an in-memory dictionary.
/// </summary>
public class SolutionDiscoveryTests
{
    private static ScannedFile Csproj(string path) => new(path, FileCategory.BuildScript, null, 0);
    private static ScannedFile Sln(string path) => new(path, FileCategory.BuildScript, null, 0);

    private static Func<string, string> ContentOf(Dictionary<string, string> map) =>
        path => map.TryGetValue(path, out var content) ? content : throw new IOException($"not found: {path}");

    private const string BareCsproj = """
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
          </PropertyGroup>
        </Project>
        """;

    private static string CsprojWithReference(string includePath) => $$"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net10.0</TargetFramework>
          </PropertyGroup>
          <ItemGroup>
            <ProjectReference Include="{{includePath}}" />
          </ItemGroup>
        </Project>
        """;

    // ---- No .csproj at all: today's flat-scan behavior preserved ----

    [Fact]
    public void NoProjectFiles_ProducesEmptyMetadata()
    {
        var result = SolutionDiscovery.Discover([], ContentOf([]));

        Assert.Empty(result.Projects);
        Assert.Null(result.Id);
        Assert.Null(result.Name);
        Assert.Empty(result.Warnings);
    }

    // ---- Single project, no solution file ----

    [Fact]
    public void SingleCsproj_NoSolutionFile_ProducesOneProject_NoSolutionIdentity()
    {
        var files = new[] { Csproj("Web/Web.csproj") };
        var content = new Dictionary<string, string> { ["Web/Web.csproj"] = BareCsproj };

        var result = SolutionDiscovery.Discover(files, ContentOf(content));

        var project = Assert.Single(result.Projects);
        Assert.Equal("Web/Web.csproj", project.Id);
        Assert.Equal("Web", project.Name);
        Assert.Empty(project.ProjectReferenceIds);
        Assert.Null(result.Id);
    }

    // ---- Two-project solution with a reference ----

    [Fact]
    public void TwoProjects_WithAProjectReference_ResolvesTheReferenceId()
    {
        var files = new[] { Csproj("src/Web/Web.csproj"), Csproj("src/Application/Application.csproj") };
        var content = new Dictionary<string, string>
        {
            ["src/Web/Web.csproj"] = CsprojWithReference(@"..\Application\Application.csproj"),
            ["src/Application/Application.csproj"] = BareCsproj,
        };

        var result = SolutionDiscovery.Discover(files, ContentOf(content));

        Assert.Equal(2, result.Projects.Count);
        var web = result.Projects.Single(p => p.Id == "src/Web/Web.csproj");
        var reference = Assert.Single(web.ProjectReferenceIds);
        Assert.Equal("src/Application/Application.csproj", reference);
        Assert.Empty(result.Warnings);
    }

    // ---- Three-project chain (Web -> Application -> Infrastructure) ----

    [Fact]
    public void ThreeProjectChain_EachReferencesTheNext()
    {
        var files = new[]
        {
            Csproj("Web/Web.csproj"), Csproj("Application/Application.csproj"), Csproj("Infrastructure/Infrastructure.csproj"),
        };
        var content = new Dictionary<string, string>
        {
            ["Web/Web.csproj"] = CsprojWithReference(@"..\Application\Application.csproj"),
            ["Application/Application.csproj"] = CsprojWithReference(@"..\Infrastructure\Infrastructure.csproj"),
            ["Infrastructure/Infrastructure.csproj"] = BareCsproj,
        };

        var result = SolutionDiscovery.Discover(files, ContentOf(content));

        Assert.Equal(3, result.Projects.Count);
        Assert.Contains(result.Projects.Single(p => p.Id == "Web/Web.csproj").ProjectReferenceIds, r => r == "Application/Application.csproj");
        Assert.Contains(result.Projects.Single(p => p.Id == "Application/Application.csproj").ProjectReferenceIds, r => r == "Infrastructure/Infrastructure.csproj");
        Assert.Empty(result.Projects.Single(p => p.Id == "Infrastructure/Infrastructure.csproj").ProjectReferenceIds);
        Assert.Empty(result.Warnings);
    }

    // ---- Multiple references from one project ----

    [Fact]
    public void MultipleReferences_FromOneProject_AreAllCaptured()
    {
        var files = new[] { Csproj("Web/Web.csproj"), Csproj("A/A.csproj"), Csproj("B/B.csproj") };
        var content = new Dictionary<string, string>
        {
            ["Web/Web.csproj"] = """
                <Project Sdk="Microsoft.NET.Sdk">
                  <ItemGroup>
                    <ProjectReference Include="..\A\A.csproj" />
                    <ProjectReference Include="..\B\B.csproj" />
                  </ItemGroup>
                </Project>
                """,
            ["A/A.csproj"] = BareCsproj,
            ["B/B.csproj"] = BareCsproj,
        };

        var result = SolutionDiscovery.Discover(files, ContentOf(content));
        var web = result.Projects.Single(p => p.Id == "Web/Web.csproj");
        Assert.Equal(2, web.ProjectReferenceIds.Count);
        Assert.Contains("A/A.csproj", web.ProjectReferenceIds);
        Assert.Contains("B/B.csproj", web.ProjectReferenceIds);
    }

    // ---- Circular references ----

    [Fact]
    public void CircularReferences_AreRecordedWithoutInfiniteLoop()
    {
        var files = new[] { Csproj("A/A.csproj"), Csproj("B/B.csproj") };
        var content = new Dictionary<string, string>
        {
            ["A/A.csproj"] = CsprojWithReference(@"..\B\B.csproj"),
            ["B/B.csproj"] = CsprojWithReference(@"..\A\A.csproj"),
        };

        var result = SolutionDiscovery.Discover(files, ContentOf(content));

        Assert.Contains(result.Projects.Single(p => p.Id == "A/A.csproj").ProjectReferenceIds, r => r == "B/B.csproj");
        Assert.Contains(result.Projects.Single(p => p.Id == "B/B.csproj").ProjectReferenceIds, r => r == "A/A.csproj");
        Assert.Empty(result.Warnings);
    }

    // ---- Missing referenced project ----

    [Fact]
    public void ReferenceToAMissingProject_ProducesAWarning_NeverFabricatesTheProject()
    {
        var files = new[] { Csproj("Web/Web.csproj") };
        var content = new Dictionary<string, string>
        {
            ["Web/Web.csproj"] = CsprojWithReference(@"..\Ghost\Ghost.csproj"),
        };

        var result = SolutionDiscovery.Discover(files, ContentOf(content));

        Assert.Single(result.Projects);
        Assert.Contains(result.Warnings, w => w.Contains("Ghost/Ghost.csproj") && w.Contains("not found"));
    }

    // ---- Malformed project file ----

    [Fact]
    public void MalformedCsproj_ProducesAWarning_AndStillListsTheProjectWithNoReferences()
    {
        var files = new[] { Csproj("Web/Web.csproj") };
        var content = new Dictionary<string, string> { ["Web/Web.csproj"] = "<Project><Unclosed>" };

        var result = SolutionDiscovery.Discover(files, ContentOf(content));

        var project = Assert.Single(result.Projects);
        Assert.Equal("Web/Web.csproj", project.Id);
        Assert.Empty(project.ProjectReferenceIds);
        Assert.Contains(result.Warnings, w => w.Contains("Malformed") && w.Contains("Web/Web.csproj"));
    }

    // ---- Unreadable project file (partial analysis) ----

    [Fact]
    public void UnreadableCsproj_IsSkipped_WithAWarning_OtherProjectsStillAnalyzed()
    {
        var files = new[] { Csproj("Web/Web.csproj"), Csproj("Ok/Ok.csproj") };
        var content = new Dictionary<string, string> { ["Ok/Ok.csproj"] = BareCsproj };

        var result = SolutionDiscovery.Discover(files, ContentOf(content));

        Assert.Single(result.Projects);
        Assert.Equal("Ok/Ok.csproj", result.Projects[0].Id);
        Assert.Contains(result.Warnings, w => w.Contains("Web/Web.csproj"));
    }

    // ---- .slnx solution file (this repository's own format) ----

    [Fact]
    public void SlnxFile_ProvidesSolutionIdentity_AndCrossChecksDeclaredProjects()
    {
        var files = new[] { Sln("Sample.slnx"), Csproj("Web/Web.csproj") };
        var content = new Dictionary<string, string>
        {
            ["Sample.slnx"] = """
                <Solution>
                  <Folder Name="/src/">
                    <Project Path="Web/Web.csproj" />
                  </Folder>
                </Solution>
                """,
            ["Web/Web.csproj"] = BareCsproj,
        };

        var result = SolutionDiscovery.Discover(files, ContentOf(content));

        Assert.Equal("Sample.slnx", result.Id);
        Assert.Equal("Sample", result.Name);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void SlnxFile_DeclaringAMissingProject_ProducesAWarning()
    {
        var files = new[] { Sln("Sample.slnx") };
        var content = new Dictionary<string, string>
        {
            ["Sample.slnx"] = """
                <Solution>
                  <Project Path="Missing/Missing.csproj" />
                </Solution>
                """,
        };

        var result = SolutionDiscovery.Discover(files, ContentOf(content));

        Assert.Contains(result.Warnings, w => w.Contains("Missing/Missing.csproj"));
    }

    // ---- Classic .sln format ----

    [Fact]
    public void ClassicSlnFile_ParsesDeclaredProjectPaths()
    {
        var files = new[] { Sln("Sample.sln"), Csproj("Web/Web.csproj") };
        var content = new Dictionary<string, string>
        {
            ["Sample.sln"] = """
                Microsoft Visual Studio Solution File, Format Version 12.00
                Project("{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}") = "Web", "Web\Web.csproj", "{11111111-1111-1111-1111-111111111111}"
                EndProject
                """,
            ["Web/Web.csproj"] = BareCsproj,
        };

        var result = SolutionDiscovery.Discover(files, ContentOf(content));

        Assert.Equal("Sample.sln", result.Id);
        Assert.Empty(result.Warnings);
    }

    // ---- Determinism ----

    [Fact]
    public void RepeatedDiscovery_ProducesIdenticalOrderingAndIds()
    {
        var files = new[] { Csproj("Z/Z.csproj"), Csproj("A/A.csproj"), Csproj("M/M.csproj") };
        var content = new Dictionary<string, string>
        {
            ["Z/Z.csproj"] = BareCsproj,
            ["A/A.csproj"] = BareCsproj,
            ["M/M.csproj"] = BareCsproj,
        };

        var result1 = SolutionDiscovery.Discover(files, ContentOf(content));
        var result2 = SolutionDiscovery.Discover(files, ContentOf(content));

        Assert.Equal(result1.Projects.Select(p => p.Id), result2.Projects.Select(p => p.Id));
        Assert.Equal(["A/A.csproj", "M/M.csproj", "Z/Z.csproj"], result1.Projects.Select(p => p.Id));
    }

    [Fact]
    public void ProjectId_IsNeverARandomGuidOrTimestamp()
    {
        var files = new[] { Csproj("Web/Web.csproj") };
        var content = new Dictionary<string, string> { ["Web/Web.csproj"] = BareCsproj };

        var result = SolutionDiscovery.Discover(files, ContentOf(content));

        Assert.False(Guid.TryParse(result.Projects[0].Id, out _));
        Assert.Equal("Web/Web.csproj", result.Projects[0].Id);
    }
}
