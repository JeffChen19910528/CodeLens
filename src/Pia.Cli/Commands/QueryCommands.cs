using Pia.AI.Ask;
using Pia.AI.Explanation;
using Pia.AI.Reasoning;
using Pia.Core.Models;

namespace Pia.Cli.Commands;

/// <summary><c>explain</c> and <c>ask</c>: one free-text subject, answered by the AI layer over the Knowledge Graph.</summary>
internal static class QueryCommands
{
    private const string OfflineAnswer =
        """{ "answer": "No AI provider is configured yet; only structural evidence is shown.", "conclusions": [] }""";

    private const int MaxAnswerFileNameLength = 80;

    public static int Explain(string[] args) => Run(
        args, "<projectPath> or <target>", "ai-explanations",
        target => $"Explaining '{target}'...",
        CliOutput.SafeFileName,
        (graph, target, format) =>
        {
            var service = new SoftwareExplanationService(new AIReasoningEngine(AiProviders.Create(OfflineAnswer)));
            var result = service.ExplainAsync(graph, target).GetAwaiter().GetResult();
            var output = format == "json" ? ExplanationResultSerializer.ToJson(result) : ExplanationFormatter.Format(result);
            return (output, result.ResolutionStatus);
        });

    public static int Ask(string[] args) => Run(
        args, "<projectPath> or <question>", "ai-answers",
        question => $"Asking: \"{question}\"...",
        question =>
        {
            var name = CliOutput.SafeFileName(question);
            return name.Length > MaxAnswerFileNameLength ? name[..MaxAnswerFileNameLength] : name;
        },
        (graph, question, format) =>
        {
            var service = new SoftwareAskService(AiProviders.Create(OfflineAnswer));
            var result = service.AskAsync(graph, question).GetAwaiter().GetResult();
            var output = format == "json" ? AskResultSerializer.ToJson(result) : AskFormatter.Format(result);
            return (output, result.ResolutionStatus);
        });

    /// <summary><c>&lt;projectPath&gt; &lt;subject&gt; [--format text|json] [--output &lt;dir&gt;]</c></summary>
    private static int Run(
        string[] args,
        string missingArgument,
        string outputFolder,
        Func<string, string> banner,
        Func<string, string> fileName,
        Func<KnowledgeGraph, string, string, (string Output, TargetResolutionKind Status)> answer)
    {
        if (args.Length < 2)
        {
            CliArguments.Missing(missingArgument);
            return 1;
        }

        var subject = args[1];
        if (!CliArguments.TryParseOptions(args, start: 2, out var format, out var outputDir) ||
            !CliArguments.ProjectExists(args[0]))
        {
            return 1;
        }

        var knowledgeGraph = AnalysisPipeline.Run(args[0]).Knowledge;

        Console.WriteLine();
        Console.WriteLine(banner(subject));

        var (output, status) = answer(knowledgeGraph, subject, format);

        Console.WriteLine();
        Console.WriteLine(output);

        // AI interpretation output is never mixed with static-analysis artifacts.
        if (outputDir is not null)
        {
            CliOutput.WriteArtifact(
                Path.Combine(outputDir, "analysis", outputFolder), fileName(subject) + CliOutput.Extension(format), output);
        }

        return status == TargetResolutionKind.Resolved ? 0 : 1;
    }
}
