using System.Text;

namespace E4GO.Core.Actions;

/// <summary>
/// A program and its arguments. Arguments are passed as a list, never joined into a shell string.
/// <paramref name="OutputEncoding"/> is how the program encodes what it prints; null means UTF-8.
/// </summary>
public sealed record CommandSpec(string FileName, IReadOnlyList<string> Arguments, Encoding? OutputEncoding = null)
{
    // Forces UTF-8 output so non-English Windows text is not garbled, and silences progress records
    // that would otherwise be serialised onto stderr when the output is redirected.
    private const string PowerShellPreamble =
        "$utf8 = [System.Text.UTF8Encoding]::new($false); " +
        "[Console]::OutputEncoding = $utf8; $OutputEncoding = $utf8; " +
        "$ProgressPreference = 'SilentlyContinue'; " +
        WindowsModulesOnly;

    // Windows PowerShell would auto-load modules from Documents (writable without admin rights), or PowerShell 7's
    // modules when the app was started from it. Every module the scripts use ships in Windows' own folder.
    internal const string WindowsModulesOnly =
        "if ($PSVersionTable.PSEdition -eq 'Desktop') { $env:PSModulePath = $PSHOME + '\\Modules' }; ";

    /// <summary>
    /// Runs fixed, application-owned PowerShell without a window, profile or prompts.
    /// Callers must never pass user-entered text as the script.
    /// </summary>
    public static CommandSpec PowerShell(string script)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(script);
        return new CommandSpec("powershell.exe",
            new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", PowerShellPreamble + script });
    }
}
