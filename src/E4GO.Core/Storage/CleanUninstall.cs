using System.IO.Compression;
using System.Text;

namespace E4GO.Core.Storage;

/// <summary>
/// The logic behind "clean uninstall": a one-file backup of the data folder, removal of that folder, the list of
/// program files that can only be deleted once the app has exited, and the script that deletes them.
/// </summary>
public static class CleanUninstall
{
    /// <summary>Every file in the data folder (settings, log, rotated log). Empty when there is nothing to back up or remove.</summary>
    public static IReadOnlyList<string> DataFiles(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        try
        {
            return Directory.Exists(dataDirectory)
                ? Directory.GetFiles(dataDirectory, "*", SearchOption.AllDirectories)
                : Array.Empty<string>();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// Saves the data folder as one zip file. The zip must be outside that folder, because the folder is deleted
    /// afterwards. Returns the number of files saved; 0 means there was nothing to back up and no file was written.
    /// </summary>
    public static int CreateBackup(string dataDirectory, string zipPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zipPath);
        if (IsInside(dataDirectory, zipPath))
            throw new ArgumentException("The backup must be saved outside the data folder, which is deleted on uninstall.", nameof(zipPath));

        IReadOnlyList<string> files = DataFiles(dataDirectory);
        if (files.Count == 0) return 0;

        WriteZip(zipPath, files.Select(file => (Path.GetRelativePath(dataDirectory, file).Replace('\\', '/'), file)));
        return files.Count;
    }

    /// <summary>Writes the files into a zip beside the target and moves it into place, so a failure never leaves a half-written backup.</summary>
    internal static void WriteZip(string zipPath, IEnumerable<(string EntryName, string File)> files)
    {
        string temp = zipPath + ".tmp";
        try
        {
            using (var zip = new ZipArchive(System.IO.File.Create(temp), ZipArchiveMode.Create))
            {
                foreach ((string entryName, string file) in files)
                {
                    using var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using Stream target = zip.CreateEntry(entryName, CompressionLevel.Optimal).Open();
                    source.CopyTo(target);
                }
            }

            System.IO.File.Move(temp, zipPath, overwrite: true);
        }
        finally
        {
            try { System.IO.File.Delete(temp); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Deletes the data folder and everything in it. False when something could not be deleted.</summary>
    public static bool DeleteDataDirectory(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        // An empty AppData would leave just "E4GO", which would delete a folder wherever the app happens to run.
        if (!Path.IsPathFullyQualified(dataDirectory)) return false;
        try
        {
            if (Directory.Exists(dataDirectory)) Directory.Delete(dataDirectory, recursive: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Program files that are locked while the app runs: its own .exe and the folder .NET unpacks a single-file app's
    /// native libraries into (&lt;extractionBase&gt;\&lt;exe name&gt;). Empty when started through the "dotnet" host
    /// (development), because that executable is not ours to delete.
    /// </summary>
    public static IReadOnlyList<string> ProgramLeftovers(string? processPath, string extractionBase)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(extractionBase);
        if (string.IsNullOrWhiteSpace(processPath)) return Array.Empty<string>();

        string fileName = processPath[(processPath.LastIndexOfAny(new[] { '\\', '/' }) + 1)..];
        string name = Path.GetFileNameWithoutExtension(fileName);
        if (name.Length == 0 || name.Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            return Array.Empty<string>();

        return new[] { processPath, Path.Combine(extractionBase, name) };
    }

    /// <summary>
    /// PowerShell that waits for this process to exit, then deletes each path, retrying briefly while Windows or an
    /// antivirus scan still holds a file. Paths are single-quoted literals, never evaluated.
    /// </summary>
    public static string BuildCleanupScript(int processId, IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        string list = string.Join(",", paths.Select(Quote));

        return Actions.CommandSpec.WindowsModulesOnly +
               "$ErrorActionPreference = 'SilentlyContinue'; " +
               $"Wait-Process -Id {processId} -Timeout 30; " +
               $"foreach ($p in @({list})) {{ " +
               "for ($i = 0; $i -lt 20 -and (Test-Path -LiteralPath $p); $i++) { " +
               "Remove-Item -LiteralPath $p -Recurse -Force; " +
               "if (Test-Path -LiteralPath $p) { Start-Sleep -Milliseconds 500 } } }";
    }

    // PowerShell also treats the typographic single quotes as quote characters, so each of them is doubled too.
    private static string Quote(string path)
    {
        var text = new StringBuilder("'");
        foreach (char c in path)
        {
            text.Append(c);
            if (c is '\'' or '\u2018' or '\u2019' or '\u201A' or '\u201B') text.Append(c);
        }

        return text.Append('\'').ToString();
    }

    private static bool IsInside(string folder, string path)
    {
        string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                      + Path.DirectorySeparatorChar;
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return Path.GetFullPath(path).StartsWith(root, comparison);
    }
}
