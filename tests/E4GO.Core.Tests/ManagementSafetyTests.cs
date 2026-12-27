using System.Diagnostics;
using System.Text.RegularExpressions;
using E4GO.Core.Actions;
using E4GO.Core.Network;
using E4GO.Core.WindowsManagement;

namespace E4GO.Core.Tests;

/// <summary>Rules that apply to every script the network and Windows management features can produce.</summary>
public sealed class ManagementSafetyTests
{
    private static string Script(ActionDefinition action) => string.Join("\n", action.Command.Arguments);

    private static NetworkAdapterInfo Adapter(string name = "Ethernet") => new(
        12, name, "Intel(R) Ethernet Connection", "{3F2504E0-4F89-11D3-9A0C-0305E82C3301}", "Up", null, null, true, false,
        Array.Empty<string>(), null, Array.Empty<string>(), Array.Empty<string>(), "Enabled");

    /// <summary>Every action the features can build, with hostile names where a name is involved.</summary>
    private static List<ActionDefinition> EverythingBuilt()
    {
        string hostile = "It's a \u2018trap\u2019 $(calc) `n \"q\" ;";
        var requests = new List<ActionRequest>
        {
            DnsActions.SetProvider(Adapter(), DnsProviders.Quad9, false),
            DnsActions.SetCustom(Adapter(), "192.168.1.53", "9.9.9.9", false),
            DnsActions.ResetToAutomatic(Adapter(), false),
            DnsActions.Restore(Adapter(), new DnsBackup(DateTime.UtcNow, "{3F2504E0-4F89-11D3-9A0C-0305E82C3301}", "Ethernet", new[] { "1.1.1.1" }, "t"), false),
            DnsActions.Test(new[] { "1.1.1.1" }),
            StartupActions.SetEnabled(new StartupEntry(hostile, StartupScope.Machine, StartupSource.Run32, "x", true), false),
            StartupActions.SetEnabled(new StartupEntry("a.lnk", StartupScope.User, StartupSource.StartupFolder, "x", false), true),
            ServiceActions.Create(ServiceCommand.Stop, new ServiceInfo("MSSQL$SQLEXPRESS", "SQL", "Running", "Manual", false, true)),
            ServiceActions.Create(ServiceCommand.Restart, new ServiceInfo("Spooler", "Print Spooler", "Running", "Auto", false, true)),
            ServiceActions.Create(ServiceCommand.SetDisabled, new ServiceInfo("Spooler", "Print Spooler", "Running", "Auto", false, true)),
            ServiceActions.Create(ServiceCommand.Start, new ServiceInfo("Spooler", "Print Spooler", "Stopped", "Manual", false, true)),
            WingetActions.UpdateSelected(new[] { new WingetPackage("Git", "Git.Git", "1", "2", "winget"), new WingetPackage("N", "Notepad++.Notepad++", "1", "2", "winget") }),
            WingetActions.Export("C:\\Users\\O'Brien \u2018x\u2019\\apps.json"),
            WingetActions.Import("C:\\Users\\O'Brien \u2018x\u2019\\apps.json", new WingetExportFile(new[] { "Git.Git" })),
        };

        foreach (ActionRequest request in requests)
            Assert.True(request.IsValid, request.Error ?? string.Empty);

        var actions = requests.Select(r => r.Action!).ToList();
        actions.AddRange(ManagementCatalog.Actions());
        actions.AddRange(new[] { AdapterInventory.LoadAction(), StartupInventory.LoadAction(), ServiceInventory.LoadAction() });
        return actions;
    }

    // ---------- quoting and the JSON hand-off ----------

    [Test]
    public void Quote_doubles_every_kind_of_single_quote_and_keeps_everything_else_literal()
    {
        Assert.Equal("'plain'", PowerShellLiteral.Quote("plain"));
        Assert.Equal("''", PowerShellLiteral.Quote(string.Empty));
        Assert.Equal("'It''s'", PowerShellLiteral.Quote("It's"));
        Assert.Equal("'\u2018\u2018a\u2019\u2019 \u201A\u201A \u201B\u201B'", PowerShellLiteral.Quote("\u2018a\u2019 \u201A \u201B"));
        Assert.Equal("'$(calc) `n \"q\" ; $x'", PowerShellLiteral.Quote("$(calc) `n \"q\" ; $x"), "nothing but the quote characters needs touching inside a single-quoted string");
        Assert.Equal("@('a', 'b''c')", PowerShellLiteral.Array(new[] { "a", "b'c" }));
        Assert.Equal("@()", PowerShellLiteral.Array(Array.Empty<string>()));
    }

    [Test]
    public void Quote_refuses_control_characters_instead_of_embedding_them()
    {
        foreach (string bad in new[] { "a\nb", "a\rb", "a\tb", "a\0b", "a\u0085b", "a\u001Bb" })
            Assert.Throws<ArgumentException>(() => PowerShellLiteral.Quote(bad));
        Assert.Throws<ArgumentNullException>(() => PowerShellLiteral.Quote(null!));
    }

    [Test]
    public void The_marker_line_is_found_among_other_output_and_bad_data_gives_a_message()
    {
        Assert.Equal("[1]", ScriptJson.Find(new[] { "x", "  E4GO-JSON:[1]", "E4GO-JSON:[2]" }));
        Assert.True(ScriptJson.Find(new[] { "[1]", "no marker" }) is null);

        var wrongShape = ScriptJson.ParseArray(new[] { "E4GO-JSON:\"text\"" }, "thing", _ => "x");
        Assert.True(wrongShape.Succeeded, "a value that is neither an array nor an object just gives no items");
        Assert.Equal(0, wrongShape.Items.Count);

        var single = ScriptJson.ParseArray(new[] { "E4GO-JSON:{\"A\":\"x\"}" }, "thing", e => ScriptJson.GetString(e, "A"));
        Assert.Equal(1, single.Items.Count, "a single object (PowerShell unrolled a one-item list) is accepted");

        var bad = ScriptJson.ParseArray(new[] { "E4GO-JSON:[{" }, "thing", _ => "x");
        Assert.False(bad.Succeeded);
        Assert.Contains("thing", bad.Error!);
    }

    // ---------- rules every built script must follow ----------

    [Test]
    public void Read_only_scripts_that_are_built_on_demand_follow_the_same_rules_as_the_catalog()
    {
        // The same pattern CatalogTests applies to the fixed read-only checks.
        var forbidden = new Regex(
            @"\b(Set|Remove|Stop|Start|New|Clear|Restart|Disable|Enable|Install|Uninstall|Add|Register|Unregister|Update|Repair|Reset|Invoke|Out)-(?!String|Host|Null)\w+|\bFormat-Volume\b|\b(taskkill|shutdown|diskpart|bcdedit|sfc|dism|chkdsk)\b|\breg(\.exe)?\s+(add|delete|import)\b",
            RegexOptions.IgnoreCase);

        List<ActionDefinition> readOnly = EverythingBuilt().Where(a => a.Risk == RiskLevel.ReadOnly).ToList();
        Assert.Equal(8, readOnly.Count, "3 lists, the DNS test, the export and the 3 fixed checks");
        foreach (ActionDefinition action in readOnly)
        {
            Assert.False(action.RequiresAdmin, $"'{action.Title}' is read-only and must not need administrator");
            Match match = forbidden.Match(Script(action));
            Assert.False(match.Success, $"read-only '{action.Title}' contains '{match.Value}'");
        }
    }

    [Test]
    public void No_built_script_downloads_or_runs_code_it_did_not_ship_with()
    {
        var forbidden = new Regex(@"Invoke-Expression|\biex\b|Invoke-WebRequest|\biwr\b|DownloadString|DownloadFile|-EncodedCommand|FromBase64String|Start-BitsTransfer",
            RegexOptions.IgnoreCase);

        foreach (ActionDefinition action in EverythingBuilt())
        {
            Match match = forbidden.Match(Script(action));
            Assert.False(match.Success, $"'{action.Title}' contains '{match.Value}'");
        }
    }

    [Test]
    public void Every_change_explains_itself_and_asks_before_it_runs()
    {
        foreach (ActionDefinition action in EverythingBuilt().Where(a => a.Risk != RiskLevel.ReadOnly))
        {
            Assert.True(action.Impact is { Length: > 30 }, $"'{action.Title}' needs a real impact text");
            Assert.True(action.Confirmation != ConfirmationMode.None, $"'{action.Title}' must ask first");
        }
    }

    [Test]
    public void Odd_adapter_names_do_not_break_building_an_action()
    {
        foreach (string name in new[] { "以太网", "Wi-Fi 2 \u2018home\u2019", "Ethernet <&> \"x\"", new string('x', 200), "a b\u00A0c" })
        {
            var request = DnsActions.SetProvider(Adapter(name), DnsProviders.Google, false);
            Assert.True(request.IsValid, $"{name}: {request.Error}");
            Assert.False(Script(request.Action!).Contains(name), "the adapter name is display text and never goes into the script");
        }
    }

    [Test]
    public void The_page_names_used_by_the_features_exist_in_the_catalog_so_the_panels_can_attach_to_them()
    {
        var catalog = ActionCatalog.Create();

        Assert.Equal("Network Tools", DnsActions.Page);
        Assert.Equal("Processes & Services", StartupActions.Page);
        Assert.Equal("Processes & Services", ServiceActions.Page);
        Assert.Equal("Updates & Packages", WingetActions.Page);

        foreach (string page in new[] { DnsActions.Page, StartupActions.Page, WingetActions.Page })
            Assert.True(catalog.TryGetValue(page, out var actions) && actions.Count > 0, $"page '{page}' must be live");
    }

    [Test]
    public void The_existing_pages_keep_their_original_actions()
    {
        var catalog = ActionCatalog.Create();
        string[] network = catalog["Network Tools"].Select(a => a.Title).ToArray();

        foreach (string title in new[] { "Flush DNS cache", "Release and renew IP address", "Network adapters", "DNS server configuration", "Connectivity check" })
            Assert.True(network.Contains(title), $"'{title}' must still be on Network Tools");
        Assert.True(catalog["System Information"].Any(a => a.Title == "Installed applications"));
        Assert.True(catalog["Updates & Packages"].Any(a => a.Title == WingetUpdates.CheckActionTitle));
        Assert.True(catalog["Processes & Services"].Any(a => a.Title == "Startup entries"));
    }

    // ---------- the real PowerShell parser ----------

    private static string? FindPowerShell()
    {
        string[] names = OperatingSystem.IsWindows() ? new[] { "powershell.exe", "pwsh.exe" } : new[] { "pwsh" };
        foreach (string directory in (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (string name in names)
            {
                string candidate = Path.Combine(directory, name);
                if (File.Exists(candidate)) return candidate;
            }
        }

        return null;
    }

    [Test]
    public void Every_built_script_parses_as_PowerShell_when_PowerShell_is_available()
    {
        string? powershell = FindPowerShell();
        if (powershell is null) return; // PowerShell is always there on Windows; on a build machine without it this check is skipped.

        using var temp = new TempDir();
        int count = 0;
        foreach (ActionDefinition action in EverythingBuilt().Where(a => a.Command.FileName.Contains("powershell", StringComparison.OrdinalIgnoreCase)))
        {
            // With a BOM: Windows PowerShell 5.1 would otherwise read the file as ANSI, not UTF-8.
            File.WriteAllText(temp.File($"{++count:000}.ps1"), action.Command.Arguments[^1], new System.Text.UTF8Encoding(true));
        }

        Assert.True(count >= 20, $"expected many scripts, found {count}");

        string parser = "$bad = foreach ($f in Get-ChildItem -LiteralPath " + PowerShellLiteral.Quote(temp.Path) + " -Filter *.ps1) { " +
                        "$e = $null; $t = $null; [void][System.Management.Automation.Language.Parser]::ParseFile($f.FullName, [ref]$t, [ref]$e); " +
                        "foreach ($x in $e) { $f.Name + ' line ' + $x.Extent.StartLineNumber + ': ' + $x.Message } }; " +
                        "if ($bad) { $bad; exit 1 }";

        var info = new ProcessStartInfo(powershell) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string argument in new[] { "-NoProfile", "-NonInteractive", "-Command", parser }) info.ArgumentList.Add(argument);

        using Process process = Process.Start(info)!;
        string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        Assert.True(process.WaitForExit(60_000), "the PowerShell parse check hung");
        Assert.Equal(0, process.ExitCode, "a built script does not parse:\n" + output);
    }
}
