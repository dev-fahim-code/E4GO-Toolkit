namespace E4GO.Core.Execution;

/// <summary>
/// Pins well-known Windows tools to the System32 folder. A bare name such as "ipconfig.exe" would otherwise be
/// searched for in the application folder first, so a look-alike file placed there could run with administrator rights.
/// </summary>
public static class ExecutableResolver
{
    public static string Resolve(string fileName, bool isWindows, string systemDirectory, Func<string, bool> fileExists)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(fileExists);

        bool hasPath = fileName.IndexOfAny(new[] { '\\', '/' }) >= 0;
        if (!isWindows || hasPath || string.IsNullOrWhiteSpace(systemDirectory))
            return fileName;

        string root = systemDirectory.TrimEnd('\\', '/');
        string name = Path.HasExtension(fileName) ? fileName : fileName + ".exe";
        string candidate = name.Equals("powershell.exe", StringComparison.OrdinalIgnoreCase)
            ? root + @"\WindowsPowerShell\v1.0\powershell.exe"
            : root + "\\" + name;

        return fileExists(candidate) ? candidate : fileName;
    }
}
