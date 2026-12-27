using System.Text;
using System.Text.RegularExpressions;
using E4GO.Core.Actions;

namespace E4GO.Core.Storage;

/// <summary>
/// Append-only action log in the batch toolkit's "[timestamp] message" format. It records which actions ran and how
/// they ended, never their output. Best effort: a log that cannot be written must never stop an action.
/// </summary>
public sealed class FileActionLog : IActionLog
{
    private static readonly Regex LineBreaks = new(@"\s*[\r\n]+\s*", RegexOptions.Compiled);

    private readonly string _path;
    private readonly long _maxBytes;
    private readonly Func<DateTime> _clock;
    private readonly object _gate = new();

    public FileActionLog(string path, long maxBytes = 1_000_000, Func<DateTime>? clock = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        _maxBytes = maxBytes;
        _clock = clock ?? (() => DateTime.Now);
    }

    public bool Enabled { get; set; } = true;

    public void Write(string message)
    {
        if (!Enabled) return;

        string oneLine = LineBreaks.Replace((message ?? string.Empty).Trim(), " ");
        string line = $"[{_clock():yyyy-MM-dd HH:mm:ss}] {oneLine}{Environment.NewLine}";

        lock (_gate)
        {
            try
            {
                string? directory = Path.GetDirectoryName(Path.GetFullPath(_path));
                if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

                var info = new FileInfo(_path);
                if (info.Exists && info.Length >= _maxBytes)
                    File.Move(_path, _path + ".1", overwrite: true);

                File.AppendAllText(_path, line, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            {
                // Logging is best effort.
            }
        }
    }

    public IReadOnlyList<string> ReadLast(int count)
    {
        if (count <= 0) return Array.Empty<string>();

        lock (_gate)
        {
            try
            {
                if (!File.Exists(_path)) return Array.Empty<string>();
                string[] lines = File.ReadAllLines(_path);
                return lines.Skip(Math.Max(0, lines.Length - count)).ToList();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Array.Empty<string>();
            }
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            try
            {
                File.Delete(_path);
                File.Delete(_path + ".1");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Nothing more can be done; the next Write simply appends.
            }
        }
    }
}
