using System.Globalization;
using System.Text.RegularExpressions;
using E4GO.Core.Actions;
using static E4GO.Core.Tests.Stage67Support;

namespace E4GO.Core.Tests;

public sealed class Stage7HardwareTests
{
    private const string HardwarePage = HardwareActions.Page;

    private static readonly string[] Titles =
    {
        "Hardware snapshot", "CPU usage and processor information", "Memory (RAM) usage", "GPU usage and memory",
        "Disk usage and free space", "Temperatures"
    };

    private static IEnumerable<ActionDefinition> All() => New(HardwarePage, Titles);

    [Test]
    public void Every_hardware_item_only_reads_and_needs_no_confirmation_or_administrator()
    {
        Assert.Equal(Titles.Length, Page(HardwarePage).Count, "Unexpected items on the Hardware Monitor page.");
        foreach (var check in All())
        {
            Assert.Equal(RiskLevel.ReadOnly, check.Risk, check.Title);
            Assert.Equal(ConfirmationMode.None, check.Confirmation, check.Title);
            Assert.False(check.RequiresAdmin, check.Title);
        }
    }

    [Test]
    public void Hardware_checks_take_a_short_reading_and_never_monitor_in_the_background()
    {
        AssertNoMatch(All(), new Regex(@"\bwhile\b|Register-\w+|Start-Job|ThreadJob|ScheduledTask|-Continuous|\bTimer\b|Wait-Event", RegexOptions.IgnoreCase),
            "must not keep monitoring");
        foreach (var check in All())
        {
            string script = Script(check);
            foreach (Match sleep in Regex.Matches(script, @"Sleep\((\d+)\)"))
                Assert.True(int.Parse(sleep.Groups[1].Value) <= 1000, $"'{check.Title}' waits too long.");
            Assert.True(!script.Contains("for (") || script.Contains("$i -lt 3"), $"'{check.Title}' must take at most three readings.");
        }
    }

    [Test]
    public void Hardware_checks_use_sources_that_work_on_every_Windows_language()
    {
        // Performance counter paths such as "\Processor(_Total)\..." are translated on non-English Windows; CIM classes are not.
        AssertNoMatch(All(), new Regex(@"Get-Counter|\\Processor\(|\\PhysicalDisk\(|\\Memory\\", RegexOptions.IgnoreCase), "uses a translated counter path");
    }

    [Test]
    public void The_CPU_temperature_is_declared_unavailable_and_zone_readings_are_not_presented_as_the_CPU()
    {
        string script = Script(Get(HardwarePage, "Temperatures"));
        Assert.Contains("Say 'CPU temperature' $null", script);
        Assert.Contains("NOT the CPU core", script);
        Assert.Contains("Test-PlausibleCelsius", script);
        Assert.Contains("nvidia-smi", script);
    }

    [Test]
    public void The_snapshot_includes_every_section()
    {
        string script = Script(Get(HardwarePage, "Hardware snapshot"));
        foreach (string header in new[] { "=== CPU ===", "=== MEMORY (RAM) ===", "=== GPU ===", "=== DISKS ===", "=== TEMPERATURES ===" })
            Assert.Contains(header, script);
    }

    [Test]
    public void Every_hardware_script_is_valid_powershell()
    {
        PowerShellHost.RequireOrSkip();
        var errors = PowerShellHost.ParseErrors(ScriptsByTitle(All()));
        Assert.True(errors.Count == 0, "PowerShell syntax errors:\n  " + string.Join("\n  ", errors));
    }

    [Test]
    public void Hardware_helper_functions_give_the_right_answers()
    {
        PowerShellHost.RequireOrSkip();
        // Invariant culture so decimals read the same on every Windows language.
        const string probe = """
            [System.Threading.Thread]::CurrentThread.CurrentCulture = [System.Globalization.CultureInfo]::InvariantCulture
            'zone=' + (ConvertFrom-DeciKelvin 3231.5)
            'p1=' + (Test-PlausibleCelsius 50)
            'p2=' + (Test-PlausibleCelsius -273.2)
            'p3=' + (Test-PlausibleCelsius 200)
            'p4=' + (Test-PlausibleCelsius $null)
            'mean=' + (Get-Mean @(1, $null, 3))
            'mean2=' + [string](Get-Mean @())
            'smi1=' + (ConvertTo-SmiNumber '62')
            'smi2=' + [string](ConvertTo-SmiNumber '[N/A]')
            'pct=' + (Format-Percent 250)
            'pct2=' + [string](Format-Percent $null)
            'samples=' + @(Get-Samples { 'row' }).Count
            """;
        var result = PowerShellHost.RunScript(HardwareActions.Helpers + probe, TimeSpan.FromSeconds(30));
        Assert.True(!result.TimedOut && result.ExitCode == 0 && result.StdErr.Length == 0, "Helper probe failed: " + result.All);

        var values = result.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        Assert.SequenceEqual(new[]
        {
            "zone=50", "p1=True", "p2=False", "p3=False", "p4=False", "mean=2", "mean2=", "smi1=62", "smi2=", "pct=100.0 %", "pct2=",
            // Three readings are taken and the first (which only primes the counters) is dropped.
            "samples=2"
        }, values);
    }

    [Test]
    public void Hardware_checks_finish_cleanly_and_say_when_something_is_unavailable()
    {
        PowerShellHost.RequireOrSkip();
        foreach (var check in All())
        {
            var result = PowerShellHost.RunAction(check, TimeSpan.FromSeconds(80));
            Assert.False(result.TimedOut, $"'{check.Title}' did not finish.");
            Assert.True(result.ExitCode == 0, $"'{check.Title}' exited with {result.ExitCode}: {result.All}");
            Assert.True(result.StdErr.Trim().Length == 0, $"'{check.Title}' wrote raw errors: {result.StdErr}");
            Assert.False(Regex.IsMatch(result.StdOut, @"At line:\d+|CategoryInfo|Exception calling|is not recognized as \w+ name"), result.StdOut);
            if (!OperatingSystem.IsWindows())
                Assert.Contains("Unavailable", result.StdOut, $"'{check.Title}' must say a reading is unavailable rather than invent one.");
        }
    }

    // ---- Real data cross-checks: only meaningful on a Windows PC ---------------------------------------------

    [Test]
    public void On_Windows_the_memory_numbers_are_real_and_consistent()
    {
        string output = RunOnWindows("Memory (RAM) usage");
        var m = Regex.Match(output, @"Used:\s+([\d.,]+) GB of ([\d.,]+) GB \((\d+) %\)");
        Assert.True(m.Success, "No memory line: " + output);

        double used = Number(m.Groups[1].Value), total = Number(m.Groups[2].Value);
        double physical = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / (1024d * 1024 * 1024);
        Assert.True(used > 0 && used <= total, output);
        Assert.True(Math.Abs(total - physical) <= physical * 0.15, $"Total {total} GB does not match the PC's {physical:N1} GB.");
    }

    [Test]
    public void On_Windows_the_logical_processor_count_matches_the_system()
    {
        if (Environment.ProcessorCount > 64) throw new SkipException("processor groups make the comparison unreliable above 64 logical processors");
        string output = RunOnWindows("CPU usage and processor information");
        var counts = Regex.Matches(output, @"Cores / logical processors:\s+\d+ / (\d+)").Select(x => int.Parse(x.Groups[1].Value)).ToList();
        Assert.True(counts.Count > 0, "No processor line: " + output);
        Assert.Equal(Environment.ProcessorCount, counts.Sum(), "Logical processors");
    }

    [Test]
    public void On_Windows_the_system_drive_free_space_matches_the_system()
    {
        string output = RunOnWindows("Disk usage and free space");
        string drive = Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\');
        var m = Regex.Match(output, Regex.Escape(drive) + @"\s+([\d.,]+) GB free of ([\d.,]+) GB");
        Assert.True(m.Success, $"No line for {drive}: {output}");

        double expected = new DriveInfo(drive).TotalFreeSpace / (1024d * 1024 * 1024);
        Assert.True(Math.Abs(Number(m.Groups[1].Value) - expected) < 2, $"Free space {m.Groups[1].Value} GB, system says {expected:N1} GB.");
    }

    private static string RunOnWindows(string title)
    {
        if (!OperatingSystem.IsWindows()) throw new SkipException("needs a real Windows PC");
        var result = PowerShellHost.RunAction(Get(HardwarePage, title), TimeSpan.FromSeconds(80));
        Assert.True(result.ExitCode == 0 && result.StdErr.Trim().Length == 0, result.All);
        return result.StdOut;
    }

    // PowerShell formats numbers with the PC's own separators, so parse with the current culture.
    private static double Number(string text) => double.Parse(text, NumberStyles.Number, CultureInfo.CurrentCulture);
}
