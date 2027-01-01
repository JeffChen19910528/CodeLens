using Pia.Cli.Commands;

namespace Pia.Cli;

/// <summary>Maps a command name to its handler.</summary>
internal static class CommandRouter
{
    private static readonly Dictionary<string, Func<string[], int>> Commands = new(StringComparer.Ordinal)
    {
        ["help"] = Help,
        ["--help"] = Help,
        ["-h"] = Help,
        ["-?"] = Help,
        ["--version"] = Version,
        ["-v"] = Version,
        ["scan"] = AnalysisCommands.Scan,
        ["analyze"] = AnalysisCommands.Analyze,
        ["graph"] = AnalysisCommands.Graph,
        ["context"] = AnalysisCommands.Context,
        ["explain"] = QueryCommands.Explain,
        ["ask"] = QueryCommands.Ask,
        ["structure"] = UnderstandingCommands.Structure.Run,
        ["interpret"] = UnderstandingCommands.Interpret.Run,
        ["processes"] = UnderstandingCommands.Processes.Run,
        ["understand"] = UnderstandingCommands.Understand.Run,
        ["document"] = DocumentCommands.Document.Run,
        ["sa"] = DocumentCommands.SoftwareArchitecture.Run,
        ["sd"] = DocumentCommands.SoftwareDesign.Run,
        ["flow"] = DocumentCommands.BusinessFlow.Run,
        ["usecase"] = DocumentCommands.UseCase.Run,
        ["rules"] = DocumentCommands.BusinessRules.Run,
        ["sequence"] = DocumentCommands.SequenceDiagrams.Run,
        ["erd"] = DocumentCommands.Erd.Run,
        ["activity"] = DocumentCommands.Activity.Run,
        ["package"] = DocumentCommands.Package.Run,
    };

    /// <summary>Runs <c>args[0]</c> with the remaining arguments.</summary>
    public static int Dispatch(string[] args)
    {
        try
        {
            if (Commands.TryGetValue(args[0], out var command))
            {
                return command(args[1..]);
            }

            Console.Error.WriteLine(Localization.UnknownCommand(args[0]));
            Usage.Print();
            return 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // A filesystem/argument-shaped failure is user-actionable, never a raw stack trace.
            Console.Error.WriteLine(Localization.Error(ex.Message));
            return 1;
        }
    }

    private static int Help(string[] args)
    {
        Usage.Print();
        return 0;
    }

    private static int Version(string[] args)
    {
        var version = typeof(CommandRouter).Assembly.GetName().Version?.ToString(3) ?? "unknown";
        Console.WriteLine(Localization.Version(version));
        return 0;
    }
}
