using E4GO.Core.Actions;
using E4GO.Core.WindowsManagement;

namespace E4GO.Core.Tests;

/// <summary>Stage 5: startup entries, services, winget updates and app list export/import.</summary>
public sealed class WindowsManagementTests
{
    private static string Script(ActionDefinition action) => action.Command.Arguments[^1];

    // ================= startup entries =================

    private static StartupEntry Entry(string name = "Dropbox", StartupScope scope = StartupScope.User, StartupSource source = StartupSource.Run, bool enabled = true) =>
        new(name, scope, source, @"C:\Program Files\Dropbox\Dropbox.exe /autostart", enabled);

    [Test]
    public void Startup_entries_are_parsed_with_their_scope_source_and_state()
    {
        string json =
            "[{\"Name\":\"Dropbox\",\"Scope\":\"User\",\"Source\":\"Run\",\"Command\":\"C:\\\\Dropbox.exe\",\"Enabled\":false}," +
            "{\"Name\":\"SecurityHealth\",\"Scope\":\"Machine\",\"Source\":\"Run\",\"Command\":\"%windir%\\\\system32\\\\SecurityHealthSystray.exe\",\"Enabled\":true}," +
            "{\"Name\":\"Legacy\",\"Scope\":\"Machine\",\"Source\":\"Run32\",\"Command\":\"old.exe\"}," +
            "{\"Name\":\"Notes.lnk\",\"Scope\":\"User\",\"Source\":\"StartupFolder\",\"Command\":\"C:\\\\Users\\\\a\\\\Notes.lnk\",\"Enabled\":true}," +
            "{\"Name\":\"\",\"Scope\":\"User\",\"Source\":\"Run\"},{\"Name\":\"x\",\"Scope\":\"Alien\",\"Source\":\"Run\"},{\"Name\":\"y\",\"Scope\":\"User\",\"Source\":\"Nowhere\"}]";

        var result = StartupInventory.Parse(new[] { "E4GO-JSON:" + json });

        Assert.True(result.Succeeded, result.Error ?? string.Empty);
        Assert.Equal(4, result.Items.Count, "entries with no name, an unknown scope or an unknown source are dropped");
        Assert.False(result.Items[0].Enabled);
        Assert.Contains("Off", result.Items[0].Summary);
        Assert.True(result.Items[1].NeedsAdministrator);
        Assert.Equal(StartupSource.Run32, result.Items[2].Source);
        Assert.True(result.Items[2].Enabled, "no flag in the data means enabled");
        Assert.Equal(StartupSource.StartupFolder, result.Items[3].Source);
        Assert.False(result.Items[3].NeedsAdministrator);
    }

    [Test]
    public void Startup_inventory_is_read_only_and_reads_the_Windows_enabled_flag()
    {
        ActionDefinition load = StartupInventory.LoadAction();
        Assert.Equal(RiskLevel.ReadOnly, load.Risk);
        Assert.False(load.RequiresAdmin);
        Assert.Equal("Processes & Services", load.Page);
        foreach (string key in new[] { "StartupApproved", "Run32", "WOW6432Node", "CommonStartup" })
            Assert.Contains(key, Script(load));
    }

    [Test]
    public void Disabling_a_startup_entry_is_a_confirmed_change_that_deletes_nothing()
    {
        var request = StartupActions.SetEnabled(Entry(), enable: false);
        Assert.True(request.IsValid, request.Error ?? string.Empty);

        ActionDefinition action = request.Action!;
        Assert.Equal("Processes & Services", action.Page);
        Assert.Equal(RiskLevel.Changes, action.Risk);
        Assert.Equal(ConfirmationMode.YesNo, action.Confirmation);
        Assert.False(action.RequiresAdmin, "a per-user entry needs no administrator");
        Assert.Contains("Nothing is deleted", action.Impact!);
        Assert.Contains("Dropbox", action.Title);

        string script = Script(action);
        Assert.Contains("$name = 'Dropbox'", script);
        Assert.Contains("[Microsoft.Win32.Registry]::CurrentUser", script);
        Assert.Contains(@"Explorer\StartupApproved\Run'", script);
        Assert.Contains("$bytes[0] = 3", script);
        foreach (string destructive in new[] { "Remove-Item", "Remove-ItemProperty", "DeleteValue", "Delete(" })
            Assert.False(script.Contains(destructive, StringComparison.OrdinalIgnoreCase), $"must never contain {destructive}");
    }

    [Test]
    public void Enabling_writes_the_on_flag_and_machine_wide_entries_need_administrator()
    {
        var enable = StartupActions.SetEnabled(Entry("Updater", StartupScope.Machine, StartupSource.Run32, enabled: false), enable: true);
        Assert.True(enable.IsValid, enable.Error ?? string.Empty);

        ActionDefinition action = enable.Action!;
        Assert.True(action.RequiresAdmin, "HKLM entries need administrator");
        Assert.Contains("administrator", action.Impact!);
        string script = Script(action);
        Assert.Contains("$bytes[0] = 2", script);
        Assert.Contains("[Microsoft.Win32.Registry]::LocalMachine", script);
        Assert.Contains(@"StartupApproved\Run32'", script);
        Assert.Contains(@"WOW6432Node\Microsoft\Windows\CurrentVersion\Run'", script);
    }

    [Test]
    public void Startup_folder_entries_use_the_right_folder_and_key()
    {
        string user = Script(StartupActions.SetEnabled(Entry("Notes.lnk", StartupScope.User, StartupSource.StartupFolder), false).Action!);
        Assert.Contains("GetFolderPath('Startup')", user);
        Assert.Contains(@"StartupApproved\StartupFolder'", user);
        Assert.Contains("GetFileName($name) -ne $name", user, "the script re-checks that the name is a plain file name");

        string common = Script(StartupActions.SetEnabled(Entry("All.lnk", StartupScope.Machine, StartupSource.StartupFolder), false).Action!);
        Assert.Contains("GetFolderPath('CommonStartup')", common);
        Assert.Contains("LocalMachine", common);
    }

    [Test]
    public void Startup_changes_are_refused_for_missing_entries_no_ops_and_names_that_are_not_safe()
    {
        Assert.False(StartupActions.SetEnabled(null, true).IsValid);
        Assert.Contains("already on", StartupActions.SetEnabled(Entry(enabled: true), enable: true).Error!);
        Assert.Contains("already off", StartupActions.SetEnabled(Entry(enabled: false), enable: false).Error!);

        Assert.False(StartupActions.SetEnabled(Entry(""), false).IsValid);
        Assert.False(StartupActions.SetEnabled(Entry("a\nb"), false).IsValid, "a line break in a name");
        Assert.False(StartupActions.SetEnabled(Entry(new string('x', 300)), false).IsValid);

        foreach (string name in new[] { @"..\evil.lnk", "sub/evil.lnk", @"C:\evil.lnk", "a:b.lnk" })
            Assert.False(StartupActions.SetEnabled(Entry(name, StartupScope.User, StartupSource.StartupFolder), false).IsValid, $"folder entry '{name}'");
    }

    [Test]
    public void A_hostile_startup_name_is_only_ever_a_quoted_literal()
    {
        string name = "It's a \u2018trap\u2019 $(calc) `n \"q\" ;";
        var request = StartupActions.SetEnabled(Entry(name), enable: false);
        Assert.True(request.IsValid, request.Error ?? string.Empty);

        // Both straight and typographic single quotes are doubled, so the text cannot close the literal.
        Assert.Contains("$name = 'It''s a \u2018\u2018trap\u2019\u2019 $(calc) `n \"q\" ;'", Script(request.Action!));
    }

    // ================= services =================

    private static ServiceInfo Service(string name = "Spooler", string state = "Running", string mode = "Auto", bool acceptStop = true, bool delayed = false) =>
        new(name, name == "Spooler" ? "Print Spooler" : name + " display", state, mode, delayed, acceptStop);

    [Test]
    public void Core_and_security_services_are_protected_and_ordinary_ones_are_not()
    {
        foreach (string name in new[] { "RpcSs", "rpcss", "DcomLaunch", "WinDefend", "mpssvc", "MpsSvc", "BFE", "wscsvc", "SecurityHealthService", "Dnscache", "Dhcp", "Schedule", "TrustedInstaller", "Appinfo", "LanmanWorkstation_3f2a1", "MDCoreSvc", "webthreatdefsvc", "webthreatdefusersvc_3f2a1" })
            Assert.True(ServiceSafety.IsProtected(name), $"{name} must be protected");

        foreach (string name in new[] { "Spooler", "wuauserv", "BITS", "Audiosrv", "WSearch", "SysMain", "DiagTrack", "Themes", "CDPUserSvc_3f2a1" })
            Assert.False(ServiceSafety.IsProtected(name), $"{name} is an ordinary service");

        Assert.True(ServiceSafety.IsProtected(""), "a nameless service is never touched");
    }

    [Test]
    public void Only_plain_service_names_are_accepted()
    {
        foreach (string good in new[] { "Spooler", "MSSQL$SQLEXPRESS", "Adobe Acrobat Update", "gupdatem", "Foo.Bar-1", "CDPUserSvc_3f2a1", "Svc(1)" })
            Assert.True(ServiceSafety.IsValidName(good), $"{good} should be valid");

        foreach (string bad in new[] { "", " ", " Spooler", "Spooler ", "Spool*", "Spool?", "[x]", "a;b", "a'b", "a\"b", "a`b", "a|b", @"a\b", "a/b", "a\nb", "a&b", new string('x', 257), "\u2018x" })
            Assert.False(ServiceSafety.IsValidName(bad), $"'{bad}' should be refused");
    }

    [Test]
    public void Services_are_parsed_with_state_and_startup_type()
    {
        string json =
            "[{\"Name\":\"Spooler\",\"DisplayName\":\"Print Spooler\",\"State\":\"Running\",\"StartMode\":\"Auto\",\"Delayed\":false,\"AcceptStop\":true}," +
            "{\"Name\":\"WSearch\",\"DisplayName\":\"Windows Search\",\"State\":\"Running\",\"StartMode\":\"Auto\",\"Delayed\":true,\"AcceptStop\":true}," +
            "{\"Name\":\"Fax\",\"DisplayName\":\"Fax\",\"State\":\"Stopped\",\"StartMode\":\"Disabled\",\"Delayed\":false,\"AcceptStop\":true}," +
            "{\"Name\":\"WinDefend\",\"DisplayName\":\"Microsoft Defender Antivirus Service\",\"State\":\"Running\",\"StartMode\":\"Auto\",\"AcceptStop\":false}," +
            "{\"DisplayName\":\"nameless\"}]";

        var result = ServiceInventory.Parse(new[] { "E4GO-JSON:" + json, "[OK] Load Windows services" });

        Assert.True(result.Succeeded, result.Error ?? string.Empty);
        Assert.Equal(4, result.Items.Count);
        Assert.Equal("Automatic", result.Items[0].StartText);
        Assert.Equal("Automatic (Delayed)", result.Items[1].StartText);
        Assert.True(result.Items[2].IsDisabled);
        Assert.True(result.Items[3].IsProtected);
        Assert.Contains("PROTECTED", result.Items[3].Summary);
        Assert.False(result.Items[3].AcceptStop);
        Assert.Equal(RiskLevel.ReadOnly, ServiceInventory.LoadAction().Risk);
    }

    [Test]
    public void Every_service_change_is_a_confirmed_administrator_action_with_an_impact_text()
    {
        foreach (ServiceCommand command in Enum.GetValues<ServiceCommand>())
        {
            var request = ServiceActions.Create(command, command == ServiceCommand.Start ? Service(state: "Stopped") : Service());
            Assert.True(request.IsValid, $"{command}: {request.Error}");

            ActionDefinition action = request.Action!;
            Assert.Equal(RiskLevel.Changes, action.Risk, command.ToString());
            Assert.Equal(ConfirmationMode.YesNo, action.Confirmation, command.ToString());
            Assert.True(action.RequiresAdmin, $"{command} needs administrator");
            Assert.Contains("Print Spooler", action.Impact!);
            Assert.Contains("$name = 'Spooler'", Script(action));
            Assert.Contains("Get-Service -Name $name", Script(action));
            Assert.Contains("was not found", Script(action), "a service that is gone is reported, not assumed");
        }
    }

    [Test]
    public void Stopping_never_forces_dependents_and_reports_them_instead()
    {
        string stop = Script(ServiceActions.Create(ServiceCommand.Stop, Service()).Action!);
        string restart = Script(ServiceActions.Create(ServiceCommand.Restart, Service()).Action!);

        Assert.False(stop.Contains("-Force"), "a stop must not take dependent services down with it");
        Assert.False(restart.Contains("-Force"));
        Assert.Contains("Show-Dependents", stop);
        Assert.Contains("-DependentServices", stop);
        Assert.Contains("Stop-Service -Name $name -ErrorAction Stop", stop);
        Assert.Contains("Restart-Service -Name $name -ErrorAction Stop", restart);
    }

    [Test]
    public void Startup_type_changes_use_one_fixed_word_and_disabling_says_how_to_undo()
    {
        Assert.Contains("-StartupType Automatic", Script(ServiceActions.Create(ServiceCommand.SetAutomatic, Service(mode: "Manual")).Action!));
        Assert.Contains("-StartupType Manual", Script(ServiceActions.Create(ServiceCommand.SetManual, Service()).Action!));

        var disable = ServiceActions.Create(ServiceCommand.SetDisabled, Service());
        Assert.Contains("-StartupType Disabled", Script(disable.Action!));
        Assert.Contains("set the startup type back to Automatic", disable.Action!.Impact!);
        Assert.Contains("keeps running", disable.Action!.Impact!, "disabling does not stop it, and the text says so");
    }

    [Test]
    public void Protected_services_cannot_be_stopped_restarted_or_reconfigured_but_can_be_started()
    {
        ServiceInfo defender = Service("WinDefend");
        foreach (ServiceCommand command in new[] { ServiceCommand.Stop, ServiceCommand.Restart, ServiceCommand.SetAutomatic, ServiceCommand.SetManual, ServiceCommand.SetDisabled })
        {
            var request = ServiceActions.Create(command, defender);
            Assert.False(request.IsValid, $"{command} on a protected service");
            Assert.Contains("core Windows or security service", request.Error!);
        }

        Assert.True(ServiceActions.Create(ServiceCommand.Start, Service("RpcSs", state: "Stopped")).IsValid, "starting a protected service is harmless");
    }

    [Test]
    public void Unavailable_or_impossible_service_actions_are_refused_with_a_reason()
    {
        Assert.False(ServiceActions.Create(ServiceCommand.Stop, null).IsValid);

        var noStop = ServiceActions.Create(ServiceCommand.Stop, Service(acceptStop: false));
        Assert.False(noStop.IsValid);
        Assert.Contains("does not allow", noStop.Error!);
        Assert.False(ServiceActions.Create(ServiceCommand.Restart, Service(acceptStop: false)).IsValid);

        var disabledStart = ServiceActions.Create(ServiceCommand.Start, Service(state: "Stopped", mode: "Disabled"));
        Assert.False(disabledStart.IsValid);
        Assert.Contains("startup type to Manual or Automatic", disabledStart.Error!);

        foreach (string bad in new[] { "Spool*", "a'; calc; '", "a;b", "[x]" })
            Assert.False(ServiceActions.Create(ServiceCommand.Stop, Service(bad)).IsValid, $"name '{bad}'");
    }

    [Test]
    public void A_service_name_with_a_dollar_sign_stays_a_literal()
    {
        var request = ServiceActions.Create(ServiceCommand.Stop, new ServiceInfo("MSSQL$SQLEXPRESS", "SQL Server (SQLEXPRESS)", "Running", "Manual", false, true));
        Assert.True(request.IsValid, request.Error ?? string.Empty);
        Assert.Contains("$name = 'MSSQL$SQLEXPRESS'", Script(request.Action!));
    }

    // ================= winget updates =================

    private static string Row(string name, string id, string version, string available, string source) =>
        name.PadRight(38) + id.PadRight(32) + version.PadRight(15) + available.PadRight(15) + source;

    // Columns are 38, 32, 15, 15 wide, like winget pads them. winget shortens a too-long ID with an ellipsis so it still fits its column.
    private static List<string> UpgradeTable(string idWord = "Id", string availableWord = "Available", string sourceWord = "Source")
    {
        string header = Row("Name", idWord, "Version", availableWord, sourceWord);
        string longId = "Microsoft.VisualStudio.2022.Community"[..30] + "\u2026";
        return new List<string>
        {
            "\\", "   -", "|",
            header,
            new string('-', 105),
            Row("Git", "Git.Git", "2.43.0", "2.44.0", "winget"),
            Row("7-Zip 23.01 (x64)", "7zip.7zip", "23.01", "24.02", "winget"),
            Row("Notepad++ (64-bit x64)", "Notepad++.Notepad++", "< 8.5.8", "8.6.2", "winget"),
            Row("Microsoft Visual Studio Commun\u2026", longId, "17.8.0", "17.9.0", "winget"),
            "4 upgrades available.",
            string.Empty,
            "The following packages have an upgrade available, but require explicit targeting for upgrade:",
            header,
            new string('-', 105),
            Row("Pinned thing", "Pinned.Thing", "Unknown", "1.0", "winget"),
            "[OK] Available app updates (winget)",
        };
    }

    [Test]
    public void The_winget_table_is_read_by_column_position()
    {
        WingetUpdateList list = WingetUpdates.Parse(UpgradeTable());

        Assert.Equal(WingetListStatus.Ok, list.Status);
        Assert.SequenceEqual(new[] { "Git.Git", "7zip.7zip", "Notepad++.Notepad++" }, list.Packages.Select(p => p.Id));
        Assert.Equal("7-Zip 23.01 (x64)", list.Packages[1].Name, "names with spaces and brackets stay whole");
        Assert.Equal("< 8.5.8", list.Packages[2].Version, "a version with a prefix and a space stays whole");
        Assert.Equal("8.6.2", list.Packages[2].Available);
        Assert.Equal("winget", list.Packages[0].Source);
        Assert.Equal(1, list.SkippedRows, "the ID that winget shortened with an ellipsis is counted, not offered");
        Assert.False(list.Packages.Any(p => p.Id.Contains("Pinned")), "only the first table is read; explicit-target packages are left alone");
    }

    [Test]
    public void The_winget_table_is_read_with_a_header_in_another_language()
    {
        WingetUpdateList german = WingetUpdates.Parse(UpgradeTable("ID", "Verf\u00FCgbar", "Quelle"));

        Assert.Equal(WingetListStatus.Ok, german.Status);
        Assert.Equal(3, german.Packages.Count);
        Assert.Equal("24.02", german.Packages[1].Available);
    }

    [Test]
    public void A_missing_winget_and_an_up_to_date_PC_are_told_apart_from_a_table()
    {
        Assert.Equal(WingetListStatus.WingetMissing,
            WingetUpdates.Parse(new[] { WingetUpdates.MissingMessage, "[OK] Available app updates (winget)" }).Status);

        WingetUpdateList none = WingetUpdates.Parse(new[] { "No installed package found matching input criteria.", "[WARNING] finished with exit code 1" });
        Assert.Equal(WingetListStatus.NoTable, none.Status);
        Assert.Equal(0, none.Packages.Count);

        Assert.Equal(WingetListStatus.NoTable, WingetUpdates.Parse(Array.Empty<string>()).Status);

        WingetUpdateList emptyTable = WingetUpdates.Parse(new[] { "Name   Id   Version   Available   Source", new string('-', 40), "0 upgrades available." });
        Assert.Equal(WingetListStatus.Ok, emptyTable.Status);
        Assert.Equal(0, emptyTable.Packages.Count);
    }

    [Test]
    public void The_existing_catalog_check_that_prints_the_table_is_still_there_and_prints_the_shared_message()
    {
        var check = ActionCatalog.Create()["Updates & Packages"].Single(a => a.Title == WingetUpdates.CheckActionTitle);

        Assert.Equal(RiskLevel.ReadOnly, check.Risk);
        Assert.Contains("winget upgrade", Script(check));
        Assert.Contains(WingetUpdates.MissingMessage, Script(check), "the parser looks for this exact text");
    }

    [Test]
    public void Package_IDs_are_strictly_validated()
    {
        foreach (string good in new[] { "Git.Git", "7zip.7zip", "Notepad++.Notepad++", "Microsoft.VCRedist.2015+.x64", "9NBLGGH4NNS1", "Valve.Steam" })
            Assert.True(WingetUpdates.IsValidPackageId(good), good);

        foreach (string bad in new[] { "", "a", "Git.Git; calc", "Git.Git --silent", "Git.Git\n", "x'y", "Microsoft.VisualStudio.2022.Commun\u2026", @"ARP\Machine\X64\App", "-rf", ".Git", "a b", new string('a', 130) })
            Assert.False(WingetUpdates.IsValidPackageId(bad), $"'{bad}'");
        Assert.False(WingetUpdates.IsValidPackageId(null));
    }

    private static WingetPackage Git() => new("Git", "Git.Git", "2.43.0", "2.44.0", "winget");

    private static WingetPackage Npp() => new("Notepad++", "Notepad++.Notepad++", "8.5.8", "8.6.2", "winget");

    [Test]
    public void Updating_the_selected_apps_is_a_confirmed_change_that_lists_them_and_continues_past_a_failure()
    {
        var request = WingetActions.UpdateSelected(new[] { Git(), Npp(), Git() });
        Assert.True(request.IsValid, request.Error ?? string.Empty);

        ActionDefinition action = request.Action!;
        Assert.Equal("Updates & Packages", action.Page);
        Assert.Equal(RiskLevel.Changes, action.Risk);
        Assert.Equal(ConfirmationMode.YesNo, action.Confirmation);
        Assert.False(action.RequiresAdmin);
        Assert.True(action.Timeout is null, "installs can be long, so there is no timeout; Cancel stops them");
        Assert.Contains("2 selected apps", action.Title, "the duplicate selection is counted once");
        Assert.Contains("Git (Git.Git): 2.43.0 -> 2.44.0", action.Impact!);
        Assert.Contains("half-updated", action.Impact!);

        string script = Script(action);
        Assert.Contains("$ids = @('Git.Git', 'Notepad++.Notepad++')", script);
        Assert.Contains("winget upgrade --id $id --exact --silent", script);
        Assert.Contains("--accept-package-agreements", script);
        Assert.Contains("Updating $($i + 1) of $($ids.Count)", script, "progress is printed per app");
        Assert.Contains("$failed += $id", script, "one failure is recorded and the loop carries on");
        Assert.False(script.Contains("--all"), "only the ticked apps are updated, never everything");
        Assert.Contains(WingetUpdates.MissingMessage, script, "a missing winget is reported safely");
    }

    [Test]
    public void Updates_are_refused_for_nothing_for_too_many_and_for_unusable_IDs()
    {
        Assert.False(WingetActions.UpdateSelected(null).IsValid);
        Assert.False(WingetActions.UpdateSelected(Array.Empty<WingetPackage>()).IsValid);

        var tooMany = Enumerable.Range(0, WingetActions.MaxUpdatesAtOnce + 1).Select(i => new WingetPackage("App" + i, $"Vendor.App{i}", "1", "2", "winget")).ToList();
        Assert.False(WingetActions.UpdateSelected(tooMany).IsValid);

        var truncated = WingetActions.UpdateSelected(new[] { new WingetPackage("VS", "Microsoft.VisualStudio.2022.Commun\u2026", "1", "2", "winget") });
        Assert.False(truncated.IsValid);
        Assert.Contains("shortened", truncated.Error!);

        Assert.False(WingetActions.UpdateSelected(new[] { new WingetPackage("x", "Git.Git; calc", "1", "2", "winget") }).IsValid);
    }

    // ================= installed app list export / import =================

    private const string ExportJson = """
        {
          "$schema": "https://aka.ms/winget-packages.schema.2.0.json",
          "CreationDate": "2026-12-20T10:00:00.000-00:00",
          "Sources": [
            { "Packages": [ { "PackageIdentifier": "Git.Git" }, { "PackageIdentifier": "7zip.7zip" }, { "PackageIdentifier": "git.git" } ],
              "SourceDetails": { "Name": "winget", "Type": "Microsoft.PreIndexed.Package" } },
            { "Packages": [ { "PackageIdentifier": "9NBLGGH4NNS1" } ], "SourceDetails": { "Name": "msstore" } }
          ],
          "WinGetVersion": "1.7.10861"
        }
        """;

    [Test]
    public void A_winget_export_file_is_read_deduplicated_and_validated()
    {
        Assert.True(WingetExport.TryParse(ExportJson, out WingetExportFile? file, out string error), error);
        Assert.SequenceEqual(new[] { "Git.Git", "7zip.7zip", "9NBLGGH4NNS1" }, file!.PackageIds);

        Assert.False(WingetExport.TryParse("not json", out _, out string notJson));
        Assert.Contains("not valid JSON", notJson);
        Assert.False(WingetExport.TryParse("{\"Other\":1}", out _, out string noSources));
        Assert.Contains("not a winget export", noSources);
        Assert.False(WingetExport.TryParse("[1,2]", out _, out _));
        Assert.False(WingetExport.TryParse("{\"Sources\":[{\"Packages\":[]}]}", out _, out string empty));
        Assert.Contains("no packages", empty);
        Assert.False(WingetExport.TryParse("{\"Sources\":[{\"Packages\":[{\"PackageIdentifier\":\"Git.Git; calc\"}]}]}", out _, out string badId));
        Assert.Contains("not valid", badId);
        Assert.False(WingetExport.TryParse("{\"Sources\":[{\"Packages\":[{\"Name\":\"no id\"}]}]}", out _, out _));
    }

    [Test]
    public void Loading_an_export_file_handles_missing_and_oversized_files()
    {
        using var temp = new TempDir();

        Assert.False(WingetExport.TryLoad(temp.File("missing.json"), out _, out string missing));
        Assert.Contains("does not exist", missing);

        File.WriteAllText(temp.File("apps.json"), ExportJson);
        Assert.True(WingetExport.TryLoad(temp.File("apps.json"), out WingetExportFile? file, out string error), error);
        Assert.Equal(3, file!.PackageIds.Count);

        File.WriteAllText(temp.File("big.json"), new string(' ', (int)WingetExport.MaxBytes + 10));
        Assert.False(WingetExport.TryLoad(temp.File("big.json"), out _, out string big));
        Assert.Contains("too big", big);
    }

    [Test]
    public void Exporting_the_app_list_is_read_only_checks_the_path_and_quotes_it()
    {
        var request = WingetActions.Export("C:\\Users\\O'Brien \u2018x\u2019\\apps.json");
        Assert.True(request.IsValid, request.Error ?? string.Empty);

        ActionDefinition action = request.Action!;
        Assert.Equal(RiskLevel.ReadOnly, action.Risk, "it changes nothing on the PC, it only writes the file the person picked");
        Assert.Equal(ConfirmationMode.None, action.Confirmation);
        Assert.Contains("$path = 'C:\\Users\\O''Brien \u2018\u2018x\u2019\u2019\\apps.json'", Script(action));
        Assert.Contains("winget export -o $path", Script(action));
        Assert.Contains(WingetUpdates.MissingMessage, Script(action));
        Assert.Equal<TimeSpan?>(TimeSpan.FromMinutes(3), action.Timeout);

        Assert.True(WingetActions.Export(@"\\server\share\apps.json").IsValid, "a network share path is fine");
        foreach (string bad in new[] { null!, "", "  ", "apps.json", @"relative\apps.json", @"C:\apps.txt", @"C:\apps*.json", @"C:\a?.json", @"C:\a|b.json", "C:\\a\"b.json", @"C:\..\apps.json", "C:\\a\nb.json", @"C:apps.json", @"C:\x:y.json" })
            Assert.False(WingetActions.Export(bad).IsValid, $"path '{bad}'");
    }

    [Test]
    public void Importing_a_list_is_a_confirmed_change_that_shows_what_will_be_installed()
    {
        WingetExport.TryParse(ExportJson, out WingetExportFile? file, out _);
        var request = WingetActions.Import(@"C:\Backups\apps.json", file);
        Assert.True(request.IsValid, request.Error ?? string.Empty);

        ActionDefinition action = request.Action!;
        Assert.Equal(RiskLevel.Changes, action.Risk);
        Assert.Equal(ConfirmationMode.YesNo, action.Confirmation);
        Assert.False(action.RequiresAdmin);
        Assert.True(action.Timeout is null);
        Assert.Contains("3 apps", action.Impact!);
        Assert.Contains("Git.Git, 7zip.7zip, 9NBLGGH4NNS1", action.Impact!);
        Assert.Contains("apps.json", action.Impact!);

        string script = Script(action);
        Assert.Contains("winget import -i $path", script);
        Assert.Contains("--ignore-unavailable", script);
        Assert.Contains("$path = 'C:\\Backups\\apps.json'", script);
        Assert.Contains(WingetUpdates.MissingMessage, script);
    }

    [Test]
    public void Importing_is_refused_without_a_valid_path_or_a_checked_file()
    {
        WingetExport.TryParse(ExportJson, out WingetExportFile? file, out _);

        Assert.False(WingetActions.Import(@"C:\apps.json", null).IsValid);
        Assert.False(WingetActions.Import(@"C:\apps.json", new WingetExportFile(Array.Empty<string>())).IsValid);
        Assert.False(WingetActions.Import("apps.json", file).IsValid);
        Assert.False(WingetActions.Import(@"C:\apps.txt", file).IsValid);
        Assert.False(WingetActions.Import(@"C:\apps.json", new WingetExportFile(new[] { "Git.Git", "Evil; calc" })).IsValid);
    }
}
