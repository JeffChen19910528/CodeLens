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
- Only one real AI provider (an OpenAI-compatible HTTP endpoint) ships; it is opt-in via
  environment variables and offline mode remains the default — see [AI architecture](#ai-architecture) below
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
- **Only one real AI provider ships** (an OpenAI-compatible HTTP endpoint); Anthropic/other vendor
  SDKs are not implemented.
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
oversight; use one of the two modes above instead.

## AI architecture

PIA's Knowledge Graph and every downstream document are fully generated by static analysis alone —
no AI provider is required to run any command. The provider abstraction (`Pia.AI.IAIProvider`) is
real and pluggable; a deterministic, network-free `MockAIProvider` is always available as the
offline fallback, and a real HTTP-backed provider (`Pia.AI.OpenAi.OpenAiCompatibleProvider`) can be
enabled by configuration (see below). Commands that use AI interpretation (`pia interpret`,
`pia processes`, `pia understand`, and the business-semantics sections of the Documentation Package)
run against whichever provider is active; with no provider configured they honestly report "no
validated interpretation available" rather than fabricating one. Regardless of which provider is
used, every AI-proposed claim is validated against the Knowledge Graph before being shown — a claim
citing evidence that doesn't exist is downgraded to Unknown, never silently trusted, and a provider
failure (timeout, HTTP error, malformed response) never crashes analysis — it degrades to the same
honest "unavailable" result with a warning explaining why.

### Configuring a real AI provider

Set these environment variables before running any AI-assisted command:

| Variable                 | Required | Description                                                                 |
|---------------------------|----------|------------------------------------------------------------------------------|
| `PIA_AI_PROVIDER`          | yes      | `openai` to enable the real provider. Unset (or `none`/`mock`) stays offline. |
| `PIA_AI_API_KEY`           | yes      | The API credential. **Never** pass this as a CLI argument — only an environment variable is read. |
| `PIA_AI_MODEL`             | yes      | The model name to request (e.g. `gpt-4o-mini`).                              |
| `PIA_AI_ENDPOINT`          | no       | Overrides the default `https://api.openai.com/v1/chat/completions` — point this at Azure OpenAI's OpenAI-compatible route or a local model server (Ollama, LM Studio, vLLM, ...) to use them instead, since they speak the same wire format. |
| `PIA_AI_TIMEOUT_SECONDS`   | no       | Per-request timeout in seconds (default 60).                                 |

```bash
export PIA_AI_PROVIDER=openai
export PIA_AI_API_KEY=sk-...
export PIA_AI_MODEL=gpt-4o-mini
dotnet run --project src/Pia.Cli -- interpret samples/OrderSystem
```

If `PIA_AI_PROVIDER=openai` is set but `PIA_AI_API_KEY` or `PIA_AI_MODEL` is missing, or the value is
unrecognized, PIA prints one warning line to stderr and continues in offline mode — it never fails
the command outright. The API key is never written to generated documentation, analysis JSON, logs,
or normal CLI output; it is sent only as the request's `Authorization: Bearer` header. A transient
provider failure (rate limit, 5xx) is retried up to 3 attempts total with a short bounded backoff;
authentication failures and other 4xx errors are never retried.

### Live smoke test (manual, opt-in only)

`dotnet test` never makes a real network call — every automated test uses a fake in-process HTTP
handler or a mock provider. If you want to verify the real `OpenAiCompatibleProvider` against an
actual OpenAI-compatible endpoint, do it manually:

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
