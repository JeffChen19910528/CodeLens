using System.Diagnostics;
using System.Net;
using System.Text;
using Xunit;

namespace Pia.Cli.Tests;

/// <summary>
/// Phase 8-6: automated, fully offline regression coverage for
/// <c>Pia.Cli.AiProviderFactory</c>'s environment-variable configuration validation (Phase 8-1) —
/// invoked as a real subprocess with explicit environment variables, exactly how a user configures
/// it, never a real network call or real credential. A fake sentinel API key is used throughout;
/// every test asserts it never appears anywhere in stdout/stderr.
/// </summary>
public class AiProviderConfigurationTests
{
    private static readonly string CliDllPath = FindCliDll();
    private static readonly string RepoRoot = FindRepoRoot();
    private const string FakeApiKey = "sk-test-sentinel-never-a-real-key-00000000";

    private static (int ExitCode, string StdOut, string StdErr) Run(
        IReadOnlyDictionary<string, string?> environment, params string[] args)
    {
        var psi = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = RepoRoot,
        };
        psi.ArgumentList.Add(CliDllPath);
        foreach (var arg in args)
        {
            psi.ArgumentList.Add(arg);
        }

        // Explicitly clear any PIA_AI_* the outer environment might already carry, so every test
        // starts from a clean, known configuration state — never inherits ambient env vars.
        foreach (var key in new[] { "PIA_AI_PROVIDER", "PIA_AI_API_KEY", "PIA_AI_MODEL", "PIA_AI_ENDPOINT", "PIA_AI_TIMEOUT_SECONDS" })
        {
            psi.Environment[key] = null;
        }

        foreach (var (key, value) in environment)
        {
            psi.Environment[key] = value;
        }

        using var process = Process.Start(psi)!;
        var stdOut = process.StandardOutput.ReadToEnd();
        var stdErr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        return (process.ExitCode, stdOut, stdErr);
    }

    private static string SampleProjectPath() => Path.Combine(RepoRoot, "samples", "OrderSystem");

    [Fact]
    public void NoProviderConfigured_UsesOfflineFallback_NoWarningPrinted()
    {
        var (exitCode, stdOut, stdErr) = Run(new Dictionary<string, string?>(), "interpret", SampleProjectPath());

        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("Warning:", stdOut);
        Assert.DoesNotContain("Warning:", stdErr);
    }

    [Fact]
    public void ProviderConfigured_ButApiKeyMissing_FallsBackHonestly_NeverCrashes()
    {
        var env = new Dictionary<string, string?> { ["PIA_AI_PROVIDER"] = "openai", ["PIA_AI_MODEL"] = "gpt-test" };
        var (exitCode, stdOut, stdErr) = Run(env, "interpret", SampleProjectPath());

        Assert.Equal(0, exitCode);
        Assert.Contains("PIA_AI_API_KEY is not set", stdOut + stdErr);
        Assert.DoesNotContain("Unhandled exception", stdOut + stdErr);
    }

    [Fact]
    public void ProviderConfigured_ButModelMissing_FallsBackHonestly_NeverCrashes()
    {
        var env = new Dictionary<string, string?> { ["PIA_AI_PROVIDER"] = "openai", ["PIA_AI_API_KEY"] = FakeApiKey };
        var (exitCode, stdOut, stdErr) = Run(env, "interpret", SampleProjectPath());

        Assert.Equal(0, exitCode);
        Assert.Contains("PIA_AI_MODEL is not set", stdOut + stdErr);
        Assert.DoesNotContain(FakeApiKey, stdOut);
        Assert.DoesNotContain(FakeApiKey, stdErr);
    }

    [Fact]
    public void UnknownProviderName_FallsBackHonestly_NeverCrashes()
    {
        var env = new Dictionary<string, string?> { ["PIA_AI_PROVIDER"] = "not-a-real-provider" };
        var (exitCode, stdOut, stdErr) = Run(env, "interpret", SampleProjectPath());

        Assert.Equal(0, exitCode);
        Assert.Contains("Unknown PIA_AI_PROVIDER value", stdOut + stdErr);
    }

    [Fact]
    public void InvalidTimeoutValue_IsIgnored_DefaultTimeoutUsed_NeverCrashes()
    {
        var env = new Dictionary<string, string?>
        {
            ["PIA_AI_PROVIDER"] = "openai",
            ["PIA_AI_API_KEY"] = FakeApiKey,
            ["PIA_AI_MODEL"] = "gpt-test",
            ["PIA_AI_ENDPOINT"] = "http://127.0.0.1:1/v1/chat/completions",
            ["PIA_AI_TIMEOUT_SECONDS"] = "not-a-number",
        };
        var (exitCode, stdOut, stdErr) = Run(env, "interpret", SampleProjectPath());

        Assert.Equal(0, exitCode);
        Assert.Contains("Ignoring invalid PIA_AI_TIMEOUT_SECONDS", stdOut + stdErr);
    }

    [Fact]
    public void UnroutableEndpoint_DegradesHonestly_AIProviderCallFailedWarning_NoCrash_NoKeyLeak()
    {
        var env = new Dictionary<string, string?>
        {
            ["PIA_AI_PROVIDER"] = "openai",
            ["PIA_AI_API_KEY"] = FakeApiKey,
            ["PIA_AI_MODEL"] = "gpt-test",
            ["PIA_AI_ENDPOINT"] = "http://127.0.0.1:1/v1/chat/completions",
        };
        var (exitCode, stdOut, stdErr) = Run(env, "interpret", SampleProjectPath());

        Assert.Equal(0, exitCode);
        Assert.Contains("AI provider call failed", stdOut + stdErr);
        Assert.DoesNotContain("Unhandled exception", stdOut + stdErr);
        Assert.DoesNotContain(FakeApiKey, stdOut);
        Assert.DoesNotContain(FakeApiKey, stdErr);
    }

    [Fact]
    public void MisconfiguredProvider_NeverLeaksTheApiKey_AcrossEveryScenario()
    {
        // A single, broader sweep across every misconfiguration this factory recognizes, asserting
        // the one non-negotiable invariant: the fake key never appears in any process output.
        var scenarios = new[]
        {
            new Dictionary<string, string?> { ["PIA_AI_PROVIDER"] = "openai", ["PIA_AI_API_KEY"] = FakeApiKey },
            new Dictionary<string, string?> { ["PIA_AI_PROVIDER"] = "openai", ["PIA_AI_MODEL"] = "gpt-test" },
            new Dictionary<string, string?> { ["PIA_AI_PROVIDER"] = "openai", ["PIA_AI_API_KEY"] = FakeApiKey, ["PIA_AI_MODEL"] = "gpt-test", ["PIA_AI_ENDPOINT"] = "http://127.0.0.1:1/v1/chat/completions" },
            new Dictionary<string, string?> { ["PIA_AI_PROVIDER"] = "bogus" },
        };

        foreach (var env in scenarios)
        {
            var (exitCode, stdOut, stdErr) = Run(env, "understand", SampleProjectPath());

            Assert.Equal(0, exitCode);
            Assert.DoesNotContain(FakeApiKey, stdOut);
            Assert.DoesNotContain(FakeApiKey, stdErr);
            Assert.DoesNotContain("Bearer", stdOut);
            Assert.DoesNotContain("Authorization", stdOut);
        }
    }

    // ---- Phase 9-1: local OpenAI-compatible provider mode ----
    //
    // "local" is selected/validated by the exact same `AiProviderFactory.TryCreateConfiguredProvider`
    // this whole file already exercises for "openai" — these tests cover the two behavioral
    // differences (no API key required; PIA_AI_ENDPOINT is mandatory, with no vendor-coupled default)
    // plus a genuine, fully-offline end-to-end round trip against a real HttpListener bound to
    // loopback (never a real local model runtime — matches this project's "no external local model
    // software required for automated tests" rule).

    private static (HttpListener Listener, string Endpoint) StartLoopbackOpenAiServer(string responseJson)
    {
        var listener = new HttpListener();
        var port = GetFreeLoopbackPort();
        var prefix = $"http://127.0.0.1:{port}/";
        listener.Prefixes.Add(prefix);
        listener.Start();

        _ = Task.Run(async () =>
        {
            try
            {
                var context = await listener.GetContextAsync();
                var bytes = Encoding.UTF8.GetBytes(responseJson);
                context.Response.ContentType = "application/json";
                context.Response.ContentLength64 = bytes.Length;
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.OutputStream.Close();
            }
            catch (Exception) when (!listener.IsListening)
            {
                // Listener was stopped/disposed before a request arrived (e.g. a misconfiguration
                // test that never sends one) — nothing to do.
            }
        });

        return (listener, prefix + "v1/chat/completions");
    }

    private static int GetFreeLoopbackPort()
    {
        var socket = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        var port = ((IPEndPoint)socket.LocalEndpoint).Port;
        socket.Stop();
        return port;
    }

    [Fact]
    public void LocalProvider_ConfiguredWithModelAndEndpoint_NoApiKey_MakesARealCallAndSucceeds()
    {
        const string successBody = """
            {
              "model": "local-model",
              "choices": [ { "message": { "role": "assistant", "content": "{}" }, "finish_reason": "stop" } ]
            }
            """;
        var (listener, endpoint) = StartLoopbackOpenAiServer(successBody);
        try
        {
            var env = new Dictionary<string, string?>
            {
                ["PIA_AI_PROVIDER"] = "local",
                ["PIA_AI_MODEL"] = "local-model",
                ["PIA_AI_ENDPOINT"] = endpoint,
            };
            var (exitCode, stdOut, stdErr) = Run(env, "interpret", SampleProjectPath());

            Assert.Equal(0, exitCode);
            Assert.DoesNotContain("Warning:", stdOut);
            Assert.DoesNotContain("Warning:", stdErr);
            Assert.DoesNotContain("Unhandled exception", stdOut + stdErr);
        }
        finally
        {
            listener.Stop();
            listener.Close();
        }
    }

    [Fact]
    public void LocalProvider_MissingEndpoint_FallsBackHonestly_NoDefaultIsGuessed()
    {
        var env = new Dictionary<string, string?> { ["PIA_AI_PROVIDER"] = "local", ["PIA_AI_MODEL"] = "local-model" };
        var (exitCode, stdOut, stdErr) = Run(env, "interpret", SampleProjectPath());

        Assert.Equal(0, exitCode);
        Assert.Contains("PIA_AI_ENDPOINT is not set", stdOut + stdErr);
        Assert.DoesNotContain("Unhandled exception", stdOut + stdErr);
    }

    [Fact]
    public void LocalProvider_MissingModel_FallsBackHonestly_NeverCrashes()
    {
        var env = new Dictionary<string, string?> { ["PIA_AI_PROVIDER"] = "local", ["PIA_AI_ENDPOINT"] = "http://127.0.0.1:1/v1/chat/completions" };
        var (exitCode, stdOut, stdErr) = Run(env, "interpret", SampleProjectPath());

        Assert.Equal(0, exitCode);
        Assert.Contains("PIA_AI_MODEL is not set", stdOut + stdErr);
    }

    [Fact]
    public void LocalProvider_NoApiKeyConfigured_NeverProducesAMissingKeyWarning()
    {
        // Deliberately points at an unroutable port so no real network access is needed: the
        // assertion is about which warning is (and is NOT) printed, not about a successful call.
        var env = new Dictionary<string, string?>
        {
            ["PIA_AI_PROVIDER"] = "local",
            ["PIA_AI_MODEL"] = "local-model",
            ["PIA_AI_ENDPOINT"] = "http://127.0.0.1:1/v1/chat/completions",
        };
        var (exitCode, stdOut, stdErr) = Run(env, "interpret", SampleProjectPath());

        Assert.Equal(0, exitCode);
        Assert.DoesNotContain("API_KEY", stdOut + stdErr);
        Assert.DoesNotContain("API key", stdOut + stdErr);
    }

    [Fact]
    public void LocalProvider_UnroutableEndpoint_DegradesHonestly_NoCrash_NoKeyLeak_EvenWhenAKeyWasSupplied()
    {
        var env = new Dictionary<string, string?>
        {
            ["PIA_AI_PROVIDER"] = "local",
            ["PIA_AI_MODEL"] = "local-model",
            ["PIA_AI_ENDPOINT"] = "http://127.0.0.1:1/v1/chat/completions",
            ["PIA_AI_API_KEY"] = FakeApiKey,
        };
        var (exitCode, stdOut, stdErr) = Run(env, "interpret", SampleProjectPath());

        Assert.Equal(0, exitCode);
        Assert.Contains("AI provider call failed", stdOut + stdErr);
        Assert.DoesNotContain("Unhandled exception", stdOut + stdErr);
        Assert.DoesNotContain(FakeApiKey, stdOut);
        Assert.DoesNotContain(FakeApiKey, stdErr);
    }

    [Fact]
    public void LocalProvider_UnknownProviderStillMentionsLocal_InTheWarning()
    {
        var env = new Dictionary<string, string?> { ["PIA_AI_PROVIDER"] = "not-a-real-provider" };
        var (exitCode, stdOut, stdErr) = Run(env, "interpret", SampleProjectPath());

        Assert.Equal(0, exitCode);
        Assert.Contains("'openai' or 'local'", stdOut + stdErr);
    }

    [Fact]
    public void LocalProviderConfiguration_SelectionIsDeterministic_AcrossRepeatedRuns()
    {
        var env = new Dictionary<string, string?> { ["PIA_AI_PROVIDER"] = "local", ["PIA_AI_MODEL"] = "local-model" };

        var first = Run(env, "interpret", SampleProjectPath());
        var second = Run(env, "interpret", SampleProjectPath());

        Assert.Equal(first.ExitCode, second.ExitCode);
        Assert.Equal(first.StdOut, second.StdOut);
    }

    [Fact]
    public void ExistingOpenAiProvider_ConfigurationBehavior_IsUnchangedByLocalModeAddition()
    {
        // Phase 9-1 regression: adding "local" must not alter "openai"'s own validation order/wording.
        var env = new Dictionary<string, string?> { ["PIA_AI_PROVIDER"] = "openai", ["PIA_AI_MODEL"] = "gpt-test" };
        var (exitCode, stdOut, stdErr) = Run(env, "interpret", SampleProjectPath());

        Assert.Equal(0, exitCode);
        Assert.Contains("PIA_AI_API_KEY is not set", stdOut + stdErr);
    }

    private static string FindCliDll()
    {
        var root = FindRepoRoot();
        foreach (var configuration in new[] { "Debug", "Release" })
        {
            var path = Path.Combine(root, "src", "Pia.Cli", "bin", configuration, "net10.0", "Pia.Cli.dll");
            if (File.Exists(path))
            {
                return path;
            }
        }

        throw new FileNotFoundException("Pia.Cli.dll not found under src/Pia.Cli/bin/{Debug,Release}/net10.0. Build the solution (dotnet build) before running Pia.Cli.Tests.");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Pia.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate the repository root (Pia.slnx) relative to the test run directory.");
    }
}
