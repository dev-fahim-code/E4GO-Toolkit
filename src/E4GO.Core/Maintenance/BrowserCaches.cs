namespace E4GO.Core.Maintenance;

public enum Browser { Edge, Chrome, Firefox, Brave }

/// <summary>
/// Where each browser keeps its disk cache. Only cache folders are listed: cookies, history, bookmarks, saved passwords
/// and site data (including service-worker storage) are never targets.
/// </summary>
public static class BrowserCaches
{
    // Chromium browsers keep one folder per profile: "Default", "Profile 1", "Profile 2" and so on.
    private static readonly string[] ChromiumCacheFolders = { "Cache", "Code Cache", "GPUCache" };
    private static readonly string[] FirefoxCacheFolders = { "cache2", "startupCache" };

    public static string DisplayName(Browser browser) => browser switch
    {
        Browser.Edge => "Microsoft Edge",
        Browser.Chrome => "Google Chrome",
        Browser.Firefox => "Mozilla Firefox",
        Browser.Brave => "Brave",
        _ => throw new ArgumentOutOfRangeException(nameof(browser))
    };

    public static string ProcessName(Browser browser) => browser switch
    {
        Browser.Edge => "msedge",
        Browser.Chrome => "chrome",
        Browser.Firefox => "firefox",
        Browser.Brave => "brave",
        _ => throw new ArgumentOutOfRangeException(nameof(browser))
    };

    /// <summary>The folder that holds the browser's profiles, under %LOCALAPPDATA%.</summary>
    public static string ProfilesFolder(string localAppData, Browser browser) => browser switch
    {
        Browser.Edge => Path.Combine(localAppData, "Microsoft", "Edge", "User Data"),
        Browser.Chrome => Path.Combine(localAppData, "Google", "Chrome", "User Data"),
        Browser.Firefox => Path.Combine(localAppData, "Mozilla", "Firefox", "Profiles"),
        Browser.Brave => Path.Combine(localAppData, "BraveSoftware", "Brave-Browser", "User Data"),
        _ => throw new ArgumentOutOfRangeException(nameof(browser))
    };

    /// <summary>The cache folders that exist now. Empty when the browser has no profile or cache on this account.</summary>
    public static IReadOnlyList<CleanTarget> Targets(string localAppData, Browser browser)
    {
        string root = ProfilesFolder(localAppData, browser);
        if (!Directory.Exists(root)) return Array.Empty<CleanTarget>();

        bool firefox = browser == Browser.Firefox;
        string[] cacheFolders = firefox ? FirefoxCacheFolders : ChromiumCacheFolders;
        var targets = new List<CleanTarget>();

        foreach (var profile in new DirectoryInfo(root).GetDirectories())
        {
            if ((profile.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            if (!firefox && !IsChromiumProfile(profile.Name)) continue;

            foreach (string name in cacheFolders)
            {
                string folder = Path.Combine(profile.FullName, name);
                if (Directory.Exists(folder)) targets.Add(new CleanTarget(folder));
            }
        }

        return targets;
    }

    private static bool IsChromiumProfile(string name) =>
        name.Equals("Default", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase);
}
