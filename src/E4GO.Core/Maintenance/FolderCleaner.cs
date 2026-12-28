using System.IO.Enumeration;

namespace E4GO.Core.Maintenance;

/// <summary>
/// What one cleanup may delete: files in <paramref name="Folder"/> whose name matches <paramref name="FilePattern"/>,
/// older than <paramref name="MinAge"/> when given. Folders are never removed.
/// </summary>
public sealed record CleanTarget(string Folder, string FilePattern = "*", bool Recursive = true, TimeSpan? MinAge = null);

/// <param name="Refused">Why a folder was not touched at all (see <see cref="CleanupPathGuard"/>), or null.</param>
public sealed record CleanSummary(bool FolderFound, int Files, long Bytes, int Skipped, string? Refused = null)
{
    public static readonly CleanSummary Empty = new(false, 0, 0, 0);

    public CleanSummary Add(CleanSummary other) =>
        new(FolderFound || other.FolderFound, Files + other.Files, Bytes + other.Bytes, Skipped + other.Skipped, Refused ?? other.Refused);
}

/// <summary>
/// Deletes files inside one folder without ever leaving it: links and junctions below the folder are skipped, never
/// followed. The folder itself may be a junction, because users move caches to other drives that way.
/// <see cref="Scan"/> and <see cref="Delete"/> share one walk, so a preview counts exactly what a delete would remove.
/// </summary>
public static class FolderCleaner
{
    public static CleanSummary Scan(CleanTarget target, DateTime nowUtc, CancellationToken cancellationToken,
        CleanupPathGuard? guard = null) =>
        Walk(target, nowUtc, cancellationToken, remove: null, guard);

    /// <param name="remove">How a file is deleted. Tests pass one that fails, to stand in for a locked file.</param>
    public static CleanSummary Delete(CleanTarget target, DateTime nowUtc, CancellationToken cancellationToken,
        Action<FileInfo>? remove = null, CleanupPathGuard? guard = null) =>
        Walk(target, nowUtc, cancellationToken, remove ?? Remove, guard);

    private static void Remove(FileInfo file)
    {
        if (file.IsReadOnly) file.IsReadOnly = false;
        file.Delete();
    }

    private static CleanSummary Walk(CleanTarget target, DateTime nowUtc, CancellationToken cancellationToken, Action<FileInfo>? remove,
        CleanupPathGuard? guard)
    {
        ArgumentNullException.ThrowIfNull(target);
        RequireSafeFolder(target.Folder);
        cancellationToken.ThrowIfCancellationRequested();

        if (!Directory.Exists(target.Folder)) return CleanSummary.Empty;

        if ((guard ?? CleanupPathGuard.Current()).Refusal(target.Folder) is { } reason)
            return new CleanSummary(true, 0, 0, 0, reason);

        DateTime cutoff = target.MinAge is { } age ? nowUtc - age : DateTime.MaxValue;
        int files = 0, skipped = 0;
        long bytes = 0;
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new DirectoryInfo(target.Folder));

        while (pending.Count > 0)
        {
            DirectoryInfo folder = pending.Pop();
            FileSystemInfo[] entries;
            try
            {
                entries = folder.GetFileSystemInfos();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                skipped++; // a folder we may not read counts as one skipped item
                continue;
            }

            foreach (FileSystemInfo entry in entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    // A link or junction can point anywhere on the PC.
                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;

                    if (entry is DirectoryInfo sub)
                    {
                        if (target.Recursive) pending.Push(sub);
                        continue;
                    }

                    var file = (FileInfo)entry;
                    if (!FileSystemName.MatchesSimpleExpression(target.FilePattern, file.Name, ignoreCase: true)) continue;
                    if (file.LastWriteTimeUtc >= cutoff) continue;

                    long size = file.Length;
                    remove?.Invoke(file);
                    files++;
                    bytes += size;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    skipped++; // in use, protected, or gone since the folder was listed
                }
            }
        }

        return new CleanSummary(true, files, bytes, skipped);
    }

    // A relative path would delete from wherever the app happens to run; a drive root would delete everything.
    private static void RequireSafeFolder(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        if (!Path.IsPathFullyQualified(folder))
            throw new ArgumentException("The folder to clean must be a full path.", nameof(folder));

        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        string root = Path.TrimEndingDirectorySeparator(Path.GetPathRoot(full) ?? string.Empty);
        if (full.Length <= root.Length)
            throw new ArgumentException("A whole drive cannot be cleaned.", nameof(folder));
    }
}
