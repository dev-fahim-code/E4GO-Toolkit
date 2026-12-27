namespace E4GO.Core;

/// <summary>Works out how to start this same app again (elevated) from the running process.</summary>
public static class ElevationRelaunch
{
    public static (string FileName, string Arguments) Build(string processPath, string? entryAssemblyPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(processPath);

        // Normally the process is the app's own .exe. During development "dotnet run" makes the process the dotnet
        // host, which needs the app's .dll as an argument.
        string name = processPath[(processPath.LastIndexOfAny(new[] { '\\', '/' }) + 1)..];
        bool isDotnetHost = name.Equals("dotnet", StringComparison.OrdinalIgnoreCase)
                            || name.Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase);

        return isDotnetHost && !string.IsNullOrWhiteSpace(entryAssemblyPath)
            ? (processPath, $"\"{entryAssemblyPath}\"")
            : (processPath, string.Empty);
    }
}
