using Pia.Core.Models;
using Xunit;

namespace Pia.Scanner.Tests;

public class FileClassifierTests
{
    [Theory]
    [InlineData("src/Order.cs", FileCategory.SourceCode)]
    [InlineData("src/Order.ts", FileCategory.SourceCode)]
    [InlineData("db/CreateOrders.sql", FileCategory.DatabaseScript)]
    [InlineData("appsettings.json", FileCategory.Configuration)]
    [InlineData("web.config", FileCategory.Configuration)]
    [InlineData("README.md", FileCategory.Documentation)]
    [InlineData("src/styles/site.css", FileCategory.Resource)]
    [InlineData("Pia.Cli.csproj", FileCategory.BuildScript)]
    [InlineData("Dockerfile", FileCategory.BuildScript)]
    [InlineData("test/OrderServiceTests.cs", FileCategory.Test)]
    [InlineData("src/tests/order_test.py", FileCategory.Test)]
    [InlineData("packages/lib/vendor.cs", FileCategory.ThirdPartyLibrary)]
    [InlineData("notes.xyz", FileCategory.Unknown)]
    public void Classify_ReturnsExpectedCategory(string relativePath, FileCategory expected)
    {
        Assert.Equal(expected, FileClassifier.Classify(relativePath));
    }
}

public class LanguageDetectorTests
{
    [Theory]
    [InlineData("Order.cs", "C#")]
    [InlineData("index.ts", "TypeScript")]
    [InlineData("app.py", "Python")]
    [InlineData("schema.sql", "SQL")]
    [InlineData("notes.txt", null)]
    public void Detect_ReturnsExpectedLanguage(string path, string? expected)
    {
        Assert.Equal(expected, LanguageDetector.Detect(path));
    }
}
