# PIA — Project Insight Analyzer

**Version 1.0.0**

English | [繁體中文](README.zh-TW.md)

PIA is a command-line tool that performs evidence-based static analysis of a C#/SQL codebase and
generates traceable documentation from it: Software Architecture, Software Design, Business Flow,
Use Case, Business Rules, Sequence Diagrams, an Entity Relationship Diagram, and Activity Diagrams.
Run `pia --version` (or `-v`) to print the version of a built/installed copy.

## Problem it solves

Understanding an unfamiliar codebase is slow and error-prone when done by reading source files one
at a time. PIA scans the project, builds a static Knowledge Graph of its classes, methods, calls,
and database schema, and derives documentation from that graph — never from AI guesswork alone.
Every non-trivial claim in the generated documentation is tagged **Confirmed**, **Inferred**, or
**Unknown**, and traces back to a specific file, class, method, or SQL statement. An AI provider is
optional and only ever *interprets* the graph; it can never assert a fact the graph does not
already contain (see [AI Architecture](#ai-architecture) below).

## Requirements

- .NET 10 SDK
- Windows, Linux, or macOS (no OS-specific dependencies — pure managed code, no native/P-Invoke)

## Build

```bash
dotnet build
```

Expected: build succeeds with 0 warnings, 0 errors.

## Test

```bash
dotnet test
```

## Run

The fastest path from an unfamiliar project to complete documentation:

```bash
dotnet run --project src/Pia.Cli -- package <projectPath> --output <outputDir>
```

This scans `<projectPath>`, runs the full C#/SQL analysis pipeline, and writes the complete
documentation package to `<outputDir>/analysis/documentation-package.txt` (add `--format json` for
the structured equivalent). Try it against the bundled sample:

```bash
dotnet run --project src/Pia.Cli -- package samples/OrderSystem --output ./pia-output
```

Then open `pia-output/analysis/documentation-package.txt`. It contains, in order: System Overview,
Software Architecture, Software Design, Business Flow, Use Case, Business Rules, Sequence Diagrams,
Activity Diagrams, and the Entity Relationship Diagram — each with its own Confirmed/Inferred/Unknown
findings and Evidence & Traceability section, plus a package-level Shared Evidence section showing
which facts multiple documents agree on.

Run `dotnet run --project src/Pia.Cli -- --help` (or `help`/`-h`) to list every command. Individual
documents can also be generated one at a time (`pia sa`, `pia sd`, `pia flow`, `pia usecase`,
`pia rules`, `pia sequence`, `pia erd`, `pia activity`, `pia document`) if only one artifact is
needed, and lower-level commands (`pia scan`, `pia analyze`, `pia graph`, `pia structure`,
`pia understand`, `pia explain`, `pia ask`) expose the intermediate pipeline stages for debugging or
partial use. Every documentation command accepts `--format text|json` (default `text`) and
`--output <dir>`.

Set `PIA_LANG=zh-TW` to show the CLI's help text and top-level error/warning messages (unknown
command, missing argument, invalid path/format) in Traditional Chinese; command names and flag
syntax always stay in English. Analysis report bodies (scan/analyze summaries and every
Documentation generator's output) are English-only regardless of `PIA_LANG`.

## Output layout

```
<outputDir>/
  analysis/
    project.json                    # pia scan
    csharp.json, sql.json,
    dependencies.json, callgraph.json,
    knowledge-graph.json            # pia analyze
    system-understanding.json       # pia structure / pia understand
    documentation.{txt,json}        # pia document
    software-architecture.{txt,json}
    software-design.{txt,json}
    business-flow.{txt,json}
    use-cases.{txt,json}
    business-rules.{txt,json}
    sequence-diagrams.{txt,json}
    erd.{txt,json}
    activity-diagrams.{txt,json}
    documentation-package.{txt,json}  # pia package — the complete bundle
  graphs/
    dependency.mmd, callgraph.mmd,
    execution-paths.mmd, knowledge-graph.mmd   # pia graph — Mermaid diagrams
```

Every artifact is named after the command that produces it and never collides with another
command's output. Raw analysis JSON (`analysis/*.json` produced by `scan`/`analyze`) is kept
separate from the human/AI-facing documentation artifacts.

## What is supported

- C# source analysis (via Roslyn) and T-SQL analysis (via ScriptDom), including SQL embedded in C#
  string literals.
- Multi-project and solution-aware analysis: point PIA at a directory containing one or more
  `.csproj` files (with or without a `.sln`/`.slnx`) and it discovers each project, its
  `<ProjectReference>`s, and attributes source files to their owning project — or point it at a
  single project directory with no `.csproj` at all (e.g. the bundled sample) and it analyzes that
  one flat scope exactly as before. Passing a `.sln`/`.slnx`/`.csproj` file path directly is
  equivalent to passing its containing directory.
- Control-flow evidence for `if`/`if-else`/nested-`if`/merge/`return`/`throw`,
  `while`/`do-while`/`for`/`foreach` loops (entry, condition where the source has one, body,
  back-edge, and exit where the source proves one exists), `try`/`catch`(es)/`finally`/exception
  paths (each catch represented independently with its exception type/filter when explicitly
  declared), and `switch` statements/`switch` expressions/pattern matching (each case section or arm
  represented independently with its exact case/pattern/guard text, `default`/discard `_` included
  honestly, multiple labels sharing one section combined rather than duplicated). `continue`/`goto
  case`/`goto default`/a `throw` *expression* are not specially recognized, and control flow inside an
  expression-bodied member (`=>`) is not extracted.
- Deterministic output: identical source produces byte-identical JSON on every run (no timestamps,
  random IDs, or machine-specific paths are ever embedded).

## What is not supported (deliberately out of scope for this version)

- Languages other than C#/SQL (Java, Python, JS/TS, etc.)
- SQL dialects other than T-SQL (PostgreSQL, MySQL, Oracle)
- A Web UI, plugin architecture, or interactive diagram editing
- No AI provider SDK ships. `Pia.AI.OpenAi.OpenAiCompatibleProvider` speaks the OpenAI-compatible HTTP
  wire format only — it is used for both the remote (`openai`) and local (`local`) provider modes; no
  vendor SDK, and no specific local model runtime (Ollama, LM Studio, vLLM, ...) is bundled or
  hard-coded. All three modes are opt-in via environment variables and offline mode (`mock`) remains
  the default — see [AI architecture](#ai-architecture) below
- MSBuild-based project loading, NuGet package reference resolution, or cross-solution analysis;
  project discovery reads `.csproj`/`.sln`/`.slnx` content directly rather than invoking MSBuild

## Known limitations

This list is deliberately exhaustive and honest — nothing here is disguised as supported elsewhere
in this document.

- **Unsupported C# control-flow constructs**: `continue`, `goto case`, `goto default`, a `throw`
  *expression* (as opposed to a `throw` *statement*, which is supported), and any construct inside an
  expression-bodied member (`=>`) — control-flow extraction only walks a block (`{ }`) body. No
  compiler-level pattern-overlap or exhaustiveness reasoning is performed for `switch`.
- **Static exception analysis is structural, not behavioral**: PIA records that a `try`/`catch`/
  `finally` exists and which exception type/filter a `catch` declares — it never predicts whether an
  exception will actually be thrown at runtime, nor which line inside a `try` block would throw it.
- **No MSBuild integration and no NuGet package reference resolution**: project discovery parses
  `.csproj`/`.sln`/`.slnx` XML/text directly. A project that depends on generated code, source
  generators, or NuGet-provided types will show those types as unresolved rather than fully analyzed.
- **No cross-solution analysis**: each `pia` invocation analyzes exactly one directory tree (a single
  project or a single discovered solution scope) — it never correlates two separately-invoked scans.
- **Live AI provider output is inherently variable**: unlike every deterministic static-analysis
  artifact, natural-language interpretation text from a real `IAIProvider` is not reproducible
  run-to-run, and its correctness depends on the configured model. Every claim it produces is still
  evidence-validated (see [AI architecture](#ai-architecture)) — variability applies only to prose and
  confidence framing, never to whether a fact is real.
- **Self-contained *single-file* publishing (`-p:PublishSingleFile=true`) is not supported** and will
  fail C#/SQL analysis at runtime (`The value cannot be an empty string`) — see
  [Release artifacts](#release-artifacts) below for why, and for the two publish modes that do work.
- **Only the OpenAI-compatible HTTP wire format is implemented** (used by both `openai` and `local`
  provider modes); Anthropic/other vendor-specific SDKs are not implemented.
- **PIA does not verify that a `local`-mode endpoint is actually local.** `PIA_AI_ENDPOINT` is just a
  URL — if you point local mode at a remote address, PIA will contact it exactly like `openai` mode
  would. "Local" describes the intended deployment (an OpenAI-compatible server on your own machine or
  network), not something PIA enforces or can enforce from a URL alone.
- Languages other than C#/SQL, and SQL dialects other than T-SQL, are not analyzed (see above).

## Security considerations

- **Credentials never reach generated output.** `AIModelOptions.ApiKey` is excluded from JSON
  serialization and redacted in `ToString()`; the key is sent only as the outbound
  `Authorization: Bearer` HTTP header to the configured `PIA_AI_ENDPOINT`, and is never written to
  stdout, stderr, an exception message, a log line, or any generated document/JSON/package output.
  This is covered by automated tests using fake sentinel keys (`test/Pia.AI.OpenAi.Tests`,
  `test/Pia.Cli.Tests/AiProviderConfigurationTests.cs`) — never real credentials.
- **AI output is untrusted input, not a source of facts.** Every claim a configured AI provider
  returns is checked against the Knowledge Graph by `EvidenceValidator` before being shown; a claim
  citing evidence that doesn't exist (or a table/relationship never actually mentioned by the graph)
  is downgraded to `Unknown` rather than trusted. This is the same trust boundary regardless of which
  provider is configured, and it cannot be weakened by prompt content in an analyzed project's source
  or in a user's own `pia ask` question text.
- **No credential is ever accepted as a CLI argument** — only `PIA_AI_API_KEY` (an environment
  variable) is read, specifically so a credential never appears in shell history or a process list.
- **Path handling**: generated output filenames (`pia context`/`pia explain`/`pia ask`) are derived
  from user-supplied target/question text with every non-alphanumeric character (including `/` and
  `\`) replaced, so a crafted target string cannot escape the configured `--output` directory via
  path traversal.
- **Malformed input never crashes the CLI**: an unparseable `.cs`/`.sql` file, a malformed
  `.csproj`/`.sln`/`.slnx`, or random binary bytes in a scanned directory all degrade to an honest,
  reduced (never fabricated) analysis result — the Roslyn/ScriptDom parsers are error-tolerant, and
  every stage downstream already handles a missing or empty upstream result. A genuine filesystem or
  argument-shaped failure (invalid `--output` path, permission denied) is caught at the top level and
  printed as a single `Error: <message>` line, never a raw stack trace.
- **No `Process.Start`/shell invocation, no `BinaryFormatter` or unsafe deserialization, anywhere in
  `src/`.** Reviewed and confirmed clean during Phase 7-6 and reconfirmed during Phase 8-10.
- **Repository-wide secret scan (Phase 8-10)**: no API key, password, private key, or credential
  pattern was found anywhere in `src/`, `test/`, or `samples/`. The only credential-shaped strings in
  the repository are clearly-named fake test sentinels (e.g. `sk-test-not-a-real-key-...`) used to
  exercise the redaction/error-handling paths — never a real key.

## Release artifacts

PIA is a pure managed .NET console application (no native/P-Invoke dependencies), so it can be
distributed either of two verified ways:

```bash
# Framework-dependent (smallest artifact; requires the .NET 10 runtime on the target machine)
dotnet publish src/Pia.Cli -c Release -o ./publish

# Self-contained, multi-file (larger; no .NET runtime required on the target machine)
dotnet publish src/Pia.Cli -c Release -r <RID> --self-contained true -o ./publish
# <RID> examples: win-x64, linux-x64, osx-x64, osx-arm64
```

Both were verified end-to-end during Phase 8-10: `--version`, `analyze`, and `package` against a
real project all produce identical results to running via `dotnet run`/`dotnet <path>\Pia.Cli.dll`.

**Do not add `-p:PublishSingleFile=true`.** PIA's Roslyn-based C# analysis resolves BCL reference
assemblies via `Assembly.Location`, which is always an empty string inside a single-file bundle (a
documented .NET single-file limitation, flagged by the `IL3000` publish warning) — every analysis
command fails at runtime under single-file publishing. This is a known, verified limitation, not an
oversight; use one of the two modes above instead — including the release script below, which never
passes `PublishSingleFile=true`.

### Prebuilt release packages (for a non-developer user)

If someone hands you a `pia-1.0.0-win-x64`, `pia-1.0.0-linux-x64`, `pia-1.0.0-osx-x64`, or
`pia-1.0.0-osx-arm64` folder (or a zip of one), you do **not** need to install the .NET SDK or the
.NET runtime separately — the folder is a **self-contained** build with its own bundled runtime.

**Windows:**
1. Unzip/copy the `pia-1.0.0-win-x64` folder anywhere.
2. Open a terminal (Command Prompt or PowerShell) in that folder.
3. Run `Pia.Cli.exe --version` — it should print `pia 1.0.0`. Then `Pia.Cli.exe --help` for the full command list.
4. Analyze a project: `Pia.Cli.exe package C:\path\to\your\project --output C:\path\to\output`.

**Linux:**
1. Extract the `pia-1.0.0-linux-x64` folder anywhere.
2. `cd` into it and run `chmod +x Pia.Cli` once (extraction tools don't always preserve the executable bit).
3. Run `./Pia.Cli --version` — it should print `pia 1.0.0`. Then `./Pia.Cli --help` for the full command list.
4. Analyze a project: `./Pia.Cli package /path/to/your/project --output /path/to/output`.

**macOS:**
1. Extract the `pia-1.0.0-osx-x64` folder (Intel Mac) or `pia-1.0.0-osx-arm64` folder (Apple Silicon
   — M1/M2/M3/M4) anywhere.
2. `cd` into it and run `chmod +x Pia.Cli` once.
3. If Gatekeeper blocks the first run ("cannot be opened because the developer cannot be verified"),
   right-click (or Control-click) `Pia.Cli` in Finder and choose **Open** once, or run
   `xattr -d com.apple.quarantine ./Pia.Cli` — this build is not code-signed/notarized.
4. Run `./Pia.Cli --version` — it should print `pia 1.0.0`. Then `./Pia.Cli --help` for the full command list.
5. Analyze a project: `./Pia.Cli package /path/to/your/project --output /path/to/output`.

No AI provider is required for any of this — every command works fully offline
(see [AI architecture](#ai-architecture) below) unless you explicitly configure one.

### Building a release from source: `scripts/release.sh` / `scripts/release.ps1`

There are two equivalent release-build scripts in this repository — pick whichever your environment
can run; both do the exact same thing (same `dotnet publish` invocation, same artifact naming, same
integrity/smoke checks) and introduce no other build tool, installer framework, or third-party
dependency:

- **`scripts/release.sh`** — Bash. Works under Git Bash or WSL on Windows, and natively on
  Linux/macOS.
- **`scripts/release.ps1`** — PowerShell. Works in Windows PowerShell 5.1+ or PowerShell 7+ with no
  extra tooling (no Git Bash/WSL needed) — the natural choice on a plain Windows machine.

```bash
# Bash — validate tooling/configuration only (fast, no publish — safe to run anywhere, e.g. in CI):
scripts/release.sh --check

# Bash — build both release targets (several minutes; ~100MB self-contained output per target):
scripts/release.sh
```

```powershell
# PowerShell — validate tooling/configuration only (fast, no publish):
powershell -File scripts\release.ps1 -Check

# PowerShell — build both release targets:
powershell -File scripts\release.ps1
```

Either script does the following, failing loudly (non-zero exit, a clear `[release] ERROR: ...` line)
at the first problem rather than producing a partial or silently broken artifact:

1. Validates `dotnet` is on `PATH`.
2. Reads the version from `Directory.Build.props` — the **only** version source; the script never
   hardcodes or duplicates it.
3. Publishes each of `win-x64`, `linux-x64`, `osx-x64`, and `osx-arm64` self-contained, multi-file to
   `release/pia-<version>-<rid>/`.
4. Verifies the expected executable exists in each artifact directory, and that no development-only
   or source file (`CLAUDE.md`, `Skill.md`, `*.cs`, `*.sql`) leaked into any of them.
5. Runs real smoke checks (`--version`, `--help`, `analyze`, `package`, all against
   `samples/OrderSystem` with the offline `MockAIProvider` — no AI credential is ever required or
   used) **only for the one artifact matching the host's OS *and* CPU architecture** — it cannot
   execute a foreign-OS/foreign-architecture binary (an osx-x64 build cannot run on an Apple Silicon
   Mac, for instance), and it says so explicitly (`Skipping <rid> smoke checks...`) rather than
   pretending to have validated it.
7. Prints the resolved version and the path to every published artifact directory.

The `release/` output directory is isolated from `bin/`/`obj/` (git-ignored, deleted and recreated on
each run) and requires no developer-specific file, working-tree state, or environment configuration —
it works from a clean checkout with only the .NET SDK installed. Runtime independence (no separately
installed .NET runtime needed) was verified directly by stripping `dotnet` from `PATH` (Windows) and
by executing the published `linux-x64` artifact inside a WSL Ubuntu image with **no .NET installed at
all** — both ran `--version`/`--help`/`analyze`/`package` successfully. Determinism was verified by
running `analyze` against the same project twice from the same artifact and diffing the resulting
`analysis/*.json` byte-for-byte (identical, as expected — see
[What is supported](#what-is-supported)). Binary byte-for-byte reproducibility of the compiled
executables themselves is **not** claimed — the .NET SDK's own publish pipeline does not guarantee
that, and this project makes no attempt to force it.

macOS builds (both `osx-x64` and `osx-arm64`) are **not code-signed or notarized** — Gatekeeper will
warn on first launch; see the macOS steps under
[Prebuilt release packages](#prebuilt-release-packages-for-a-non-developer-user) above for the
one-time workaround. Extending either script to yet another runtime identifier is a one-line addition
to its RID list (`RIDS` in `release.sh`, `$RIDs` in `release.ps1`) — the publish/verify/smoke-check
logic already generalizes to any RID with a cached (or restorable) runtime pack.

## AI architecture

PIA's Knowledge Graph and every downstream document are fully generated by static analysis alone —
no AI provider is required to run any command. The provider abstraction (`Pia.AI.IAIProvider`) is
real and pluggable; a deterministic, network-free `MockAIProvider` is always available as the
offline fallback. Two more provider modes reach a real model over HTTP, both through the exact same
class, `Pia.AI.OpenAi.OpenAiCompatibleProvider` — it speaks only the OpenAI-compatible Chat
Completions wire format, so which server actually gets contacted is decided entirely by
`PIA_AI_ENDPOINT`, never by a vendor-specific SDK:

- **`openai`** — a remote OpenAI-compatible endpoint (OpenAI itself, Azure OpenAI's compatible route,
  or any other hosted OpenAI-compatible API). Requires an API key.
- **`local`** — an OpenAI-compatible endpoint you run yourself (e.g. Ollama, LM Studio, vLLM,
  llama.cpp's server, or any other local runtime that exposes an OpenAI-compatible `/chat/completions`
  route). No API key is required by default. **PIA does not bundle, install, or officially endorse any
  specific local runtime** — you provide the server and its endpoint URL; PIA only ever speaks the
  standard wire format to it.

Commands that use AI interpretation (`pia interpret`, `pia processes`, `pia understand`, and the
business-semantics sections of the Documentation Package) run against whichever provider is active;
with no provider configured they honestly report "no validated interpretation available" rather than
fabricating one. **The provider mode never changes the trust boundary**: regardless of whether the
answer came from `mock`, `openai`, or `local` — including a model running on your own machine — every
AI-proposed claim is validated against the Knowledge Graph by the same `EvidenceValidator` before
being shown. A claim citing evidence that doesn't exist is downgraded to Unknown, never silently
trusted, and a provider failure (timeout, HTTP error, malformed response, connection refused) never
crashes analysis or falls back to a different provider — it degrades to the same honest "unavailable"
result with a warning explaining why.

### Configuring a real AI provider

**There is no config file to open.** PIA reads these five settings only from OS environment
variables at process start — there is no `appsettings.json`, no `.env` file, no `pia.config`
anywhere in this repository that AI configuration goes into. You set them directly in your shell,
then run `dotnet run`/the built `pia` executable in that same shell session:

- **Where "here" is**: whatever terminal you're about to run `dotnet run --project src/Pia.Cli --
  ...` from — Git Bash/WSL/macOS/Linux use `export VAR=value` (as in every example below); Windows
  PowerShell uses `$env:VAR = "value"` instead; Windows `cmd.exe` uses `set VAR=value`. Pick the
  syntax matching the shell you're actually typing `dotnet run` into.
- **How long it lasts**: `export`/`$env:`/`set` only apply to the current shell session/process
  tree — close the terminal (or open a new one) and they're gone, so you'd set them again next
  time. To make them permanent, add the `export`/`$env:` lines to your shell's own startup file
  (`~/.bashrc`/`~/.zshrc` for bash/zsh, your PowerShell `$PROFILE` script for PowerShell) — that's
  a preference of your shell, not something PIA reads or ships a file for — or, on Windows, set
  them as persistent user/system environment variables via System Properties → Environment
  Variables, which every new terminal picks up automatically.
- **Where `PIA_AI_ENDPOINT` for a local server goes**: the same place as every other variable here
  — an environment variable, not a file. It's just a URL string pointing at whatever local
  OpenAI-compatible server you already have running (Ollama, LM Studio, vLLM, etc.) — PIA doesn't
  install, start, or manage that server; you start it yourself first and then tell PIA its address
  via this variable.
- **Do you need to rebuild after setting them?** No. These are read once, at the start of each
  `pia` run, via `Environment.GetEnvironmentVariable` — not compiled in. Set the variables, then
  just run the command; no `dotnet build`/`dotnet publish` step is needed for the configuration
  itself to take effect. You only need to rebuild if you're rebuilding for an unrelated code change.
  One catch: if you set the variables in one terminal but run `pia` from a *different*,
  already-open terminal (or an IDE's own run configuration, or a background/service process
  started earlier), that other process won't see them — environment variables are inherited by
  child processes at the moment they're launched, not picked up live from other windows. Set them
  in, and run `pia` from, the same terminal window/session.

Set these environment variables before running any AI-assisted command:

| Variable                 | Required | Description                                                                 |
|---------------------------|----------|------------------------------------------------------------------------------|
| `PIA_AI_PROVIDER`          | yes      | `openai` or `local` to enable a real provider. Unset (or `none`/`mock`) stays offline. |
| `PIA_AI_API_KEY`           | `openai`: yes. `local`: no (optional). | The credential. **Never** pass this as a CLI argument — only an environment variable is read. For `local`, set it only if your own local server requires one; if set, it is still sent as a Bearer header exactly like `openai` mode. |
| `PIA_AI_MODEL`             | yes      | The model name to request (e.g. `gpt-4o-mini` for `openai`; whatever name your local server serves, e.g. `llama3` or `qwen2.5-coder`, for `local`). |
| `PIA_AI_ENDPOINT`          | `openai`: no. `local`: **yes**. | For `openai`, overrides the default `https://api.openai.com/v1/chat/completions` (e.g. for Azure OpenAI's compatible route). For `local`, **there is no default** — you must state your own server's URL explicitly; PIA deliberately never guesses a port/path for any specific local runtime, so it stays coupled only to the wire format, never to one vendor's tool. |
| `PIA_AI_TIMEOUT_SECONDS`   | no       | Per-request timeout in seconds (default 60).                                 |

**The blocks below use `bash` syntax (`export VAR=value`)** — that works verbatim in Git Bash, WSL,
macOS Terminal, and Linux shells. It does **not** work if pasted as-is into Windows `cmd.exe` or
PowerShell — those need their own syntax, shown right after each `bash` block. Pick the block that
matches the terminal you're actually typing into; don't mix syntaxes in the same session.

```bash
# Remote OpenAI-compatible provider (Git Bash / WSL / macOS / Linux)
export PIA_AI_PROVIDER=openai
export PIA_AI_API_KEY=sk-...
export PIA_AI_MODEL=gpt-4o-mini
dotnet run --project src/Pia.Cli -- interpret samples/OrderSystem
```

```powershell
# Remote OpenAI-compatible provider (Windows PowerShell)
$env:PIA_AI_PROVIDER = "openai"
$env:PIA_AI_API_KEY = "sk-..."
$env:PIA_AI_MODEL = "gpt-4o-mini"
dotnet run --project src/Pia.Cli -- interpret samples/OrderSystem
```

```bat
:: Remote OpenAI-compatible provider (Windows cmd.exe)
set PIA_AI_PROVIDER=openai
set PIA_AI_API_KEY=sk-...
set PIA_AI_MODEL=gpt-4o-mini
dotnet run --project src/Pia.Cli -- interpret samples/OrderSystem
```

```bash
# Local OpenAI-compatible provider — no API key, no hosted cost. (Git Bash / WSL / macOS / Linux)
# Point PIA_AI_ENDPOINT at whatever OpenAI-compatible server you already have running; the two
# examples below assume Ollama's and vLLM's own default ports respectively — adjust to your setup.
export PIA_AI_PROVIDER=local
export PIA_AI_MODEL=llama3
export PIA_AI_ENDPOINT=http://localhost:11434/v1/chat/completions   # e.g. Ollama
# export PIA_AI_ENDPOINT=http://localhost:8000/v1/chat/completions  # e.g. vLLM
dotnet run --project src/Pia.Cli -- interpret samples/OrderSystem
```

```powershell
# Local OpenAI-compatible provider (Windows PowerShell)
$env:PIA_AI_PROVIDER = "local"
$env:PIA_AI_MODEL = "llama3"
$env:PIA_AI_ENDPOINT = "http://localhost:11434/v1/chat/completions"   # e.g. Ollama
# $env:PIA_AI_ENDPOINT = "http://localhost:8000/v1/chat/completions"  # e.g. vLLM
dotnet run --project src/Pia.Cli -- interpret samples/OrderSystem
```

```bat
:: Local OpenAI-compatible provider (Windows cmd.exe)
set PIA_AI_PROVIDER=local
set PIA_AI_MODEL=llama3
set PIA_AI_ENDPOINT=http://localhost:11434/v1/chat/completions
:: set PIA_AI_ENDPOINT=http://localhost:8000/v1/chat/completions
dotnet run --project src/Pia.Cli -- interpret samples/OrderSystem
```

If `PIA_AI_PROVIDER` selects a mode but a required variable is missing (`PIA_AI_API_KEY`/
`PIA_AI_MODEL` for `openai`; `PIA_AI_MODEL`/`PIA_AI_ENDPOINT` for `local`), or the provider name isn't
recognized, PIA prints one warning line to stderr and continues in offline mode — it never fails the
command outright, and it never silently substitutes a different provider (a failed `local` config
does not fall back to `openai`, or vice versa). An API key, when one is configured, is never written
to generated documentation, analysis JSON, logs, or normal CLI output; it is sent only as the
request's `Authorization: Bearer` header — and for `local` mode, that header is omitted entirely
unless you explicitly set `PIA_AI_API_KEY`. A transient provider failure (rate limit, 5xx, connection
refused, timeout) is retried up to 3 attempts total with a short bounded backoff; authentication
failures and other 4xx errors are never retried.

### Privacy: local vs. remote

- **`mock`**: no network access at all.
- **`local`**: PIA contacts only the exact URL you set in `PIA_AI_ENDPOINT`. If that URL points at a
  server on your own machine or private network, your source-derived evidence (identifiers, file/line
  references — never secret values, see below) never leaves it. **This is a consequence of the URL you
  choose, not a guarantee PIA enforces** — if you set `PIA_AI_ENDPOINT` to a remote address while
  `PIA_AI_PROVIDER=local`, PIA will contact that remote address exactly as `openai` mode would, since
  the wire format and transport code are identical. Point `local` mode at your own machine if privacy
  is the reason you're using it.
- **`openai`**: contacts the configured remote endpoint (OpenAI or another hosted OpenAI-compatible
  API), sending whatever evidence context the request builds.

In every mode, `Pia.AI.Context.SecretRedactor` runs on evidence text before it reaches any AI request,
and the Knowledge Graph itself never carries secret values (only names and file/line spans) — see
[Security considerations](#security-considerations).

### Troubleshooting local mode

- **"PIA_AI_ENDPOINT is not set"** — expected: `local` mode has no default endpoint. Set it to your
  server's OpenAI-compatible chat-completions URL.
- **"AI provider call failed" / connection refused** — the configured local server isn't running, or
  the endpoint/port is wrong. Confirm the server is up and reachable at that exact URL first (e.g.
  `curl` it) before re-running PIA.
- **Local server returns a non-OpenAI-shaped response** — PIA reports this as a malformed-response
  warning rather than crashing; confirm your runtime actually exposes an OpenAI-compatible
  `/chat/completions` route (some runtimes need a specific flag or a different port for it).
- **Local mode seems to require a key** — it doesn't, by default. Only set `PIA_AI_API_KEY` if your
  own server enforces one; otherwise leave it unset.

### Live smoke test (manual, opt-in only)

`dotnet test` never makes a real network call — every automated test uses a fake in-process HTTP
handler or a mock provider. If you want to verify the real `OpenAiCompatibleProvider` against an
actual OpenAI-compatible endpoint, do it manually:

*(shown in `bash` syntax — see [Configuring a real AI provider](#configuring-a-real-ai-provider)
above for the PowerShell/`cmd.exe` equivalents of the `export` lines if you're on Windows)*

```bash
export PIA_AI_PROVIDER=openai
export PIA_AI_API_KEY=sk-...      # your own credential — never commit this, never pass it as a CLI argument
export PIA_AI_MODEL=gpt-4o-mini   # or any model your endpoint serves
# export PIA_AI_ENDPOINT=...      # optional: Azure OpenAI / a local model server

# 1. A three-project fixture is the smallest realistic multi-project case (see CLAUDE.md Phase 8-3
#    for how to build one, or point at any real multi-project solution you have on disk).

# 2. Whole-system architecture interpretation:
dotnet run --project src/Pia.Cli -- interpret <path>

# 3. Architecture-level question (must reach the system-level path, never "not found"):
dotnet run --project src/Pia.Cli -- ask <path> "What is the dependency direction?"

# 4. Targeted dependency question (must resolve the named class):
dotnet run --project src/Pia.Cli -- ask <path> "What does <SomeClass> depend on?"

# 5. Full package, to see the interpretation embedded in the Software Architecture document:
dotnet run --project src/Pia.Cli -- package <path>
```

**What success looks like**: each command exits `0`; `interpret`'s "Architecture Overview" contains
real, evidence-cited observations (a direct project/class dependency should read as **Confirmed**; a
pattern label like "layered architecture" should read as **Inferred**, never Confirmed); the
architecture-level `ask` question is answered without a "not found"/target-resolution error; the
targeted `ask` question correctly names the class you asked about. **Your API key never appears in
any of this output** — only `[REDACTED]`/omitted where the key would be, and never in an error
message if something goes wrong.

**If it fails instead**: a bad key surfaces as an authentication warning inside the relevant
section's "Warnings"/"Unknowns" text (never a stack trace); an unreachable endpoint or timeout
degrades the same way. Either is expected, honest behavior, not a bug — the static analysis output
around it is never affected.

Do not commit any credential, and do not paste one into a shared terminal/chat session — set it only
in your own local shell environment for the duration of this manual check.

### Manual validation: local mode (opt-in, requires a local OpenAI-compatible server)

Automated tests never require Ollama, LM Studio, vLLM, or any other external local-model application —
they use a fake HTTP handler or a real `HttpListener` bound to loopback instead. If you have a real
local OpenAI-compatible runtime available, this procedure exercises the actual end-to-end path:

*(shown in `bash` syntax — see [Configuring a real AI provider](#configuring-a-real-ai-provider)
above for the PowerShell/`cmd.exe` equivalents of the `export` lines if you're on Windows)*

```bash
# 1. Start your local OpenAI-compatible model server (any runtime that exposes a
#    /v1/chat/completions route) and note its URL and the model name it serves.

# 2. Configure PIA for local mode — no API key needed unless your server requires one.
export PIA_AI_PROVIDER=local
export PIA_AI_MODEL=<your local model name>
export PIA_AI_ENDPOINT=<your local server's OpenAI-compatible endpoint URL>
# export PIA_AI_API_KEY=...   # only if your local server itself enforces a key

# 3. Analyze the sample project (static analysis only — no AI call yet):
dotnet run --project src/Pia.Cli -- analyze samples/OrderSystem

# 4. Run whole-system architecture interpretation against the local model:
dotnet run --project src/Pia.Cli -- interpret samples/OrderSystem

# 5. Ask an architecture-aware question:
dotnet run --project src/Pia.Cli -- ask samples/OrderSystem "What does OrderService depend on?"

# 6. Generate the Software Architecture document (embeds the same interpretation):
dotnet run --project src/Pia.Cli -- sa samples/OrderSystem
```

**What to confirm**: each command exits `0`; `interpret`/`sa` produce real prose from your local
model, not the offline "no validated interpretation available" placeholder; every claim still carries
a Confirmed/Inferred/Unknown status (a local model asserting something the Knowledge Graph doesn't
support should show up as Unknown, exactly like a remote model would — this is
`EvidenceValidator` running unconditionally, not something local mode can bypass); no API key (if you
set one) appears anywhere in the output; and no network request reaches anywhere other than the
`PIA_AI_ENDPOINT` you configured (a local server's own request log is the simplest way to confirm
this).

## Architecture

```
Project Source
      ↓
   Scanner (Pia.Scanner)
      ↓
   C# Analysis (Pia.Analyzers.CSharp, via Roslyn)      SQL Analysis (Pia.Analyzers.Sql, via ScriptDom)
      ↓                                                        ↓
   Dependency / Call Graph (Pia.Analysis.Graph)
      ↓
   Knowledge Graph (Pia.Analysis.Knowledge) — the authoritative fact graph
      ↓
   System Understanding (Pia.AI: StructuralDiscovery + AI interpretation, evidence-validated)
      ↓
   Documentation Generators (Pia.AI.Documentation.*) — 9 independent generators
      ↓
   Documentation Package (Pia.AI.Documentation — Phase 7-5)
      ↓
   Engineer
```

Control-flow evidence follows its own, narrower path that joins in only at the Documentation layer:

```
if/if-else Control-Flow Extraction (Pia.Analyzers.CSharp.ControlFlowExtractor)
      ↓
Knowledge Graph (ControlFlowNodes/ControlFlowEdges — kept structurally separate from Nodes/Edges)
      ↓
StructuralSystemModel (Pia.AI.SystemUnderstanding)
      ↓
Activity Diagram Generator
```

See `CLAUDE.md` for the complete, phase-by-phase implementation history and the specific design
rules each layer must never violate, and `Skill.md` for the original product specification.

## Repository layout

```
src/
  Pia.Core/               # Models, Interfaces, Configuration
  Pia.Scanner/            # File scanning, language/file-kind detection
  Pia.Analyzers.Roslyn/   # Shared C# parsing/compilation for the analyzers
  Pia.Analyzers.CSharp/   # C# analysis via Roslyn
  Pia.Analyzers.Sql/      # T-SQL analysis via ScriptDom
  Pia.Analysis.Graph/     # Dependency & call graph
  Pia.Analysis.Knowledge/ # The unified Knowledge Graph
  Pia.AI/                 # AI provider abstraction, evidence validation, Documentation generators
  Pia.AI.OpenAi/          # The real, HTTP-backed IAIProvider (OpenAI-compatible wire format)
  Pia.Cli/                # The `pia` command-line entry point
test/                     # One test project per src/ project, plus golden end-to-end fixtures
samples/OrderSystem/      # A small hand-built C#+SQL project used by the golden tests
```
