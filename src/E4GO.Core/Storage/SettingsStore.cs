using System.Text;

namespace E4GO.Core.Storage;

/// <summary>
/// Reads and writes %APPDATA%\E4GO\settings.ini in the same KEY=on|off format the batch toolkit uses,
/// so both tools share one read-only switch. Keys this class does not own (THEME, AUTOBACKUP, ...) are kept untouched.
/// </summary>
public sealed class SettingsStore
{
    private const string ReadOnlyKey = "READONLY";
    private const string LoggingKey = "LOGGING";

    private readonly string _path;

    public SettingsStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
    }

    public AppSettings Load()
    {
        var settings = new AppSettings();
        foreach (string line in ReadLinesOrEmpty())
        {
            (string key, string value) = Split(line);
            if (ParseFlag(value) is not bool flag) continue;

            if (key.Equals(ReadOnlyKey, StringComparison.OrdinalIgnoreCase)) settings.ReadOnlyMode = flag;
            else if (key.Equals(LoggingKey, StringComparison.OrdinalIgnoreCase)) settings.LoggingEnabled = flag;
        }

        return settings;
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        string readOnlyLine = $"{ReadOnlyKey}={OnOff(settings.ReadOnlyMode)}";
        string loggingLine = $"{LoggingKey}={OnOff(settings.LoggingEnabled)}";
        bool wroteReadOnly = false, wroteLogging = false;
        var lines = new List<string>();

        foreach (string line in ReadLinesOrEmpty())
        {
            string key = Split(line).Key;
            if (key.Equals(ReadOnlyKey, StringComparison.OrdinalIgnoreCase))
            {
                if (!wroteReadOnly) lines.Add(readOnlyLine);
                wroteReadOnly = true;
            }
            else if (key.Equals(LoggingKey, StringComparison.OrdinalIgnoreCase))
            {
                if (!wroteLogging) lines.Add(loggingLine);
                wroteLogging = true;
            }
            else
            {
                lines.Add(line);
            }
        }

        if (!wroteLogging) lines.Add(loggingLine);
        if (!wroteReadOnly) lines.Add(readOnlyLine);

        string? directory = Path.GetDirectoryName(Path.GetFullPath(_path));
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        // No byte-order mark (the batch would read it as part of the first key) and CRLF like the batch writes.
        string temp = _path + ".tmp";
        File.WriteAllText(temp, string.Join("\r\n", lines) + "\r\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temp, _path, overwrite: true);
    }

    private string[] ReadLinesOrEmpty()
    {
        try { return File.ReadAllLines(_path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return Array.Empty<string>(); }
    }

    private static (string Key, string Value) Split(string line)
    {
        int equals = line.IndexOf('=');
        return equals > 0 ? (line[..equals].Trim(), line[(equals + 1)..].Trim()) : (string.Empty, string.Empty);
    }

    private static bool? ParseFlag(string value) =>
        value.Equals("on", StringComparison.OrdinalIgnoreCase) ? true :
        value.Equals("off", StringComparison.OrdinalIgnoreCase) ? false : null;

    private static string OnOff(bool value) => value ? "on" : "off";
}
