using System.Text.RegularExpressions;
using E4GO.Core.Actions;

namespace E4GO.Core.Tests;

public sealed class ActionCatalogTests
{
    private static readonly string[] DiagnosticPages =
    {
        "System Information", "Network Tools", "Processes & Services",
        "Disk & Storage", "Security & Defender", "Intrusion Check"
    };

    private static List<ActionDefinition> All() => ActionCatalog.Create().Values.SelectMany(v => v).ToList();

    [Test]
    public void Every_diagnostic_page_has_at_least_one_action()
    {
        var catalog = ActionCatalog.Create();
        foreach (string page in DiagnosticPages)
        {
            Assert.True(catalog.TryGetValue(page, out var actions) && actions.Count > 0, $"page '{page}' has no actions");
            Assert.True(actions!.All(a => a.Page == page), $"an action on '{page}' reports a different page");
        }
    }

    [Test]
    public void Action_ids_are_unique_across_the_whole_catalog()
    {
        var duplicates = All().GroupBy(a => a.Id).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.Equal(0, duplicates.Count, "duplicate ids: " + string.Join(", ", duplicates));
    }

    [Test]
    public void Titles_are_unique_within_a_page_so_the_log_and_the_list_are_unambiguous()
    {
        foreach (var page in ActionCatalog.Create())
        {
            var duplicates = page.Value.GroupBy(a => a.Title).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            Assert.Equal(0, duplicates.Count, $"duplicate titles on '{page.Key}': " + string.Join(", ", duplicates));
        }
    }

    [Test]
    public void Read_only_checks_contain_no_state_changing_cmdlets_or_tools()
    {
        var forbidden = new Regex(
            @"\b(Set|Remove|Stop|Start|New|Clear|Restart|Disable|Enable|Install|Uninstall|Add|Register|Unregister|Update|Repair|Reset|Invoke|Out)-(?!String|Host|Null)\w+|\bFormat-Volume\b|\b(taskkill|shutdown|diskpart|bcdedit|sfc|dism|chkdsk)\b|\breg(\.exe)?\s+(add|delete|import)\b",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        var readOnly = All().Where(a => a.Risk == RiskLevel.ReadOnly).ToList();
        Assert.True(readOnly.Count >= 20, $"expected the existing checks to be present, found {readOnly.Count}");
        foreach (var action in readOnly)
        {
            string text = string.Join(" ", action.Command.Arguments);
            var match = forbidden.Match(text);
            Assert.False(match.Success, $"read-only check '{action.Title}' contains '{match.Value}'");
        }
    }

    [Test]
    public void Every_changing_action_explains_its_impact_and_has_a_command()
    {
        foreach (var action in All().Where(a => a.Risk != RiskLevel.ReadOnly))
        {
            Assert.True(!string.IsNullOrWhiteSpace(action.Impact), $"'{action.Title}' has no impact text");
            Assert.True(!string.IsNullOrWhiteSpace(action.Command.FileName), $"'{action.Title}' has no command");
        }
    }

    [Test]
    public void Flush_DNS_cache_is_a_confirmed_admin_action_that_only_runs_ipconfig_flushdns()
    {
        var flush = All().Single(a => a.Title == "Flush DNS cache");

        Assert.Equal("Network Tools", flush.Page);
        Assert.Equal(RiskLevel.Changes, flush.Risk);
        Assert.True(flush.RequiresAdmin);
        Assert.Equal("ipconfig.exe", flush.Command.FileName);
        Assert.SequenceEqual(new[] { "/flushdns" }, flush.Command.Arguments);
    }

    [Test]
    public void System_Repair_actions_are_confirmed_admin_actions_with_no_time_limit()
    {
        // The single-command DISM and SFC actions. The page also has a guided sequence, CHKDSK and a restore point (see Batch2CatalogTests).
        var repair = ActionCatalog.Create()["System Repair"]
            .Where(a => a.AllSteps.Count == 1 && a.Command.FileName is "dism.exe" or "sfc.exe")
            .ToList();

        string[] expected =
        {
            "dism.exe /Online /Cleanup-Image /CheckHealth",
            "dism.exe /Online /Cleanup-Image /RestoreHealth",
            "dism.exe /Online /Cleanup-Image /ScanHealth",
            "sfc.exe /scannow"
        };
        Assert.SequenceEqual(expected,
            repair.Select(a => a.Command.FileName + " " + string.Join(" ", a.Command.Arguments)).OrderBy(x => x, StringComparer.Ordinal));

        foreach (var action in repair)
        {
            Assert.Equal("System Repair", action.Page);
            Assert.Equal(RiskLevel.Changes, action.Risk);
            Assert.True(action.RequiresAdmin, $"'{action.Title}' needs administrator rights");
            Assert.True(action.Timeout is null, $"'{action.Title}' runs for many minutes, so the 60-second check limit must not apply");
        }

        Assert.Equal(System.Text.Encoding.Unicode, repair.Single(a => a.Command.FileName == "sfc.exe").Command.OutputEncoding,
            "sfc.exe writes UTF-16");
    }
}
