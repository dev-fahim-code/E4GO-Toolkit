using System.Diagnostics;
using System.Text;
using E4GO.Core.Actions;

namespace E4GO.Core.Tests;

/// <summary>Thrown by a test that cannot run on this machine. The runner reports it as SKIP, never as a pass.</summary>
public sealed class SkipException(string reason) : Exception(reason);

/// <summary>
/// Runs the exact arguments the app would run (<see cref="CommandSpec.PowerShell"/>) in whatever PowerShell this
/// machine has: Windows PowerShell 5.1 on a Windows PC (the real thing, real hardware) or pwsh elsewhere (which
/// exercises how every script behaves on a PC that lacks the Windows features it asks for).
/// </summary>
public static class PowerShellHost
{
    public sealed record Result(int ExitCode, string StdOut, string StdErr, bool TimedOut)
    {
        public string All => StdOut + StdErr;
    }

    private static readonly Lazy<string?> Found = new(Find);

    public static string? Path => Found.Value;

    public static void RequireOrSkip()
    {
        if (Path is null) throw new SkipException("no PowerShell (powershell.exe or pwsh) was found on this machine");
    }

    private static string? Find()
    {
        if (OperatingSystem.IsWindows())
        {
            string? root = Environment.GetEnvironmentVariable("SystemRoot");
            if (!string.IsNullOrEmpty(root))
            {
                string candidate = System.IO.Path.Combine(root, "System32", "WindowsPowerShell", "v1.0", "powershell.exe");
                if (File.Exists(candidate)) return candidate;
            }
        }

        string exeName = OperatingSystem.IsWindows() ? "pwsh.exe" : "pwsh";
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            string candidate = System.IO.Path.Combine(dir, exeName);
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    public static Result RunAction(ActionDefinition action, TimeSpan timeout, IDictionary<string, string?>? environment = null) =>
        Run(action.Command.Arguments, timeout, environment);

    public static Result RunScript(string script, TimeSpan timeout, IDictionary<string, string?>? environment = null) =>
        Run(CommandSpec.PowerShell(script).Arguments, timeout, environment);

    public static Result Run(IEnumerable<string> arguments, TimeSpan timeout, IDictionary<string, string?>? environment = null)
    {
        RequireOrSkip();
        var info = new ProcessStartInfo(Path!)
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        foreach (string argument in arguments) info.ArgumentList.Add(argument);
        if (environment is not null)
        {
            foreach (var (key, value) in environment)
            {
                if (value is null) info.Environment.Remove(key);
                else info.Environment[key] = value;
            }
        }

        using var process = Process.Start(info) ?? throw new InvalidOperationException("PowerShell did not start.");
        process.StandardInput.Close();
        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
        Task<string> stderr = process.StandardError.ReadToEndAsync();

        bool exited = process.WaitForExit((int)timeout.TotalMilliseconds);
        if (!exited)
        {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
        }
        process.WaitForExit();
        return new Result(exited ? process.ExitCode : -1, stdout.Result, stderr.Result, TimedOut: !exited);
    }

    /// <summary>Parses scripts with PowerShell's own parser (all in one process, so it is quick). Returns the syntax errors.</summary>
    public static List<string> ParseErrors(IReadOnlyDictionary<string, string> scriptsByName)
    {
        RequireOrSkip();
        string dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "e4go-parse-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var utf8WithBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
            int n = 0;
            foreach (var (name, script) in scriptsByName)
                File.WriteAllText(System.IO.Path.Combine(dir, $"{++n:000}-{Sanitize(name)}.ps1"), script, utf8WithBom);

            const string command =
                "$bad = 0; foreach ($f in Get-ChildItem -LiteralPath $env:E4GO_PARSE_DIR -Filter *.ps1) { " +
                "$t = $null; $e = $null; [void][System.Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$t, [ref]$e); " +
                "foreach ($x in $e) { $bad++; $f.Name + ': ' + $x.Message + ' (line ' + $x.Extent.StartLineNumber + ')' } }; if ($bad) { exit 1 }";
            var result = Run(new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", command }, TimeSpan.FromSeconds(60),
                new Dictionary<string, string?> { ["E4GO_PARSE_DIR"] = dir });

            if (result.TimedOut) throw new AssertionException("The PowerShell parser did not finish.");
            return result.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static string Sanitize(string name) =>
        new string(name.Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray());
}
