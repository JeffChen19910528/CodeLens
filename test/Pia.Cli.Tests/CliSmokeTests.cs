using System.Diagnostics;
using Xunit;

namespace Pia.Cli.Tests;

/// <summary>
/// Phase 7-6 release-readiness gap: `Pia.Cli` (top-level statements, no public entry point) had zero
/// tests despite being the product's only user-facing surface. These invoke the already-built CLI
/// executable as a real subprocess — exactly how a user runs it — and assert on exit codes and
/// output, never on internal implementation details. Deliberately narrow: this is a smoke/regression
/// suite for CLI-level concerns (help, invalid input, error messages, end-to-end package generation),
/// not a substitute for the exhaustive per-layer unit tests elsewhere in the solution.
/// </summary>
public class CliSmokeTests
{
    private static readonly string CliDllPath = FindCliDll();
    private static readonly string RepoRoot = FindRepoRoot();

    private static (int ExitCode, string StdOut, string StdErr) Run(params string[] args) =>
        Run(env: null, args);

    private static (int ExitCode, string StdOut, string StdErr) Run(
        IReadOnlyDictionary<string, string>? env, params string[] args)
    {
        var psi = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = RepoRoot,
            // The CLI explicitly writes UTF-8 (Program.cs sets Console.OutputEncoding) so this
            // harness must decode with the same encoding, or a non-ASCII (e.g. zh-TW) message
            // read back here would be garbled even though the child process wrote it correctly.
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
        };
        psi.ArgumentList.Add(CliDllPath);
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        if (env is not null)
        {
            foreach (var (key, value) in env)
            {
                psi.Environment[key] = value;
            }
        }

        using var process = Process.Start(psi)!;
        var stdOut = process.StandardOutput.ReadToEnd();
        var stdErr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        return (process.ExitCode, stdOut, stdErr);
    }

    [Fact]
    public void NoArguments_PrintsUsageAndReturnsNonZero()
    {
        var (exitCode, stdOut, _) = Run();

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage:", stdOut);
    }

    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("help")]
    public void HelpFlags_PrintUsageAndReturnZero(string flag)
    {
        var (exitCode, stdOut, _) = Run(flag);

        Assert.Equal(0, exitCode);
        Assert.Contains("pia package", stdOut);
        Assert.Contains("Quick start", stdOut);
    }

    [Theory]
    [InlineData("--version")]
    [InlineData("-v")]
    public void VersionFlags_PrintAConsistentVersion_AndReturnZero(string flag)
    {
        var (exitCode, stdOut, _) = Run(flag);

        Assert.Equal(0, exitCode);
        Assert.Matches(@"^pia \d+\.\d+\.\d+\r?\n$", stdOut);
    }

    [Fact]
    public void DefaultLocale_HelpAndErrors_StayEnglish()
    {
        var (_, stdOut, _) = Run("--help");
        Assert.Contains("Quick start", stdOut);

        var (_, _, stdErr) = Run("frobnicate");
        Assert.Contains("Unknown command", stdErr);
    }

    [Fact]
    public void PiaLangZhTw_LocalizesHelpAndTopLevelErrors_ToTraditionalChinese()
    {
        var env = new Dictionary<string, string> { ["PIA_LANG"] = "zh-TW" };

        var (helpExit, helpOut, _) = Run(env, "--help");
        Assert.Equal(0, helpExit);
        Assert.Contains("快速開始", helpOut);
        Assert.Contains("pia package", helpOut); // command syntax itself stays English

        var (unknownExit, _, unknownErr) = Run(env, "frobnicate");
        Assert.Equal(1, unknownExit);
        Assert.Contains("未知的指令", unknownErr);

        var (versionExit, versionOut, _) = Run(env, "--version");
        Assert.Equal(0, versionExit);
        Assert.Contains("pia", versionOut);
        Assert.Matches(@"\d+\.\d+\.\d+", versionOut);

        var (pathExit, _, pathErr) = Run(env, "analyze", "C:/this/path/does/not/exist/anywhere");
        Assert.Equal(1, pathExit);
        Assert.Contains("找不到", pathErr);
    }

    [Fact]
    public void UnknownCommand_ReturnsNonZero_AndStillPrintsUsage()
    {
        var (exitCode, stdOut, stdErr) = Run("frobnicate");

        Assert.Equal(1, exitCode);
        Assert.Contains("Unknown command", stdErr);
        Assert.Contains("Usage:", stdOut);
    }

    [Fact]
    public void InvalidProjectPath_FailsCleanly_WithNoStackTrace()
    {
        var (exitCode, _, stdErr) = Run("scan", "C:/this/path/does/not/exist/anywhere");

        Assert.Equal(1, exitCode);
        Assert.Contains("not found", stdErr, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Unhandled exception", stdErr);
        Assert.DoesNotContain("at Program.", stdErr);
    }

    [Fact]
    public void InvalidFormat_FailsCleanly_WithActionableMessage()
    {
        var (exitCode, _, stdErr) = Run("package", Path.Combine(RepoRoot, "samples", "OrderSystem"), "--format", "xml");

        Assert.Equal(1, exitCode);
        Assert.Contains("Invalid --format value", stdErr);
        Assert.DoesNotContain("Unhandled exception", stdErr);
    }

    [Fact]
    public void InvalidOutputPath_FailsCleanly_WithNoUnhandledException()
    {
        // Regression test: an unwritable/invalid --output path previously crashed with a raw
        // System.IO.DirectoryNotFoundException stack trace instead of a clean, actionable error.
        var invalidOutput = OperatingSystem.IsWindows()
            ? "Z:/definitely/not/a/real/drive/path"
            : "/proc/definitely-not-writable/nested/path";

        var (exitCode, _, stdErr) = Run("scan", Path.Combine(RepoRoot, "samples", "OrderSystem"), "--output", invalidOutput);

        Assert.Equal(1, exitCode);
        Assert.Contains("Error:", stdErr);
        Assert.DoesNotContain("Unhandled exception", stdErr);
        Assert.DoesNotContain("at Program.", stdErr);
    }

    [Fact]
    public void Package_AgainstOrderSystem_SucceedsAndProducesTheCompleteBundle()
    {
        var outputDir = Path.Combine(Path.GetTempPath(), "pia-cli-smoke-" + Guid.NewGuid());
        try
        {
            var (exitCode, stdOut, stdErr) = Run(
                "package", Path.Combine(RepoRoot, "samples", "OrderSystem"), "--format", "json", "--output", outputDir);

            Assert.Equal(0, exitCode);
            Assert.Empty(stdErr);

            var packagePath = Path.Combine(outputDir, "analysis", "documentation-package.json");
            Assert.True(File.Exists(packagePath));
            Assert.Contains("Wrote", stdOut);

            var json = File.ReadAllText(packagePath);
            Assert.Contains("\"DocumentType\": \"SoftwareArchitecture\"", json);
            Assert.Contains("\"DocumentType\": \"EntityRelationshipDiagram\"", json);
        }
        finally
        {
            if (Directory.Exists(outputDir))
            {
                Directory.Delete(outputDir, recursive: true);
            }
        }
    }

    [Fact]
    public void RepeatedPackageGeneration_AgainstIdenticalSource_IsByteIdentical()
    {
        var output1 = Path.Combine(Path.GetTempPath(), "pia-cli-det-1-" + Guid.NewGuid());
        var output2 = Path.Combine(Path.GetTempPath(), "pia-cli-det-2-" + Guid.NewGuid());
        try
        {
            Run("package", Path.Combine(RepoRoot, "samples", "OrderSystem"), "--format", "json", "--output", output1);
            Run("package", Path.Combine(RepoRoot, "samples", "OrderSystem"), "--format", "json", "--output", output2);

            var json1 = File.ReadAllText(Path.Combine(output1, "analysis", "documentation-package.json"));
            var json2 = File.ReadAllText(Path.Combine(output2, "analysis", "documentation-package.json"));

            Assert.Equal(json1, json2);
        }
        finally
        {
            if (Directory.Exists(output1)) Directory.Delete(output1, recursive: true);
            if (Directory.Exists(output2)) Directory.Delete(output2, recursive: true);
        }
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

        throw new FileNotFoundException(
            "Pia.Cli.dll not found under src/Pia.Cli/bin/{Debug,Release}/net10.0. Build the solution (dotnet build) before running Pia.Cli.Tests.");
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
