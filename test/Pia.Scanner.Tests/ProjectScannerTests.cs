using Pia.Core.Configuration;
using Pia.Core.Models;
using Xunit;

namespace Pia.Scanner.Tests;

public class ProjectScannerTests : IDisposable
{
    private readonly string _tempRoot;

    public ProjectScannerTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), "pia-scanner-tests-" + Guid.NewGuid());
        Directory.CreateDirectory(Path.Combine(_tempRoot, "src"));
        Directory.CreateDirectory(Path.Combine(_tempRoot, "test"));
        Directory.CreateDirectory(Path.Combine(_tempRoot, "node_modules", "left-pad"));

        File.WriteAllText(Path.Combine(_tempRoot, "src", "Order.cs"), "class Order {}");
        File.WriteAllText(Path.Combine(_tempRoot, "test", "OrderTests.cs"), "class OrderTests {}");
        File.WriteAllText(Path.Combine(_tempRoot, "appsettings.json"), "{}");
        File.WriteAllText(Path.Combine(_tempRoot, "node_modules", "left-pad", "index.js"), "module.exports = {}");
    }

    [Fact]
    public void Scan_IgnoresDefaultDirectories_AndCountsFiles()
    {
        var overview = new ProjectScanner().Scan(_tempRoot, new ScanOptions());

        Assert.Equal(3, overview.TotalFileCount);
        Assert.Equal(1, overview.SourceFileCount);
        Assert.Equal(1, overview.TestFileCount);
        Assert.Contains("C#", overview.Languages);
        Assert.DoesNotContain(overview.Files, f => f.RelativePath.Contains("node_modules"));
    }

    [Fact]
    public void Scan_ClassifiesEachFile()
    {
        var overview = new ProjectScanner().Scan(_tempRoot, new ScanOptions());

        var config = Assert.Single(overview.Files, f => f.RelativePath == "appsettings.json");
        Assert.Equal(FileCategory.Configuration, config.Category);
    }

    public void Dispose()
    {
        Directory.Delete(_tempRoot, recursive: true);
    }
}
