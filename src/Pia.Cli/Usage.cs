namespace Pia.Cli;

/// <summary>The CLI's help text.</summary>
internal static class Usage
{
    public static void Print()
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
}
