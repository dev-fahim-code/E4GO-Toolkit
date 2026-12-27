using System.Text;
using E4GO.Core.Storage;

namespace E4GO.Core.Tests;

public sealed class SettingsStoreTests
{
    [Test]
    public void Missing_file_gives_safe_defaults_logging_on_read_only_off()
    {
        using var dir = new TempDir();
        var settings = new SettingsStore(dir.File("settings.ini")).Load();

        Assert.False(settings.ReadOnlyMode);
        Assert.True(settings.LoggingEnabled);
    }

    [Test]
    public void Reads_a_file_written_by_the_batch_toolkit_including_CRLF_lines_and_other_keys()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.File("settings.ini"), "THEME=ocean\r\nLOGGING=off\r\nREADONLY=on\r\nAUTOBACKUP=on\r\n");
        var settings = new SettingsStore(dir.File("settings.ini")).Load();

        Assert.True(settings.ReadOnlyMode);
        Assert.False(settings.LoggingEnabled);
    }

    [Test]
    public void Keys_and_values_are_case_insensitive()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.File("settings.ini"), "readonly=ON\nlogging=Off\n");
        var settings = new SettingsStore(dir.File("settings.ini")).Load();

        Assert.True(settings.ReadOnlyMode);
        Assert.False(settings.LoggingEnabled);
    }

    [Test]
    public void Unrecognised_values_keep_the_default_for_that_setting()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.File("settings.ini"), "READONLY=maybe\nLOGGING=perhaps\n");
        var settings = new SettingsStore(dir.File("settings.ini")).Load();

        Assert.False(settings.ReadOnlyMode);
        Assert.True(settings.LoggingEnabled);
    }

    [Test]
    public void A_corrupt_file_never_throws_and_falls_back_to_defaults()
    {
        using var dir = new TempDir();
        File.WriteAllBytes(dir.File("settings.ini"), new byte[] { 0, 0, 255, 254, 10, (byte)'=', (byte)'=', 10, (byte)'R', (byte)'E', 10 });
        var settings = new SettingsStore(dir.File("settings.ini")).Load();

        Assert.False(settings.ReadOnlyMode);
        Assert.True(settings.LoggingEnabled);
    }

    [Test]
    public void Save_then_Load_round_trips_and_creates_the_folder()
    {
        using var dir = new TempDir();
        string path = Path.Combine(dir.Path, "new", "folder", "settings.ini");
        var store = new SettingsStore(path);
        store.Save(new AppSettings { ReadOnlyMode = true, LoggingEnabled = false });

        var loaded = store.Load();
        Assert.True(loaded.ReadOnlyMode);
        Assert.False(loaded.LoggingEnabled);
    }

    [Test]
    public void Save_into_a_new_file_writes_the_two_batch_compatible_lines()
    {
        using var dir = new TempDir();
        new SettingsStore(dir.File("settings.ini")).Save(new AppSettings { ReadOnlyMode = false, LoggingEnabled = true });

        var lines = File.ReadAllLines(dir.File("settings.ini"));
        Assert.True(lines.Contains("READONLY=off"), "READONLY=off missing");
        Assert.True(lines.Contains("LOGGING=on"), "LOGGING=on missing");
    }

    [Test]
    public void Save_updates_only_its_own_keys_and_keeps_the_batch_keys_and_order()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.File("settings.ini"), "THEME=ocean\r\nLOGGING=on\r\nREADONLY=off\r\nAUTOBACKUP=on\r\n");
        new SettingsStore(dir.File("settings.ini")).Save(new AppSettings { ReadOnlyMode = true, LoggingEnabled = true });

        Assert.SequenceEqual(
            new[] { "THEME=ocean", "LOGGING=on", "READONLY=on", "AUTOBACKUP=on" },
            File.ReadAllLines(dir.File("settings.ini")));
    }

    [Test]
    public void Saved_file_has_no_byte_order_mark_because_the_batch_would_misread_the_first_key()
    {
        using var dir = new TempDir();
        new SettingsStore(dir.File("settings.ini")).Save(new AppSettings());

        byte[] bytes = File.ReadAllBytes(dir.File("settings.ini"));
        Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF, "UTF-8 BOM found");
    }
}

public sealed class FileActionLogTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 14, 3, 11);

    private static FileActionLog Create(string path, long maxBytes = 1_000_000) => new(path, maxBytes, () => Now);

    [Test]
    public void Write_appends_timestamped_lines_in_the_batch_log_format()
    {
        using var dir = new TempDir();
        var log = Create(dir.File("glowup.log"));
        log.Write("first");
        log.Write("second");

        Assert.SequenceEqual(
            new[] { "[2026-12-15 14:03:11] first", "[2026-12-15 14:03:11] second" },
            File.ReadAllLines(dir.File("glowup.log")));
    }

    [Test]
    public void Write_creates_missing_folders()
    {
        using var dir = new TempDir();
        var log = Create(Path.Combine(dir.Path, "a", "b", "glowup.log"));
        log.Write("hello");

        Assert.True(File.Exists(Path.Combine(dir.Path, "a", "b", "glowup.log")));
    }

    [Test]
    public void A_disabled_log_writes_nothing()
    {
        using var dir = new TempDir();
        var log = Create(dir.File("glowup.log"));
        log.Enabled = false;
        log.Write("secret");

        Assert.False(File.Exists(dir.File("glowup.log")));
    }

    [Test]
    public void Messages_containing_line_breaks_stay_on_one_log_line()
    {
        using var dir = new TempDir();
        var log = Create(dir.File("glowup.log"));
        log.Write("a\r\nb\nc");

        Assert.SequenceEqual(new[] { "[2026-12-15 14:03:11] a b c" }, File.ReadAllLines(dir.File("glowup.log")));
    }

    [Test]
    public void ReadLast_returns_the_newest_entries_in_order()
    {
        using var dir = new TempDir();
        var log = Create(dir.File("glowup.log"));
        for (int i = 1; i <= 5; i++) log.Write($"entry {i}");

        Assert.SequenceEqual(
            new[] { "[2026-12-15 14:03:11] entry 3", "[2026-12-15 14:03:11] entry 4", "[2026-12-15 14:03:11] entry 5" },
            log.ReadLast(3));
        Assert.Equal(5, log.ReadLast(100).Count, "asking for more than exist returns everything");
    }

    [Test]
    public void ReadLast_without_a_log_file_returns_nothing()
    {
        using var dir = new TempDir();
        Assert.Equal(0, Create(dir.File("glowup.log")).ReadLast(10).Count);
    }

    [Test]
    public void A_full_log_is_rotated_to_dot_1_and_a_fresh_file_is_started()
    {
        using var dir = new TempDir();
        var log = Create(dir.File("glowup.log"), maxBytes: 100);
        for (int i = 1; i <= 5; i++) log.Write($"msg-{i}");

        Assert.Equal(4, File.ReadAllLines(dir.File("glowup.log.1")).Length, "older entries move to .1");
        Assert.SequenceEqual(new[] { "[2026-12-15 14:03:11] msg-5" }, File.ReadAllLines(dir.File("glowup.log")));
    }

    [Test]
    public void Clear_removes_every_entry()
    {
        using var dir = new TempDir();
        var log = Create(dir.File("glowup.log"));
        log.Write("one");
        log.Clear();

        Assert.Equal(0, log.ReadLast(10).Count);
        log.Write("after");
        Assert.Equal(1, log.ReadLast(10).Count, "logging still works after Clear");
    }

    [Test]
    public void An_unwritable_location_never_throws_because_logging_must_not_break_actions()
    {
        using var dir = new TempDir();
        File.WriteAllText(dir.File("not-a-folder"), "x");
        var log = Create(Path.Combine(dir.File("not-a-folder"), "glowup.log"));

        log.Write("this cannot be saved");
        Assert.Equal(0, log.ReadLast(10).Count);
    }
}
