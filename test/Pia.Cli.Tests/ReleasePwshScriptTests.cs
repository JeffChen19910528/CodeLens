using Xunit;

namespace Pia.Cli.Tests;

/// <summary>
/// Phase 9-2: static, fully offline coverage for <c>scripts/release.ps1</c> — the PowerShell
/// counterpart to <c>scripts/release.sh</c> for a Windows user without Git Bash/WSL. Mirrors
/// <see cref="ReleaseScriptTests"/>'s configuration assertions against the PowerShell script's own
/// text; dynamic execution (--check, argument validation, missing-tool detection) is covered for
/// release.sh already and is not duplicated here since both scripts share the same design and a
/// real run of release.ps1 was performed manually for this phase (see the completion report).
/// </summary>
public class ReleasePwshScriptTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string ScriptPath = Path.Combine(RepoRoot, "scripts", "release.ps1");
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

    [Fact]
    public void ReleasePs1_TargetsTheSameRuntimeIdentifiersAsReleaseSh()
    {
        Assert.Contains("win-x64", ScriptContent);
        Assert.Contains("linux-x64", ScriptContent);
        Assert.Contains("osx-x64", ScriptContent);
        Assert.Contains("osx-arm64", ScriptContent);
    }

    [Fact]
    public void ReleasePs1_PublishesSelfContained_NeverSingleFile()
    {
        Assert.Contains("--self-contained true", ScriptContent);
        Assert.DoesNotContain("PublishSingleFile=true", ScriptContent);
        Assert.Contains("PublishSingleFile=false", ScriptContent);
    }

    [Fact]
    public void ReleasePs1_UsesReleaseConfiguration()
    {
        Assert.Contains("Configuration = 'Release'", ScriptContent);
    }

    [Fact]
    public void ReleasePs1_UsesAnIsolatedOutputDirectory_NeverBinOrObj()
    {
        Assert.Contains("OutRoot = Join-Path $RepoRoot 'release'", ScriptContent);
    }

    [Fact]
    public void ReleasePs1_NamesArtifactsWithVersionAndRuntimeIdentifier()
    {
        Assert.Contains("pia-$Version-$rid", ScriptContent);
    }

    [Fact]
    public void ReleasePs1_ReadsVersionFromDirectoryBuildProps_NeverHardcodesIt()
    {
        Assert.Contains("Directory.Build.props", ScriptContent);
    }

    [Fact]
    public void ReleasePs1_HostRidDetection_DistinguishesMacArchitectures()
    {
        // Uses RuntimeInformation (not $IsWindows/$IsMacOS, which don't exist in Windows PowerShell
        // 5.1) so osx-x64 vs. osx-arm64 (and every other RID) resolves correctly under both Windows
        // PowerShell and cross-platform PowerShell 7+.
        Assert.Contains("RuntimeInformation", ScriptContent);
        Assert.Contains("OSArchitecture", ScriptContent);
        Assert.Contains("Arm64", ScriptContent);
    }

    [Fact]
    public void ReleasePs1_ChecksForDevelopmentOnlyFilesInPublishedOutput()
    {
        Assert.Contains("CLAUDE.md", ScriptContent);
        Assert.Contains("Skill.md", ScriptContent);
    }

    [Fact]
    public void ReleasePs1_SmokeChecks_UseOfflineMockProvider_NeverARealCredential()
    {
        Assert.Contains("PIA_AI_PROVIDER = 'mock'", ScriptContent);
        Assert.DoesNotContain("PIA_AI_API_KEY", ScriptContent);
    }

    [Fact]
    public void ReleasePs1_SupportsACheckOnlyFastPath()
    {
        Assert.Contains("[switch]$Check", ScriptContent);
        Assert.Contains("No artifacts were published", ScriptContent);
    }
}
