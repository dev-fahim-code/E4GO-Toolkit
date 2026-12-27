using System.IO.Compression;
using E4GO.Core.Storage;

namespace E4GO.Core.Tests;

/// <summary>Backup and restore of settings.ini. A restore file is untrusted input: it can come from anywhere.</summary>
public sealed class SettingsBackupTests
{
    private const string Good = "THEME=ocean\r\nLOGGING=off\r\nREADONLY=on\r\n";

    private static string Zip(TempDir dir, string name, params (string Entry, string Content)[] entries)
    {
        string path = dir.File(name);
        using var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create);
        foreach ((string entry, string content) in entries)
        {
            using var writer = new StreamWriter(zip.CreateEntry(entry).Open());
            writer.Write(content);
        }

        return path;
    }

    [Test]
    public void Create_then_restore_brings_the_settings_back_and_keeps_a_copy_of_the_replaced_file()
    {
        using var dir = new TempDir();
        string settings = dir.File("settings.ini");
        File.WriteAllText(settings, Good);
        string backup = dir.File("backup.zip");

        SettingsBackup.Create(settings, backup);
        File.WriteAllText(settings, "READONLY=off\r\n");
        SettingsBackup.Restore(backup, settings);

        Assert.Equal(Good, File.ReadAllText(settings));
        Assert.Equal("READONLY=off\r\n", File.ReadAllText(settings + ".before-restore"));
        Assert.False(File.Exists(settings + ".tmp"), "no half-written file may stay behind");
    }

    [Test]
    public void The_backup_contains_only_the_settings_file()
    {
        using var dir = new TempDir();
        string settings = dir.File("settings.ini");
        File.WriteAllText(settings, Good);
        File.WriteAllText(dir.File("glowup.log"), "log");
        string backup = dir.File("backup.zip");

        SettingsBackup.Create(settings, backup);

        using var zip = ZipFile.OpenRead(backup);
        Assert.SequenceEqual(new[] { "settings.ini" }, zip.Entries.Select(e => e.FullName));
    }

    [Test]
    public void Restore_accepts_the_backup_made_by_clean_uninstall()
    {
        using var dir = new TempDir();
        string data = dir.File("data");
        Directory.CreateDirectory(data);
        File.WriteAllText(Path.Combine(data, "settings.ini"), Good);
        File.WriteAllText(Path.Combine(data, "glowup.log"), "[x] y\r\n");
        string backup = dir.File("uninstall.zip");
        CleanUninstall.CreateBackup(data, backup);

        string restored = dir.File("restored/settings.ini");
        SettingsBackup.Restore(backup, restored);

        Assert.Equal(Good, File.ReadAllText(restored));
    }

    [Test]
    public void Restore_rejects_hostile_or_broken_files_and_leaves_the_current_settings_alone()
    {
        using var dir = new TempDir();
        string settings = dir.File("settings.ini");
        File.WriteAllText(settings, "READONLY=on\r\n");
        File.WriteAllText(dir.File("not-a-zip.zip"), "hello");

        string[] bad =
        {
            dir.File("not-a-zip.zip"),
            Zip(dir, "empty.zip"),
            Zip(dir, "other.zip", ("glowup.log", "x")),
            Zip(dir, "traversal.zip", ("../settings.ini", Good)),
            Zip(dir, "nested.zip", ("sub/settings.ini", Good)),
            Zip(dir, "blank.zip", ("settings.ini", "\r\n\r\n")),
            Zip(dir, "garbage.zip", ("settings.ini", "this is not a setting\r\n")),
            // The batch toolkit expands these values on a command line, so shell characters would execute there.
            Zip(dir, "inject.zip", ("settings.ini", "THEME=x&calc.exe\r\n")),
            Zip(dir, "percent.zip", ("settings.ini", "THEME=%COMSPEC%\r\n")),
            Zip(dir, "quote.zip", ("settings.ini", "THEME=a\"b\r\n")),
            Zip(dir, "flag.zip", ("settings.ini", "READONLY=maybe\r\n")),
            Zip(dir, "big.zip", ("settings.ini", new string('A', 70_000) + "=1\r\n"))
        };

        foreach (string zip in bad)
        {
            Assert.Throws<InvalidDataException>(() => SettingsBackup.Restore(zip, settings));
            Assert.Equal("READONLY=on\r\n", File.ReadAllText(settings), "settings changed by " + Path.GetFileName(zip));
        }

        Assert.False(File.Exists(settings + ".before-restore"), "a rejected file must not even create a safety copy");
    }

    [Test]
    public void Create_reports_a_missing_settings_file_instead_of_writing_an_empty_zip()
    {
        using var dir = new TempDir();
        Assert.Throws<FileNotFoundException>(() => SettingsBackup.Create(dir.File("settings.ini"), dir.File("b.zip")));
        Assert.False(File.Exists(dir.File("b.zip")));
    }

    [Test]
    public void Create_refuses_to_write_the_backup_over_the_settings_file()
    {
        using var dir = new TempDir();
        string settings = dir.File("settings.ini");
        File.WriteAllText(settings, Good);
        Assert.Throws<ArgumentException>(() => SettingsBackup.Create(settings, settings));
        Assert.Equal(Good, File.ReadAllText(settings));
    }
}
