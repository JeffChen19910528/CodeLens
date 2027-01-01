using Pia.Cli;

try
{
    // Without this, a non-ASCII OS-localized message (e.g. a Win32 path-validation error on a
    // non-English Windows locale) is written using the host console codepage instead of UTF-8,
    // rendering as mojibake in terminals (including redirected/piped output) that expect UTF-8.
    // Swallowed defensively: setting this can throw when there is no real console (e.g. certain
    // hosted/service environments) and failing here must never block normal CLI usage.
    Console.OutputEncoding = System.Text.Encoding.UTF8;
}
catch (IOException)
{
}

if (args.Length == 0)
{
    Usage.Print();
    return 1;
}

// The analyzed project is untrusted input and the parsers (Roslyn, ScriptDom) and our own walkers are
// recursive: a deeply left-nested expression (e.g. 20k chained `AND`/`+`) overflows the default 1 MB
// stack, and a .NET stack overflow cannot be caught — it kills the process. Run the command on a
// dedicated large-stack thread (virtual reservation only; pages are committed on demand).
const int WorkerStackBytes = 512 * 1024 * 1024;
var exitCode = 1;
var worker = new Thread(() => exitCode = CommandRouter.Dispatch(args), WorkerStackBytes);
worker.Start();
worker.Join();
return exitCode;
