#!/usr/bin/env bash
# PIA release builder (Phase 9-2).
#
# Produces self-contained, multi-file Windows/Linux/macOS release artifacts using the existing
# `dotnet publish` pipeline — no third-party build tool, installer framework, or Docker requirement.
# Single-file publishing is deliberately never used (see README.md's "Release artifacts" section for
# why it is unsupported for this project).
#
# This script cannot execute a foreign-OS/foreign-architecture artifact — a win-x64 binary cannot
# run on Linux, an osx-arm64 binary cannot run on an Intel Mac, etc. — so it only runs real smoke
# checks against the one artifact matching the current host's OS+architecture, and honestly reports
# when a check was skipped rather than pretending to validate it.
#
# Usage:
#   scripts/release.sh            # publish every RID below, then smoke-test what this host can run
#   scripts/release.sh --check    # validate tooling/configuration only — no publish, fast, safe for CI
#
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$ROOT"

RIDS=(win-x64 linux-x64 osx-x64 osx-arm64)
CONFIGURATION=Release
OUT_ROOT="$ROOT/release"
SAMPLE_PROJECT="$ROOT/samples/OrderSystem"
CHECK_ONLY=0

for arg in "$@"; do
    case "$arg" in
        --check) CHECK_ONLY=1 ;;
        *) echo "[release] ERROR: unrecognized argument '$arg' (expected: --check)" >&2; exit 1 ;;
    esac
done

log() { echo "[release] $*"; }
fail() { echo "[release] ERROR: $*" >&2; exit 1; }

# ---- 1. Validate required tools --------------------------------------------------------------
command -v dotnet >/dev/null 2>&1 || fail "dotnet SDK not found on PATH. Install the .NET 10 SDK first."

# ---- Version: the single source of truth is Directory.Build.props, never hardcoded here -------
VERSION="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$ROOT/Directory.Build.props" | head -n1)"
[ -n "$VERSION" ] || fail "Could not read <Version> from Directory.Build.props."
log "PIA release version: $VERSION"
log "Target runtime identifiers: ${RIDS[*]}"

if [ "$CHECK_ONLY" -eq 1 ]; then
    log "--check: tooling and configuration look valid. No artifacts were published."
    exit 0
fi

# ---- 2. Isolated output directory — never bin/obj, never touched by ordinary `dotnet build/test` -
rm -rf "$OUT_ROOT"
mkdir -p "$OUT_ROOT"

# Detects the single RID (if any) this host can actually execute, by OS *and* CPU architecture —
# an osx-x64 (Intel) artifact cannot run on an osx-arm64 (Apple Silicon) Mac or vice versa, so OS
# alone is not enough once macOS has two supported architectures.
detect_host_rid() {
    local os arch
    os="$(uname -s 2>/dev/null || echo unknown)"
    arch="$(uname -m 2>/dev/null || echo unknown)"

    case "$os" in
        Linux)
            [ "$arch" = "x86_64" ] && echo "linux-x64"
            ;;
        Darwin)
            case "$arch" in
                arm64) echo "osx-arm64" ;;
                x86_64) echo "osx-x64" ;;
            esac
            ;;
        MINGW*|MSYS*|CYGWIN*)
            [ "$arch" = "x86_64" ] && echo "win-x64"
            ;;
    esac
}

HOST_OS="$(uname -s 2>/dev/null || echo unknown)"
HOST_RID="$(detect_host_rid)"
ARTIFACT_DIRS=()
ARTIFACT_EXES=()

# ---- 3/4. Publish each target -------------------------------------------------------------------
for rid in "${RIDS[@]}"; do
    ARTIFACT_DIR="$OUT_ROOT/pia-$VERSION-$rid"
    log "Publishing $rid -> $ARTIFACT_DIR"

    dotnet publish "$ROOT/src/Pia.Cli" \
        -c "$CONFIGURATION" \
        -r "$rid" \
        --self-contained true \
        -p:PublishSingleFile=false \
        -o "$ARTIFACT_DIR" \
        || fail "dotnet publish failed for $rid"

    if [ "$rid" = "win-x64" ]; then
        EXE="$ARTIFACT_DIR/Pia.Cli.exe"
    else
        EXE="$ARTIFACT_DIR/Pia.Cli"
        chmod +x "$EXE" 2>/dev/null || true
    fi

    # ---- 5. Verify artifacts exist -------------------------------------------------------------
    [ -f "$EXE" ] || fail "Expected executable not found: $EXE"

    # ---- Artifact integrity: no development-only/source files leaked into the publish output ---
    if find "$ARTIFACT_DIR" -iname "CLAUDE.md" -o -iname "Skill.md" -o -iname "*.cs" -o -iname "*.sql" | grep -q .; then
        fail "$rid: unexpected development-only/source file found under $ARTIFACT_DIR"
    fi

    ARTIFACT_DIRS+=("$ARTIFACT_DIR")
    ARTIFACT_EXES+=("$EXE")

    SIZE="$(du -sh "$ARTIFACT_DIR" 2>/dev/null | cut -f1)"
    log "Published $rid ($SIZE) at $ARTIFACT_DIR"
done

# ---- 6. Smoke checks — only for the artifact matching this host's OS+architecture --------------
run_smoke() {
    local exe="$1"
    local rid="$2"
    local smoke_out
    smoke_out="$(mktemp -d)"

    log "Running smoke checks for $rid ($exe)"

    local version_output
    version_output="$("$exe" --version)" || fail "$rid: '--version' failed"
    echo "$version_output" | grep -q "$VERSION" \
        || fail "$rid: --version output '$version_output' does not contain expected version $VERSION"

    "$exe" --help >/dev/null || fail "$rid: '--help' failed"

    # Offline MockAIProvider — no AI credential is required or used for a release smoke test.
    PIA_AI_PROVIDER=mock "$exe" analyze "$SAMPLE_PROJECT" --output "$smoke_out/analyze" >/dev/null \
        || fail "$rid: 'analyze' failed"
    [ -f "$smoke_out/analyze/analysis/knowledge-graph.json" ] \
        || fail "$rid: 'analyze' did not produce analysis/knowledge-graph.json"

    PIA_AI_PROVIDER=mock "$exe" package "$SAMPLE_PROJECT" --format json --output "$smoke_out/package" >/dev/null \
        || fail "$rid: 'package' failed"
    [ -f "$smoke_out/package/analysis/documentation-package.json" ] \
        || fail "$rid: 'package' did not produce analysis/documentation-package.json"

    rm -rf "$smoke_out"
    log "$rid: smoke checks passed (--version, --help, analyze, package)"
}

for i in "${!RIDS[@]}"; do
    rid="${RIDS[$i]}"
    exe="${ARTIFACT_EXES[$i]}"

    if [ -n "$HOST_RID" ] && [ "$rid" = "$HOST_RID" ]; then
        run_smoke "$exe" "$rid"
    else
        log "Skipping $rid smoke checks (this host, OS='$HOST_OS' arch='$(uname -m 2>/dev/null || echo unknown)', cannot execute a $rid binary)"
    fi
done

# ---- 7/8. Report --------------------------------------------------------------------------------
log "Release build complete."
log "Version: $VERSION"
for dir in "${ARTIFACT_DIRS[@]}"; do
    log "Artifact: $dir"
done
