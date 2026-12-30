using E4GO.Core.Actions;
using E4GO.Core.Execution;
using E4GO.Core.Maintenance;
using E4GO.Core.Network;
using E4GO.Core.Storage;
using E4GO.Core.WindowsManagement;

namespace E4GO.Core.Tests;

/// <summary>1.3.1: winget resolution, service rules, running as another account, cleanup path checks and bad input.</summary>
public sealed class ReleaseHardeningTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(90);
    private static readonly SessionState OtherAccount = new(IsAdministrator: true, ReadOnlyMode: false, IsOtherAccount: true);

    private static IEnumerable<ActionDefinition> Catalog() =>
        ActionCatalog.Create().Values.SelectMany(actions => actions);

    // ---- winget resolution -------------------------------------------------------------------------------------

    /// <summary>A pretend PC: a protected package folder and a per-account alias folder, both under a temp directory.</summary>
    private sealed class FakeWinget : IDisposable
    {
        private readonly TempDir _temp = new();

        public string ProgramFiles => Path.Combine(_temp.Path, "Program Files");
        public string LocalAppData => Path.Combine(_temp.Path, "Local");
        public string PackageFolder => Path.Combine(ProgramFiles, "WindowsApps", "Microsoft.DesktopAppInstaller_1.0_x64__8wekyb3d8bbwe");
        public string Exe => Path.Combine(PackageFolder, "winget.exe");
        public string Alias => Path.Combine(LocalAppData, "Microsoft", "WindowsApps", "Microsoft.DesktopAppInstaller_8wekyb3d8bbwe", "winget.exe");
        public string Elsewhere => Path.Combine(_temp.Path, "Downloads", "Fake");

        public FakeWinget()
        {
            foreach (string file in new[] { Exe, Alias, Path.Combine(Elsewhere, "winget.exe") })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, "stub");
            }
        }

        public string Resolve(bool elevated, string publisher = "8wekyb3d8bbwe", string signature = "Store",
            string? location = null, bool registered = true)
        {
            // The mocks come after the real helpers, so they replace them; the first stub keeps a real winget out.
            string script = "function Get-AppxPackage { }\n" + WingetUpdates.ResolveScript + "\n" + """
                function Get-ProgramFilesFolder { $env:E4GO_PF }
                function Get-LocalAppDataFolder { $env:E4GO_LOCAL }
                function Test-Elevated { $env:E4GO_ELEVATED -eq '1' }
                function Get-AppxPackage {
                    if ($env:E4GO_REGISTERED -ne '1') { return }
                    [pscustomobject]@{ PublisherId = $env:E4GO_PUBLISHER; SignatureKind = $env:E4GO_SIGNATURE; IsDevelopmentMode = $false; Version = '1.0.0.0'; InstallLocation = $env:E4GO_LOCATION }
                }
                'RESOLVED=' + (Resolve-Winget)
                """;

            var result = PowerShellHost.RunScript(script, Timeout, new Dictionary<string, string?>
            {
                ["E4GO_PF"] = ProgramFiles,
                ["E4GO_LOCAL"] = LocalAppData,
                ["E4GO_ELEVATED"] = elevated ? "1" : "0",
                ["E4GO_REGISTERED"] = registered ? "1" : "0",
                ["E4GO_PUBLISHER"] = publisher,
                ["E4GO_SIGNATURE"] = signature,
                ["E4GO_LOCATION"] = location ?? PackageFolder
            });

            string line = result.StdOut.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("RESOLVED=", StringComparison.Ordinal))
                ?? throw new AssertionException("The resolver printed nothing: " + result.All);
            string path = line["RESOLVED=".Length..];
            return path.Length == 0 ? path : Path.GetFullPath(path);
        }

        public void Dispose() => _temp.Dispose();
    }

    [Test]
    public void Elevated_runs_use_only_the_winget_in_the_protected_package_folder()
    {
        using var pc = new FakeWinget();
        Assert.Equal(Path.GetFullPath(pc.Exe), pc.Resolve(elevated: true));
    }

    [Test]
    public void Standard_runs_use_the_alias_of_the_Microsoft_package_and_fall_back_to_the_package_file()
    {
        using var pc = new FakeWinget();
        Assert.Equal(Path.GetFullPath(pc.Alias), pc.Resolve(elevated: false));
        File.Delete(pc.Alias);
        Assert.Equal(Path.GetFullPath(pc.Exe), pc.Resolve(elevated: false));
    }

    [Test]
    public void A_package_that_is_not_Microsofts_signed_installed_App_Installer_is_refused()
    {
        using var pc = new FakeWinget();
        Assert.Equal("", pc.Resolve(elevated: true, publisher: "abcdefgh12345"), "other publisher");
        Assert.Equal("", pc.Resolve(elevated: true, signature: "None"), "unsigned");
        Assert.Equal("", pc.Resolve(elevated: true, location: pc.Elsewhere), "outside Program Files\\WindowsApps");
        Assert.Equal("", pc.Resolve(elevated: false, location: pc.Elsewhere), "the alias must not rescue a bad package");
    }

    [Test]
    public void A_missing_winget_resolves_to_nothing()
    {
        using var pc = new FakeWinget();
        Assert.Equal("", pc.Resolve(elevated: true, registered: false), "package not registered");
        File.Delete(pc.Exe);
        Assert.Equal("", pc.Resolve(elevated: true), "winget.exe is gone");
    }

    [Test]
    public void A_winget_planted_on_PATH_is_never_run()
    {
        using var temp = new TempDir();
        foreach (string name in new[] { "winget", "winget.exe", "winget.cmd" })
        {
            string file = temp.File(name);
            File.WriteAllText(file, name.EndsWith(".cmd", StringComparison.Ordinal) ? "@echo PLANTED" : "#!/bin/sh\necho PLANTED\n");
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.UserWrite);
        }

        var environment = new Dictionary<string, string?> { ["PATH"] = temp.Path + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH") };
        foreach (string title in new[] { "Available app updates (winget)", "Installed applications" })
        {
            ActionDefinition action = Catalog().Single(a => a.Title == title);
            var result = PowerShellHost.RunScript("function Get-AppxPackage { }\n" + action.Command.Arguments[^1], Timeout, environment);
            Assert.False(result.All.Contains("PLANTED"), $"'{title}' ran a winget from PATH.");
            Assert.Contains(WingetUpdates.MissingMessage, result.All);
        }
    }

    [Test]
    public void Every_script_that_calls_winget_resolves_it_first()
    {
        var actions = Catalog()
            .Append(WingetActions.UpdateSelected(new[] { new WingetPackage("Git", "Git.Git", "1", "2", "winget") }).Action!)
            .Append(WingetActions.Export(@"C:\Users\a\apps.json").Action!);

        foreach (ActionDefinition action in actions)
        {
            foreach (ActionStep step in action.AllSteps)
            {
                string script = step.Command.Arguments.Count > 0 ? step.Command.Arguments[^1] : string.Empty;
                Assert.False(script.Contains("Get-Command winget"), $"'{action.Title}' looks winget up on PATH.");
                if (System.Text.RegularExpressions.Regex.IsMatch(script, @"(?m)^\s*winget (list|upgrade|export|import)\b"))
                    Assert.Contains("$wingetPath = Resolve-Winget", script, $"'{action.Title}' calls winget without resolving it.");
            }
        }
    }

    // ---- services ----------------------------------------------------------------------------------------------

    private static ServiceInfo Service(string name, string state = "Running") => new(name, name, state, "Manual", false, true);

    [Test]
    public void Update_network_and_installer_services_cannot_be_disabled_but_can_still_be_managed()
    {
        foreach (string name in new[] { "wuauserv", "UsoSvc", "WaaSMedicSvc", "BITS", "DoSvc", "netprofm", "WlanSvc", "AppXSvc", "msiserver", "VSS" })
        {
            Assert.False(ServiceActions.Create(ServiceCommand.SetDisabled, Service(name)).IsValid, $"{name} could be disabled.");
            Assert.True(ServiceActions.Create(ServiceCommand.Stop, Service(name)).IsValid, $"{name} cannot be stopped.");
            Assert.True(ServiceActions.Create(ServiceCommand.Restart, Service(name)).IsValid, $"{name} cannot be restarted.");
            Assert.True(ServiceActions.Create(ServiceCommand.Start, Service(name, "Stopped")).IsValid, $"{name} cannot be started.");
            Assert.True(ServiceActions.Create(ServiceCommand.SetManual, Service(name)).IsValid, $"{name} cannot be set to Manual.");
        }

        Assert.Contains("Windows Update", ServiceActions.Create(ServiceCommand.SetDisabled, Service("WUAUSERV")).Error!);
        Assert.True(ServiceActions.Create(ServiceCommand.SetDisabled, Service("Spooler")).IsValid, "Ordinary services stay manageable.");
    }

    [Test]
    public void Licensing_services_are_protected()
    {
        Assert.True(ServiceSafety.IsProtected("sppsvc"));
        Assert.False(ServiceActions.Create(ServiceCommand.Stop, Service("sppsvc")).IsValid);
    }

    // ---- running as a different account ------------------------------------------------------------------------

    [Test]
    public void Another_account_is_recognised_and_unknown_counts_as_another_only_when_elevated()
    {
        Assert.False(SignedInUser.IsOtherAccount(@"PC\alice", @"pc\ALICE", isElevated: true));
        Assert.True(SignedInUser.IsOtherAccount(@"PC\admin", @"PC\alice", isElevated: true));
        Assert.True(SignedInUser.IsOtherAccount(@"PC\admin", @"PC\alice", isElevated: false));
        Assert.True(SignedInUser.IsOtherAccount(@"PC\admin", null, isElevated: true));
        Assert.False(SignedInUser.IsOtherAccount(@"PC\alice", null, isElevated: false));
    }

    [Test]
    public void Every_cleanup_that_needs_no_admin_rights_is_marked_as_acting_on_the_user_profile()
    {
        var cleanups = Catalog()
            .Where(a => a.Page == "Cleanup & Optimization" && a.Risk != RiskLevel.ReadOnly && !a.RequiresAdmin)
            .ToList();
        Assert.True(cleanups.Count >= 5, "Expected the temp, thumbnail, browser and Recycle Bin cleanups.");
        foreach (ActionDefinition action in cleanups)
            Assert.True(action.ActsOnUserProfile, $"'{action.Title}' would run against another account's files.");

        Assert.True(Catalog().Single(a => a.Title == "Clear shader caches").ActsOnUserProfile);
    }

    [Test]
    public void Only_current_user_startup_entries_are_tied_to_the_account()
    {
        var mine = new StartupEntry("App", StartupScope.User, StartupSource.Run, "app.exe", true);
        Assert.True(StartupActions.SetEnabled(mine, false).Action!.ActsOnUserProfile);
        Assert.False(StartupActions.SetEnabled(mine with { Scope = StartupScope.Machine }, false).Action!.ActsOnUserProfile);
    }

    [Test]
    public void A_per_user_cleanup_does_not_run_or_even_ask_under_another_account()
    {
        var runner = new FakeRunner();
        var prompt = new FakePrompt { Answer = "YES" };
        var executor = new ActionExecutor(runner, new ListLog(), prompt);
        ActionDefinition cleanup = Defs.Destructive() with { ActsOnUserProfile = true };

        ExecutionResult result = executor.ExecuteAsync(cleanup, OtherAccount, null, CancellationToken.None).GetAwaiter().GetResult();

        Assert.Equal(ExecutionOutcome.BlockedOtherAccount, result.Outcome);
        Assert.Equal(0, runner.Calls);
        Assert.Equal(0, prompt.Requests.Count);
        Assert.Equal(GateVerdict.BlockedReadOnlyMode, ActionGate.Evaluate(cleanup, OtherAccount with { ReadOnlyMode = true }));
        Assert.Equal(GateVerdict.Allowed, ActionGate.Evaluate(Defs.Change(), OtherAccount), "Machine-wide changes are unaffected.");
        Assert.Equal(GateVerdict.Allowed, ActionGate.Evaluate(Defs.Check() with { ActsOnUserProfile = true }, OtherAccount));
    }

    // ---- cleanup paths -----------------------------------------------------------------------------------------

    private sealed class FakeDisk : IDisposable
    {
        private readonly TempDir _temp = new();

        public string Users => Path.Combine(_temp.Path, "Users");
        public string Alice => Path.Combine(Users, "alice");
        public string Cache => Path.Combine(Alice, "AppData", "cache");
        public string Bob => Path.Combine(Users, "bob", "AppData");
        public string Windows => Path.Combine(_temp.Path, "Windows", "System32");
        public string Moved => Path.Combine(_temp.Path, "Data", "cache");
        public CleanupPathGuard Guard => new(Alice, new[] { Path.Combine(_temp.Path, "Windows") });

        public FakeDisk()
        {
            foreach (string folder in new[] { Cache, Bob, Windows, Moved }) Directory.CreateDirectory(folder);
        }

        public string Link(string name, string target)
        {
            string link = Path.Combine(Alice, name);
            try { Directory.CreateSymbolicLink(link, target); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new SkipException("links cannot be created on this machine");
            }

            return link;
        }

        public void Dispose() => _temp.Dispose();
    }

    [Test]
    public void The_cleanup_guard_allows_cache_folders_and_refuses_everything_that_is_not_one()
    {
        using var disk = new FakeDisk();
        Assert.True(disk.Guard.Refusal(disk.Cache) is null, disk.Guard.Refusal(disk.Cache) ?? "");
        Assert.True(disk.Guard.Refusal(disk.Moved) is null, "A cache moved off the profile is fine.");

        Assert.Contains("full path", disk.Guard.Refusal("cache")!);
        Assert.Contains("whole drive", disk.Guard.Refusal(Path.GetPathRoot(disk.Cache)!)!);
        Assert.Contains("whole user profile", disk.Guard.Refusal(disk.Alice)!);
        Assert.Contains("whole user profile", disk.Guard.Refusal(disk.Users)!);
        Assert.Contains("another user", disk.Guard.Refusal(disk.Bob)!);
        Assert.Contains("leads into", disk.Guard.Refusal(disk.Windows)!);
        Assert.Contains("leads into", disk.Guard.Refusal(Path.Combine(disk.Cache, "..", "..", "..", "..", "Windows"))!);
    }

    [Test]
    public void The_cleanup_guard_follows_links_anywhere_in_the_path()
    {
        using var disk = new FakeDisk();
        Assert.Contains("leads into", disk.Guard.Refusal(disk.Link("to-windows", disk.Windows))!);
        string viaParent = Path.Combine(disk.Link("to-bob", Path.GetDirectoryName(disk.Bob)!), "AppData");
        Assert.Contains("another user", disk.Guard.Refusal(viaParent)!);
        Assert.True(disk.Guard.Refusal(disk.Link("moved", disk.Moved)) is null, "A junction to an ordinary folder is fine.");
    }

    [Test]
    public void A_refused_folder_keeps_every_file()
    {
        using var disk = new FakeDisk();
        string file = Path.Combine(disk.Bob, "keep.db");
        File.WriteAllText(file, "bob");

        CleanSummary summary = FolderCleaner.Delete(new CleanTarget(disk.Bob), DateTime.UtcNow, CancellationToken.None, guard: disk.Guard);

        Assert.True(summary.Refused is not null);
        Assert.Equal(0, summary.Files);
        Assert.True(File.Exists(file));
    }

    [Test]
    public void Temp_cleanup_leaves_the_unpacked_libraries_of_running_apps_alone()
    {
        using var temp = new TempDir();
        string old = Path.Combine(temp.Path, "Temp", "old.tmp");
        string library = Path.Combine(temp.Path, "Temp", ".net", "E4GO", "abc", "native.dll");
        foreach (string file in new[] { old, library })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "x");
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-10));
        }

        ActionDefinition action = Catalog().Single(a => a.Title == "Delete old files from your temp folder");
        var result = PowerShellHost.RunAction(action, Timeout, new Dictionary<string, string?> { ["LOCALAPPDATA"] = temp.Path });

        Assert.False(File.Exists(old), result.All);
        Assert.True(File.Exists(library), "The .net extraction folder must not be cleaned.");
    }

    [Test]
    public void Temp_cleanup_does_not_delete_through_a_folder_swapped_for_a_link_after_listing()
    {
        using var disk = new TempDir();
        string temp = Path.Combine(disk.Path, "Temp");
        string outside = Path.Combine(disk.Path, "Outside");
        foreach (string folder in new[] { Path.Combine(temp, "a"), Path.Combine(temp, "b"), outside })
        {
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "data.bin");
            File.WriteAllText(file, "x");
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-10));
        }

        // Plays the attacker: at the first delete, the folder still waiting its turn becomes a link leading elsewhere.
        // A function takes precedence over the cmdlet of the same name.
        const string swapBeforeSecondDelete = """
            function Remove-Item {
                [CmdletBinding()] param([string]$LiteralPath, [switch]$Force)
                if (-not $script:swapped) {
                    $script:swapped = $true
                    $here = Split-Path -Parent $LiteralPath
                    $next = if ((Split-Path -Leaf $here) -eq 'a') { 'b' } else { 'a' }
                    $victim = Join-Path (Split-Path -Parent $here) $next
                    [IO.Directory]::Delete($victim, $true)
                    $kind = if ($PSVersionTable.PSEdition -eq 'Desktop' -or $IsWindows) { 'Junction' } else { 'SymbolicLink' }
                    New-Item -ItemType $kind -Path $victim -Target $env:E4GO_OUTSIDE -ErrorAction Stop | Out-Null
                }
                Microsoft.PowerShell.Management\Remove-Item -LiteralPath $LiteralPath -Force:$Force
            }

            """;
        ActionDefinition action = Catalog().Single(a => a.Title == "Delete old files from your temp folder");
        var result = PowerShellHost.Run(
            new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", swapBeforeSecondDelete + action.Command.Arguments[^1] },
            Timeout, new Dictionary<string, string?> { ["LOCALAPPDATA"] = disk.Path, ["E4GO_OUTSIDE"] = outside });

        Assert.True(File.Exists(Path.Combine(outside, "data.bin")), "A file outside the temp folder was deleted. " + result.All);
        Assert.Contains("1 files deleted", result.All);
        Assert.Contains("1 files were skipped", result.All);
    }

    [Test]
    public void Temp_cleanup_still_works_when_the_temp_folder_itself_was_moved_with_a_link()
    {
        // With administrator rights a linked Temp folder is refused on purpose, and Windows test runners are elevated.
        if (OperatingSystem.IsWindows()) throw new SkipException("an elevated run refuses a linked temp folder by design");

        using var disk = new TempDir();
        string real = Path.Combine(disk.Path, "moved");
        string file = Path.Combine(real, "sub", "old.tmp");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "x");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-10));
        Directory.CreateSymbolicLink(Path.Combine(disk.Path, "Temp"), real);

        ActionDefinition action = Catalog().Single(a => a.Title == "Delete old files from your temp folder");
        var result = PowerShellHost.RunAction(action, Timeout, new Dictionary<string, string?> { ["LOCALAPPDATA"] = disk.Path });

        Assert.False(File.Exists(file), result.All);
    }

    [Test]
    public void Shader_cleanup_does_not_follow_a_linked_vendor_folder()
    {
        using var temp = new TempDir();
        string local = Path.Combine(temp.Path, "Local");
        string outside = Path.Combine(temp.Path, "Outside");
        string file = Path.Combine(outside, "DXCache", "precious.bin");
        Directory.CreateDirectory(local);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "x");
        // The link is the parent of the cache folder, so the cache folder itself looks ordinary.
        try { Directory.CreateSymbolicLink(Path.Combine(local, "NVIDIA"), outside); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SkipException("links cannot be created on this machine");
        }

        ActionDefinition action = Catalog().Single(a => a.Title == "Clear shader caches");
        var result = PowerShellHost.RunAction(action, Timeout, new Dictionary<string, string?> { ["LOCALAPPDATA"] = local });

        Assert.True(File.Exists(file), result.All);
    }

    // ---- Windows Update reset ----------------------------------------------------------------------------------

    [Test]
    public void Windows_Update_reset_restarts_the_services_it_stopped_along_the_way()
    {
        // Every command that could touch the machine is replaced: functions take precedence over cmdlets.
        const string mocks = """
            if (-not $env:SystemRoot) { $env:SystemRoot = '/nowhere' }
            function Get-Service {
                param($Name)
                foreach ($n in $Name) {
                    $dependents = @()
                    if ($n -eq 'cryptsvc') {
                        $dependents = @([pscustomobject]@{ Name = 'DependsOnIt'; Status = 'Running' }, [pscustomobject]@{ Name = 'WasStopped'; Status = 'Stopped' })
                    }
                    [pscustomobject]@{ Name = $n; Status = 'Running'; DependentServices = $dependents }
                }
            }
            function Stop-Service { param($Name, [switch]$Force) }
            function Start-Service { param($Name) }
            function Test-Path { $false }
            function Rename-Item { throw 'nothing may be renamed in this test' }

            """;
        ActionDefinition action = Catalog().Single(a => a.Title == "Reset Windows Update components");
        var result = PowerShellHost.RunScript(mocks + action.Command.Arguments[^1], Timeout);

        Assert.Contains("Started DependsOnIt.", result.All);
        Assert.False(result.All.Contains("Started WasStopped."), "A service that was not running must stay stopped.");
    }

    // ---- bad input and limits ----------------------------------------------------------------------------------

    [Test]
    public void A_null_entry_in_the_DNS_backup_file_is_skipped()
    {
        using var temp = new TempDir();
        string path = temp.File("dns.json");
        File.WriteAllText(path,
            "{\"Entries\":[null,{\"CreatedUtc\":\"2026-01-01T00:00:00Z\",\"AdapterGuid\":\"{11111111-2222-3333-4444-555555555555}\"," +
            "\"AdapterName\":\"Ethernet\",\"StaticDns\":[\"1.1.1.1\"],\"Source\":\"manual\"}]}");

        Assert.Equal(1, new DnsBackupStore(path).Load().Count);
    }

    [Test]
    public void Uninstall_never_deletes_a_relative_data_folder() =>
        Assert.False(CleanUninstall.DeleteDataDirectory("E4GO"));

    [Test]
    public void Every_PowerShell_command_fits_in_the_Windows_command_line()
    {
        var packages = Enumerable.Range(0, WingetActions.MaxUpdatesAtOnce)
            .Select(i => new WingetPackage(new string('n', 40), $"Vendor.Product{i}." + new string('x', 60), "1", "2", "winget"))
            .ToList();

        foreach (ActionDefinition action in Catalog().Append(WingetActions.UpdateSelected(packages).Action!))
        {
            foreach (ActionStep step in action.AllSteps)
            {
                // Quoting adds two characters per argument and one backslash per quote; CreateProcess stops at 32,767.
                int length = step.Command.FileName.Length + step.Command.Arguments.Sum(a => a.Length + 3 + a.Count(c => c == '"'));
                Assert.True(length < 32_767, $"'{action.Title}' needs {length} characters.");
            }
        }
    }
}
