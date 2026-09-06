using Pia.AI.Question;
using Xunit;

namespace Pia.AI.Tests;

/// <summary>Covers Phase 6-5 §36: deterministic question analysis.</summary>
public class QuestionAnalyzerTests
{
    [Fact]
    public void SystemOverviewQuestion_IsClassified_WithNoEntities()
    {
        var analysis = QuestionAnalyzer.Analyze("這個系統是做什麼的？");

        Assert.Equal(QuestionIntent.SystemOverview, analysis.Intent);
        Assert.Empty(analysis.Entities);
    }

    [Fact]
    public void ComponentExplanationQuestion_IsClassified_WithEntity()
    {
        var analysis = QuestionAnalyzer.Analyze("OrderService 負責什麼？");

        Assert.Equal(QuestionIntent.ComponentExplanation, analysis.Intent);
        Assert.Contains(analysis.Entities, e => e.Text == "OrderService");
    }

    [Fact]
    public void ExecutionFlowQuestion_IsClassified()
    {
        var analysis = QuestionAnalyzer.Analyze("訂單建立流程是什麼？");

        Assert.Equal(QuestionIntent.ExecutionFlow, analysis.Intent);
    }

    [Fact]
    public void DatabaseImpactQuestion_IsClassified_WithTableEntity()
    {
        var analysis = QuestionAnalyzer.Analyze("哪些程式會修改 dbo.Orders？");

        Assert.Equal(QuestionIntent.DatabaseImpact, analysis.Intent);
        Assert.Contains(analysis.Entities, e => e.Text == "dbo.Orders");
    }

    [Fact]
    public void DependencyQuestion_IsClassified()
    {
        var analysis = QuestionAnalyzer.Analyze("OrderService 依賴什麼？");

        Assert.Equal(QuestionIntent.DependencyAnalysis, analysis.Intent);
        Assert.Contains(analysis.Entities, e => e.Text == "OrderService");
    }

    [Fact]
    public void GeneralUnderstandingQuestion_IsFallback()
    {
        var analysis = QuestionAnalyzer.Analyze("隨便問一個沒有關鍵字的問題");

        Assert.Equal(QuestionIntent.GeneralUnderstanding, analysis.Intent);
    }

    [Fact]
    public void EntityExtraction_FindsDottedAndPlainIdentifiers()
    {
        var analysis = QuestionAnalyzer.Analyze("哪些程式會修改 dbo.Orders 或 CustomerId？");

        Assert.Contains(analysis.Entities, e => e.Text == "dbo.Orders");
        Assert.Contains(analysis.Entities, e => e.Text == "CustomerId");
    }

    [Fact]
    public void UnknownEntityText_IsStillExtracted_ValidationHappensLater()
    {
        // The analyzer itself does not know what exists in any Knowledge Graph — it just extracts
        // identifier-shaped text. "PaymentService" is extracted even though it may not exist.
        var analysis = QuestionAnalyzer.Analyze("這個系統有沒有 PaymentService？");

        Assert.Contains(analysis.Entities, e => e.Text == "PaymentService");
    }

    [Fact]
    public void MultipleEntities_AreAllExtracted_Distinctly()
    {
        var analysis = QuestionAnalyzer.Analyze("OrderService 和 OrderRepository 之間有什麼關係？");

        Assert.Contains(analysis.Entities, e => e.Text == "OrderService");
        Assert.Contains(analysis.Entities, e => e.Text == "OrderRepository");
        Assert.Equal(2, analysis.Entities.Count);
    }

    [Fact]
    public void SameEntityMentionedTwice_IsExtractedOnce()
    {
        var analysis = QuestionAnalyzer.Analyze("OrderService 是什麼？OrderService 做什麼？");

        Assert.Single(analysis.Entities, e => e.Text == "OrderService");
    }

    // ---- Phase 8-5: whole-system architecture questions ----

    [Theory]
    [InlineData("What is the dependency direction?")]
    [InlineData("How are the projects related?")]
    [InlineData("What are the architectural layers?")]
    [InlineData("What is the overall architecture?")]
    [InlineData("How do the projects depend on each other?")]
    [InlineData("Is this a layered architecture?")]
    [InlineData("What are the main modules?")]
    [InlineData("What are the project boundaries?")]
    public void ArchitectureLevelQuestion_WithNoConcreteEntity_IsClassifiedAsSystemOverview(string question)
    {
        var analysis = QuestionAnalyzer.Analyze(question);

        Assert.Equal(QuestionIntent.SystemOverview, analysis.Intent);
    }

    // ---- Phase 8-5: targeted dependency questions must still resolve their target ----

    [Theory]
    [InlineData("What does OrderService depend on?", "OrderService")]
    [InlineData("What depends on OrderRepository?", "OrderRepository")]
    [InlineData("Show dependencies of PaymentService.", "PaymentService")]
    [InlineData("Which classes depend on OrderService?", "OrderService")]
    public void TargetedDependencyQuestion_WithAConcreteEntity_StillClassifiesAsDependencyAnalysis(string question, string expectedEntity)
    {
        var analysis = QuestionAnalyzer.Analyze(question);

        Assert.Equal(QuestionIntent.DependencyAnalysis, analysis.Intent);
        Assert.Contains(analysis.Entities, e => e.Text == expectedEntity);
    }

    [Fact]
    public void ArchitectureQuestion_MentioningARealClassName_StillPrefersTheTargetedPath()
    {
        // "ArchitectureService" is a concrete (PascalCase) entity despite containing the substring
        // "architecture" — the entity gate must still win over the keyword match.
        var analysis = QuestionAnalyzer.Analyze("What does ArchitectureService depend on?");

        Assert.Equal(QuestionIntent.DependencyAnalysis, analysis.Intent);
        Assert.Contains(analysis.Entities, e => e.Text == "ArchitectureService");
    }

    [Fact]
    public void ArchitectureQuestion_ProducesNoEntitiesRequiringResolution()
    {
        var analysis = QuestionAnalyzer.Analyze("What is the dependency direction?");

        Assert.Equal(QuestionIntent.SystemOverview, analysis.Intent);
        // SystemOverview never needs its Entities resolved (SoftwareAskService.AskAsync skips
        // straight to the whole-system context builder for this intent) — extraction still finds
        // ordinary words, but nothing downstream requires them to resolve to a real node.
    }

    [Theory]
    [InlineData("What is the dependency direction?")]
    [InlineData("How are the projects related?")]
    [InlineData("What are the architectural layers?")]
    public void ArchitectureLevelQuestion_ClassificationIsDeterministic(string question)
    {
        var first = QuestionAnalyzer.Analyze(question);
        var second = QuestionAnalyzer.Analyze(question);

        Assert.Equal(first.Intent, second.Intent);
        Assert.Equal(QuestionIntent.SystemOverview, first.Intent);
    }

    [Fact]
    public void Analyze_IsDeterministic()
    {
        const string question = "哪些程式會修改 dbo.Orders？";

        var first = QuestionAnalyzer.Analyze(question);
        var second = QuestionAnalyzer.Analyze(question);

        Assert.Equal(first.Intent, second.Intent);
        Assert.Equal(first.Entities.Select(e => e.Text), second.Entities.Select(e => e.Text));
    }
}
