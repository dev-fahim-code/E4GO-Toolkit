using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace E4GO.Core.Storage;

/// <summary>
/// Saves settings.ini to a zip file and brings it back. A restore file is untrusted: it is read into memory, checked
/// line by line, and only then written. Zips made by Clean uninstall work too.
/// </summary>
public static class SettingsBackup
{
    private const string EntryName = "settings.ini";
    private const long MaxBytes = 64 * 1024;

    // The batch toolkit reads this file and later expands the values on a command line, where & | < > % ^ " would
    // execute. Keys and values are therefore limited to characters that are plain text everywhere.
    private static readonly Regex SettingLine = new(@"^(?<key>[A-Za-z0-9_]{1,32})=(?<value>[A-Za-z0-9_. \-]{0,64})$", RegexOptions.CultureInvariant);

    public static void Create(string settingsFile, string zipPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsFile);
        ArgumentException.ThrowIfNullOrWhiteSpace(zipPath);
        if (Path.GetFullPath(settingsFile).Equals(Path.GetFullPath(zipPath), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The backup cannot replace the settings file itself.", nameof(zipPath));
        if (!File.Exists(settingsFile))
            throw new FileNotFoundException("There is no settings file to back up yet.", settingsFile);

        CleanUninstall.WriteZip(zipPath, new[] { (EntryName, settingsFile) });
    }

    /// <summary>
    /// Replaces <paramref name="settingsFile"/> with the settings in the zip. The replaced file is kept beside it as
    /// "settings.ini.before-restore". Throws <see cref="InvalidDataException"/> and changes nothing when the zip is not
    /// a valid E4GO backup.
    /// </summary>
    public static void Restore(string zipPath, string settingsFile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zipPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(settingsFile);

        string content = ReadValidated(zipPath);

        string? directory = Path.GetDirectoryName(Path.GetFullPath(settingsFile));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        if (File.Exists(settingsFile)) File.Copy(settingsFile, settingsFile + ".before-restore", overwrite: true);

        string temp = settingsFile + ".tmp";
        File.WriteAllText(temp, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temp, settingsFile, overwrite: true);
    }

    private static string ReadValidated(string zipPath)
    {
        using ZipArchive zip = ZipFile.OpenRead(zipPath); // throws InvalidDataException when it is not a zip

        // Only the entry at the top of the zip counts, so a name like "../settings.ini" is never looked at.
        ZipArchiveEntry entry = zip.Entries.FirstOrDefault(e => e.FullName.Equals(EntryName, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("This file is not an E4GO backup: it has no settings.ini.");

        // The size recorded in the zip can lie, so the read itself is capped too.
        var buffer = new byte[MaxBytes + 1];
        int length = 0;
        using (Stream stream = entry.Open())
        {
            int read;
            while (length < buffer.Length && (read = stream.Read(buffer, length, buffer.Length - length)) > 0)
                length += read;
        }

        if (entry.Length > MaxBytes || length > MaxBytes)
            throw new InvalidDataException("The settings file in this backup is too large to be an E4GO settings file.");

        string text = Encoding.UTF8.GetString(buffer, 0, length).TrimStart('\uFEFF');
        var lines = new List<string>();
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.TrimEnd('\r', ' ');
            if (line.Length == 0) continue;

            Match match = SettingLine.Match(line);
            if (!match.Success || !IsValidValue(match.Groups["key"].Value, match.Groups["value"].Value))
                throw new InvalidDataException("This backup contains a line that is not a valid E4GO setting, so nothing was restored.");
            lines.Add(line);
        }

        if (lines.Count == 0)
            throw new InvalidDataException("The settings file in this backup is empty.");

        return string.Join("\r\n", lines) + "\r\n";
    }

    // An unreadable flag would silently fall back to "off", which for read-only mode means less protection.
    private static bool IsValidValue(string key, string value) =>
        !(key.Equals("READONLY", StringComparison.OrdinalIgnoreCase) || key.Equals("LOGGING", StringComparison.OrdinalIgnoreCase))
        || value.Equals("on", StringComparison.OrdinalIgnoreCase)
        || value.Equals("off", StringComparison.OrdinalIgnoreCase);
}
