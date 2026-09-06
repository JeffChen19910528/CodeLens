using System.Diagnostics;
using Xunit;

namespace Pia.Cli.Tests;

/// <summary>
/// Phase 9-2: automated, fully offline coverage for <c>scripts/release.sh</c> — the cross-platform
/// release builder that produces self-contained win-x64/linux-x64 artifacts via `dotnet publish`.
/// None of these tests perform an actual Windows/Linux publish (that takes minutes and produces
/// ~100MB per artifact); they exercise the script's fast paths (<c>--check</c>, argument validation,
/// missing-tool detection — all of which fail or succeed before any publish step runs) and verify
/// the script's *configuration* statically (RIDs, self-contained flag, no single-file publish,
/// output path, naming convention, offline smoke-test provider). A full, real publish of both
/// artifacts plus win-x64 smoke checks (this repo's host OS) was run manually for this phase — see
/// the completion report — but is intentionally not part of `dotnet test` per the phase's own
/// "ordinary dotnet test must not depend on actual publishing" rule.
/// </summary>
public class ReleaseScriptTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string ScriptPath = Path.Combine(RepoRoot, "scripts", "release.sh");
    private static readonly string ScriptContent = File.ReadAllText(ScriptPath);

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

    private static string ReadVersionFromDirectoryBuildProps()
    {
        var props = File.ReadAllText(Path.Combine(RepoRoot, "Directory.Build.props"));
        // Strip XML comments first — this file's own explanatory comment mentions the literal text
        // "<Version>" in prose, which would otherwise be mistaken for the real element.
        var withoutComments = System.Text.RegularExpressions.Regex.Replace(props, "<!--.*?-->", string.Empty, System.Text.RegularExpressions.RegexOptions.Singleline);
        var match = System.Text.RegularExpressions.Regex.Match(withoutComments, "<Version>([^<]+)</Version>");
        Assert.True(match.Success, "Could not find a <Version> element in Directory.Build.props.");
        return match.Groups[1].Value;
    }

    private static bool TryFindBash(out string bashPath)
    {
        // On Windows, plain "bash" can resolve to WSL's launcher (C:\Windows\System32\bash.exe),
        // which cannot see a Windows-style path the way Git Bash's real bash.exe can — so prefer a
        // real POSIX bash explicitly (Git for Windows' own bash) before falling back to PATH
        // resolution, which is what a Linux/macOS CI runner (with exactly one real bash) will hit.
        var candidates = new[]
        {
            @"C:\Program Files\Git\usr\bin\bash.exe",
            @"C:\Program Files\Git\bin\bash.exe",
            "bash",
        };

        foreach (var candidate in candidates)
        {
            try
            {
                var psi = new ProcessStartInfo(candidate, "--version") { RedirectStandardOutput = true, UseShellExecute = false };
                using var probe = Process.Start(psi);
                probe!.WaitForExit(5000);
                if (probe.ExitCode == 0)
                {
                    bashPath = candidate;
                    return true;
                }
            }
            catch
            {
                // fall through to the next candidate
            }
        }

        bashPath = string.Empty;
        return false;
    }

    private static (int ExitCode, string StdOut, string StdErr) RunScript(string bash, string[] args, string? pathOverride = null)
    {
        var psi = new ProcessStartInfo(bash)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = RepoRoot,
        };
        // MSYS/Git-Bash's own argv parsing treats a raw backslash as an escape character, so a
        // Windows-style path passed as an argument (as opposed to typed at a bash prompt, where
        // Git Bash's wrapper does this translation for you) gets mangled — normalize to forward
        // slashes first, which both Windows and bash accept identically.
        psi.ArgumentList.Add(ScriptPath.Replace('\\', '/'));
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        if (pathOverride is not null)
        {
            psi.Environment["PATH"] = pathOverride;
        }

        using var process = Process.Start(psi)!;
        var stdOut = process.StandardOutput.ReadToEnd();
        var stdErr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        return (process.ExitCode, stdOut, stdErr);
    }

    // ---- 1. Version consistency ----

    [Fact]
    public void ReleaseScript_CheckMode_ReportsTheVersionFromDirectoryBuildProps()
    {
        if (!TryFindBash(out var bash))
        {
            return; // bash unavailable in this environment — release validation is documented as a manual step there.
        }

        var expectedVersion = ReadVersionFromDirectoryBuildProps();
        var (exitCode, stdOut, stdErr) = RunScript(bash, ["--check"]);

        Assert.Equal(0, exitCode);
        Assert.Contains(expectedVersion, stdOut + stdErr);
    }

    [Fact]
    public void DirectoryBuildProps_IsTheOnlyVersionSource_ReleaseScriptNeverHardcodesOne()
    {
        var version = ReadVersionFromDirectoryBuildProps();

        // The script must read <Version> out of Directory.Build.props via `sed`, never embed a
        // literal version string of its own (which would become a second, competing version source).
        Assert.Contains("Directory.Build.props", ScriptContent);
        Assert.DoesNotContain($"VERSION=\"{version}\"", ScriptContent);
        Assert.DoesNotContain($"VERSION={version}", ScriptContent);
    }

    // ---- 2. Release configuration ----

    [Fact]
    public void ReleaseScript_TargetsTheRequiredRuntimeIdentifiers()
    {
        Assert.Contains("win-x64", ScriptContent);
        Assert.Contains("linux-x64", ScriptContent);
        Assert.Contains("osx-x64", ScriptContent);
        Assert.Contains("osx-arm64", ScriptContent);
    }

    [Fact]
    public void ReleaseScript_HostRidDetection_DistinguishesMacArchitectures()
    {
        // osx-x64 (Intel) and osx-arm64 (Apple Silicon) binaries are mutually incompatible — the
        // script must key smoke-test eligibility off CPU architecture, not just "Darwin".
        Assert.Contains("Darwin", ScriptContent);
        Assert.Contains("arm64", ScriptContent);
    }

    [Fact]
    public void ReleaseScript_PublishesSelfContained_NeverSingleFile()
    {
        Assert.Contains("--self-contained true", ScriptContent);
        Assert.DoesNotContain("PublishSingleFile=true", ScriptContent);
        // The explicit `=false` is fine (and present) — only `=true` is forbidden.
        Assert.Contains("PublishSingleFile=false", ScriptContent);
    }

    [Fact]
    public void ReleaseScript_UsesReleaseConfiguration()
    {
        Assert.Contains("CONFIGURATION=Release", ScriptContent);
    }

    // ---- 3. Artifact naming ----

    [Fact]
    public void ReleaseScript_NamesArtifactsWithVersionAndRuntimeIdentifier()
    {
        Assert.Contains("pia-$VERSION-$rid", ScriptContent);
    }

    // ---- 4. Release output path ----

    [Fact]
    public void ReleaseScript_UsesAnIsolatedOutputDirectory_NeverBinOrObj()
    {
        Assert.Contains("OUT_ROOT=\"$ROOT/release\"", ScriptContent);
        Assert.DoesNotContain("OUT_ROOT=\"$ROOT/bin\"", ScriptContent);
        Assert.DoesNotContain("OUT_ROOT=\"$ROOT/obj\"", ScriptContent);
    }

    // ---- 5. Missing runtime/tool detection ----

    [Fact]
    public void ReleaseScript_MissingDotnet_FailsFast_WithAnActionableMessage()
    {
        if (!TryFindBash(out var bash))
        {
            return; // bash unavailable in this environment.
        }

        // Strip any directory containing a `dotnet`/`dotnet.exe` executable from PATH, keeping
        // everything else (so bash/sed/coreutils used by the script itself remain available).
        var originalPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var separator = OperatingSystem.IsWindows() ? ';' : ':';
        var filtered = originalPath.Split(separator)
            .Where(dir => !File.Exists(Path.Combine(dir, "dotnet")) && !File.Exists(Path.Combine(dir, "dotnet.exe")))
            .ToArray();

        if (filtered.Length == originalPath.Split(separator).Length)
        {
            return; // dotnet wasn't found on a discrete PATH entry (e.g. a shim) — nothing to strip.
        }

        var (exitCode, stdOut, stdErr) = RunScript(bash, [], pathOverride: string.Join(separator, filtered));

        Assert.NotEqual(0, exitCode);
        Assert.Contains("dotnet SDK not found", stdOut + stdErr);
    }

    // ---- 6. Release script argument validation ----

    [Fact]
    public void ReleaseScript_UnrecognizedArgument_FailsWithAnActionableMessage()
    {
        if (!TryFindBash(out var bash))
        {
            return;
        }

        var (exitCode, stdOut, stdErr) = RunScript(bash, ["--not-a-real-flag"]);

        Assert.NotEqual(0, exitCode);
        Assert.Contains("unrecognized argument", stdOut + stdErr);
    }

    [Fact]
    public void ReleaseScript_CheckFlag_IsRecognized_AndNeverPublishes()
    {
        if (!TryFindBash(out var bash))
        {
            return;
        }

        var (exitCode, stdOut, stdErr) = RunScript(bash, ["--check"]);

        Assert.Equal(0, exitCode);
        Assert.Contains("No artifacts were published", stdOut + stdErr);
    }

    // ---- 7. Offline smoke-test behavior ----

    [Fact]
    public void ReleaseScript_SmokeChecks_UseOfflineMockProvider_NeverARealCredential()
    {
        Assert.Contains("PIA_AI_PROVIDER=mock", ScriptContent);
        Assert.DoesNotContain("PIA_AI_API_KEY=", ScriptContent);
        Assert.DoesNotContain("PIA_AI_PROVIDER=openai", ScriptContent);
    }

    [Fact]
    public void ReleaseScript_SmokeChecks_CoverVersionHelpAnalyzeAndPackage()
    {
        Assert.Contains("--version", ScriptContent);
        Assert.Contains("--help", ScriptContent);
        Assert.Contains("analyze", ScriptContent);
        Assert.Contains("package", ScriptContent);
    }

    // ---- Artifact integrity: the script itself must guard against dev-file leakage ----

    [Fact]
    public void ReleaseScript_ChecksForDevelopmentOnlyFilesInPublishedOutput()
    {
        Assert.Contains("CLAUDE.md", ScriptContent);
        Assert.Contains("Skill.md", ScriptContent);
    }

    // ---- Single-file publishing must remain explicitly unsupported ----

    [Fact]
    public void Readme_StillDocumentsSingleFilePublishingAsUnsupported()
    {
        var readme = File.ReadAllText(Path.Combine(RepoRoot, "README.md"));
        Assert.Contains("PublishSingleFile=true", readme);
        Assert.Contains("not supported", readme, StringComparison.OrdinalIgnoreCase);
    }
}
