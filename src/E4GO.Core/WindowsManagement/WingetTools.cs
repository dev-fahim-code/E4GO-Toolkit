using System.Text.Json;
using System.Text.RegularExpressions;
using E4GO.Core.Actions;

namespace E4GO.Core.WindowsManagement;

/// <summary>One app that winget says has a newer version.</summary>
public sealed record WingetPackage(string Name, string Id, string Version, string Available, string Source)
{
    public string Summary => $"{Name}  |  {Id}  |  {Version} -> {Available}";
}

public enum WingetListStatus
{
    /// <summary>A table was read (it may be empty rows only if nothing needs updating, which is Ok with zero packages).</summary>
    Ok,

    /// <summary>winget is not installed or not on the PATH.</summary>
    WingetMissing,

    /// <summary>The output had no table, which is what winget prints when everything is up to date.</summary>
    NoTable,
}

/// <param name="SkippedRows">Rows whose package ID winget shortened (it ends with an ellipsis) or that did not look like an ID. They are listed in the output but cannot be selected.</param>
public sealed record WingetUpdateList(WingetListStatus Status, IReadOnlyList<WingetPackage> Packages, int SkippedRows);

/// <summary>Reads the table printed by <c>winget upgrade</c>. winget has no machine-readable output for this, so the table is read by column position.</summary>
public static class WingetUpdates
{
    /// <summary>The catalog check that prints the table. The app runs this existing check and parses its output, instead of keeping a second script.</summary>
    public const string CheckActionTitle = "Available app updates (winget)";

    /// <summary>Exactly what the existing winget checks print when winget is missing; the parser and the scripts share it.</summary>
    public const string MissingMessage = "winget is not installed or is not available for this account.";

    /// <summary>
    /// PowerShell that sets <c>$wingetPath</c> (or $null) and makes the word "winget" run exactly that file, so PATH is never
    /// searched. The path comes from the Microsoft-published App Installer package that Windows has registered for this account.
    /// An elevated run uses only the copy under Program Files\WindowsApps, which a normal program cannot overwrite.
    /// </summary>
    public const string ResolveScript = """
        function Get-ProgramFilesFolder { [Environment]::GetFolderPath('ProgramFiles') }
        function Get-LocalAppDataFolder { [Environment]::GetFolderPath('LocalApplicationData') }
        function Test-Elevated {
            $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
            ([Security.Principal.WindowsPrincipal]$identity).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
        }
        function Resolve-Winget {
            try {
                $package = Get-AppxPackage -Name Microsoft.DesktopAppInstaller -ErrorAction Stop |
                    Where-Object { $_.PublisherId -eq '8wekyb3d8bbwe' -and "$($_.SignatureKind)" -ne 'None' -and -not $_.IsDevelopmentMode } |
                    Sort-Object { [version]$_.Version } | Select-Object -Last 1
            } catch { return $null }
            if (-not $package -or -not $package.InstallLocation) { return $null }

            $protected = (Join-Path (Get-ProgramFilesFolder) 'WindowsApps') + [IO.Path]::DirectorySeparatorChar
            if (-not $package.InstallLocation.StartsWith($protected, [StringComparison]::OrdinalIgnoreCase)) { return $null }
            $exe = Join-Path $package.InstallLocation 'winget.exe'
            if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { return $null }

            # Without admin rights, start it through this package's own alias: the launch path Windows supports.
            if (-not (Test-Elevated)) {
                $alias = Join-Path (Get-LocalAppDataFolder) 'Microsoft/WindowsApps/Microsoft.DesktopAppInstaller_8wekyb3d8bbwe/winget.exe'
                if (Test-Path -LiteralPath $alias) { return $alias }
            }
            return $exe
        }
        $wingetPath = Resolve-Winget
        if ($wingetPath) { function winget { & $wingetPath @args } }
        """;

    // A winget package ID: letters, digits and . _ + - only, starting with a letter or digit. Anything else is never put in a command.
    private static readonly Regex ValidId = new(@"^[A-Za-z0-9][A-Za-z0-9._+-]{1,126}\z", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static bool IsValidPackageId(string? id) => id is not null && ValidId.IsMatch(id);

    public static WingetUpdateList Parse(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        List<string> all = lines.Select(line => line.TrimEnd()).ToList();

        if (all.Any(line => string.Equals(line.Trim(), MissingMessage, StringComparison.Ordinal)))
            return new WingetUpdateList(WingetListStatus.WingetMissing, Array.Empty<WingetPackage>(), 0);

        int separator = all.FindIndex(IsSeparator);
        int headerIndex = separator - 1;
        while (headerIndex >= 0 && all[headerIndex].Trim().Length == 0) headerIndex--;
        if (separator < 1 || headerIndex < 0)
            return new WingetUpdateList(WingetListStatus.NoTable, Array.Empty<WingetPackage>(), 0);

        // Columns start where a word of the header starts, so the language of the header does not matter.
        List<int> starts = ColumnStarts(all[headerIndex]);
        if (starts.Count < 2)
            return new WingetUpdateList(WingetListStatus.NoTable, Array.Empty<WingetPackage>(), 0);

        var packages = new List<WingetPackage>();
        int skipped = 0;
        for (int i = separator + 1; i < all.Count; i++)
        {
            string line = all[i];
            if (line.Trim().Length == 0) break; // a blank line ends the first table

            string id = Cell(line, starts, 1);
            // The "N upgrades available." footer has spaces (or nothing) where an ID would be: that is the end of the table.
            if (id.Length == 0 || id.Any(char.IsWhiteSpace)) break;

            if (!ValidId.IsMatch(id)) // for example an ID that winget shortened with an ellipsis
            {
                skipped++;
                continue;
            }

            packages.Add(new WingetPackage(Cell(line, starts, 0), id, Cell(line, starts, 2), Cell(line, starts, 3), Cell(line, starts, 4)));
        }

        return new WingetUpdateList(WingetListStatus.Ok, packages, skipped);
    }

    private static bool IsSeparator(string line)
    {
        string text = line.Trim();
        return text.Length >= 5 && text.All(c => c == '-');
    }

    private static List<int> ColumnStarts(string header)
    {
        var starts = new List<int>();
        for (int i = 0; i < header.Length; i++)
        {
            if (header[i] != ' ' && (i == 0 || header[i - 1] == ' ')) starts.Add(i);
        }

        return starts;
    }

    private static string Cell(string line, List<int> starts, int column)
    {
        if (column >= starts.Count) return string.Empty;
        int from = starts[column];
        if (from >= line.Length) return string.Empty;

        int to = column + 1 < starts.Count ? Math.Min(starts[column + 1], line.Length) : line.Length;
        return line[from..to].Trim();
    }
}

/// <summary>The package IDs inside a file made by <c>winget export</c>.</summary>
public sealed record WingetExportFile(IReadOnlyList<string> PackageIds);

public static class WingetExport
{
    /// <summary>An export of a normal PC is far below this. A bigger file is not a winget export.</summary>
    public const long MaxBytes = 2_000_000;

    public const int MaxPackages = 1000;

    public static bool TryLoad(string path, out WingetExportFile? file, out string error)
    {
        file = null;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) { error = "That file does not exist."; return false; }
            if (info.Length > MaxBytes) { error = "That file is too big to be a winget export."; return false; }

            return TryParse(File.ReadAllText(path), out file, out error);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            error = "That file could not be read: " + ex.Message;
            return false;
        }
    }

    public static bool TryParse(string json, out WingetExportFile? file, out string error)
    {
        file = null;
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("Sources", out JsonElement sources)
                || sources.ValueKind != JsonValueKind.Array)
            {
                error = "That file is not a winget export (it has no package sources).";
                return false;
            }

            var ids = new List<string>();
            foreach (JsonElement source in sources.EnumerateArray())
            {
                if (source.ValueKind != JsonValueKind.Object
                    || !source.TryGetProperty("Packages", out JsonElement packages)
                    || packages.ValueKind != JsonValueKind.Array)
                    continue;

                foreach (JsonElement package in packages.EnumerateArray())
                {
                    string? id = package.ValueKind == JsonValueKind.Object ? ScriptJson.GetString(package, "PackageIdentifier") : null;
                    if (!WingetUpdates.IsValidPackageId(id))
                    {
                        error = $"The file lists a package ID that is not valid ({Shorten(id)}), so it was not used.";
                        return false;
                    }

                    if (!ids.Contains(id!, StringComparer.OrdinalIgnoreCase)) ids.Add(id!);
                }
            }

            if (ids.Count == 0) { error = "That winget export lists no packages."; return false; }
            if (ids.Count > MaxPackages) { error = $"That file lists more than {MaxPackages} packages, which is not a normal export."; return false; }

            file = new WingetExportFile(ids);
            error = string.Empty;
            return true;
        }
        catch (JsonException)
        {
            error = "That file is not valid JSON, so it is not a winget export.";
            return false;
        }
    }

    private static string Shorten(string? id) => string.IsNullOrEmpty(id) ? "empty" : id.Length <= 40 ? id : id[..40] + "…";
}

/// <summary>Updating chosen apps, and exporting/importing the list of installed apps, all through winget.</summary>
public static class WingetActions
{
    public const string Page = "Updates & Packages";

    public const int MaxUpdatesAtOnce = 50;

    private const string WingetGuard = WingetUpdates.ResolveScript + "\nif (-not $wingetPath) { '" + WingetUpdates.MissingMessage + "'; exit 1 }";

    /// <summary>Updates exactly the chosen apps, one after the other. One failing app does not stop the rest.</summary>
    public static ActionRequest UpdateSelected(IReadOnlyList<WingetPackage>? selected)
    {
        if (selected is null || selected.Count == 0) return ActionRequest.Fail("Tick at least one app to update.");
        if (selected.Count > MaxUpdatesAtOnce) return ActionRequest.Fail($"Update at most {MaxUpdatesAtOnce} apps at a time.");

        foreach (WingetPackage package in selected)
        {
            if (!WingetUpdates.IsValidPackageId(package.Id))
                return ActionRequest.Fail($"\"{package.Name}\" has a package ID that winget shortened or that is not valid, so it cannot be updated from here. Update it with winget directly.");
        }

        List<string> ids = selected.Select(p => p.Id).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        string list = string.Join("\n", ids.Take(15).Select(id =>
        {
            WingetPackage p = selected.First(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
            return $"  - {p.Name} ({p.Id}): {p.Version} -> {p.Available}";
        })) + (ids.Count > 15 ? $"\n  ... and {ids.Count - 15} more" : string.Empty);

        string impact =
            $"Updates {ids.Count} app{(ids.Count == 1 ? string.Empty : "s")} with winget, one after the other:\n{list}\n" +
            "Each update downloads and installs the newer version silently over the current one. Some apps close or restart themselves, and Windows may ask for permission. " +
            "Close those apps first. If you cancel while an installer is running, that one app can be left half-updated.";

        string script = $$"""
            {{WingetGuard}}
            $ids = {{PowerShellLiteral.Array(ids)}}
            $failed = @()
            for ($i = 0; $i -lt $ids.Count; $i++) {
                $id = $ids[$i]
                "=== Updating $($i + 1) of $($ids.Count): $id ==="
                winget upgrade --id $id --exact --silent --accept-package-agreements --accept-source-agreements --disable-interactivity
                if ($LASTEXITCODE -ne 0) { $failed += $id; "winget finished $id with exit code $LASTEXITCODE." }
            }
            ''
            if ($failed.Count) { 'These updates did not finish: ' + ($failed -join ', '); exit 1 }
            'All selected updates finished.'
            """;

        return ActionRequest.Ok(ActionDefinition.Change(
            Page,
            $"Update {ids.Count} selected app{(ids.Count == 1 ? string.Empty : "s")}",
            "Updates the ticked apps with winget.",
            impact,
            CommandSpec.PowerShell(script),
            requiresAdmin: false));
    }

    /// <summary>Saves the list of installed apps that winget knows. It writes only the file the person picked and changes nothing on the PC.</summary>
    public static ActionRequest Export(string? path)
    {
        if (!TryCheckPath(path, out string error)) return ActionRequest.Fail(error);

        string script = $$"""
            {{WingetGuard}}
            $path = {{PowerShellLiteral.Quote(path!)}}
            'Exporting the list of installed apps. This can take a minute...'
            winget export -o $path --accept-source-agreements
            $code = $LASTEXITCODE
            if (-not (Test-Path -LiteralPath $path)) { "winget did not create the file (exit code $code)."; exit 1 }
            if ($code -ne 0) { "winget finished with exit code $code, which usually means some installed apps are not in its catalog. They are not in the file." }
            "Saved: $path"
            """;

        return ActionRequest.Ok(ActionDefinition.ReadOnlyCheck(
            Page,
            "Export installed apps list",
            "Saves the list of installed apps that winget knows to a file you choose.",
            script,
            TimeSpan.FromMinutes(3)));
    }

    /// <summary>Installs everything in an export file. The file is read and checked here first, and the person sees what it contains.</summary>
    public static ActionRequest Import(string? path, WingetExportFile? file)
    {
        if (!TryCheckPath(path, out string error)) return ActionRequest.Fail(error);
        if (file is null || file.PackageIds.Count == 0) return ActionRequest.Fail("Open a winget export file first.");
        foreach (string id in file.PackageIds)
        {
            if (!WingetUpdates.IsValidPackageId(id)) return ActionRequest.Fail("That file lists a package ID that is not valid, so it was not used.");
        }

        string list = string.Join(", ", file.PackageIds.Take(15)) + (file.PackageIds.Count > 15 ? $", and {file.PackageIds.Count - 15} more" : string.Empty);
        string impact =
            $"Installs the {file.PackageIds.Count} app{(file.PackageIds.Count == 1 ? string.Empty : "s")} listed in \"{Path.GetFileName(path)}\" with winget:\n{list}\n" +
            "Apps that are already installed are skipped, and apps winget cannot find are skipped. This downloads and installs software, which can take a long time and may show Windows permission prompts. " +
            "If you cancel while an installer is running, that one app can be left half-installed.";

        string script = $$"""
            {{WingetGuard}}
            $path = {{PowerShellLiteral.Quote(path!)}}
            if (-not (Test-Path -LiteralPath $path)) { 'The file was not found. Choose it again.'; exit 1 }
            'Installing the apps from the list. This can take a long time...'
            winget import -i $path --ignore-unavailable --accept-package-agreements --accept-source-agreements --disable-interactivity
            if ($LASTEXITCODE -ne 0) { "winget finished with exit code $LASTEXITCODE. Some apps may not have been installed."; exit 1 }
            'The import finished.'
            """;

        return ActionRequest.Ok(ActionDefinition.Change(
            Page,
            $"Install apps from {Path.GetFileName(path)}",
            "Installs the apps listed in a winget export file.",
            impact,
            CommandSpec.PowerShell(script),
            requiresAdmin: false));
    }

    // The path comes from a file dialog, but it is checked anyway: absolute, a .json file, and no wildcard or control characters.
    // The check is written out (not Path.IsPathFullyQualified) so it gives the same answer on every platform the tests run on.
    private static readonly Regex AbsoluteWindowsPath = new(@"^([A-Za-z]:\\|\\\\[^\\/:*?""<>|]+\\[^\\/:*?""<>|]+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static bool TryCheckPath(string? path, out string error)
    {
        if (string.IsNullOrWhiteSpace(path)) { error = "Choose a file first."; return false; }
        if (path.Length > 259 || path.Any(char.IsControl) || !AbsoluteWindowsPath.IsMatch(path)
            || path.IndexOfAny(new[] { '*', '?', '"', '<', '>', '|' }) >= 0 || path[2..].Contains(':'))
        { error = "That file path is not valid."; return false; }
        if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) { error = "The list must be a .json file."; return false; }
        if (path.Split('\\').Contains("..")) { error = "That file path is not valid."; return false; }

        error = string.Empty;
        return true;
    }
}
