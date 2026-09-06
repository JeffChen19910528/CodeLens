using System.Text.RegularExpressions;
using Pia.Core.Models;

namespace Pia.AI.Question;

/// <summary>
/// Deterministic question analysis (Phase 6-5 §16) — no AI call, no randomness, same question
/// text always yields the same <see cref="QuestionAnalysis"/> (Phase 6-5 §47). This is
/// intentionally simple keyword/pattern matching, not a natural-language ontology (§5), and
/// entity extraction is a syntactic guess only — nothing here is validated against the Knowledge
/// Graph, that happens downstream in <see cref="Explanation.TargetResolver"/>.
/// </summary>
public static class QuestionAnalyzer
{
    // Identifier-like substrings: "OrderService", "dbo.Orders", "CustomerId", dotted chains.
    // Deliberately Latin-script only — this is what PIA's own symbol/table names always are,
    // since they come from C#/SQL identifiers, regardless of what language the question is in.
    private static readonly Regex EntityPattern = new(@"\b[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)*\b", RegexOptions.Compiled);

    private static readonly string[] SystemOverviewKeywords = ["這個系統", "整個系統", "this system", "the system do", "system overview", "what is this project"];
    private static readonly string[] DatabaseImpactKeywords = ["修改", "更新", "寫入", "writes to", "write to", "updates", "modify", "modifies", "who writes"];
    private static readonly string[] ExecutionFlowKeywords = ["流程", "flow", "執行順序", "怎麼執行", "execution path"];
    private static readonly string[] DependencyKeywords = ["依賴", "depend"];
    private static readonly string[] ComponentExplanationKeywords = ["做什麼", "負責什麼", "what does", "responsible for", "是做什麼的", "what is"];
    private static readonly string[] IncomingDependencyPhrases = ["哪些東西依賴", "哪些程式依賴", "哪些類別依賴", "what depends on", "who depends on"];

    // Phase 8-5: whole-system architecture/project-structure language. Gated (below, in
    // ClassifyIntent) on the absence of a concrete target entity — a question naming a real class/
    // table (e.g. "What does OrderService depend on?") must still resolve that target and go through
    // DependencyAnalysis/ComponentExplanation exactly as before; only a *targetless* dependency or
    // architecture question ("What is the dependency direction?") is redirected to the existing,
    // already-correct whole-system SystemOverview path.
    private static readonly string[] ArchitectureKeywords =
    [
        "architecture", "architectural", "layered", "layer", "module", "solution structure",
        "solution structured", "project structure", "project boundary", "project boundaries",
        "projects related", "project related", "how are the projects", "projects depend",
        "project depend", "cross-project", "架構", "分層", "模組",
    ];

    public static QuestionAnalysis Analyze(string questionText)
    {
        var entities = ExtractEntities(questionText);
        var intent = ClassifyIntent(questionText, entities);
        return new QuestionAnalysis(intent, entities);
    }

    /// <summary>For a <see cref="QuestionIntent.DependencyAnalysis"/> question, whether it's asking "what does X depend on" (outgoing, default) or "what depends on X" (incoming).</summary>
    public static bool IsIncomingDependencyQuestion(string questionText) =>
        ContainsAny(questionText, IncomingDependencyPhrases);

    private static QuestionIntent ClassifyIntent(string questionText, IReadOnlyList<QuestionEntity> entities)
    {
        if (ContainsAny(questionText, SystemOverviewKeywords) && entities.Count == 0)
        {
            return QuestionIntent.SystemOverview;
        }

        // Phase 8-5: a targetless architecture/dependency-direction question ("What is the
        // dependency direction?", "How are the projects related?") is a whole-system question, not
        // a request to resolve a specific class/method target — classify it as SystemOverview
        // before the generic "depend" keyword below would otherwise route it to the
        // target-oriented DependencyAnalysis path. A question that also names a real-looking
        // entity (PascalCase/camelCase, dotted, or underscored — e.g. "OrderService",
        // "dbo.Orders") is never affected by this branch and proceeds exactly as before.
        if (!entities.Any(LooksLikeConcreteEntity) && ContainsAny(questionText, ArchitectureKeywords.Concat(DependencyKeywords)))
        {
            return QuestionIntent.SystemOverview;
        }

        if (ContainsAny(questionText, DatabaseImpactKeywords))
        {
            return QuestionIntent.DatabaseImpact;
        }

        if (ContainsAny(questionText, ExecutionFlowKeywords))
        {
            return QuestionIntent.ExecutionFlow;
        }

        if (ContainsAny(questionText, DependencyKeywords))
        {
            return QuestionIntent.DependencyAnalysis;
        }

        if (ContainsAny(questionText, ComponentExplanationKeywords) && entities.Count > 0)
        {
            return QuestionIntent.ComponentExplanation;
        }

        if (ContainsAny(questionText, SystemOverviewKeywords))
        {
            // System-ish phrasing but with a stray identifier-like token — still the closest fit.
            return QuestionIntent.SystemOverview;
        }

        return QuestionIntent.GeneralUnderstanding;
    }

    private static List<QuestionEntity> ExtractEntities(string questionText)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var entities = new List<QuestionEntity>();

        foreach (Match match in EntityPattern.Matches(questionText))
        {
            var text = match.Value;
            if (text.Length < 3 || !seen.Add(text))
            {
                continue;
            }

            entities.Add(new QuestionEntity(text, SuggestedKind: null, Confidence.Medium));
        }

        return entities;
    }

    private static bool ContainsAny(string text, IEnumerable<string> keywords) =>
        keywords.Any(k => text.Contains(k, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// True when an extracted entity looks like a real code/database identifier rather than an
    /// ordinary English word that merely happens to be capitalized because it starts a sentence
    /// (Phase 8-5). A dot or underscore is an unambiguous signal ("dbo.Orders",
    /// "customer_id"); otherwise an uppercase letter anywhere after the first character
    /// (PascalCase/camelCase, e.g. "OrderService", "CustomerId") is the same signal ordinary
    /// English words ("What", "Dependency", "Architecture") never exhibit — those are capitalized,
    /// if at all, only at position 0. This is a classification-only heuristic; it never feeds into
    /// <see cref="Explanation.TargetResolver"/>, which still validates the raw extracted text
    /// against the actual Knowledge Graph regardless of this check.
    /// </summary>
    private static bool LooksLikeConcreteEntity(QuestionEntity entity)
    {
        var text = entity.Text;
        return text.Contains('.') || text.Contains('_') || text.Skip(1).Any(char.IsUpper);
    }
}
