using System.Text.RegularExpressions;
using E4GO.Core.Actions;
using static E4GO.Core.Tests.Stage67Support;

namespace E4GO.Core.Tests;

public sealed class Stage7SecurityTests
{
    private const string SecurityPage = SecurityActions.Page;

    private static readonly string[] ReadOnlyTitles = { "Defender protection summary", "Windows security audit" };
    private static readonly string[] ActionTitles = { "Defender quick scan", "Defender full scan", "Stop a running Defender scan" };

    private static IEnumerable<ActionDefinition> All() => New(SecurityPage, ReadOnlyTitles.Concat(ActionTitles).ToArray());

    [Test]
    public void Reports_only_read_and_scans_ask_first_and_need_administrator()
    {
        foreach (var check in New(SecurityPage, ReadOnlyTitles))
        {
            Assert.Equal(RiskLevel.ReadOnly, check.Risk, check.Title);
            Assert.False(check.RequiresAdmin, $"'{check.Title}' must work without administrator rights (it says what it could not read).");
        }
        foreach (var action in New(SecurityPage, ActionTitles))
        {
            Assert.Equal(RiskLevel.Changes, action.Risk, action.Title);
            Assert.Equal(ConfirmationMode.YesNo, action.Confirmation, action.Title);
            Assert.True(action.RequiresAdmin, $"'{action.Title}' needs administrator rights.");
            Assert.True(!string.IsNullOrWhiteSpace(action.Impact), $"'{action.Title}' must explain what it does.");
        }
    }

    [Test]
    public void No_security_item_can_change_or_turn_off_protection()
    {
        var forbidden = new Regex(
            @"Set-MpPreference|Add-MpPreference|Remove-MpPreference|Remove-MpThreat|DisableRealtimeMonitoring|DisableAntiSpyware|" +
            @"Set-NetFirewall|netsh\s+advfirewall|Disable-\w+|Stop-Service|Set-Service|\bsc(\.exe)?\s+(stop|config|delete)\b|" +
            @"Set-ItemProperty|New-ItemProperty|Remove-ItemProperty|\breg(\.exe)?\s+(add|delete)\b|Uninstall-\w+|Set-ExecutionPolicy|bcdedit",
            RegexOptions.IgnoreCase);
        AssertNoMatch(All(), forbidden, "must never change or disable a security setting");
    }

    [Test]
    public void Scans_use_the_documented_Defender_scan_types_and_warn_about_Defender_remediation()
    {
        var quick = Get(SecurityPage, "Defender quick scan");
        var full = Get(SecurityPage, "Defender full scan");
        Assert.Contains("-Scan -ScanType 1", Script(quick));
        Assert.Contains("-Scan -ScanType 2", Script(full));
        foreach (var scan in new[] { quick, full })
        {
            string script = Script(scan);
            Assert.False(script.Contains("@@"), "A placeholder was not replaced.");
            Assert.False(script.Contains("DisableRemediation"), "Scans must keep Defender's normal protection.");
            Assert.Equal(1, Regex.Matches(script, @"& \$mp ").Count, "Exactly one Defender command.");
            Assert.Contains("quarantine", scan.Impact!);
            Assert.Contains("Stop a running Defender scan", scan.Impact!, "Cancel does not end the background scan, so say how to.");
        }
        Assert.Contains("an hour or more", full.Impact!);
    }

    [Test]
    public void Stopping_a_scan_only_cancels_the_scan()
    {
        string script = Script(Get(SecurityPage, "Stop a running Defender scan"));
        Assert.Contains("& $mp -Scan -Cancel", script);
        Assert.Equal(1, Regex.Matches(script, @"& \$mp ").Count);
        Assert.False(Regex.IsMatch(script, @"-ScanType|-RemoveDefinitions|-Restore|-SignatureUpdate"));
    }

    [Test]
    public void The_audit_covers_the_common_misconfigurations_and_never_prints_a_stored_password()
    {
        string script = Script(Get(SecurityPage, "Windows security audit"));
        foreach (string area in new[]
        {
            "Windows Update", "Real-time protection", "Tamper Protection", "Defender exclusions", "Windows Firewall", "User Account Control",
            "SmartScreen", "Guest account", "Automatic sign-in", "Remote Desktop", "SMB1", "Secure Boot", "TPM", "Memory integrity", "Drive encryption"
        })
            Assert.Contains($"'{area}'", script, $"The audit should report on {area}.");
        Assert.Contains("WHAT TO FIX FIRST (nothing has been changed for you)", script);

        var mentions = Regex.Matches(script, "DefaultPassword");
        Assert.Equal(1, mentions.Count, "The stored password may only be tested for existence.");
        Assert.Contains("$passwordStored = $null -ne (Get-RegValue $winlogon 'DefaultPassword')", script);
    }

    [Test]
    public void Every_security_script_is_valid_powershell()
    {
        PowerShellHost.RequireOrSkip();
        var errors = PowerShellHost.ParseErrors(ScriptsByTitle(All()));
        Assert.True(errors.Count == 0, "PowerShell syntax errors:\n  " + string.Join("\n  ", errors));
    }

    [Test]
    public void The_audit_runs_cleanly_and_its_summary_matches_its_findings()
    {
        PowerShellHost.RequireOrSkip();
        var result = PowerShellHost.RunAction(Get(SecurityPage, "Windows security audit"), TimeSpan.FromSeconds(100));
        Assert.False(result.TimedOut, "The audit did not finish.");
        Assert.True(result.ExitCode == 0 && result.StdErr.Trim().Length == 0, "Audit failed: " + result.All);

        var summary = Regex.Match(result.StdOut, @"(\d+) OK, (\d+) warning\(s\), (\d+) to consider, (\d+) could not be checked\.");
        Assert.True(summary.Success, "No summary line: " + result.StdOut);
        Assert.Equal(CountLevel(result.StdOut, "OK"), int.Parse(summary.Groups[1].Value), "OK count");
        Assert.Equal(CountLevel(result.StdOut, "WARNING"), int.Parse(summary.Groups[2].Value), "Warning count");
        Assert.Equal(CountLevel(result.StdOut, "INFO"), int.Parse(summary.Groups[3].Value), "Info count");
        Assert.Equal(CountLevel(result.StdOut, "UNKNOWN"), int.Parse(summary.Groups[4].Value), "Unknown count");

        if (!OperatingSystem.IsWindows())
        {
            // With no Windows to ask, nothing may be reported as fine or broken by guesswork.
            Assert.Equal(0, CountLevel(result.StdOut, "WARNING"), "A check that cannot be read must not become a warning: " + result.StdOut);
            Assert.True(CountLevel(result.StdOut, "UNKNOWN") >= 8, "Unreadable checks should say UNKNOWN: " + result.StdOut);
        }
    }

    [Test]
    public void The_Defender_summary_reports_unavailable_data_instead_of_inventing_it()
    {
        PowerShellHost.RequireOrSkip();
        var result = PowerShellHost.RunAction(Get(SecurityPage, "Defender protection summary"), TimeSpan.FromSeconds(60));
        Assert.False(result.TimedOut);
        Assert.True(result.ExitCode is 0 or 1 && result.StdErr.Trim().Length == 0, "Summary failed: " + result.All);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Contains("could not be read", result.StdOut);
            Assert.False(result.StdOut.Contains("[OK]"), "Nothing may be reported as fine when it was not read.");
        }
    }

    // ---- Scan outcome handling, exercised with a stand-in for MpCmdRun.exe (non-Windows only) -----------------

    [Test]
    public void A_clean_scan_reports_no_threats()
    {
        var quick = RunWithFakeDefender("Defender quick scan", fakeExitCode: 0);
        Assert.Equal(0, quick.ExitCode, quick.All);
        Assert.Contains("args: -Scan -ScanType 1", quick.StdOut);
        Assert.Contains("Defender reported no threats", quick.StdOut);

        var full = RunWithFakeDefender("Defender full scan", fakeExitCode: 0);
        Assert.Contains("args: -Scan -ScanType 2", full.StdOut);
    }

    [Test]
    public void A_scan_that_fails_is_not_reported_as_clean()
    {
        var result = RunWithFakeDefender("Defender quick scan", fakeExitCode: 2);
        Assert.Equal(1, result.ExitCode, result.All);
        Assert.Contains("did not finish normally (exit code 2)", result.StdOut);
        Assert.Contains("Protection history", result.StdOut, "exit code 2 can mean a threat is still there");
        Assert.False(result.StdOut.Contains("reported no threats"), "A failed scan must never look clean.");
    }

    [Test]
    public void Stop_scan_passes_the_cancel_request_and_the_exit_code_through()
    {
        var ok = RunWithFakeDefender("Stop a running Defender scan", fakeExitCode: 0);
        Assert.Equal(0, ok.ExitCode, ok.All);
        Assert.Contains("args: -Scan -Cancel", ok.StdOut);

        var nothing = RunWithFakeDefender("Stop a running Defender scan", fakeExitCode: 2);
        Assert.Equal(2, nothing.ExitCode, nothing.All);
        Assert.Contains("If no scan was running", nothing.StdOut);
    }

    [Test]
    public void Scan_items_stop_clearly_when_the_Defender_tool_is_missing()
    {
        PowerShellHost.RequireOrSkip();
        string empty = Path.Combine(Path.GetTempPath(), "e4go-no-defender-" + Guid.NewGuid().ToString("N"));
        // ProgramFiles must be replaced inside the session: an override set on the new process is not guaranteed to
        // survive startup on Windows, and then this test finds the real MpCmdRun.exe and starts a real scan.
        const string hideDefender = "$env:ProgramFiles = $env:E4GO_TEST_PROGRAMFILES\n";
        foreach (string title in ActionTitles)
        {
            var result = PowerShellHost.RunScript(hideDefender + Script(Get(SecurityPage, title)), TimeSpan.FromSeconds(60),
                new Dictionary<string, string?> { ["E4GO_TEST_PROGRAMFILES"] = empty });
            Assert.Equal(1, result.ExitCode, $"{title}: {result.All}");
            Assert.Contains("was not found", result.StdOut);
            Assert.False(result.StdOut.Contains("reported no threats"), $"'{title}' must never look clean: {result.StdOut}");
            Assert.True(result.StdErr.Length == 0, result.StdErr);
        }
    }

    private static PowerShellHost.Result RunWithFakeDefender(string title, int fakeExitCode)
    {
        PowerShellHost.RequireOrSkip();
        if (OperatingSystem.IsWindows())
            throw new SkipException("uses a Unix-style stand-in for MpCmdRun.exe; on Windows the real Defender is not started by tests");

        string programFiles = Path.Combine(Path.GetTempPath(), "e4go-fake-defender-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(programFiles);
        try
        {
            // pwsh's Join-Path turns the script's "Windows Defender\MpCmdRun.exe" into a normal nested path here.
            Directory.CreateDirectory(Path.Combine(programFiles, "Windows Defender"));
            string tool = Path.Combine(programFiles, "Windows Defender", "MpCmdRun.exe");
            File.WriteAllText(tool, $"#!/bin/sh\necho \"args: $@\"\nexit {fakeExitCode}\n");
            File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

            return PowerShellHost.RunAction(Get(SecurityPage, title), TimeSpan.FromSeconds(60),
                new Dictionary<string, string?> { ["ProgramFiles"] = programFiles });
        }
        finally
        {
            Directory.Delete(programFiles, recursive: true);
        }
    }
}
