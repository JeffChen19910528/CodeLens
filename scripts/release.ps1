<#
.SYNOPSIS
    PIA release builder (Phase 9-2) — PowerShell counterpart to scripts/release.sh.

.DESCRIPTION
    Produces self-contained, multi-file Windows/Linux/macOS release artifacts using the existing
    `dotnet publish` pipeline — no third-party build tool, installer framework, or Docker
    requirement, and single-file publishing is never enabled (see README.md's "Release artifacts"
    section for why it is unsupported for this project).

    This script exists for a Windows user who does not have Git Bash/WSL available to run
    scripts/release.sh — both scripts do the exact same thing (same dotnet publish invocation, same
    artifact naming, same integrity/smoke checks) so pick whichever one your environment can run.
    PowerShell 7+ is cross-platform, so this script also runs natively on Linux/macOS if you prefer
    it over release.sh there.

    This script cannot execute a foreign-OS/foreign-architecture artifact — a linux-x64 binary
    cannot run under Windows, an osx-arm64 binary cannot run on an Intel Mac, etc. — so it only runs
    real smoke checks against the one artifact matching the current host's OS+architecture, and
    honestly reports when a check was skipped rather than pretending to validate it.

.PARAMETER Check
    Validate tooling/configuration only (reads dotnet + the version) and exit — no publish. Fast and
    safe to run anywhere, including CI.

.EXAMPLE
    scripts\release.ps1 -Check

.EXAMPLE
    scripts\release.ps1
#>
[CmdletBinding()]
param(
    [switch]$Check
)

$ErrorActionPreference = 'Stop'

$RepoRoot = Split-Path -Parent $PSScriptRoot
Set-Location $RepoRoot

$RIDs = @('win-x64', 'linux-x64', 'osx-x64', 'osx-arm64')
$Configuration = 'Release'
$OutRoot = Join-Path $RepoRoot 'release'
$SampleProject = Join-Path $RepoRoot 'samples\OrderSystem'

function Write-ReleaseLog {
    param([string]$Message)
    Write-Host "[release] $Message"
}

function Invoke-ReleaseFailure {
    param([string]$Message)
    Write-Host "[release] ERROR: $Message"
    exit 1
}

# Detects the single RID (if any) this host can actually execute, by OS *and* CPU architecture —
# an osx-x64 (Intel) artifact cannot run on an osx-arm64 (Apple Silicon) Mac or vice versa, so OS
# alone is not enough once macOS has two supported architectures. Uses RuntimeInformation (not
# $IsWindows/$IsMacOS, which don't exist in Windows PowerShell 5.1) so this works identically under
# both Windows PowerShell and cross-platform PowerShell 7+.
function Get-HostRid {
    $platform = [System.Runtime.InteropServices.RuntimeInformation]
    $arch = $platform::OSArchitecture

    if ($platform::IsOSPlatform([System.Runtime.InteropServices.OSPlatform]::Windows) -and $arch -eq 'X64') {
        return 'win-x64'
    }
    if ($platform::IsOSPlatform([System.Runtime.InteropServices.OSPlatform]::Linux) -and $arch -eq 'X64') {
        return 'linux-x64'
    }
    if ($platform::IsOSPlatform([System.Runtime.InteropServices.OSPlatform]::OSX)) {
        if ($arch -eq 'Arm64') { return 'osx-arm64' }
        if ($arch -eq 'X64') { return 'osx-x64' }
    }
    return $null
}

# ---- 1. Validate required tools --------------------------------------------------------------
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    Invoke-ReleaseFailure "dotnet SDK not found on PATH. Install the .NET 10 SDK first."
}

# ---- Version: the single source of truth is Directory.Build.props, never hardcoded here -------
$propsPath = Join-Path $RepoRoot 'Directory.Build.props'
$propsContent = Get-Content -Raw -Path $propsPath
$propsNoComments = [regex]::Replace($propsContent, '<!--.*?-->', '', [System.Text.RegularExpressions.RegexOptions]::Singleline)
$versionMatch = [regex]::Match($propsNoComments, '<Version>([^<]+)</Version>')
if (-not $versionMatch.Success) {
    Invoke-ReleaseFailure "Could not read <Version> from Directory.Build.props."
}
$Version = $versionMatch.Groups[1].Value
Write-ReleaseLog "PIA release version: $Version"
Write-ReleaseLog "Target runtime identifiers: $($RIDs -join ' ')"

if ($Check) {
    Write-ReleaseLog "-Check: tooling and configuration look valid. No artifacts were published."
    exit 0
}

# ---- 2. Isolated output directory — never bin/obj, never touched by ordinary `dotnet build/test` -
if (Test-Path $OutRoot) {
    Remove-Item -Recurse -Force $OutRoot
}
New-Item -ItemType Directory -Path $OutRoot | Out-Null

$artifactDirs = @()
$artifactExes = @{}

# ---- 3/4. Publish each target -------------------------------------------------------------------
foreach ($rid in $RIDs) {
    $artifactDir = Join-Path $OutRoot "pia-$Version-$rid"
    Write-ReleaseLog "Publishing $rid -> $artifactDir"

    & dotnet publish (Join-Path $RepoRoot 'src\Pia.Cli') `
        -c $Configuration `
        -r $rid `
        --self-contained true `
        -p:PublishSingleFile=false `
        -o $artifactDir
    if ($LASTEXITCODE -ne 0) {
        Invoke-ReleaseFailure "dotnet publish failed for $rid"
    }

    if ($rid -eq 'win-x64') {
        $exe = Join-Path $artifactDir 'Pia.Cli.exe'
    }
    else {
        $exe = Join-Path $artifactDir 'Pia.Cli'
    }

    # ---- 5. Verify artifacts exist -------------------------------------------------------------
    if (-not (Test-Path $exe)) {
        Invoke-ReleaseFailure "Expected executable not found: $exe"
    }

    # ---- Artifact integrity: no development-only/source files leaked into the publish output ---
    $forbidden = Get-ChildItem -Path $artifactDir -Recurse -Include 'CLAUDE.md', 'Skill.md', '*.cs', '*.sql' -ErrorAction SilentlyContinue
    if ($forbidden) {
        Invoke-ReleaseFailure "${rid}: unexpected development-only/source file found under $artifactDir"
    }

    $artifactDirs += $artifactDir
    $artifactExes[$rid] = $exe

    $sizeMB = [math]::Round(((Get-ChildItem -Path $artifactDir -Recurse -File | Measure-Object -Property Length -Sum).Sum / 1MB), 1)
    Write-ReleaseLog "Published $rid (${sizeMB}MB) at $artifactDir"
}

# ---- 6. Smoke checks — only for the artifact matching this host's OS+architecture --------------
function Invoke-ReleaseSmokeTest {
    param([string]$Exe, [string]$Rid)

    Write-ReleaseLog "Running smoke checks for $Rid ($Exe)"
    $smokeOut = Join-Path ([System.IO.Path]::GetTempPath()) ("pia-smoke-" + [guid]::NewGuid())
    New-Item -ItemType Directory -Path $smokeOut | Out-Null

    try {
        $versionOutput = & $Exe --version
        if ($LASTEXITCODE -ne 0) {
            Invoke-ReleaseFailure "${Rid}: '--version' failed"
        }
        if ($versionOutput -notmatch [regex]::Escape($Version)) {
            Invoke-ReleaseFailure "${Rid}: --version output '$versionOutput' does not contain expected version $Version"
        }

        & $Exe --help | Out-Null
        if ($LASTEXITCODE -ne 0) {
            Invoke-ReleaseFailure "${Rid}: '--help' failed"
        }

        # Offline MockAIProvider — no AI credential is required or used for a release smoke test.
        $env:PIA_AI_PROVIDER = 'mock'
        & $Exe analyze $SampleProject --output (Join-Path $smokeOut 'analyze') | Out-Null
        if ($LASTEXITCODE -ne 0) {
            Invoke-ReleaseFailure "${Rid}: 'analyze' failed"
        }
        if (-not (Test-Path (Join-Path $smokeOut 'analyze\analysis\knowledge-graph.json'))) {
            Invoke-ReleaseFailure "${Rid}: 'analyze' did not produce analysis/knowledge-graph.json"
        }

        & $Exe package $SampleProject --format json --output (Join-Path $smokeOut 'package') | Out-Null
        if ($LASTEXITCODE -ne 0) {
            Invoke-ReleaseFailure "${Rid}: 'package' failed"
        }
        if (-not (Test-Path (Join-Path $smokeOut 'package\analysis\documentation-package.json'))) {
            Invoke-ReleaseFailure "${Rid}: 'package' did not produce analysis/documentation-package.json"
        }

        Write-ReleaseLog "${Rid}: smoke checks passed (--version, --help, analyze, package)"
    }
    finally {
        Remove-Item -Recurse -Force $smokeOut -ErrorAction SilentlyContinue
        Remove-Item Env:\PIA_AI_PROVIDER -ErrorAction SilentlyContinue
    }
}

$hostRid = Get-HostRid

foreach ($rid in $RIDs) {
    if ($hostRid -and $rid -eq $hostRid) {
        Invoke-ReleaseSmokeTest -Exe $artifactExes[$rid] -Rid $rid
    }
    else {
        Write-ReleaseLog "Skipping $rid smoke checks (this host resolves to RID '$hostRid', cannot execute a $rid binary)"
    }
}

# ---- 7/8. Report --------------------------------------------------------------------------------
Write-ReleaseLog "Release build complete."
Write-ReleaseLog "Version: $Version"
foreach ($dir in $artifactDirs) {
    Write-ReleaseLog "Artifact: $dir"
}
