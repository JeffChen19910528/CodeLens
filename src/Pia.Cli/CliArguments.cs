namespace Pia.Cli;

/// <summary>Command-line parsing shared by every command. Each method prints its own error and returns false on failure.</summary>
internal static class CliArguments
{
    /// <summary>Reads <c>[--format text|json] [--output &lt;dir&gt;]</c> starting at <paramref name="start"/>.</summary>
    public static bool TryParseOptions(string[] args, int start, out string format, out string? outputDir)
    {
        format = "text";
        outputDir = null;

        for (var i = start; i < args.Length; i++)
        {
            if (args[i] == "--format" && i + 1 < args.Length)
            {
                format = args[++i];
            }
            else if (args[i] == "--output" && i + 1 < args.Length)
            {
                outputDir = args[++i];
            }
        }

        if (format is "text" or "json")
        {
            return true;
        }

        Console.Error.WriteLine(Localization.InvalidFormat(format));
        return false;
    }

    /// <summary>Reads <c>&lt;projectPath&gt; [--output &lt;dir&gt;]</c>. A .sln/.slnx/.csproj path means its containing directory.</summary>
    public static bool TryParseProject(string[] args, out string projectPath, out string? outputDir)
    {
        projectPath = string.Empty;
        outputDir = null;

        if (args.Length == 0)
        {
            return Missing("<projectPath>");
        }

        projectPath = args[0];

        for (var i = 1; i < args.Length; i++)
        {
            if (args[i] == "--output" && i + 1 < args.Length)
            {
                outputDir = args[++i];
            }
        }

        if (!Directory.Exists(projectPath) && File.Exists(projectPath) &&
            (projectPath.EndsWith(".sln", StringComparison.OrdinalIgnoreCase) ||
             projectPath.EndsWith(".slnx", StringComparison.OrdinalIgnoreCase) ||
             projectPath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase)))
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(projectPath));
            projectPath = string.IsNullOrEmpty(directory) ? "." : directory;
        }

        return ProjectExists(projectPath);
    }

    public static bool ProjectExists(string projectPath)
    {
        if (Directory.Exists(projectPath))
        {
            return true;
        }

        Console.Error.WriteLine(Localization.ProjectPathNotFound(projectPath));
        return false;
    }

    public static bool Missing(string argument)
    {
        Console.Error.WriteLine(Localization.MissingArgument(argument));
        Usage.Print();
        return false;
    }
}
