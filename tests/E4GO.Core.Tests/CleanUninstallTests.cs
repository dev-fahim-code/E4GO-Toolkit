using System.IO.Compression;
using E4GO.Core.Storage;

namespace E4GO.Core.Tests;

public sealed class CleanUninstallTests
{
    private static string MakeDataFolder(TempDir dir)
    {
        string data = dir.File("E4GO");
        Directory.CreateDirectory(data);
        File.WriteAllText(Path.Combine(data, "settings.ini"), "READONLY=off\r\nLOGGING=on\r\n");
        File.WriteAllText(Path.Combine(data, "glowup.log"), "[2026-12-17 10:00:00] Session started\r\n");
        File.WriteAllText(Path.Combine(data, "glowup.log.1"), "[2026-12-01 09:00:00] older entry\r\n");
        return data;
    }

    [Test]
    public void Backup_holds_every_data_file_with_its_content()
    {
        using var dir = new TempDir();
        string data = MakeDataFolder(dir);
        string zipPath = dir.File("backup.zip");

        int saved = CleanUninstall.CreateBackup(data, zipPath);

        Assert.Equal(3, saved);
        using ZipArchive zip = ZipFile.OpenRead(zipPath);
        Assert.SequenceEqual(new[] { "glowup.log", "glowup.log.1", "settings.ini" },
            zip.Entries.Select(e => e.FullName).OrderBy(n => n, StringComparer.Ordinal));

        using var reader = new StreamReader(zip.GetEntry("settings.ini")!.Open());
        Assert.Equal("READONLY=off\r\nLOGGING=on\r\n", reader.ReadToEnd());
    }

    [Test]
    public void Backup_leaves_no_temporary_file_next_to_it()
    {
        using var dir = new TempDir();
        string data = MakeDataFolder(dir);
        string target = Path.Combine(dir.File("out"));
        Directory.CreateDirectory(target);

        CleanUninstall.CreateBackup(data, Path.Combine(target, "backup.zip"));

        Assert.SequenceEqual(new[] { "backup.zip" }, Directory.GetFiles(target).Select(Path.GetFileName)!);
    }

    [Test]
    public void Backup_replaces_an_existing_file_at_the_chosen_path()
    {
        using var dir = new TempDir();
        string data = MakeDataFolder(dir);
        string zipPath = dir.File("backup.zip");
        File.WriteAllText(zipPath, "old, not a zip");

        CleanUninstall.CreateBackup(data, zipPath);

        using ZipArchive zip = ZipFile.OpenRead(zipPath);
        Assert.Equal(3, zip.Entries.Count);
    }

    [Test]
    public void Backup_is_refused_inside_the_data_folder_because_it_would_be_deleted()
    {
        using var dir = new TempDir();
        string data = MakeDataFolder(dir);
        string inside = Path.Combine(data, "backup.zip");

        Assert.Throws<ArgumentException>(() => CleanUninstall.CreateBackup(data, inside));
        Assert.False(File.Exists(inside));
    }

    [Test]
    public void Backup_of_a_missing_folder_writes_nothing_and_returns_zero()
    {
        using var dir = new TempDir();
        string zipPath = dir.File("backup.zip");

        Assert.Equal(0, CleanUninstall.CreateBackup(dir.File("never-created"), zipPath));
        Assert.False(File.Exists(zipPath));
    }

    [Test]
    public void Backup_reads_a_log_that_another_program_has_open()
    {
        using var dir = new TempDir();
        string data = MakeDataFolder(dir);
        using var holder = new FileStream(Path.Combine(data, "glowup.log"), FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        Assert.Equal(3, CleanUninstall.CreateBackup(data, dir.File("backup.zip")));
    }

    [Test]
    public void DataFiles_is_empty_for_a_missing_folder()
    {
        using var dir = new TempDir();
        Assert.Equal(0, CleanUninstall.DataFiles(dir.File("never-created")).Count);
    }

    [Test]
    public void Delete_removes_the_folder_with_everything_in_it()
    {
        using var dir = new TempDir();
        string data = MakeDataFolder(dir);
        Directory.CreateDirectory(Path.Combine(data, "sub"));
        File.WriteAllText(Path.Combine(data, "sub", "x.txt"), "x");

        Assert.True(CleanUninstall.DeleteDataDirectory(data));
        Assert.False(Directory.Exists(data));
    }

    [Test]
    public void Delete_of_a_folder_that_is_already_gone_counts_as_done()
    {
        using var dir = new TempDir();
        Assert.True(CleanUninstall.DeleteDataDirectory(dir.File("never-created")));
    }

    [Test]
    public void Leftovers_are_the_exe_and_its_unpack_folder()
    {
        string unpack = Path.Combine("/temp", ".net");
        var leftovers = CleanUninstall.ProgramLeftovers("/apps/E4GO.exe", unpack);

        Assert.SequenceEqual(new[] { "/apps/E4GO.exe", Path.Combine(unpack, "E4GO") }, leftovers);
    }

    [Test]
    public void Leftovers_follow_a_renamed_exe_and_windows_style_paths()
    {
        string unpack = Path.Combine("/temp", ".net");
        var leftovers = CleanUninstall.ProgramLeftovers(@"C:\Tools\My Toolkit.exe", unpack);

        Assert.SequenceEqual(new[] { @"C:\Tools\My Toolkit.exe", Path.Combine(unpack, "My Toolkit") }, leftovers);
    }

    [Test]
    public void Leftovers_never_include_the_dotnet_host_when_started_from_source()
    {
        Assert.Equal(0, CleanUninstall.ProgramLeftovers(@"C:\Program Files\dotnet\dotnet.exe", "/temp/.net").Count);
        Assert.Equal(0, CleanUninstall.ProgramLeftovers("/usr/bin/dotnet", "/temp/.net").Count);
        Assert.Equal(0, CleanUninstall.ProgramLeftovers(null, "/temp/.net").Count);
    }

    [Test]
    public void Cleanup_script_waits_for_the_process_then_deletes_each_path_literally()
    {
        string script = CleanUninstall.BuildCleanupScript(4242, new[] { @"C:\Users\me\AppData\Roaming\E4GO", @"C:\Apps\E4GO.exe" });

        Assert.Contains("Wait-Process -Id 4242", script);
        Assert.Contains(@"'C:\Users\me\AppData\Roaming\E4GO','C:\Apps\E4GO.exe'", script);
        Assert.Contains("Remove-Item -LiteralPath $p -Recurse -Force", script);
    }

    [Test]
    public void Cleanup_script_loads_modules_only_from_the_Windows_folder()
    {
        string script = CleanUninstall.BuildCleanupScript(1, new[] { @"C:\Apps\E4GO.exe" });

        // It may run elevated, so a module planted in the user's Documents must not be able to replace Remove-Item.
        int pinned = script.IndexOf("$env:PSModulePath = $PSHOME", StringComparison.Ordinal);
        Assert.True(pinned >= 0 && pinned < script.IndexOf("Wait-Process", StringComparison.Ordinal), script);
    }

    [Test]
    public void Cleanup_script_doubles_straight_and_curly_apostrophes_so_a_name_cannot_end_the_string()
    {
        string script = CleanUninstall.BuildCleanupScript(1, new[] { @"C:\Users\O'Brien\x", "C:\\Users\\O\u2019Neil\\x" });

        Assert.Contains(@"'C:\Users\O''Brien\x'", script);
        Assert.Contains("'C:\\Users\\O\u2019\u2019Neil\\x'", script);
    }
}
