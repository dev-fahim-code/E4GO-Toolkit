using System.Text.RegularExpressions;
using E4GO.Core.Actions;

namespace E4GO.Core.Tests;

/// <summary>Catalog rules for the repair, update, cleanup and crash-viewer actions added after 1.2.0.</summary>
public sealed class Batch2CatalogTests
{
    private static List<ActionDefinition> All() => ActionCatalog.Create().Values.SelectMany(v => v).ToList();

    private static ActionDefinition Get(string title) => All().Single(a => a.Title == title);

    private static string Script(ActionDefinition action) => string.Join("\n", action.AllSteps.SelectMany(s => s.Command.Arguments));

    [Test]
    public void The_new_pages_now_have_actions_on_the_right_page()
    {
        var catalog = ActionCatalog.Create();
        foreach (string page in new[] { "Updates & Packages", "Cleanup & Optimization", "Gaming & Crash Fix" })
        {
            Assert.True(catalog.TryGetValue(page, out var actions) && actions.Count > 0, $"page '{page}' has no actions");
            Assert.True(actions!.All(a => a.Page == page), $"an action on '{page}' reports a different page");
        }
    }

    [Test]
    public void Guided_repair_runs_DISM_restore_health_then_SFC_after_a_single_confirmation()
    {
        var guided = Get("Guided repair: DISM restore, then SFC");

        Assert.Equal("System Repair", guided.Page);
        Assert.Equal(RiskLevel.Changes, guided.Risk);
        Assert.True(guided.RequiresAdmin);
        Assert.True(guided.Timeout is null, "repairs run for many minutes; the user stops them with Cancel");
        Assert.Equal(2, guided.AllSteps.Count);

        var dism = guided.AllSteps[0].Command;
        Assert.Equal("dism.exe", dism.FileName);
        Assert.SequenceEqual(new[] { "/Online", "/Cleanup-Image", "/RestoreHealth" }, dism.Arguments);

        var sfc = guided.AllSteps[1].Command;
        Assert.Equal("sfc.exe", sfc.FileName);
        Assert.SequenceEqual(new[] { "/scannow" }, sfc.Arguments);
        Assert.Equal(System.Text.Encoding.Unicode, sfc.OutputEncoding, "sfc.exe writes UTF-16");
    }

    [Test]
    public void Every_sequence_names_each_of_its_steps_in_the_text_shown_before_confirming()
    {
        var sequences = All().Where(a => a.AllSteps.Count > 1).ToList();
        Assert.True(sequences.Count >= 1, "expected at least the guided repair");
        foreach (var action in sequences)
            foreach (var step in action.AllSteps)
                Assert.Contains(step.Label, action.Impact ?? "", $"'{action.Title}' does not tell the user about step '{step.Label}'");
    }

    [Test]
    public void CHKDSK_only_scans_the_system_drive_and_never_repairs_or_schedules_a_repair()
    {
        var chkdsk = Get("CHKDSK: scan the system drive (no repairs)");
        string script = Script(chkdsk);

        Assert.Equal("System Repair", chkdsk.Page);
        Assert.Equal(RiskLevel.Changes, chkdsk.Risk);
        Assert.True(chkdsk.RequiresAdmin);
        // Goes through PowerShell so the app never has to start chkdsk.exe, which some PCs refuse with "Access is denied".
        Assert.Equal("powershell.exe", chkdsk.Command.FileName);
        Assert.True(Regex.IsMatch(script, @"Repair-Volume -DriveLetter [A-Z] -Scan\b"), "it scans one drive letter");
        foreach (string repairSwitch in new[] { "-SpotFix", "-OfflineScanAndFix", "chkdsk" })
            Assert.False(script.Contains(repairSwitch, StringComparison.OrdinalIgnoreCase),
                $"the scan must not use {repairSwitch}");
        Assert.Contains("NoErrorsFound", script, "only a clean result may be shown as OK");
        Assert.Contains("exit 3", script);
        Assert.Contains("exit 1", script, "a scan that could not run must not be shown as OK");
    }

    [Test]
    public void Create_a_restore_point_does_not_switch_System_Protection_on_by_itself()
    {
        var restore = Get("Create a restore point");
        string script = Script(restore);

        Assert.Equal(RiskLevel.Changes, restore.Risk);
        Assert.True(restore.RequiresAdmin);
        Assert.Contains("Checkpoint-Computer", script);
        Assert.False(script.Contains("Enable-ComputerRestore"), "turning System Protection on is a separate decision for the user");
        Assert.Contains("exit 1", script, "a failure must reach the exit code so it is not shown as OK");
    }

    [Test]
    public void Windows_Update_reset_is_destructive_admin_only_and_renames_instead_of_deleting()
    {
        var reset = Get("Reset Windows Update components");
        string script = Script(reset);

        Assert.Equal("Updates & Packages", reset.Page);
        Assert.Equal(RiskLevel.Destructive, reset.Risk);
        Assert.Equal(ConfirmationMode.TypeYes, reset.Confirmation);
        Assert.True(reset.RequiresAdmin);
        Assert.Contains("SoftwareDistribution", script);
        Assert.Contains("catroot2", script);
        Assert.Contains("Rename-Item", script);
        Assert.False(script.Contains("Remove-Item"), "the old folders are kept as backups, never deleted");
        Assert.Contains("finally", script, "services must be started again even when a step fails");
        Assert.Contains("exit 1", script);
    }

    [Test]
    public void Temp_cleanups_are_destructive_limited_to_one_fixed_Temp_folder_and_never_follow_links()
    {
        var user = Get("Delete old files from your temp folder");
        var windows = Get("Delete old files from the Windows temp folder");

        foreach (var action in new[] { user, windows })
        {
            string script = Script(action);
            Assert.Equal("Cleanup & Optimization", action.Page);
            Assert.Equal(RiskLevel.Destructive, action.Risk);
            Assert.Equal(ConfirmationMode.TypeYes, action.Confirmation);
            Assert.Contains("ReparsePoint", script, "links and junctions must be skipped");
            Assert.Contains("-ne 'Temp'", script, "the folder must be called Temp before anything is deleted");
            Assert.Contains("AddDays(-2)", script, "recent files must be left alone");
            Assert.False(script.Contains("-Recurse"), "the folder is walked by hand so links are never entered");
            Assert.False(Regex.IsMatch(script, @"Remove-Item[^\r\n]*-Recurse"), "never delete whole folders");
        }

        Assert.False(user.RequiresAdmin, "your own temp folder needs no administrator rights");
        Assert.True(windows.RequiresAdmin);
        Assert.Contains("$env:LOCALAPPDATA", Script(user));
        Assert.Contains("$env:SystemRoot", Script(windows));
        Assert.False(Script(user).Contains("$env:TEMP"), "a redirected TEMP variable must not decide what is deleted");
    }

    [Test]
    public void The_temp_preview_is_read_only_and_counts_with_the_same_rules_as_the_delete()
    {
        var preview = Get("Preview old temp files");
        string previewScript = Script(preview);

        Assert.Equal(RiskLevel.ReadOnly, preview.Risk);
        Assert.Contains("Get-OldFiles", previewScript);
        Assert.Contains("ReparsePoint", previewScript);
        Assert.Contains("AddDays(-2)", previewScript);

        // The shared helper must be word for word the same in the preview and in both deletes.
        string helperLine = "if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }";
        Assert.Contains(helperLine, Script(Get("Delete old files from your temp folder")));
        Assert.Contains(helperLine, Script(Get("Delete old files from the Windows temp folder")));
    }

    [Test]
    public void No_catalog_script_downloads_or_runs_code_it_did_not_ship_with()
    {
        var forbidden = new Regex(@"Invoke-Expression|\biex\b|Invoke-WebRequest|\biwr\b|DownloadString|DownloadFile|-EncodedCommand|FromBase64String|Start-BitsTransfer",
            RegexOptions.IgnoreCase);
        foreach (var action in All())
        {
            var match = forbidden.Match(Script(action));
            Assert.False(match.Success, $"'{action.Title}' contains '{match.Value}'");
        }
    }

    [Test]
    public void Crash_viewer_and_update_checks_only_read()
    {
        foreach (string title in new[] { "Recent application crashes", "Windows Update services", "Pending restart check", "Available app updates (winget)" })
        {
            var action = Get(title);
            Assert.Equal(RiskLevel.ReadOnly, action.Risk, $"'{title}' must be read-only");
            Assert.False(action.RequiresAdmin);
        }
        Assert.Equal("Gaming & Crash Fix", Get("Recent application crashes").Page);
        foreach (string title in new[] { "Available app updates (winget)", "Installed applications" })
        {
            Assert.Equal<TimeSpan?>(TimeSpan.FromMinutes(3), Get(title).Timeout,
                $"'{title}': winget refreshes its sources first and can take longer than the 60-second default");
            Assert.Contains("--accept-source-agreements", Script(Get(title)),
                $"'{title}': the app closes stdin, so winget's first-use source-terms prompt could never be answered");
        }
    }

    [Test]
    public void The_connectivity_check_reports_no_replies_instead_of_showing_nothing()
    {
        string script = Script(Get("Connectivity check"));

        // Failed pings come back as hidden errors, so without this branch a blocked ping ends as an empty "[OK]".
        Assert.Contains("No replies from 1.1.1.1", script);
        Assert.Contains("exit 1", script, "an unanswered ping must not be reported as a plain success");
        Assert.Equal(RiskLevel.ReadOnly, Get("Connectivity check").Risk);
    }
}