using System.Text.Json;
using System.Text.Json.Serialization;
using Pia.AI;
using Pia.AI.Ask;
using Pia.AI.BusinessProcess;
using Pia.AI.Context;
using Pia.AI.Documentation;
using Pia.AI.Documentation.BusinessAnalysis;
using Pia.AI.Documentation.BusinessFlow;
using Pia.AI.Documentation.Diagrams;
using Pia.AI.Documentation.SoftwareArchitecture;
using Pia.AI.Documentation.SoftwareDesign;
using Pia.AI.Explanation;
using Pia.AI.Interpretation;
using Pia.AI.Providers;
using Pia.AI.Reasoning;
using Pia.AI.SystemUnderstanding;
using Pia.Analyzers.CSharp;
using Pia.Analysis.Graph;
using Pia.Analysis.Knowledge;
using Pia.Cli;
using Pia.Core.Configuration;
using Pia.Core.IO;
using Pia.Core.Models;
using Pia.Scanner;
using SqlAnalyzer = Pia.Analyzers.Sql.SqlAnalyzer;

try
{
    // Without this, a non-ASCII OS-localized message (e.g. a Win32 path-validation error on a
    // non-English Windows locale) is written using the host console codepage instead of UTF-8,
    // rendering as mojibake in terminals (including redirected/piped output) that expect UTF-8.
    // Swallowed defensively: setting this can throw when there is no real console (e.g. certain
    // hosted/service environments) and failing here must never block normal CLI usage.
    Console.OutputEncoding = System.Text.Encoding.UTF8;
}
catch (IOException)
{
}

var JsonOptions = new JsonSerializerOptions
{
    WriteIndented = true,
    Converters = { new JsonStringEnumConverter() },
};

if (args.Length == 0)
{
    PrintUsage();
    return 1;
}

var command = args[0];

// The analyzed project is untrusted input and the parsers (Roslyn, ScriptDom) and our own walkers are
// recursive: a deeply left-nested expression (e.g. 20k chained `AND`/`+`) overflows the default 1 MB
// stack, and a .NET stack overflow cannot be caught — it kills the process. Run the command on a
// dedicated large-stack thread (virtual reservation only; pages are committed on demand).
const int WorkerStackBytes = 512 * 1024 * 1024;
var exitCode = 1;
var worker = new Thread(() => exitCode = Dispatch(), WorkerStackBytes);
worker.Start();
worker.Join();
return exitCode;

int Dispatch()
{
try
{
    return command switch
    {
        "help" or "--help" or "-h" or "-?" => Help(),
        "--version" or "-v" => PrintVersion(),
        "scan" => RunScan(args[1..]),
        "analyze" => RunAnalyze(args[1..]),
        "graph" => RunGraph(args[1..]),
        "context" => RunContext(args[1..]),
        "explain" => RunExplain(args[1..]),
        "ask" => RunAsk(args[1..]),
        "structure" => RunStructure(args[1..]),
        "interpret" => RunInterpret(args[1..]),
        "processes" => RunProcesses(args[1..]),
        "understand" => RunUnderstand(args[1..]),
        "document" => RunDocument(args[1..]),
        "sa" => RunSoftwareArchitecture(args[1..]),
        "sd" => RunSoftwareDesign(args[1..]),
        "flow" => RunBusinessFlow(args[1..]),
        "usecase" => RunUseCase(args[1..]),
        "rules" => RunBusinessRules(args[1..]),
        "sequence" => RunSequenceDiagrams(args[1..]),
        "erd" => RunErd(args[1..]),
        "activity" => RunActivity(args[1..]),
        "package" => RunPackage(args[1..]),
        _ => Unknown(command),
    };
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
{
    // A filesystem/argument-shaped failure (invalid output path, permission denied, a malformed
    // drive/UNC path, etc.) is a user-actionable error, never a raw stack trace — Phase 7-6 §10.
    Console.Error.WriteLine(Localization.Error(ex.Message));
    return 1;
}
}

int Unknown(string cmd)
{
    Console.Error.WriteLine(Localization.UnknownCommand(cmd));
    PrintUsage();
    return 1;
}

int Help()
{
    PrintUsage();
    return 0;
}

int PrintVersion()
{
    var version = System.Reflection.Assembly.GetExecutingAssembly()
        .GetName().Version?.ToString(3) ?? "unknown";
    Console.WriteLine(Localization.Version(version));
    return 0;
}

// Phase 8-1: every AI-assisted command asks for its provider through this single choke point.
// Real AI is additive — when PIA_AI_PROVIDER is not configured (or is misconfigured), every caller
// falls back to its own existing offlineResponder exactly as it did before this phase existed.
IAIProvider CreateProvider(Func<AIRequest, string> offlineResponder)
{
    var configured = AiProviderFactory.TryCreateConfiguredProvider(out var warning);
    if (warning is not null)
    {
        Console.Error.WriteLine(Localization.Warning(warning));
    }

    return configured ?? new MockAIProvider(offlineResponder);
}

void PrintUsage()
{
    if (Localization.IsChinese)
    {
        Console.WriteLine("PIA（Project Insight Analyzer）— 以證據為基礎的靜態分析與文件產生工具。");
        Console.WriteLine();
        Console.WriteLine("快速開始：分析一個不熟悉的專案，並一次產生完整文件套件");
        Console.WriteLine("（軟體架構、軟體設計、業務流程、使用案例、業務規則、循序圖、ERD、活動圖）：");
        Console.WriteLine();
        Console.WriteLine("    pia package <projectPath> --output <outputDir>");
        Console.WriteLine();
        Console.WriteLine("結果會寫入 <outputDir>/analysis/documentation-package.{txt,json}。");
        Console.WriteLine("下方每個指令都支援 --format text|json（預設 text），");
        Console.WriteLine("若只需要單一文件，也可以個別執行。");
        Console.WriteLine();
        Console.WriteLine("（提示：設定環境變數 PIA_LANG=zh-TW 可切換此說明文字為繁體中文；");
        Console.WriteLine("指令名稱與參數語法本身維持英文，因為它們是實際輸入到終端機的指令。）");
        Console.WriteLine();
    }
    else
    {
        Console.WriteLine("PIA (Project Insight Analyzer) - evidence-based static analysis & documentation.");
        Console.WriteLine();
        Console.WriteLine("Quick start: analyze an unfamiliar project and generate its complete");
        Console.WriteLine("documentation package (Software Architecture, Software Design, Business Flow,");
        Console.WriteLine("Use Case, Business Rules, Sequence Diagrams, ERD, Activity Diagrams) in one step:");
        Console.WriteLine();
        Console.WriteLine("    pia package <projectPath> --output <outputDir>");
        Console.WriteLine();
        Console.WriteLine("The result is written to <outputDir>/analysis/documentation-package.{txt,json}.");
        Console.WriteLine("Every command below also accepts --format text|json (default text) and can be");
        Console.WriteLine("run individually if only one artifact is needed.");
        Console.WriteLine();
        Console.WriteLine("(Tip: set PIA_LANG=zh-TW to show this help text in Traditional Chinese;");
        Console.WriteLine("command names and flag syntax below always stay in English.)");
        Console.WriteLine();
    }

    Console.WriteLine("Usage: pia scan <projectPath> [--output <outputDir>]");
    Console.WriteLine("       pia analyze <projectPath> [--output <outputDir>]");
    Console.WriteLine("       pia graph <projectPath> [--output <outputDir>]");
    Console.WriteLine("       pia context <projectPath> <targetNodeId> [--output <outputDir>]");
    Console.WriteLine("       pia explain <projectPath> <target> [--format text|json] [--output <outputDir>]");
    Console.WriteLine("       pia ask <projectPath> \"<question>\" [--format text|json] [--output <outputDir>]");
    Console.WriteLine("       pia structure <projectPath> [--format text|json] [--output <outputDir>]");
    Console.WriteLine("       pia interpret <projectPath> [--format text|json] [--output <outputDir>]");
    Console.WriteLine("       pia processes <projectPath> [--format text|json] [--output <outputDir>]");
    Console.WriteLine("       pia understand <projectPath> [--format text|json] [--output <outputDir>]");
    Console.WriteLine("       pia document <projectPath> [--format text|json] [--output <outputDir>]");
    Console.WriteLine("       pia sa <projectPath> [--format text|json] [--output <outputDir>]");
    Console.WriteLine("       pia sd <projectPath> [--format text|json] [--output <outputDir>]");
    Console.WriteLine("       pia flow <projectPath> [--format text|json] [--output <outputDir>]");
    Console.WriteLine("       pia usecase <projectPath> [--format text|json] [--output <outputDir>]");
    Console.WriteLine("       pia rules <projectPath> [--format text|json] [--output <outputDir>]");
    Console.WriteLine("       pia sequence <projectPath> [--format text|json] [--output <outputDir>]");
    Console.WriteLine("       pia erd <projectPath> [--format text|json] [--output <outputDir>]");
    Console.WriteLine("       pia activity <projectPath> [--format text|json] [--output <outputDir>]");
    Console.WriteLine("       pia package <projectPath> [--format text|json] [--output <outputDir>]");
    Console.WriteLine("       pia --version");
}

int RunScan(string[] scanArgs)
{
    if (!TryParseArgs(scanArgs, out var projectPath, out var outputDir))
    {
        return 1;
    }

    Console.WriteLine("Scanning Project...");

    var overview = new ProjectScanner().Scan(projectPath, new ScanOptions());
    PrintOverview(overview);

    Console.WriteLine();
    Console.WriteLine("Analysis completed.");

    if (outputDir is not null)
    {
        Directory.CreateDirectory(outputDir);
        var jsonPath = Path.Combine(outputDir, "project.json");
        WriteJson(jsonPath, overview);
        Console.WriteLine();
        Console.WriteLine($"Wrote {jsonPath}");
    }

    return 0;
}

int RunAnalyze(string[] analyzeArgs)
{
    if (!TryParseArgs(analyzeArgs, out var projectPath, out var outputDir))
    {
        return 1;
    }

    var (overview, csharpResult, sqlResult, graphResult, knowledgeGraph) = RunPipeline(projectPath);

    if (outputDir is not null)
    {
        var analysisDir = Path.Combine(outputDir, "analysis");
        Directory.CreateDirectory(analysisDir);
        WriteJson(Path.Combine(analysisDir, "project.json"), overview);
        WriteJson(Path.Combine(analysisDir, "csharp.json"), csharpResult);
        WriteJson(Path.Combine(analysisDir, "sql.json"), sqlResult);
        WriteJson(Path.Combine(analysisDir, "dependencies.json"), graphResult.Dependencies);
        WriteJson(Path.Combine(analysisDir, "callgraph.json"), new
        {
            graphResult.CallGraph,
            graphResult.References,
            graphResult.ExecutionPaths,
        });
        WriteJson(Path.Combine(analysisDir, "knowledge-graph.json"), knowledgeGraph);
        Console.WriteLine();
        Console.WriteLine($"Wrote {analysisDir}");
    }

    return 0;
}

int RunGraph(string[] graphArgs)
{
    if (!TryParseArgs(graphArgs, out var projectPath, out var outputDir))
    {
        return 1;
    }

    var (_, _, _, graphResult, knowledgeGraph) = RunPipeline(projectPath);

    outputDir ??= ".";
    var graphsDir = Path.Combine(outputDir, "graphs");
    Directory.CreateDirectory(graphsDir);

    File.WriteAllText(Path.Combine(graphsDir, "dependency.mmd"), MermaidWriter.WriteDependencyGraph(graphResult.Dependencies));
    File.WriteAllText(Path.Combine(graphsDir, "callgraph.mmd"), MermaidWriter.WriteCallGraph(graphResult.CallGraph));
    File.WriteAllText(Path.Combine(graphsDir, "execution-paths.mmd"), MermaidWriter.WriteExecutionPaths(graphResult.ExecutionPaths));
    File.WriteAllText(Path.Combine(graphsDir, "knowledge-graph.mmd"), MermaidWriter.WriteKnowledgeGraph(knowledgeGraph));

    Console.WriteLine();
    Console.WriteLine($"Wrote {graphsDir}");

    return 0;
}

int RunContext(string[] contextArgs)
{
    // <projectPath> <targetNodeId> [--output <dir>] — targetNodeId is a single argument (the
    // shell/caller is responsible for quoting an id containing spaces or parentheses).
    if (contextArgs.Length < 2)
    {
        Console.Error.WriteLine(Localization.MissingArgument("<projectPath> or <targetNodeId>"));
        PrintUsage();
        return 1;
    }

    var targetNodeId = contextArgs[1];
    var remaining = new[] { contextArgs[0] }.Concat(contextArgs[2..]).ToArray();

    if (!TryParseArgs(remaining, out var projectPath, out var outputDir))
    {
        return 1;
    }

    var (_, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine($"Building evidence context for '{targetNodeId}'...");

    var context = KnowledgeGraphContextBuilder.Build(knowledgeGraph, ContextRequest.ForNode(targetNodeId));

    Console.WriteLine();
    Console.WriteLine(context.Summary);
    Console.WriteLine($"Context nodes: {context.Nodes.Count}, edges: {context.Edges.Count}, paths: {context.Paths.Count}, evidence items: {context.Evidence.Count}");
    if (context.IsTruncated)
    {
        Console.WriteLine($"TRUNCATED: {context.TruncationReason}");
    }

    // Debug-only AI interpretation output — kept out of analysis/ (the authoritative static
    // analysis artifacts) so it can never be mistaken for a Knowledge Graph fact (Phase 6-2 §25).
    if (outputDir is not null)
    {
        var contextDir = Path.Combine(outputDir, "analysis", "ai-context");
        Directory.CreateDirectory(contextDir);
        var fileName = string.Concat(targetNodeId.Select(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_')) + ".json";
        var path = Path.Combine(contextDir, fileName);
        File.WriteAllText(path, EvidenceContextSerializer.ToJson(context));
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return 0;
}

int RunExplain(string[] explainArgs)
{
    // <projectPath> <target> [--format text|json] [--output <dir>] — target is a single argument
    // (the shell/caller is responsible for quoting a target containing spaces or parentheses).
    if (explainArgs.Length < 2)
    {
        Console.Error.WriteLine(Localization.MissingArgument("<projectPath> or <target>"));
        PrintUsage();
        return 1;
    }

    var target = explainArgs[1];
    var format = "text";
    string? outputDir = null;

    for (var i = 2; i < explainArgs.Length; i++)
    {
        if (explainArgs[i] == "--format" && i + 1 < explainArgs.Length)
        {
            format = explainArgs[++i];
        }
        else if (explainArgs[i] == "--output" && i + 1 < explainArgs.Length)
        {
            outputDir = explainArgs[++i];
        }
    }

    if (format is not ("text" or "json"))
    {
        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return 1;
    }

    var projectPath = explainArgs[0];
    if (!Directory.Exists(projectPath))
    {
        Console.Error.WriteLine(Localization.ProjectPathNotFound(projectPath));
        return 1;
    }

    var (_, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine($"Explaining '{target}'...");

    // Phase 8-1: uses a real provider when PIA_AI_PROVIDER is configured, otherwise falls back to
    // this deliberately honest offline placeholder rather than fabricating insight.
    var provider = CreateProvider(_ =>
        """{ "answer": "No AI provider is configured yet; only structural evidence is shown.", "conclusions": [] }""");
    var service = new SoftwareExplanationService(new AIReasoningEngine(provider));
    var result = service.ExplainAsync(knowledgeGraph, target).GetAwaiter().GetResult();

    var output = format == "json" ? ExplanationResultSerializer.ToJson(result) : ExplanationFormatter.Format(result);

    Console.WriteLine();
    Console.WriteLine(output);

    // Kept out of analysis/knowledge-graph.json and graphs/knowledge-graph.mmd — AI interpretation
    // output must never be mistaken for a static-analysis artifact (Phase 6-4 §21, §36).
    if (outputDir is not null)
    {
        var explanationsDir = Path.Combine(outputDir, "analysis", "ai-explanations");
        Directory.CreateDirectory(explanationsDir);
        var fileName = string.Concat(target.Select(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_'));
        var extension = format == "json" ? ".json" : ".txt";
        var path = Path.Combine(explanationsDir, fileName + extension);
        File.WriteAllText(path, output);
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return result.ResolutionStatus == TargetResolutionKind.Resolved ? 0 : 1;
}

int RunAsk(string[] askArgs)
{
    // <projectPath> "<question>" [--format text|json] [--output <dir>] — question is a single
    // argument (the shell/caller is responsible for quoting it).
    if (askArgs.Length < 2)
    {
        Console.Error.WriteLine(Localization.MissingArgument("<projectPath> or <question>"));
        PrintUsage();
        return 1;
    }

    var question = askArgs[1];
    var format = "text";
    string? outputDir = null;

    for (var i = 2; i < askArgs.Length; i++)
    {
        if (askArgs[i] == "--format" && i + 1 < askArgs.Length)
        {
            format = askArgs[++i];
        }
        else if (askArgs[i] == "--output" && i + 1 < askArgs.Length)
        {
            outputDir = askArgs[++i];
        }
    }

    if (format is not ("text" or "json"))
    {
        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return 1;
    }

    var projectPath = askArgs[0];
    if (!Directory.Exists(projectPath))
    {
        Console.Error.WriteLine(Localization.ProjectPathNotFound(projectPath));
        return 1;
    }

    var (_, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine($"Asking: \"{question}\"...");

    // Phase 8-1: same real-provider-when-configured, honest-placeholder-otherwise pattern as `pia explain`.
    var provider = CreateProvider(_ =>
        """{ "answer": "No AI provider is configured yet; only structural evidence is shown.", "conclusions": [] }""");
    var service = new SoftwareAskService(provider);
    var result = service.AskAsync(knowledgeGraph, question).GetAwaiter().GetResult();

    var output = format == "json" ? AskResultSerializer.ToJson(result) : AskFormatter.Format(result);

    Console.WriteLine();
    Console.WriteLine(output);

    // Kept out of analysis/knowledge-graph.json and graphs/knowledge-graph.mmd, same as `pia
    // explain` (Phase 6-5 §54) — AI interpretation output is never mixed with static analysis.
    if (outputDir is not null)
    {
        var answersDir = Path.Combine(outputDir, "analysis", "ai-answers");
        Directory.CreateDirectory(answersDir);
        var fileName = string.Concat(question.Select(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '-' ? c : '_'));
        if (fileName.Length > 80)
        {
            fileName = fileName[..80];
        }

        var extension = format == "json" ? ".json" : ".txt";
        var path = Path.Combine(answersDir, fileName + extension);
        File.WriteAllText(path, output);
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return result.ResolutionStatus == TargetResolutionKind.Resolved ? 0 : 1;
}

int RunStructure(string[] structureArgs)
{
    // <projectPath> [--format text|json] [--output <dir>] — deterministic only, never calls an AI provider.
    var format = "text";
    string? outputDir = null;

    for (var i = 1; i < structureArgs.Length; i++)
    {
        if (structureArgs[i] == "--format" && i + 1 < structureArgs.Length)
        {
            format = structureArgs[++i];
        }
        else if (structureArgs[i] == "--output" && i + 1 < structureArgs.Length)
        {
            outputDir = structureArgs[++i];
        }
    }

    if (format is not ("text" or "json"))
    {
        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return 1;
    }

    if (!TryParseArgs(structureArgs, out var projectPath, out _))
    {
        return 1;
    }

    var (overview, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine("Building system understanding (structural, no AI call)...");

    var understanding = SystemUnderstanding.FromKnowledgeGraph(knowledgeGraph, overview);
    var output = format == "json" ? SystemUnderstandingSerializer.ToJson(understanding) : SystemUnderstandingFormatter.Format(understanding);

    Console.WriteLine();
    Console.WriteLine(output);

    // Never touches analysis/knowledge-graph.json or graphs/knowledge-graph.mmd (Phase 6-6-1 §38).
    if (outputDir is not null)
    {
        var analysisDir = Path.Combine(outputDir, "analysis");
        Directory.CreateDirectory(analysisDir);
        var extension = format == "json" ? ".json" : ".txt";
        var path = Path.Combine(analysisDir, "system-understanding" + extension);
        File.WriteAllText(path, output);
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return 0;
}

int RunInterpret(string[] interpretArgs)
{
    // <projectPath> [--format text|json] [--output <dir>] — Phase 6-6-3 semantic interpretation.
    var format = "text";
    string? outputDir = null;

    for (var i = 1; i < interpretArgs.Length; i++)
    {
        if (interpretArgs[i] == "--format" && i + 1 < interpretArgs.Length)
        {
            format = interpretArgs[++i];
        }
        else if (interpretArgs[i] == "--output" && i + 1 < interpretArgs.Length)
        {
            outputDir = interpretArgs[++i];
        }
    }

    if (format is not ("text" or "json"))
    {
        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return 1;
    }

    if (!TryParseArgs(interpretArgs, out var projectPath, out _))
    {
        return 1;
    }

    var (overview, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine("Interpreting system purpose (AI layer over the Knowledge Graph)...");

    // No real AI provider is wired up yet — same deliberately honest placeholder as `pia explain`
    // and `pia ask`; MockAIProvider is used elsewhere for tests exercising real responses.
    var provider = CreateProvider(_ => """{ "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }""");
    var service = new SystemInterpretationService(provider);
    var result = service.InterpretAsync(knowledgeGraph, overview.ProjectRoot).GetAwaiter().GetResult();

    var output = format == "json" ? SystemInterpretationSerializer.ToJson(result) : SystemInterpretationFormatter.Format(result);

    Console.WriteLine();
    Console.WriteLine(output);

    // Kept out of analysis/knowledge-graph.json and analysis/system-understanding.json — semantic
    // interpretation is a separate, auditable layer over the structural facts (Phase 6-6-3 §50).
    if (outputDir is not null)
    {
        var analysisDir = Path.Combine(outputDir, "analysis");
        Directory.CreateDirectory(analysisDir);
        var extension = format == "json" ? ".json" : ".txt";
        var path = Path.Combine(analysisDir, "system-interpretation" + extension);
        File.WriteAllText(path, output);
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return 0;
}

int RunProcesses(string[] processesArgs)
{
    // <projectPath> [--format text|json] [--output <dir>] — Phase 6-6-4B business process interpretation.
    var format = "text";
    string? outputDir = null;

    for (var i = 1; i < processesArgs.Length; i++)
    {
        if (processesArgs[i] == "--format" && i + 1 < processesArgs.Length)
        {
            format = processesArgs[++i];
        }
        else if (processesArgs[i] == "--output" && i + 1 < processesArgs.Length)
        {
            outputDir = processesArgs[++i];
        }
    }

    if (format is not ("text" or "json"))
    {
        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return 1;
    }

    if (!TryParseArgs(processesArgs, out var projectPath, out _))
    {
        return 1;
    }

    var (overview, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine("Interpreting business processes (AI layer over execution paths)...");

    // No real AI provider is wired up yet — same deliberately honest placeholder as `pia interpret`.
    var provider = CreateProvider(_ => """{ "processes": [] }""");
    var service = new BusinessProcessInterpretationService(provider);
    var result = service.InterpretAsync(knowledgeGraph, overview.ProjectRoot).GetAwaiter().GetResult();

    var output = format == "json" ? BusinessProcessResultSerializer.ToJson(result) : BusinessProcessFormatter.Format(result);

    Console.WriteLine();
    Console.WriteLine(output);

    // Kept out of analysis/knowledge-graph.json, analysis/system-understanding.json, and
    // analysis/system-interpretation.json — process-level interpretation is its own separate,
    // auditable layer (Phase 6-6-4B §63).
    if (outputDir is not null)
    {
        var analysisDir = Path.Combine(outputDir, "analysis");
        Directory.CreateDirectory(analysisDir);
        var extension = format == "json" ? ".json" : ".txt";
        var path = Path.Combine(analysisDir, "business-processes" + extension);
        File.WriteAllText(path, output);
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return 0;
}

int RunUnderstand(string[] understandArgs)
{
    // <projectPath> [--format text|json] [--output <dir>] — Phase 6-6-5 unified system understanding.
    var format = "text";
    string? outputDir = null;

    for (var i = 1; i < understandArgs.Length; i++)
    {
        if (understandArgs[i] == "--format" && i + 1 < understandArgs.Length)
        {
            format = understandArgs[++i];
        }
        else if (understandArgs[i] == "--output" && i + 1 < understandArgs.Length)
        {
            outputDir = understandArgs[++i];
        }
    }

    if (format is not ("text" or "json"))
    {
        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return 1;
    }

    if (!TryParseArgs(understandArgs, out var projectPath, out _))
    {
        return 1;
    }

    var (overview, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine("Building unified system understanding (structure + AI interpretation + business processes)...");

    // No real AI provider is wired up yet — same deliberately honest placeholder as `pia interpret`
    // and `pia processes`. A bare "{}" is a valid, empty response for both response shapes.
    var provider = CreateProvider(_ => "{}");
    var service = new SystemUnderstandingService(provider);
    var result = service.UnderstandAsync(knowledgeGraph, overview).GetAwaiter().GetResult();

    var output = format == "json" ? SystemUnderstandingSerializer.ToJson(result) : SystemUnderstandingFormatter.FormatUnified(result);

    Console.WriteLine();
    Console.WriteLine(output);

    // Phase 6-6-5's preferred final artifact naming (§76/§77): this becomes the FINAL unified
    // system-understanding.{txt,json} — the structural-only `pia structure` artifact writes to the
    // same path (it is a structural-only instance of the same composed type), so whichever command
    // ran last determines what that file currently represents. It never touches
    // analysis/knowledge-graph.json, analysis/system-interpretation.json, or
    // analysis/business-processes.json — those remain separate, per-phase artifacts.
    if (outputDir is not null)
    {
        var analysisDir = Path.Combine(outputDir, "analysis");
        Directory.CreateDirectory(analysisDir);
        var extension = format == "json" ? ".json" : ".txt";
        var path = Path.Combine(analysisDir, "system-understanding" + extension);
        File.WriteAllText(path, output);
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return 0;
}

int RunDocument(string[] documentArgs)
{
    // <projectPath> [--format text|json] [--output <dir>] — Phase 7-1 document generation.
    var format = "text";
    string? outputDir = null;

    for (var i = 1; i < documentArgs.Length; i++)
    {
        if (documentArgs[i] == "--format" && i + 1 < documentArgs.Length)
        {
            format = documentArgs[++i];
        }
        else if (documentArgs[i] == "--output" && i + 1 < documentArgs.Length)
        {
            outputDir = documentArgs[++i];
        }
    }

    if (format is not ("text" or "json"))
    {
        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return 1;
    }

    if (!TryParseArgs(documentArgs, out var projectPath, out _))
    {
        return 1;
    }

    var (overview, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine("Building unified system understanding...");

    // Same deliberately honest no-provider placeholder as `pia understand` — the document
    // generator itself never calls IAIProvider at all (Phase 7-1's no-AI requirement); this only
    // determines whether the *underlying* SystemUnderstanding has real interpretation/process content.
    var provider = CreateProvider(_ => "{}");
    var understanding = new SystemUnderstandingService(provider).UnderstandAsync(knowledgeGraph, overview).GetAwaiter().GetResult();

    Console.WriteLine();
    Console.WriteLine("Generating document...");

    var result = DocumentGenerationService.Generate(understanding);

    var output = format == "json" ? DocumentSerializer.ToJson(result.Document) : DocumentFormatter.Format(result.Document);

    Console.WriteLine();
    Console.WriteLine(output);

    // Phase 7-1 §13: system-understanding.json keeps its Phase 6-6-5 meaning unchanged — this
    // command only ever reads it, never writes it. Its own output is a separate, clearly named pair
    // of files, never merged with analysis/knowledge-graph.json, analysis/system-interpretation.json,
    // or analysis/business-processes.json.
    if (outputDir is not null)
    {
        var analysisDir = Path.Combine(outputDir, "analysis");
        Directory.CreateDirectory(analysisDir);
        var extension = format == "json" ? ".json" : ".txt";
        var path = Path.Combine(analysisDir, "documentation" + extension);
        File.WriteAllText(path, output);
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return 0;
}

int RunSoftwareArchitecture(string[] saArgs)
{
    // <projectPath> [--format text|json] [--output <dir>] — Phase 7-2 Software Architecture Document.
    var format = "text";
    string? outputDir = null;

    for (var i = 1; i < saArgs.Length; i++)
    {
        if (saArgs[i] == "--format" && i + 1 < saArgs.Length)
        {
            format = saArgs[++i];
        }
        else if (saArgs[i] == "--output" && i + 1 < saArgs.Length)
        {
            outputDir = saArgs[++i];
        }
    }

    if (format is not ("text" or "json"))
    {
        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return 1;
    }

    if (!TryParseArgs(saArgs, out var projectPath, out _))
    {
        return 1;
    }

    var (overview, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine("Building unified system understanding...");

    // Same deliberately honest no-provider placeholder as `pia document`/`pia understand` — the SA
    // generator itself never calls IAIProvider at all (Phase 7-2's no-AI requirement); it still
    // produces a useful structural SA (system structure, components, dependencies, execution paths,
    // database architecture, business process summary, confirmed/inferred/unknown findings) even
    // when interpretation/business-process content is honestly empty.
    var provider = CreateProvider(_ => "{}");
    var understanding = new SystemUnderstandingService(provider).UnderstandAsync(knowledgeGraph, overview).GetAwaiter().GetResult();

    Console.WriteLine();
    Console.WriteLine("Generating Software Architecture Document...");

    var request = new DocumentGenerationRequest(Type: DocumentType.SoftwareArchitecture);
    var result = DocumentGenerationService.Generate(understanding, request, new SoftwareArchitectureDocumentGenerator());

    var output = format == "json" ? DocumentSerializer.ToJson(result.Document) : DocumentFormatter.Format(result.Document);

    Console.WriteLine();
    Console.WriteLine(output);

    // Phase 7-2 §CLI: a separate, clearly named artifact pair — never merged with
    // analysis/knowledge-graph.json, analysis/system-understanding.json, analysis/system-interpretation.json,
    // analysis/business-processes.json, or analysis/documentation.{txt,json}.
    if (outputDir is not null)
    {
        var analysisDir = Path.Combine(outputDir, "analysis");
        Directory.CreateDirectory(analysisDir);
        var extension = format == "json" ? ".json" : ".txt";
        var path = Path.Combine(analysisDir, "software-architecture" + extension);
        File.WriteAllText(path, output);
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return 0;
}

int RunSoftwareDesign(string[] sdArgs)
{
    // <projectPath> [--format text|json] [--output <dir>] — Phase 7-3 Software Design Document.
    var format = "text";
    string? outputDir = null;

    for (var i = 1; i < sdArgs.Length; i++)
    {
        if (sdArgs[i] == "--format" && i + 1 < sdArgs.Length)
        {
            format = sdArgs[++i];
        }
        else if (sdArgs[i] == "--output" && i + 1 < sdArgs.Length)
        {
            outputDir = sdArgs[++i];
        }
    }

    if (format is not ("text" or "json"))
    {
        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return 1;
    }

    if (!TryParseArgs(sdArgs, out var projectPath, out _))
    {
        return 1;
    }

    var (overview, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine("Building unified system understanding...");

    // Same deliberately honest no-provider placeholder as `pia sa`/`pia document`/`pia understand` —
    // the SD generator itself never calls IAIProvider at all (Phase 7-3's no-AI requirement); it
    // still produces a useful implementation-level design (types, methods, parameters, properties,
    // fields, dependencies, call relationships, SQL/database access, execution paths, database
    // relationships) even when interpretation/business-process content is honestly empty.
    var provider = CreateProvider(_ => "{}");
    var understanding = new SystemUnderstandingService(provider).UnderstandAsync(knowledgeGraph, overview).GetAwaiter().GetResult();

    Console.WriteLine();
    Console.WriteLine("Generating Software Design Document...");

    var request = new DocumentGenerationRequest(Type: DocumentType.SoftwareDesign);
    var result = DocumentGenerationService.Generate(understanding, request, new SoftwareDesignDocumentGenerator());

    var output = format == "json" ? DocumentSerializer.ToJson(result.Document) : DocumentFormatter.Format(result.Document);

    Console.WriteLine();
    Console.WriteLine(output);

    // Phase 7-3 §CLI: a separate, clearly named artifact pair — never merged with
    // analysis/knowledge-graph.json, analysis/system-understanding.json, analysis/system-interpretation.json,
    // analysis/business-processes.json, analysis/documentation.{txt,json}, or analysis/software-architecture.{txt,json}.
    if (outputDir is not null)
    {
        var analysisDir = Path.Combine(outputDir, "analysis");
        Directory.CreateDirectory(analysisDir);
        var extension = format == "json" ? ".json" : ".txt";
        var path = Path.Combine(analysisDir, "software-design" + extension);
        File.WriteAllText(path, output);
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return 0;
}

int RunBusinessFlow(string[] flowArgs)
{
    // <projectPath> [--format text|json] [--output <dir>] — Phase 7-4A Business Flow Document.
    var format = "text";
    string? outputDir = null;

    for (var i = 1; i < flowArgs.Length; i++)
    {
        if (flowArgs[i] == "--format" && i + 1 < flowArgs.Length)
        {
            format = flowArgs[++i];
        }
        else if (flowArgs[i] == "--output" && i + 1 < flowArgs.Length)
        {
            outputDir = flowArgs[++i];
        }
    }

    if (format is not ("text" or "json"))
    {
        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return 1;
    }

    if (!TryParseArgs(flowArgs, out var projectPath, out _))
    {
        return 1;
    }

    var (overview, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine("Building unified system understanding...");

    // Same deliberately honest no-provider placeholder as `pia sd`/`pia sa`/`pia document`/
    // `pia understand` — the Business Flow generator itself never calls IAIProvider at all (Phase
    // 7-4A's no-AI requirement). Without a real provider, BusinessProcessResult.Processes is
    // honestly empty, so this reports "no validated business process is currently available"
    // rather than fabricating one.
    var provider = CreateProvider(_ => "{}");
    var understanding = new SystemUnderstandingService(provider).UnderstandAsync(knowledgeGraph, overview).GetAwaiter().GetResult();

    Console.WriteLine();
    Console.WriteLine("Generating Business Flow Document...");

    var request = new DocumentGenerationRequest(Type: DocumentType.BusinessFlow);
    var result = DocumentGenerationService.Generate(understanding, request, new BusinessFlowDocumentGenerator());

    var output = format == "json" ? DocumentSerializer.ToJson(result.Document) : DocumentFormatter.Format(result.Document);

    Console.WriteLine();
    Console.WriteLine(output);

    // Phase 7-4A §CLI: a separate, clearly named artifact pair — never merged with
    // analysis/knowledge-graph.json, analysis/system-understanding.json, analysis/system-interpretation.json,
    // analysis/business-processes.json, analysis/documentation.{txt,json}, analysis/software-architecture.{txt,json},
    // or analysis/software-design.{txt,json}.
    if (outputDir is not null)
    {
        var analysisDir = Path.Combine(outputDir, "analysis");
        Directory.CreateDirectory(analysisDir);
        var extension = format == "json" ? ".json" : ".txt";
        var path = Path.Combine(analysisDir, "business-flow" + extension);
        File.WriteAllText(path, output);
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return 0;
}

int RunUseCase(string[] useCaseArgs)
{
    // <projectPath> [--format text|json] [--output <dir>] — Phase 7-4B Use Case Document.
    var format = "text";
    string? outputDir = null;

    for (var i = 1; i < useCaseArgs.Length; i++)
    {
        if (useCaseArgs[i] == "--format" && i + 1 < useCaseArgs.Length)
        {
            format = useCaseArgs[++i];
        }
        else if (useCaseArgs[i] == "--output" && i + 1 < useCaseArgs.Length)
        {
            outputDir = useCaseArgs[++i];
        }
    }

    if (format is not ("text" or "json"))
    {
        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return 1;
    }

    if (!TryParseArgs(useCaseArgs, out var projectPath, out _))
    {
        return 1;
    }

    var (overview, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine("Building unified system understanding...");

    // Same deliberately honest no-provider placeholder as `pia flow`/`pia sd`/`pia sa`/
    // `pia document`/`pia understand` — the Use Case generator itself never calls IAIProvider at
    // all (Phase 7-4B's no-AI requirement). Without a real provider, BusinessProcessResult.Processes
    // is honestly empty, so this reports zero use cases (and the one Unknown Actor) rather than
    // fabricating anything.
    var provider = CreateProvider(_ => "{}");
    var understanding = new SystemUnderstandingService(provider).UnderstandAsync(knowledgeGraph, overview).GetAwaiter().GetResult();

    Console.WriteLine();
    Console.WriteLine("Generating Use Case Document...");

    var request = new DocumentGenerationRequest(Type: DocumentType.UseCase);
    var result = DocumentGenerationService.Generate(understanding, request, new UseCaseDocumentGenerator());

    var output = format == "json" ? DocumentSerializer.ToJson(result.Document) : DocumentFormatter.Format(result.Document);

    Console.WriteLine();
    Console.WriteLine(output);

    // Phase 7-4B §CLI: a separate, clearly named artifact pair — never merged with
    // analysis/knowledge-graph.json, analysis/system-understanding.json, analysis/system-interpretation.json,
    // analysis/business-processes.json, analysis/documentation.{txt,json}, analysis/software-architecture.{txt,json},
    // analysis/software-design.{txt,json}, or analysis/business-flow.{txt,json}.
    if (outputDir is not null)
    {
        var analysisDir = Path.Combine(outputDir, "analysis");
        Directory.CreateDirectory(analysisDir);
        var extension = format == "json" ? ".json" : ".txt";
        var path = Path.Combine(analysisDir, "use-cases" + extension);
        File.WriteAllText(path, output);
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return 0;
}

int RunBusinessRules(string[] rulesArgs)
{
    // <projectPath> [--format text|json] [--output <dir>] — Phase 7-4C Business Rule Document.
    var format = "text";
    string? outputDir = null;

    for (var i = 1; i < rulesArgs.Length; i++)
    {
        if (rulesArgs[i] == "--format" && i + 1 < rulesArgs.Length)
        {
            format = rulesArgs[++i];
        }
        else if (rulesArgs[i] == "--output" && i + 1 < rulesArgs.Length)
        {
            outputDir = rulesArgs[++i];
        }
    }

    if (format is not ("text" or "json"))
    {
        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return 1;
    }

    if (!TryParseArgs(rulesArgs, out var projectPath, out _))
    {
        return 1;
    }

    var (overview, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine("Building unified system understanding...");

    // Same deliberately honest no-provider placeholder as every other Documentation command —
    // BusinessRuleDocumentGenerator itself never calls IAIProvider at all (Phase 7-4C's no-AI
    // requirement). Without a real provider, BusinessProcessResult.Processes is honestly empty, so
    // this reports zero business rule candidates rather than fabricating anything.
    var provider = CreateProvider(_ => "{}");
    var understanding = new SystemUnderstandingService(provider).UnderstandAsync(knowledgeGraph, overview).GetAwaiter().GetResult();

    Console.WriteLine();
    Console.WriteLine("Generating Business Rule Document...");

    var request = new DocumentGenerationRequest(Type: DocumentType.BusinessRule);
    var result = DocumentGenerationService.Generate(understanding, request, new BusinessRuleDocumentGenerator());

    var output = format == "json" ? DocumentSerializer.ToJson(result.Document) : DocumentFormatter.Format(result.Document);

    Console.WriteLine();
    Console.WriteLine(output);

    // Phase 7-4C §CLI: a separate, clearly named artifact pair — never merged with any prior
    // phase's output (analysis/knowledge-graph.json, analysis/system-understanding.json,
    // analysis/system-interpretation.json, analysis/business-processes.json,
    // analysis/documentation.{txt,json}, analysis/software-architecture.{txt,json},
    // analysis/software-design.{txt,json}, analysis/business-flow.{txt,json}, analysis/use-cases.{txt,json}).
    if (outputDir is not null)
    {
        var analysisDir = Path.Combine(outputDir, "analysis");
        Directory.CreateDirectory(analysisDir);
        var extension = format == "json" ? ".json" : ".txt";
        var path = Path.Combine(analysisDir, "business-rules" + extension);
        File.WriteAllText(path, output);
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return 0;
}

int RunSequenceDiagrams(string[] sequenceArgs)
{
    // <projectPath> [--format text|json] [--output <dir>] — Phase 7-4D-1 Sequence Diagram Document.
    var format = "text";
    string? outputDir = null;

    for (var i = 1; i < sequenceArgs.Length; i++)
    {
        if (sequenceArgs[i] == "--format" && i + 1 < sequenceArgs.Length)
        {
            format = sequenceArgs[++i];
        }
        else if (sequenceArgs[i] == "--output" && i + 1 < sequenceArgs.Length)
        {
            outputDir = sequenceArgs[++i];
        }
    }

    if (format is not ("text" or "json"))
    {
        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return 1;
    }

    if (!TryParseArgs(sequenceArgs, out var projectPath, out _))
    {
        return 1;
    }

    var (overview, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine("Building unified system understanding...");

    // Same deliberately honest no-provider placeholder as every other Documentation command —
    // SequenceDiagramDocumentGenerator itself never calls IAIProvider at all (Phase 7-4D-1's no-AI
    // requirement). Without a real provider, BusinessProcessResult.Processes is honestly empty, so
    // this reports zero sequence diagrams rather than fabricating anything.
    var provider = CreateProvider(_ => "{}");
    var understanding = new SystemUnderstandingService(provider).UnderstandAsync(knowledgeGraph, overview).GetAwaiter().GetResult();

    Console.WriteLine();
    Console.WriteLine("Generating Sequence Diagram Document...");

    var request = new DocumentGenerationRequest(Type: DocumentType.SequenceDiagram);
    var result = DocumentGenerationService.Generate(understanding, request, new SequenceDiagramDocumentGenerator());

    var output = format == "json" ? DocumentSerializer.ToJson(result.Document) : DocumentFormatter.Format(result.Document);

    Console.WriteLine();
    Console.WriteLine(output);

    // Phase 7-4D-1 §CLI: a separate, clearly named artifact pair — never merged with any prior
    // phase's output (analysis/knowledge-graph.json, analysis/system-understanding.json,
    // analysis/system-interpretation.json, analysis/business-processes.json,
    // analysis/documentation.{txt,json}, analysis/software-architecture.{txt,json},
    // analysis/software-design.{txt,json}, analysis/business-flow.{txt,json},
    // analysis/use-cases.{txt,json}, analysis/business-rules.{txt,json}).
    if (outputDir is not null)
    {
        var analysisDir = Path.Combine(outputDir, "analysis");
        Directory.CreateDirectory(analysisDir);
        var extension = format == "json" ? ".json" : ".txt";
        var path = Path.Combine(analysisDir, "sequence-diagrams" + extension);
        File.WriteAllText(path, output);
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return 0;
}

int RunErd(string[] erdArgs)
{
    // <projectPath> [--format text|json] [--output <dir>] — Phase 7-4D-2 Entity Relationship Diagram Document.
    var format = "text";
    string? outputDir = null;

    for (var i = 1; i < erdArgs.Length; i++)
    {
        if (erdArgs[i] == "--format" && i + 1 < erdArgs.Length)
        {
            format = erdArgs[++i];
        }
        else if (erdArgs[i] == "--output" && i + 1 < erdArgs.Length)
        {
            outputDir = erdArgs[++i];
        }
    }

    if (format is not ("text" or "json"))
    {
        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return 1;
    }

    if (!TryParseArgs(erdArgs, out var projectPath, out _))
    {
        return 1;
    }

    var (overview, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine("Building unified system understanding...");

    // Same deliberately honest no-provider placeholder as every other Documentation command —
    // ErdDocumentGenerator itself never calls IAIProvider at all (Phase 7-4D-2's no-AI requirement).
    // Unlike the other diagram/business-analysis commands, the ERD is derived purely from database
    // evidence (DatabaseObjects/ForeignKeys/DatabaseAccess), so it does not depend on
    // BusinessProcessResult being non-empty — only the "Related Business Processes" section does.
    var provider = CreateProvider(_ => "{}");
    var understanding = new SystemUnderstandingService(provider).UnderstandAsync(knowledgeGraph, overview).GetAwaiter().GetResult();

    Console.WriteLine();
    Console.WriteLine("Generating Entity Relationship Diagram Document...");

    var request = new DocumentGenerationRequest(Type: DocumentType.EntityRelationshipDiagram);
    var result = DocumentGenerationService.Generate(understanding, request, new ErdDocumentGenerator());

    var output = format == "json" ? DocumentSerializer.ToJson(result.Document) : DocumentFormatter.Format(result.Document);

    Console.WriteLine();
    Console.WriteLine(output);

    // Phase 7-4D-2 §CLI: a separate, clearly named artifact pair — never merged with any prior
    // phase's output (analysis/knowledge-graph.json, analysis/system-understanding.json,
    // analysis/system-interpretation.json, analysis/business-processes.json,
    // analysis/documentation.{txt,json}, analysis/software-architecture.{txt,json},
    // analysis/software-design.{txt,json}, analysis/business-flow.{txt,json},
    // analysis/use-cases.{txt,json}, analysis/business-rules.{txt,json},
    // analysis/sequence-diagrams.{txt,json}).
    if (outputDir is not null)
    {
        var analysisDir = Path.Combine(outputDir, "analysis");
        Directory.CreateDirectory(analysisDir);
        var extension = format == "json" ? ".json" : ".txt";
        var path = Path.Combine(analysisDir, "erd" + extension);
        File.WriteAllText(path, output);
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return 0;
}

int RunActivity(string[] activityArgs)
{
    // <projectPath> [--format text|json] [--output <dir>] — Phase 7-4D-3C Activity Diagram Document.
    var format = "text";
    string? outputDir = null;

    for (var i = 1; i < activityArgs.Length; i++)
    {
        if (activityArgs[i] == "--format" && i + 1 < activityArgs.Length)
        {
            format = activityArgs[++i];
        }
        else if (activityArgs[i] == "--output" && i + 1 < activityArgs.Length)
        {
            outputDir = activityArgs[++i];
        }
    }

    if (format is not ("text" or "json"))
    {
        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return 1;
    }

    if (!TryParseArgs(activityArgs, out var projectPath, out _))
    {
        return 1;
    }

    var (overview, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine("Building unified system understanding...");

    // Same deliberately honest no-provider placeholder as every other Documentation command —
    // ActivityDiagramDocumentGenerator itself never calls IAIProvider at all (Phase 7-4D-3C's no-AI
    // requirement). Its content depends only on StructuralSystemModel.ControlFlowNodes/ControlFlowEdges,
    // which exist regardless of whether any AI provider ever ran.
    var provider = CreateProvider(_ => "{}");
    var understanding = new SystemUnderstandingService(provider).UnderstandAsync(knowledgeGraph, overview).GetAwaiter().GetResult();

    Console.WriteLine();
    Console.WriteLine("Generating Activity Diagram Document...");

    var request = new DocumentGenerationRequest(Type: DocumentType.ActivityDiagram);
    var result = DocumentGenerationService.Generate(understanding, request, new ActivityDiagramDocumentGenerator());

    var output = format == "json" ? DocumentSerializer.ToJson(result.Document) : DocumentFormatter.Format(result.Document);

    Console.WriteLine();
    Console.WriteLine(output);

    // Phase 7-4D-3C §CLI: a separate, clearly named artifact pair — never merged with any prior
    // phase's output (analysis/knowledge-graph.json, analysis/system-understanding.json,
    // analysis/system-interpretation.json, analysis/business-processes.json,
    // analysis/documentation.{txt,json}, analysis/software-architecture.{txt,json},
    // analysis/software-design.{txt,json}, analysis/business-flow.{txt,json},
    // analysis/use-cases.{txt,json}, analysis/business-rules.{txt,json},
    // analysis/sequence-diagrams.{txt,json}, analysis/erd.{txt,json}).
    if (outputDir is not null)
    {
        var analysisDir = Path.Combine(outputDir, "analysis");
        Directory.CreateDirectory(analysisDir);
        var extension = format == "json" ? ".json" : ".txt";
        var path = Path.Combine(analysisDir, "activity-diagrams" + extension);
        File.WriteAllText(path, output);
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return 0;
}

int RunPackage(string[] packageArgs)
{
    // <projectPath> [--format text|json] [--output <dir>] — Phase 7-5 Documentation Package: every
    // Phase 7-4 document, generated from one shared SystemUnderstanding, bundled together.
    var format = "text";
    string? outputDir = null;

    for (var i = 1; i < packageArgs.Length; i++)
    {
        if (packageArgs[i] == "--format" && i + 1 < packageArgs.Length)
        {
            format = packageArgs[++i];
        }
        else if (packageArgs[i] == "--output" && i + 1 < packageArgs.Length)
        {
            outputDir = packageArgs[++i];
        }
    }

    if (format is not ("text" or "json"))
    {
        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return 1;
    }

    if (!TryParseArgs(packageArgs, out var projectPath, out _))
    {
        return 1;
    }

    var (overview, _, _, _, knowledgeGraph) = RunPipeline(projectPath);

    Console.WriteLine();
    Console.WriteLine("Building unified system understanding...");

    // Same deliberately honest no-provider placeholder as every other Documentation command — every
    // generator inside the package runs exactly as its own standalone `pia <doc>` command would.
    var provider = CreateProvider(_ => "{}");
    var understanding = new SystemUnderstandingService(provider).UnderstandAsync(knowledgeGraph, overview).GetAwaiter().GetResult();

    Console.WriteLine();
    Console.WriteLine("Generating Documentation Package...");

    var package = DocumentationPackageBuilder.Build(understanding);
    var output = format == "json" ? DocumentationPackageSerializer.ToJson(package) : DocumentationPackageFormatter.Format(package);

    Console.WriteLine();
    Console.WriteLine(output);

    // Phase 7-5 §CLI: a separate, clearly named artifact pair — never merged with any individual
    // generator's own output (analysis/documentation.{txt,json}, analysis/software-architecture.{txt,json},
    // analysis/software-design.{txt,json}, analysis/business-flow.{txt,json}, analysis/use-cases.{txt,json},
    // analysis/business-rules.{txt,json}, analysis/sequence-diagrams.{txt,json}, analysis/erd.{txt,json},
    // analysis/activity-diagrams.{txt,json}) — those individual commands remain fully functional and
    // unchanged; this command only additionally bundles the same generators' output together.
    if (outputDir is not null)
    {
        var analysisDir = Path.Combine(outputDir, "analysis");
        Directory.CreateDirectory(analysisDir);
        var extension = format == "json" ? ".json" : ".txt";
        var path = Path.Combine(analysisDir, "documentation-package" + extension);
        File.WriteAllText(path, output);
        Console.WriteLine();
        Console.WriteLine($"Wrote {path}");
    }

    return 0;
}

(ProjectOverview Overview, CodeAnalysisResult CSharp, SqlAnalysisResult Sql, GraphAnalysisResult Graph, KnowledgeGraph Knowledge) RunPipeline(string projectPath)
{
    Console.WriteLine("Scanning Project...");

    var fullProjectRoot = Path.GetFullPath(projectPath);
    var overview = new ProjectScanner().Scan(fullProjectRoot, new ScanOptions());
    PrintOverview(overview);

    var csharpFiles = overview.Files
        .Where(f => f.Category == FileCategory.SourceCode && f.Language == "C#")
        .Select(f => f.RelativePath)
        .ToList();

    Console.WriteLine();
    Console.WriteLine("Analyzing C#...");

    var csharpResult = new CSharpAnalyzer().Analyze(fullProjectRoot, csharpFiles);

    Console.WriteLine();
    Console.WriteLine($"C# files analyzed: {csharpFiles.Count}");
    Console.WriteLine($"Namespaces:        {csharpResult.Namespaces.Count}");
    Console.WriteLine($"Types:             {csharpResult.Types.Count}");
    Console.WriteLine($"  Classes:           {csharpResult.Types.Count(t => t.Kind == TypeKind.Class)}");
    Console.WriteLine($"  Interfaces:        {csharpResult.Types.Count(t => t.Kind == TypeKind.Interface)}");
    Console.WriteLine($"  Structs:           {csharpResult.Types.Count(t => t.Kind == TypeKind.Struct)}");
    Console.WriteLine($"  Enums:             {csharpResult.Types.Count(t => t.Kind == TypeKind.Enum)}");
    Console.WriteLine($"Methods:           {csharpResult.Methods.Count} (constructors: {csharpResult.Methods.Count(m => m.IsConstructor)}, async: {csharpResult.Methods.Count(m => m.IsAsync)})");
    Console.WriteLine($"Properties:        {csharpResult.Properties.Count}");
    Console.WriteLine($"Fields:            {csharpResult.Fields.Count}");
    Console.WriteLine($"Invocations:       {csharpResult.Invocations.Count} (resolved: {csharpResult.Invocations.Count(i => i.TargetMethodId is not null)})");

    var sqlFiles = overview.Files
        .Where(f => f.Category == FileCategory.DatabaseScript && f.Language == "SQL")
        .Select(f => f.RelativePath)
        .ToList();

    Console.WriteLine();
    Console.WriteLine("Analyzing SQL...");

    var sqlResult = new SqlAnalyzer().Analyze(fullProjectRoot, sqlFiles, csharpFiles);

    Console.WriteLine();
    Console.WriteLine($"SQL files analyzed: {sqlFiles.Count}");
    Console.WriteLine($"SQL statements:     {sqlResult.Statements.Count}");
    Console.WriteLine($"  SELECT:             {sqlResult.Statements.Count(s => s.Operation == SqlOperationKind.Select)}");
    Console.WriteLine($"  INSERT:             {sqlResult.Statements.Count(s => s.Operation == SqlOperationKind.Insert)}");
    Console.WriteLine($"  UPDATE:             {sqlResult.Statements.Count(s => s.Operation == SqlOperationKind.Update)}");
    Console.WriteLine($"  DELETE:             {sqlResult.Statements.Count(s => s.Operation == SqlOperationKind.Delete)}");
    Console.WriteLine($"  MERGE:              {sqlResult.Statements.Count(s => s.Operation == SqlOperationKind.Merge)}");
    Console.WriteLine($"  EXECUTE:            {sqlResult.Statements.Count(s => s.Operation == SqlOperationKind.Execute)}");
    Console.WriteLine($"Dynamic/unresolved: {sqlResult.Statements.Count(s => s.IsDynamic)}");
    Console.WriteLine($"Database objects:   {sqlResult.DatabaseObjects.Count}");
    Console.WriteLine($"  Tables:             {sqlResult.DatabaseObjects.Count(o => o.Kind == DatabaseObjectKind.Table)}");
    Console.WriteLine($"  Views:              {sqlResult.DatabaseObjects.Count(o => o.Kind == DatabaseObjectKind.View)}");
    Console.WriteLine($"  Stored procedures:  {sqlResult.DatabaseObjects.Count(o => o.Kind == DatabaseObjectKind.StoredProcedure)}");
    Console.WriteLine($"  Functions:          {sqlResult.DatabaseObjects.Count(o => o.Kind == DatabaseObjectKind.Function)}");
    Console.WriteLine($"  Triggers:           {sqlResult.DatabaseObjects.Count(o => o.Kind == DatabaseObjectKind.Trigger)}");
    Console.WriteLine($"Relationships (FK): {sqlResult.Relationships.Count}");
    Console.WriteLine($"ORM accesses:       {sqlResult.OrmAccesses.Count}");

    Console.WriteLine();
    Console.WriteLine("Building dependency & call graph...");

    var graphResult = GraphBuilder.Build(csharpResult, sqlResult);

    Console.WriteLine();
    Console.WriteLine($"Dependency edges:   {graphResult.Dependencies.Edges.Count} ({graphResult.Dependencies.Nodes.Count} types)");
    Console.WriteLine($"Call graph nodes:   {graphResult.CallGraph.Nodes.Count}");
    Console.WriteLine($"Call graph edges:   {graphResult.CallGraph.Edges.Count} (unresolved: {graphResult.CallGraph.Edges.Count(e => e.ResolutionStatus == ResolutionStatus.Unresolved)})");
    Console.WriteLine($"SQL linkages:       {graphResult.References.Count(r => r.Kind == AnalysisRelationshipKind.ExecutesSql)}");
    Console.WriteLine($"Table linkages:     {graphResult.References.Count(r => r.Kind is AnalysisRelationshipKind.Reads or AnalysisRelationshipKind.Writes)}");
    Console.WriteLine($"Execution paths:    {graphResult.ExecutionPaths.Count}");

    Console.WriteLine();
    Console.WriteLine("Discovering project/solution structure...");

    var solution = SolutionDiscovery.Discover(overview.Files, relativePath => SafeSourceReader.ReadOrEmpty(Path.Combine(fullProjectRoot, relativePath), relativePath));

    if (solution.Projects.Count > 0)
    {
        Console.WriteLine($"Projects discovered: {solution.Projects.Count}" + (solution.Name is not null ? $" (solution: {solution.Name})" : string.Empty));
        foreach (var project in solution.Projects)
        {
            Console.WriteLine($"  {project.Id}" + (project.ProjectReferenceIds.Count > 0 ? $" -> {string.Join(", ", project.ProjectReferenceIds)}" : string.Empty));
        }
    }
    else
    {
        Console.WriteLine("Projects discovered: 0 (single flat scope; no .csproj found)");
    }

    foreach (var warning in solution.Warnings)
    {
        Console.WriteLine($"  {Localization.Warning(warning)}");
    }

    Console.WriteLine();
    Console.WriteLine("Building knowledge graph...");

    var knowledgeGraph = KnowledgeGraphBuilder.Build(overview, csharpResult, sqlResult, graphResult, solution);

    Console.WriteLine();
    Console.WriteLine($"Knowledge graph nodes: {knowledgeGraph.Nodes.Count}");
    foreach (var group in knowledgeGraph.Nodes.GroupBy(n => n.Kind).OrderByDescending(g => g.Count()))
    {
        Console.WriteLine($"  {group.Key,-16} {group.Count()}");
    }

    Console.WriteLine($"Knowledge graph edges: {knowledgeGraph.Edges.Count} (unresolved: {knowledgeGraph.Edges.Count(e => e.ResolutionStatus == ResolutionStatus.Unresolved)})");
    foreach (var group in knowledgeGraph.Edges.GroupBy(e => e.Kind).OrderByDescending(g => g.Count()))
    {
        Console.WriteLine($"  {group.Key,-16} {group.Count()}");
    }

    var evidenced = knowledgeGraph.Nodes.Count(n => n.Evidence is not null);
    Console.WriteLine($"Evidence coverage:  {evidenced}/{knowledgeGraph.Nodes.Count} nodes ({(knowledgeGraph.Nodes.Count == 0 ? 0 : evidenced * 100 / knowledgeGraph.Nodes.Count)}%)");
    Console.WriteLine("Confidence distribution (edges): " + string.Join(", ",
        knowledgeGraph.Edges.GroupBy(e => e.Confidence).OrderByDescending(g => g.Key).Select(g => $"{g.Key}={g.Count()}")));

    Console.WriteLine();
    Console.WriteLine("Analysis completed.");

    return (overview, csharpResult, sqlResult, graphResult, knowledgeGraph);
}

bool TryParseArgs(string[] commandArgs, out string projectPath, out string? outputDir)
{
    projectPath = string.Empty;
    outputDir = null;

    if (commandArgs.Length == 0)
    {
        Console.Error.WriteLine(Localization.MissingArgument("<projectPath>"));
        PrintUsage();
        return false;
    }

    projectPath = commandArgs[0];

    for (var i = 1; i < commandArgs.Length; i++)
    {
        if (commandArgs[i] == "--output" && i + 1 < commandArgs.Length)
        {
            outputDir = commandArgs[++i];
        }
    }

    // Phase 8-3: pointing at a .sln/.slnx/.csproj file directly is equivalent to pointing at its
    // containing directory — the smallest additive change to accept "solution path" or "project
    // path" alongside the existing "directory path" without any new flag or command.
    if (!Directory.Exists(projectPath) && File.Exists(projectPath) &&
        (projectPath.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) ||
         projectPath.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase) ||
         projectPath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)))
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(projectPath));
        projectPath = string.IsNullOrEmpty(directory) ? "." : directory;
    }

    if (!Directory.Exists(projectPath))
    {
        Console.Error.WriteLine(Localization.ProjectPathNotFound(projectPath));
        return false;
    }

    return true;
}

void PrintOverview(ProjectOverview overview)
{
    Console.WriteLine();
    Console.WriteLine($"Files:     {overview.TotalFileCount}");
    Console.WriteLine($"Source:    {overview.SourceFileCount}");
    Console.WriteLine($"Tests:     {overview.TestFileCount}");
    Console.WriteLine($"Languages: {string.Join(", ", overview.Languages)}");
}

void WriteJson<T>(string path, T value) =>
    File.WriteAllText(path, JsonSerializer.Serialize(value, JsonOptions));
