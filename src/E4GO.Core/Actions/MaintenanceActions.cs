using System.Globalization;
using E4GO.Core.Maintenance;

namespace E4GO.Core.Actions;

/// <summary>
/// The cache and Recycle Bin actions of the Cleanup page. The file cleanups run inside the app so their safety rules
/// can be tested; emptying the Recycle Bin needs Windows itself, so it stays PowerShell.
/// </summary>
internal static class MaintenanceActions
{
    private const string Page = "Cleanup & Optimization";

    public static IEnumerable<ActionDefinition> All(MaintenanceEnvironment environment)
    {
        yield return Thumbnails(environment);
        yield return BrowserPreview(environment);
        foreach (Browser browser in Enum.GetValues<Browser>())
            yield return BrowserCleanup(environment, browser);
        yield return RecycleBinPreview();
        yield return EmptyRecycleBin();
    }

    private static ActionDefinition Thumbnails(MaintenanceEnvironment environment)
    {
        const string title = "Delete thumbnail cache";
        string folder = Path.Combine(environment.LocalAppData, "Microsoft", "Windows", "Explorer");

        return ActionDefinition.ChangeWork(Page, title,
            "Deletes the saved picture and video previews. Windows rebuilds them when you open folders again, which also fixes wrong or blank thumbnails.",
            $"Deletes the thumbcache_*.db files in {folder}. Nothing else in that folder is touched. " +
            "Windows Explorer usually has some of them open; those are skipped and reported.",
            context => Task.Run(() =>
            {
                if (!Path.IsPathFullyQualified(folder)) return Unknown(context);

                CleanSummary summary = FolderCleaner.Delete(
                    new CleanTarget(folder, "thumbcache_*.db", Recursive: false), DateTime.UtcNow, context.CancellationToken);

                if (!summary.FolderFound) context.Say("There is no thumbnail cache on this account, so there is nothing to clean.");
                else Report(context, title, summary);
                return summary.Refused is null ? 0 : 1;
            }, context.CancellationToken),
            requiresAdmin: false) with { ActsOnUserProfile = true };
    }

    private static ActionDefinition BrowserCleanup(MaintenanceEnvironment environment, Browser browser)
    {
        string name = BrowserCaches.DisplayName(browser);
        string title = $"Clear {name} cache";
        string profiles = BrowserCaches.ProfilesFolder(environment.LocalAppData, browser);

        return ActionDefinition.ChangeWork(Page, title,
            $"Deletes the files {name} saved to load sites faster. Close {name} first.",
            $"Deletes the cached files of every {name} profile under {profiles}. " +
            "Cookies, history, bookmarks, saved passwords and offline site data are kept, so you stay signed in. " +
            $"Nothing is deleted while {name} is running.",
            context => Task.Run(() =>
            {
                if (!Path.IsPathFullyQualified(profiles)) return Unknown(context);

                if (environment.IsProcessRunning(BrowserCaches.ProcessName(browser)))
                {
                    // Edge can stay in memory with no window open, so closing windows is not always enough.
                    string background = browser == Browser.Edge
                        ? "turn off \"Startup boost\" and \"background apps\" in Edge's System settings"
                        : "turn off \"keep running in the background\"";
                    context.Say($"{name} is running. Close all of its windows (and {background}) and try again. Nothing was deleted.", isError: true);
                    return 2;
                }

                IReadOnlyList<CleanTarget> targets = BrowserCaches.Targets(environment.LocalAppData, browser);
                if (targets.Count == 0)
                {
                    context.Say($"{name} has no cache on this account (it may not be installed), so there is nothing to clean.");
                    return 0;
                }

                CleanSummary total = CleanSummary.Empty;
                foreach (CleanTarget target in targets)
                    total = total.Add(FolderCleaner.Delete(target, DateTime.UtcNow, context.CancellationToken));
                Report(context, title, total);
                return total.Refused is null ? 0 : 1;
            }, context.CancellationToken),
            requiresAdmin: false) with { ActsOnUserProfile = true };
    }

    private static ActionDefinition BrowserPreview(MaintenanceEnvironment environment) =>
        ActionDefinition.CheckWork(Page, "Preview browser caches",
            "Shows how much space each browser's cache uses and whether the browser is running. Deletes nothing.",
            context => Task.Run(() =>
            {
                if (!Path.IsPathFullyQualified(environment.LocalAppData)) return Unknown(context);

                foreach (Browser browser in Enum.GetValues<Browser>())
                {
                    IReadOnlyList<CleanTarget> targets = BrowserCaches.Targets(environment.LocalAppData, browser);
                    if (targets.Count == 0)
                    {
                        context.Say($"{BrowserCaches.DisplayName(browser)}: not found");
                        continue;
                    }

                    CleanSummary total = CleanSummary.Empty;
                    foreach (CleanTarget target in targets)
                        total = total.Add(FolderCleaner.Scan(target, DateTime.UtcNow, context.CancellationToken));

                    string running = environment.IsProcessRunning(BrowserCaches.ProcessName(browser))
                        ? " (running: close it before clearing)"
                        : string.Empty;
                    context.Say($"{BrowserCaches.DisplayName(browser)}: {Megabytes(total.Bytes)} in {Files(total.Files)}{running}");
                    if (total.Refused is not null) context.Say($"  A folder was not counted or cleaned because {total.Refused}.", isError: true);
                }

                context.Say("Nothing was deleted.");
                return 0;
            }, context.CancellationToken),
            timeout: TimeSpan.FromMinutes(3));

    private static ActionDefinition RecycleBinPreview() =>
        ActionDefinition.ReadOnlyCheck(Page, "Preview Recycle Bin",
            "Shows how many items are in your Recycle Bin and how much space they use. Deletes nothing.",
            RecycleBinSummary + """

            "Recycle Bin: $($items.Count) item(s), $([math]::Round($bytes / 1MB, 1)) MB."
            'Nothing was deleted.'
            """);

    private static ActionDefinition EmptyRecycleBin() =>
        ActionDefinition.Change(Page, "Empty the Recycle Bin",
            "Permanently deletes everything in your Recycle Bin on all drives. Run \"Preview Recycle Bin\" first to see what is there.",
            "Permanently deletes every item in your Recycle Bin, on all drives. They cannot be restored afterwards.",
            CommandSpec.PowerShell(RecycleBinSummary + """

                if ($items.Count -eq 0) { 'The Recycle Bin is already empty.'; exit 0 }
                try {
                    Clear-RecycleBin -Force -ErrorAction Stop
                    "Emptied the Recycle Bin: $($items.Count) item(s), $([math]::Round($bytes / 1MB, 1)) MB."
                } catch {
                    'The Recycle Bin could not be emptied: ' + $_.Exception.Message
                    exit 1
                }
                """),
            requiresAdmin: false,
            destructive: true) with { ActsOnUserProfile = true };

    // The Shell lists the bin across all drives (folder 10). Created through COM activation because the read-only
    // check must not contain cmdlets that create or change things.
    private const string RecycleBinSummary = """
        try {
            $shell = [System.Activator]::CreateInstance([type]::GetTypeFromProgID('Shell.Application'))
            $items = @($shell.NameSpace(10).Items())
        } catch {
            'The Recycle Bin could not be read: ' + $_.Exception.Message
            exit 1
        }
        $bytes = [int64]0
        foreach ($item in $items) { $bytes += [int64]$item.Size }
        """;

    private static int Unknown(WorkContext context)
    {
        context.Say("The AppData folder of this account could not be located, so nothing was deleted.", isError: true);
        return 1;
    }

    private static void Report(WorkContext context, string title, CleanSummary summary)
    {
        string line = $"{Files(summary.Files)} deleted, {Megabytes(summary.Bytes)} freed.";
        context.Say(line + (summary.Skipped > 0 ? $" {summary.Skipped} skipped because they are in use or protected." : string.Empty));
        if (summary.Refused is not null) context.Say($"A folder was left alone because {summary.Refused}.", isError: true);
        // Counts only: file names can reveal what someone browsed or opened.
        context.Log.Write($"Cleanup: {title}: {Files(summary.Files)} deleted, {Megabytes(summary.Bytes)}, {summary.Skipped} skipped");
    }

    private static string Files(int count) => count == 1 ? "1 file" : $"{count} files";

    private static string Megabytes(long bytes) => (bytes / 1048576d).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
}
