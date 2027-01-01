using Pia.AI.BusinessProcess;
using Pia.AI.Interpretation;
using Pia.AI.SystemUnderstanding;

namespace Pia.Cli.Commands;

/// <summary><c>structure</c>, <c>interpret</c>, <c>processes</c> and <c>understand</c>.</summary>
internal static class UnderstandingCommands
{
    /// <summary>Deterministic only; never calls an AI provider.</summary>
    public static ReportCommand Structure { get; } = new("system-understanding", (analysis, json) =>
    {
        Banner("Building system understanding (structural, no AI call)...");
        var understanding = SystemUnderstanding.FromKnowledgeGraph(analysis.Knowledge, analysis.Overview);
        return json ? SystemUnderstandingSerializer.ToJson(understanding) : SystemUnderstandingFormatter.Format(understanding);
    });

    public static ReportCommand Interpret { get; } = new("system-interpretation", (analysis, json) =>
    {
        Banner("Interpreting system purpose (AI layer over the Knowledge Graph)...");
        var provider = AiProviders.Create("""{ "functionalAreas": [], "businessConcepts": [], "architecturalObservations": [] }""");
        var result = new SystemInterpretationService(provider)
            .InterpretAsync(analysis.Knowledge, analysis.Overview.ProjectRoot).GetAwaiter().GetResult();
        return json ? SystemInterpretationSerializer.ToJson(result) : SystemInterpretationFormatter.Format(result);
    });

    public static ReportCommand Processes { get; } = new("business-processes", (analysis, json) =>
    {
        Banner("Interpreting business processes (AI layer over execution paths)...");
        var provider = AiProviders.Create("""{ "processes": [] }""");
        var result = new BusinessProcessInterpretationService(provider)
            .InterpretAsync(analysis.Knowledge, analysis.Overview.ProjectRoot).GetAwaiter().GetResult();
        return json ? BusinessProcessResultSerializer.ToJson(result) : BusinessProcessFormatter.Format(result);
    });

    public static ReportCommand Understand { get; } = new("system-understanding", (analysis, json) =>
    {
        Banner("Building unified system understanding (structure + AI interpretation + business processes)...");
        var result = Unify(analysis);
        return json ? SystemUnderstandingSerializer.ToJson(result) : SystemUnderstandingFormatter.FormatUnified(result);
    });

    /// <summary>Structure plus AI interpretation; without a configured provider the AI parts are honestly empty.</summary>
    public static SystemUnderstanding Unify(PipelineResult analysis) =>
        new SystemUnderstandingService(AiProviders.Create("{}"))
            .UnderstandAsync(analysis.Knowledge, analysis.Overview).GetAwaiter().GetResult();

    public static void Banner(string message)
    {
        Console.WriteLine();
        Console.WriteLine(message);
    }
}
