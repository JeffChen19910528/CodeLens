namespace Pia.Cli.Commands;

/// <summary>
/// The shape shared by every <c>&lt;projectPath&gt; [--format text|json] [--output &lt;dir&gt;]</c> command:
/// analyze, render one report, print it, and optionally save it as <c>analysis/&lt;artifactName&gt;.{txt,json}</c>.
/// Each command uses its own artifact name so that no command overwrites another's output
/// (<c>structure</c> and <c>understand</c> deliberately share one: both produce a system understanding).
/// </summary>
internal sealed class ReportCommand(string artifactName, Func<PipelineResult, bool, string> render)
{
    public int Run(string[] args)
    {
        if (!CliArguments.TryParseOptions(args, start: 1, out var format, out var outputDir) ||
            !CliArguments.TryParseProject(args, out var projectPath, out _))
        {
            return 1;
        }

        var analysis = AnalysisPipeline.Run(projectPath);
        var output = render(analysis, format == "json");

        Console.WriteLine();
        Console.WriteLine(output);

        if (outputDir is not null)
        {
            CliOutput.WriteArtifact(Path.Combine(outputDir, "analysis"), artifactName + CliOutput.Extension(format), output);
        }

        return 0;
    }
}
