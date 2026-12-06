using Pia.Core.Configuration;
using Pia.Core.IO;
using Xunit;

namespace Pia.Scanner.Tests;

/// <summary>Regression tests for hostile-input handling found in the stress/penetration pass.</summary>
public class SecurityHardeningTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pia-sec-" + Guid.NewGuid());

    public SecurityHardeningTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    [Fact]
    public void FileScanner_DoesNotFollowSymlinkedDirectories()
    {
        var outside = Path.Combine(Path.GetTempPath(), "pia-outside-" + Guid.NewGuid());
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "secret.cs"), "class Secret {}");
        File.WriteAllText(Path.Combine(_root, "Real.cs"), "class Real {}");

        try
        {
            try
            {
                Directory.CreateSymbolicLink(Path.Combine(_root, "link"), outside);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
            {
                return; // creating symlinks needs privilege on some Windows setups; nothing to assert then
            }

            var files = FileScanner.EnumerateFiles(_root, new ScanOptions()).ToList();

            Assert.Equal(["Real.cs"], files);
        }
        finally
        {
            Directory.Delete(outside, true);
        }
    }

    [Fact]
    public void FileScanner_SymlinkLoop_Terminates()
    {
        Directory.CreateDirectory(Path.Combine(_root, "a"));
        File.WriteAllText(Path.Combine(_root, "a", "A.cs"), "class A {}");
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(_root, "a", "back"), _root);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        {
            return;
        }

        Assert.Equal(["a/A.cs"], FileScanner.EnumerateFiles(_root, new ScanOptions()).ToList());
    }

    [Fact]
    public void SafeSourceReader_SkipsPathologicallyNestedSource()
    {
        var path = Path.Combine(_root, "deep.cs");
        File.WriteAllText(path, new string('(', 20000) + "1" + new string(')', 20000));

        Assert.False(SafeSourceReader.TryRead(path, out var text, out var reason));
        Assert.Equal(string.Empty, text);
        Assert.Contains("nesting", reason);
    }

    [Fact]
    public void SafeSourceReader_SkipsOversizedFile()
    {
        var path = Path.Combine(_root, "big.sql");
        using (var fs = File.Create(path))
        {
            fs.SetLength(SafeSourceReader.MaxFileBytes + 1);
        }

        Assert.False(SafeSourceReader.TryRead(path, out _, out var reason));
        Assert.Contains("MB", reason);
    }

    [Fact]
    public void SafeSourceReader_ReadsNormalSourceUnchanged()
    {
        var path = Path.Combine(_root, "ok.cs");
        File.WriteAllText(path, "class A { void M() { if (true) { } } }");

        Assert.True(SafeSourceReader.TryRead(path, out var text, out _));
        Assert.Equal("class A { void M() { if (true) { } } }", text);
    }
}
