using E4GO.Core.Actions;
using E4GO.Core.Execution;
using E4GO.Core.Maintenance;

namespace E4GO.Core.Tests;

/// <summary>
/// The thumbnail and browser cache cleaners, against real folders in a temporary sandbox that stands in for %LOCALAPPDATA%,
/// plus the catalog rules for the Recycle Bin actions and the restore-point suggestion.
/// </summary>
public sealed class MaintenanceTests
{
    private sealed class Sandbox : IDisposable
    {
        private readonly TempDir _dir = new();
        public HashSet<string> Running { get; } = new(StringComparer.OrdinalIgnoreCase);
        public string Local { get; }
        public MaintenanceEnvironment Environment { get; }

        public Sandbox()
        {
            Local = Path.Combine(_dir.Path, "LocalAppData");
            Directory.CreateDirectory(Local);
            Environment = new MaintenanceEnvironment(Local, Running.Contains);
        }

        /// <summary>Creates a file (and its folders) whose last write time is <paramref name="daysOld"/> days ago.</summary>
        public string File(string relative, int daysOld = 10, int bytes = 100)
        {
            string path = Path.Combine(_dir.Path, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            System.IO.File.WriteAllBytes(path, new byte[bytes]);
            System.IO.File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-daysOld));
            return path;
        }

        public string Root => _dir.Path;
        public void Dispose() => _dir.Dispose();
    }

    private sealed record Run(ExecutionResult Result, ListProgress Output, ListLog Log)
    {
        public string Text => string.Join("\n", Output.Texts);
    }

    private static ActionDefinition Action(Sandbox box, string title) =>
        ActionCatalog.Create(box.Environment).Values.SelectMany(v => v).Single(a => a.Title == title);

    private static async Task<Run> Execute(Sandbox box, string title, string answer = "y")
    {
        var log = new ListLog();
        var output = new ListProgress();
        var executor = new ActionExecutor(new FakeRunner(), log, new FakePrompt { Answer = answer });
        ExecutionResult result = await executor.ExecuteAsync(Action(box, title), Defs.StandardUser, output, CancellationToken.None);
        return new Run(result, output, log);
    }

    // ---- the engine ------------------------------------------------------------------------------------------------

    [Test]
    public void Delete_removes_old_files_in_subfolders_keeps_new_ones_and_reports_what_it_did()
    {
        using var box = new Sandbox();
        string old = box.File("clean/a.tmp", bytes: 300);
        string nested = box.File("clean/sub/deeper/b.tmp", bytes: 200);
        string fresh = box.File("clean/new.tmp", daysOld: 0);
        var target = new CleanTarget(Path.Combine(box.Root, "clean"), MinAge: TimeSpan.FromDays(2));

        CleanSummary summary = FolderCleaner.Delete(target, DateTime.UtcNow, CancellationToken.None);

        Assert.True(summary.FolderFound);
        Assert.Equal(2, summary.Files);
        Assert.Equal(500L, summary.Bytes);
        Assert.Equal(0, summary.Skipped);
        Assert.False(File.Exists(old));
        Assert.False(File.Exists(nested));
        Assert.True(File.Exists(fresh), "files newer than the minimum age are left alone");
        Assert.True(Directory.Exists(Path.Combine(box.Root, "clean", "sub")), "folders are kept, only files are removed");
    }

    [Test]
    public void Scan_counts_exactly_what_Delete_would_remove_and_deletes_nothing()
    {
        using var box = new Sandbox();
        string old = box.File("clean/a.tmp", bytes: 300);
        box.File("clean/new.tmp", daysOld: 0);
        var target = new CleanTarget(Path.Combine(box.Root, "clean"), MinAge: TimeSpan.FromDays(2));

        CleanSummary scan = FolderCleaner.Scan(target, DateTime.UtcNow, CancellationToken.None);

        Assert.Equal(1, scan.Files);
        Assert.Equal(300L, scan.Bytes);
        Assert.True(File.Exists(old), "scanning must not delete");
    }

    [Test]
    public void Delete_never_follows_a_link_out_of_the_folder()
    {
        using var box = new Sandbox();
        string outside = box.File("precious/keep.txt");
        box.File("clean/a.tmp");
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(box.Root, "clean", "shortcut"), Path.Combine(box.Root, "precious"));
            File.CreateSymbolicLink(Path.Combine(box.Root, "clean", "file-link"), outside);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return; // Windows without the privilege to create links
        }

        CleanSummary summary = FolderCleaner.Delete(new CleanTarget(Path.Combine(box.Root, "clean")), DateTime.UtcNow, CancellationToken.None);

        Assert.Equal(1, summary.Files);
        Assert.True(File.Exists(outside), "nothing behind a link may be deleted");
    }

    [Test]
    public void A_file_that_cannot_be_deleted_is_counted_as_skipped_and_the_rest_still_goes()
    {
        using var box = new Sandbox();
        string locked = box.File("clean/locked.tmp");
        string free = box.File("clean/free.tmp");

        CleanSummary summary = FolderCleaner.Delete(new CleanTarget(Path.Combine(box.Root, "clean")), DateTime.UtcNow,
            CancellationToken.None,
            file => { if (file.Name == "locked.tmp") throw new IOException("in use"); file.Delete(); });

        Assert.Equal(1, summary.Files);
        Assert.Equal(1, summary.Skipped);
        Assert.True(File.Exists(locked));
        Assert.False(File.Exists(free));
    }

    [Test]
    public void A_read_only_file_is_still_removed()
    {
        using var box = new Sandbox();
        string file = box.File("clean/ro.tmp");
        File.SetAttributes(file, FileAttributes.ReadOnly);

        CleanSummary summary = FolderCleaner.Delete(new CleanTarget(Path.Combine(box.Root, "clean")), DateTime.UtcNow, CancellationToken.None);

        Assert.Equal(1, summary.Files);
        Assert.False(File.Exists(file));
    }

    [Test]
    public void A_pattern_and_a_non_recursive_target_limit_what_is_touched()
    {
        using var box = new Sandbox();
        string match = box.File("x/thumbcache_96.db");
        string other = box.File("x/iconcache_96.db");
        string nested = box.File("x/sub/thumbcache_32.db");

        FolderCleaner.Delete(new CleanTarget(Path.Combine(box.Root, "x"), "thumbcache_*.db", Recursive: false),
            DateTime.UtcNow, CancellationToken.None);

        Assert.False(File.Exists(match));
        Assert.True(File.Exists(other));
        Assert.True(File.Exists(nested));
    }

    [Test]
    public void A_missing_folder_is_reported_as_not_found_not_as_an_error()
    {
        using var box = new Sandbox();
        CleanSummary summary = FolderCleaner.Delete(new CleanTarget(Path.Combine(box.Root, "nope")), DateTime.UtcNow, CancellationToken.None);
        Assert.False(summary.FolderFound);
        Assert.Equal(0, summary.Files);
    }

    [Test]
    public void A_drive_root_or_a_relative_folder_is_refused()
    {
        // Scan, never Delete: it goes through the same guard, and if the guard were broken this test must not be
        // the thing that empties a drive.
        string root = Path.GetPathRoot(Path.GetTempPath())!;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        foreach (string folder in new[] { root, "Temp", "", "../Temp" })
            Assert.Throws<ArgumentException>(() => FolderCleaner.Scan(new CleanTarget(folder), DateTime.UtcNow, cts.Token));
    }

    [Test]
    public void Cancelling_stops_the_cleanup()
    {
        using var box = new Sandbox();
        string file = box.File("clean/a.tmp");
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(
            () => FolderCleaner.Delete(new CleanTarget(Path.Combine(box.Root, "clean")), DateTime.UtcNow, cts.Token));
        Assert.True(File.Exists(file));
    }

    // ---- thumbnail cache -------------------------------------------------------------------------------------------

    private const string Explorer = "LocalAppData/Microsoft/Windows/Explorer/";

    [Test]
    public async Task The_thumbnail_cleanup_removes_only_thumbcache_databases()
    {
        using var box = new Sandbox();
        string thumb = box.File(Explorer + "thumbcache_256.db", daysOld: 0, bytes: 2 * 1024 * 1024);
        string icon = box.File(Explorer + "iconcache_256.db");
        string nested = box.File(Explorer + "sub/thumbcache_96.db");

        Run run = await Execute(box, "Delete thumbnail cache");

        Assert.Equal(ExecutionOutcome.Completed, run.Result.Outcome);
        Assert.False(File.Exists(thumb));
        Assert.True(File.Exists(icon));
        Assert.True(File.Exists(nested));
        Assert.Contains("1 file deleted, 2.0 MB freed", run.Text);
        Assert.True(run.Log.Messages.Any(m => m.Contains("1 file deleted")), "the log records the numbers");
        Assert.False(run.Log.Messages.Any(m => m.Contains("thumbcache_")), "file names stay out of the log");
    }

    [Test]
    public async Task A_declined_cache_cleanup_deletes_nothing()
    {
        using var box = new Sandbox();
        string thumb = box.File(Explorer + "thumbcache_256.db");

        Run run = await Execute(box, "Delete thumbnail cache", answer: "n");

        Assert.Equal(ExecutionOutcome.Declined, run.Result.Outcome);
        Assert.True(File.Exists(thumb));
    }

    [Test]
    public async Task An_unknown_AppData_folder_never_falls_back_to_a_relative_path()
    {
        var environment = new MaintenanceEnvironment("", _ => false);
        var all = ActionCatalog.Create(environment).Values.SelectMany(v => v).ToList();
        var executor = new ActionExecutor(new FakeRunner(), new ListLog(), new FakePrompt { Answer = "y" });

        foreach (string title in new[] { "Delete thumbnail cache", "Clear Google Chrome cache" })
        {
            var output = new ListProgress();
            ExecutionResult result = await executor.ExecuteAsync(all.Single(a => a.Title == title), Defs.StandardUser, output, CancellationToken.None);
            Assert.Equal(ExecutionOutcome.Failed, result.Outcome, title);
            Assert.Contains("nothing was deleted", string.Join("\n", output.Texts));
        }
    }

    // ---- browsers --------------------------------------------------------------------------------------------------

    private const string Chrome = "LocalAppData/Google/Chrome/User Data/";

    [Test]
    public async Task Clearing_Chrome_removes_cache_folders_of_every_profile_and_keeps_cookies_history_and_passwords()
    {
        using var box = new Sandbox();
        string[] caches =
        {
            box.File(Chrome + "Default/Cache/Cache_Data/f_000001", daysOld: 0),
            box.File(Chrome + "Default/Code Cache/js/x", daysOld: 0),
            box.File(Chrome + "Default/GPUCache/data_0", daysOld: 0),
            box.File(Chrome + "Profile 2/Cache/Cache_Data/f_000002", daysOld: 0)
        };
        string[] keep =
        {
            box.File(Chrome + "Default/Network/Cookies"),
            box.File(Chrome + "Default/History"),
            box.File(Chrome + "Default/Login Data"),
            box.File(Chrome + "Default/Bookmarks"),
            box.File(Chrome + "Default/Service Worker/CacheStorage/x"),
            box.File(Chrome + "Local State")
        };

        Run run = await Execute(box, "Clear Google Chrome cache");

        Assert.Equal(ExecutionOutcome.Completed, run.Result.Outcome);
        foreach (string path in caches) Assert.False(File.Exists(path), "cache file left behind: " + path);
        foreach (string path in keep) Assert.True(File.Exists(path), "user data deleted: " + path);
    }

    [Test]
    public async Task A_running_browser_is_refused_and_nothing_is_deleted()
    {
        using var box = new Sandbox();
        string cache = box.File(Chrome + "Default/Cache/Cache_Data/f_1");
        box.Running.Add("chrome");

        Run run = await Execute(box, "Clear Google Chrome cache");

        Assert.Equal(ExecutionOutcome.Failed, run.Result.Outcome);
        Assert.Equal<int?>(2, run.Result.ExitCode);
        Assert.True(File.Exists(cache));
        Assert.Contains("is running", run.Text);
    }

    [Test]
    public async Task A_browser_that_is_not_installed_is_not_an_error()
    {
        using var box = new Sandbox();
        Run run = await Execute(box, "Clear Brave cache");
        Assert.Equal(ExecutionOutcome.Completed, run.Result.Outcome);
        Assert.Contains("nothing to clean", run.Text);
    }

    [Test]
    public async Task Each_browser_cleans_only_its_own_folder()
    {
        using var box = new Sandbox();
        string edge = box.File("LocalAppData/Microsoft/Edge/User Data/Default/Cache/a");
        string brave = box.File("LocalAppData/BraveSoftware/Brave-Browser/User Data/Default/Cache/a");
        string firefox = box.File("LocalAppData/Mozilla/Firefox/Profiles/abc.default-release/cache2/entries/a");
        string startup = box.File("LocalAppData/Mozilla/Firefox/Profiles/abc.default-release/startupCache/b");
        string chrome = box.File(Chrome + "Default/Cache/a");

        await Execute(box, "Clear Mozilla Firefox cache");
        Assert.False(File.Exists(firefox));
        Assert.False(File.Exists(startup));
        Assert.True(File.Exists(edge) && File.Exists(brave) && File.Exists(chrome));

        await Execute(box, "Clear Microsoft Edge cache");
        Assert.False(File.Exists(edge));
        Assert.True(File.Exists(brave) && File.Exists(chrome));
    }

    [Test]
    public async Task The_browser_preview_shows_sizes_and_deletes_nothing()
    {
        using var box = new Sandbox();
        string cache = box.File(Chrome + "Default/Cache/a", bytes: 1024 * 1024);
        box.Running.Add("chrome");

        Run run = await Execute(box, "Preview browser caches", answer: "");

        Assert.Equal(ExecutionOutcome.Completed, run.Result.Outcome);
        Assert.Contains("Google Chrome: 1.0 MB", run.Text);
        Assert.Contains("running", run.Text);
        Assert.Contains("Mozilla Firefox: not found", run.Text);
        Assert.True(File.Exists(cache));
    }

    // ---- catalog rules ---------------------------------------------------------------------------------------------

    [Test]
    public void Cache_cleanups_name_their_folder_ask_first_and_need_no_administrator()
    {
        using var box = new Sandbox();
        foreach (string title in new[] { "Delete thumbnail cache", "Clear Microsoft Edge cache", "Clear Google Chrome cache", "Clear Mozilla Firefox cache", "Clear Brave cache" })
        {
            ActionDefinition cache = Action(box, title);
            Assert.Equal(RiskLevel.Changes, cache.Risk, title);
            Assert.Equal(ConfirmationMode.YesNo, cache.Confirmation);
            Assert.False(cache.RequiresAdmin, title + ": your own cache needs no administrator rights");
            Assert.Equal("Cleanup & Optimization", cache.Page);
            Assert.Contains(box.Local, cache.Impact!, title + " must name the folder it cleans");
            Assert.True(cache.AllSteps.Single().Work is not null, "cleanup runs inside the app, where it can be tested");
        }

        Assert.Equal(RiskLevel.ReadOnly, Action(box, "Preview browser caches").Risk);
    }

    [Test]
    public void Emptying_the_Recycle_Bin_is_destructive_and_its_preview_only_reads()
    {
        var all = ActionCatalog.Create().Values.SelectMany(v => v).ToList();
        ActionDefinition empty = all.Single(a => a.Title == "Empty the Recycle Bin");
        ActionDefinition preview = all.Single(a => a.Title == "Preview Recycle Bin");

        Assert.Equal(RiskLevel.Destructive, empty.Risk);
        Assert.Equal(ConfirmationMode.TypeYes, empty.Confirmation);
        Assert.False(empty.RequiresAdmin);
        string script = empty.Command.Arguments[^1];
        Assert.Contains("Clear-RecycleBin -Force -ErrorAction Stop", script);
        Assert.Contains("already empty", script);
        Assert.Contains("exit 1", script);

        Assert.Equal(RiskLevel.ReadOnly, preview.Risk);
        Assert.False(preview.Command.Arguments[^1].Contains("Clear-RecycleBin"));
    }

    [Test]
    public void Only_the_repairs_that_change_Windows_suggest_a_restore_point_and_the_offer_is_the_catalog_action()
    {
        var all = ActionCatalog.Create().Values.SelectMany(v => v).ToList();
        string[] expected =
        {
            "Guided repair: DISM restore, then SFC",
            "Reset Winsock and TCP/IP (restart required)",
            "Reset Windows Update components"
        };

        var flagged = all.Where(a => a.SuggestsRestorePoint).ToList();
        foreach (string title in expected)
            Assert.True(flagged.Any(a => a.Title == title), $"'{title}' should suggest a restore point");
        Assert.True(flagged.Any(a => a.Command.FileName == "sfc.exe"), "SFC repairs system files");
        Assert.True(flagged.Any(a => a.Command.FileName == "dism.exe" && a.Command.Arguments.Contains("/RestoreHealth") && a.AllSteps.Count == 1));
        Assert.Equal(5, flagged.Count, "flagged: " + string.Join(", ", flagged.Select(a => a.Title)));
        Assert.True(flagged.All(a => a.RequiresAdmin), "the offer needs admin, so only admin actions may ask for it");

        ActionDefinition offer = ActionCatalog.RestorePointAction;
        Assert.Equal(all.Single(a => a.Title == "Create a restore point").Id, offer.Id);
        Assert.False(offer.SuggestsRestorePoint);
    }
}
