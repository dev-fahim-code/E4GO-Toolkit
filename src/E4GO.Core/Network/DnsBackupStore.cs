using System.Text.Json;
using E4GO.Core.Actions;

namespace E4GO.Core.Network;

/// <summary>
/// A saved copy of one adapter's IPv4 DNS setting. An empty <see cref="StaticDns"/> means the adapter was on
/// automatic (DHCP) DNS, which is how most adapters are set up.
/// </summary>
public sealed record DnsBackup(DateTime CreatedUtc, string AdapterGuid, string AdapterName, IReadOnlyList<string> StaticDns, string Source)
{
    public bool IsAutomatic => StaticDns.Count == 0;

    public string Describe() => IsAutomatic ? "Automatic (DHCP)" : string.Join(", ", StaticDns);
}

/// <summary>
/// Keeps the last few DNS settings of each adapter in one small JSON file inside the app data folder, so a change can be
/// undone later. The file is edited by hand sometimes, so every entry is checked again when it is read: an entry with a
/// bad GUID or a bad address is dropped instead of ever being used in a command.
/// </summary>
public sealed class DnsBackupStore
{
    public const int MaxPerAdapter = 10;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _path;

    public DnsBackupStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
    }

    /// <summary>All valid backups, newest first. A missing or unreadable file gives an empty list.</summary>
    public IReadOnlyList<DnsBackup> Load()
    {
        try
        {
            if (!File.Exists(_path)) return Array.Empty<DnsBackup>();

            FileDto? file = JsonSerializer.Deserialize<FileDto>(File.ReadAllText(_path), JsonOptions);
            var backups = new List<DnsBackup>();
            foreach (EntryDto entry in file?.Entries ?? new List<EntryDto>())
            {
                if (entry is null) continue; // a hand-edited "null" must not crash the app
                string? guid = NetworkAdapterInfo.NormalizeGuid(entry.AdapterGuid);
                if (guid is null || entry.CreatedUtc == default) continue;

                IReadOnlyList<string> servers = Array.Empty<string>();
                if (entry.StaticDns is { Count: > 0 } && !DnsValidation.TryNormalizeList(entry.StaticDns, out servers, out _))
                    continue;

                backups.Add(new DnsBackup(DateTime.SpecifyKind(entry.CreatedUtc, DateTimeKind.Utc), guid,
                    entry.AdapterName ?? string.Empty, servers, entry.Source ?? "unknown"));
            }

            return backups.OrderByDescending(b => b.CreatedUtc).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return Array.Empty<DnsBackup>();
        }
    }

    public IReadOnlyList<DnsBackup> ForAdapter(string adapterGuid)
    {
        string? guid = NetworkAdapterInfo.NormalizeGuid(adapterGuid);
        return guid is null
            ? Array.Empty<DnsBackup>()
            : Load().Where(b => string.Equals(b.AdapterGuid, guid, StringComparison.Ordinal)).ToList();
    }

    /// <summary>
    /// Saves a backup. Returns false (and writes nothing) when the newest backup of that adapter is identical, so pressing
    /// the button twice does not push an older, different backup out of the list. Only the newest
    /// <see cref="MaxPerAdapter"/> per adapter are kept.
    /// </summary>
    public bool Add(DnsBackup backup)
    {
        ArgumentNullException.ThrowIfNull(backup);
        string guid = NetworkAdapterInfo.NormalizeGuid(backup.AdapterGuid)
            ?? throw new ArgumentException("The adapter GUID is not valid.", nameof(backup));
        if (backup.StaticDns.Count > 0 && !DnsValidation.TryNormalizeList(backup.StaticDns, out _, out string problem))
            throw new ArgumentException(problem, nameof(backup));

        List<DnsBackup> all = Load().ToList();
        DnsBackup? newest = all.FirstOrDefault(b => b.AdapterGuid == guid);
        if (newest is not null && newest.StaticDns.SequenceEqual(backup.StaticDns, StringComparer.Ordinal))
            return false;

        all.Add(backup with { AdapterGuid = guid });
        var kept = all
            .GroupBy(b => b.AdapterGuid)
            .SelectMany(group => group.OrderByDescending(b => b.CreatedUtc).Take(MaxPerAdapter))
            .OrderByDescending(b => b.CreatedUtc)
            .ToList();

        Save(kept);
        return true;
    }

    /// <summary>
    /// Reads the "before" line that every DNS change prints (see DnsActions) and returns the DNS servers the adapter had
    /// before the change, or null when the output has no readable line.
    /// </summary>
    public static IReadOnlyList<string>? ReadBeforeState(IEnumerable<string> outputLines)
    {
        string? json = ScriptJson.Find(outputLines);
        if (json is null) return null;

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return null;

            IReadOnlyList<string> raw = ScriptJson.GetStrings(document.RootElement, "StaticDns");
            if (raw.Count == 0) return raw;

            return DnsValidation.TryNormalizeList(raw, out IReadOnlyList<string> servers, out _) ? servers : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void Save(List<DnsBackup> backups)
    {
        string? directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        var file = new FileDto
        {
            Version = 1,
            Entries = backups.Select(b => new EntryDto
            {
                CreatedUtc = b.CreatedUtc,
                AdapterGuid = b.AdapterGuid,
                AdapterName = b.AdapterName,
                StaticDns = b.StaticDns.ToList(),
                Source = b.Source,
            }).ToList(),
        };

        // Write a temporary file first so a crash cannot leave a half-written backup file.
        string temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(file, JsonOptions));
        File.Move(temp, _path, overwrite: true);
    }

    private sealed class FileDto
    {
        public int Version { get; set; }

        public List<EntryDto> Entries { get; set; } = new();
    }

    private sealed class EntryDto
    {
        public DateTime CreatedUtc { get; set; }

        public string? AdapterGuid { get; set; }

        public string? AdapterName { get; set; }

        public List<string>? StaticDns { get; set; }

        public string? Source { get; set; }
    }
}
