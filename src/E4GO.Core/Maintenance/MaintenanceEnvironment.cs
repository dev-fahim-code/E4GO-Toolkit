using System.Diagnostics;

namespace E4GO.Core.Maintenance;

/// <summary>
/// The facts about this PC that the cleaners depend on. Passed in so tests can point them at a temporary folder.
/// </summary>
public sealed record MaintenanceEnvironment(string LocalAppData, Func<string, bool> IsProcessRunning)
{
    public static MaintenanceEnvironment Current() => new(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        IsRunning);

    private static bool IsRunning(string processName)
    {
        Process[] found = Process.GetProcessesByName(processName);
        foreach (Process process in found) process.Dispose();
        return found.Length > 0;
    }
}
