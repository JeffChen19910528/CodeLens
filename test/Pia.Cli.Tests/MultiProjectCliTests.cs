using System.Diagnostics;
using Xunit;

namespace Pia.Cli.Tests;

/// <summary>
/// Phase 8-3: end-to-end CLI verification against a realistic three-project solution
/// (Web -&gt; Application -&gt; Infrastructure), built fresh in a temp directory per test run. Invokes
/// the real, already-built <c>Pia.Cli.dll</c> as a subprocess — the same way
/// <see cref="CliSmokeTests"/> does — so this proves the actual shipped tool, not just the library
/// call, discovers and preserves cross-project structure.
/// </summary>
public class MultiProjectCliTests : IDisposable
{
    private static readonly string CliDllPath = FindCliDll();
    private static readonly string RepoRoot = FindRepoRoot();
    private readonly string _solutionRoot;

    public MultiProjectCliTests()
    {
        _solutionRoot = Path.Combine(Path.GetTempPath(), "pia-multiproject-cli-" + Guid.NewGuid());
        BuildFixture(_solutionRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_solutionRoot))
        {
            Directory.Delete(_solutionRoot, recursive: true);
        }
    }

    private static void BuildFixture(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, "Web"));
        Directory.CreateDirectory(Path.Combine(root, "Application"));
        Directory.CreateDirectory(Path.Combine(root, "Infrastructure"));

        File.WriteAllText(Path.Combine(root, "TestSolution.slnx"), """
            <Solution>
              <Project Path="Web/Web.csproj" />
              <Project Path="Application/Application.csproj" />
              <Project Path="Infrastructure/Infrastructure.csproj" />
            </Solution>
            """);

        File.WriteAllText(Path.Combine(root, "Web", "Web.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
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
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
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
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(root, "Infrastructure", "OrderRepository.cs"), """
            namespace TestSolution.Infrastructure;

            public class OrderRepository
            {
                public void Insert(int customerId) { }
            }
            """);
    }

    private static (int ExitCode, string StdOut, string StdErr) Run(params string[] args)
    {
        var psi = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = RepoRoot,
        };
        psi.ArgumentList.Add(CliDllPath);
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        using var process = Process.Start(psi)!;
        var stdOut = process.StandardOutput.ReadToEnd();
        var stdErr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        return (process.ExitCode, stdOut, stdErr);
    }

    [Fact]
    public void Analyze_DiscoversAllThreeProjects_AndTheirReferenceChain()
    {
        var (exitCode, stdOut, _) = Run("analyze", _solutionRoot);

        Assert.Equal(0, exitCode);
        Assert.Contains("Projects discovered: 3", stdOut);
        Assert.Contains("solution: TestSolution", stdOut);
        Assert.Contains("Web/Web.csproj -> Application/Application.csproj", stdOut);
        Assert.Contains("Application/Application.csproj -> Infrastructure/Infrastructure.csproj", stdOut);
        Assert.Contains("Module           3", stdOut);
    }

    [Fact]
    public void Analyze_PointedDirectlyAtTheSlnxFile_ProducesTheSameDiscovery()
    {
        var (exitCode, stdOut, _) = Run("analyze", Path.Combine(_solutionRoot, "TestSolution.slnx"));

        Assert.Equal(0, exitCode);
        Assert.Contains("Projects discovered: 3", stdOut);
    }

    [Fact]
    public void Analyze_ResolvesTheCrossProjectMethodCalls()
    {
        var (exitCode, stdOut, _) = Run("analyze", _solutionRoot);

        Assert.Equal(0, exitCode);
        Assert.Contains("Invocations:       2 (resolved: 2)", stdOut);
    }

    [Fact]
    public void SoftwareArchitecture_ListsEachProjectAndItsReference()
    {
        var (exitCode, stdOut, _) = Run("sa", _solutionRoot);

        Assert.Equal(0, exitCode);
        Assert.Contains("Project Structure", stdOut);
        Assert.Contains("Module 'Web' exists", stdOut);
        Assert.Contains("Module 'Application' exists", stdOut);
        Assert.Contains("Module 'Infrastructure' exists", stdOut);
        Assert.Contains("DependsOn module:Application/Application.csproj", stdOut);
    }

    [Fact]
    public void Package_SucceedsEndToEnd_AndIsDeterministic()
    {
        var output1 = Path.Combine(Path.GetTempPath(), "pia-multiproject-pkg-1-" + Guid.NewGuid());
        var output2 = Path.Combine(Path.GetTempPath(), "pia-multiproject-pkg-2-" + Guid.NewGuid());
        try
        {
            var (exit1, _, stdErr1) = Run("package", _solutionRoot, "--format", "json", "--output", output1);
            var (exit2, _, stdErr2) = Run("package", _solutionRoot, "--format", "json", "--output", output2);

            Assert.Equal(0, exit1);
            Assert.Equal(0, exit2);
            Assert.Empty(stdErr1);
            Assert.Empty(stdErr2);

            var json1 = File.ReadAllText(Path.Combine(output1, "analysis", "documentation-package.json"));
            var json2 = File.ReadAllText(Path.Combine(output2, "analysis", "documentation-package.json"));
            Assert.Equal(json1, json2);
            Assert.Contains("module:Web/Web.csproj", json1);
        }
        finally
        {
            if (Directory.Exists(output1)) Directory.Delete(output1, recursive: true);
            if (Directory.Exists(output2)) Directory.Delete(output2, recursive: true);
        }
    }

    [Fact]
    public void MalformedProjectFile_IsSkippedWithAWarning_RestOfSolutionStillAnalyzed()
    {
        File.WriteAllText(Path.Combine(_solutionRoot, "Application", "Application.csproj"), "<Project><Unclosed>");

        var (exitCode, stdOut, _) = Run("analyze", _solutionRoot);

        Assert.Equal(0, exitCode);
        Assert.Contains("Warning: Malformed project file 'Application/Application.csproj'", stdOut);
        Assert.Contains("Projects discovered: 3", stdOut);
    }

    [Fact]
    public void MissingReferencedProject_ProducesAWarning_NeverCrashes()
    {
        File.WriteAllText(Path.Combine(_solutionRoot, "Web", "Web.csproj"), """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup><ProjectReference Include="..\Ghost\Ghost.csproj" /></ItemGroup>
            </Project>
            """);

        var (exitCode, stdOut, _) = Run("analyze", _solutionRoot);

        Assert.Equal(0, exitCode);
        Assert.Contains("Ghost/Ghost.csproj", stdOut);
        Assert.Contains("not found among the analyzed projects", stdOut);
    }

    private static string FindCliDll()
    {
        var root = FindRepoRoot();
        foreach (var configuration in new[] { "Debug", "Release" })
        {
            var path = Path.Combine(root, "src", "Pia.Cli", "bin", configuration, "net10.0", "Pia.Cli.dll");
            if (File.Exists(path))
            {
                return path;
            }
        }

        throw new FileNotFoundException("Pia.Cli.dll not found under src/Pia.Cli/bin/{Debug,Release}/net10.0. Build the solution (dotnet build) before running Pia.Cli.Tests.");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Pia.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the repository root (Pia.slnx) relative to the test run directory.");
    }
}
