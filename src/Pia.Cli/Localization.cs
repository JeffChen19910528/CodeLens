namespace Pia.Cli;

/// <summary>
/// Traditional Chinese (zh-TW) localization for the CLI's primary interface surface — usage/help
/// text, version output, and top-level argument/path/format error messages. Deliberately scoped to
/// this surface only: the analysis report bodies (scan/analyze summaries, every Documentation
/// generator's output) remain English-only, since localizing those would touch nearly every
/// formatter in the solution. Off by default — English is unchanged unless a user opts in — so no
/// existing test or script that matches English CLI text is affected.
/// </summary>
internal static class Localization
{
    /// <summary>
    /// True when the user opted into Traditional Chinese via <c>PIA_LANG=zh-TW</c> (or any value
    /// starting with "zh", e.g. "zh", "zh-Hant", "zh-CN"). Unset or any other value stays English.
    /// </summary>
    public static readonly bool IsChinese =
        (Environment.GetEnvironmentVariable("PIA_LANG") ?? string.Empty)
            .StartsWith("zh", StringComparison.OrdinalIgnoreCase);

    public static string UnknownCommand(string cmd) => IsChinese
        ? $"未知的指令：{cmd}"
        : $"Unknown command: {cmd}";

    public static string MissingArgument(string usage) => IsChinese
        ? $"缺少必要參數：{usage}"
        : $"Missing {usage} argument.";

    public static string InvalidFormat(string format) => IsChinese
        ? $"無效的 --format 值：「{format}」。請使用 'text' 或 'json'。"
        : $"Invalid --format value: '{format}'. Expected 'text' or 'json'.";

    public static string ProjectPathNotFound(string path) => IsChinese
        ? $"找不到專案路徑：{path}"
        : $"Project path not found: {path}";

    public static string Error(string message) => IsChinese
        ? $"錯誤：{message}"
        : $"Error: {message}";

    public static string Warning(string message) => IsChinese
        ? $"警告：{message}"
        : $"Warning: {message}";

    public static string Version(string version) => IsChinese
        ? $"pia {version}（Project Insight Analyzer）"
        : $"pia {version}";
}
