namespace E4GO.Core;

/// <summary>Where the app keeps its files. Shared with the batch toolkit, which uses the same folder.</summary>
public static class AppPaths
{
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "E4GO");

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.ini");

    public static string LogFile => Path.Combine(DataDirectory, "glowup.log");
}
