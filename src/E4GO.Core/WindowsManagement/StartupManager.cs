using E4GO.Core.Actions;

namespace E4GO.Core.WindowsManagement;

public enum StartupScope { User, Machine }

public enum StartupSource { Run, Run32, StartupFolder }

/// <summary>One program that Windows starts at sign-in: a Run registry value or a file in a Startup folder.</summary>
public sealed record StartupEntry(string Name, StartupScope Scope, StartupSource Source, string Command, bool Enabled)
{
    /// <summary>Entries for all users live under HKLM or the common Startup folder, which only an administrator can change.</summary>
    public bool NeedsAdministrator => Scope == StartupScope.Machine;

    public string Summary =>
        $"[{(Enabled ? "On " : "Off")}] {Name}  |  {(Scope == StartupScope.User ? "this user" : "all users")}  |  {Command}";
}

/// <summary>Lists startup entries (read-only) and turns the answer into <see cref="StartupEntry"/> records.</summary>
public static class StartupInventory
{
    public const string LoadTitle = "Load startup entries";

    // Windows (Task Manager and Settings > Startup apps) keeps the on/off switch of an entry in a separate StartupApproved key
    // and leaves the Run value alone: a first byte with the lowest bit set means disabled, anything else (or no value) means enabled.
    private const string Script = """
        function Test-Approved($root, $approvedPath, $name) {
            $k = $root.OpenSubKey($approvedPath)
            if ($k -eq $null) { return $true }
            $v = $k.GetValue($name)
            $k.Close()
            if ($v -is [byte[]] -and $v.Length -gt 0) { return (($v[0] -band 1) -eq 0) }
            return $true
        }
        $base = 'Software\Microsoft\Windows\CurrentVersion'
        $user = [Microsoft.Win32.Registry]::CurrentUser
        $machine = [Microsoft.Win32.Registry]::LocalMachine
        $sources = @(
            @{ Scope = 'User'; Source = 'Run'; Root = $user; Path = "$base\Run"; Approved = "$base\Explorer\StartupApproved\Run" },
            @{ Scope = 'Machine'; Source = 'Run'; Root = $machine; Path = "$base\Run"; Approved = "$base\Explorer\StartupApproved\Run" },
            @{ Scope = 'Machine'; Source = 'Run32'; Root = $machine; Path = 'Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run'; Approved = "$base\Explorer\StartupApproved\Run32" }
        )
        $rows = @()
        foreach ($s in $sources) {
            $key = $s.Root.OpenSubKey($s.Path)
            if ($key -eq $null) { continue }
            foreach ($name in $key.GetValueNames()) {
                if ($name -eq '') { continue }
                $command = [string]$key.GetValue($name, '', [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
                $rows += [pscustomobject]@{ Name = $name; Scope = $s.Scope; Source = $s.Source; Command = $command; Enabled = [bool](Test-Approved $s.Root $s.Approved $name) }
            }
            $key.Close()
        }
        $folders = @(
            @{ Scope = 'User'; Root = $user; Path = [Environment]::GetFolderPath('Startup') },
            @{ Scope = 'Machine'; Root = $machine; Path = [Environment]::GetFolderPath('CommonStartup') }
        )
        foreach ($f in $folders) {
            if (-not $f.Path -or -not (Test-Path -LiteralPath $f.Path)) { continue }
            foreach ($file in @(Get-ChildItem -LiteralPath $f.Path -File -Force -ErrorAction SilentlyContinue)) {
                if ($file.Name -ieq 'desktop.ini') { continue }
                $rows += [pscustomobject]@{ Name = $file.Name; Scope = $f.Scope; Source = 'StartupFolder'; Command = $file.FullName; Enabled = [bool](Test-Approved $f.Root "$base\Explorer\StartupApproved\StartupFolder" $file.Name) }
            }
        }
        """;

    public static ActionDefinition LoadAction() => ActionDefinition.ReadOnlyCheck(
        StartupActions.Page,
        LoadTitle,
        "Lists the programs that start with Windows and whether each one is switched on.",
        Script + "\n" + ScriptJson.EmitRows);

    public static InventoryResult<StartupEntry> Parse(IEnumerable<string> lines) =>
        ScriptJson.ParseArray(lines, "startup entry", element =>
        {
            string? name = ScriptJson.GetString(element, "Name");
            if (string.IsNullOrEmpty(name)) return null;
            if (!Enum.TryParse(ScriptJson.GetString(element, "Scope"), out StartupScope scope)) return null;
            if (!Enum.TryParse(ScriptJson.GetString(element, "Source"), out StartupSource source)) return null;

            return new StartupEntry(name, scope, source, ScriptJson.GetString(element, "Command") ?? string.Empty,
                ScriptJson.GetBool(element, "Enabled", fallback: true));
        });
}

/// <summary>
/// Switches a startup entry on or off the way Task Manager does: by writing the StartupApproved flag. The Run value or shortcut is
/// never deleted, so the change is always reversible. The entry name is quoted as a literal and the script re-checks that it exists.
/// </summary>
public static class StartupActions
{
    public const string Page = "Processes & Services";

    private const string ApprovedBase = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    public static ActionRequest SetEnabled(StartupEntry? entry, bool enable)
    {
        if (entry is null) return ActionRequest.Fail("Choose a startup entry first.");

        string? problem = ValidateName(entry);
        if (problem is not null) return ActionRequest.Fail(problem);

        if (entry.Enabled == enable)
            return ActionRequest.Fail($"\"{entry.Name}\" is already {(enable ? "on" : "off")}.");

        string who = entry.Scope == StartupScope.User ? "this user signs in" : "anyone signs in";
        string impact = enable
            ? $"Lets \"{entry.Name}\" start by itself again when {who}.\nIt takes effect at the next sign-in."
            : $"Stops \"{entry.Name}\" from starting by itself when {who}.\n" +
              "Nothing is deleted: Windows keeps the entry, and you can switch it on again here or in Task Manager > Startup apps.\n" +
              "A program that is running now is not closed. It takes effect at the next sign-in.";
        impact += $"\nStartup command: {entry.Command}" +
                  (entry.NeedsAdministrator ? "\nThis entry is shared by all users, so it needs administrator rights." : string.Empty);

        return ActionRequest.Ok(ActionDefinition.Change(
            Page,
            $"{(enable ? "Enable" : "Disable")} startup entry: {Shorten(entry.Name)}",
            "Switches one startup entry on or off.",
            impact,
            CommandSpec.PowerShell(BuildScript(entry, enable)),
            requiresAdmin: entry.NeedsAdministrator) with { ActsOnUserProfile = entry.Scope == StartupScope.User });
    }

    private static string? ValidateName(StartupEntry entry)
    {
        string name = entry.Name;
        if (string.IsNullOrWhiteSpace(name) || name.Length > 260 || name.Any(char.IsControl))
            return "That startup entry has a name that cannot be handled safely, so it was not changed.";

        // A Startup-folder entry is a file name inside one fixed folder: refuse anything that could point elsewhere.
        if (entry.Source == StartupSource.StartupFolder && name.IndexOfAny(new[] { '\\', '/', ':' }) >= 0)
            return "That startup file name contains a path, so it was not changed.";

        return null;
    }

    private static string BuildScript(StartupEntry entry, bool enable)
    {
        string root = entry.Scope == StartupScope.User ? "CurrentUser" : "LocalMachine";
        string approvedKey = ApprovedBase + entry.Source switch
        {
            StartupSource.Run => "Run",
            StartupSource.Run32 => "Run32",
            _ => "StartupFolder",
        };

        string folderKind = entry.Scope == StartupScope.User ? "Startup" : "CommonStartup";
        string runPath = entry.Source == StartupSource.Run32
            ? @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run"
            : @"Software\Microsoft\Windows\CurrentVersion\Run";
        string state = enable ? "on" : "off";

        string existsCheck = entry.Source == StartupSource.StartupFolder
            ? $$"""
              $folder = [Environment]::GetFolderPath('{{folderKind}}')
              if ([System.IO.Path]::GetFileName($name) -ne $name -or -not (Test-Path -LiteralPath (Join-Path $folder $name) -PathType Leaf)) {
                  "The startup file '$name' was not found. It may have been removed already; load the list again."
                  exit 1
              }
              """
            : $$"""
              $run = $root.OpenSubKey('{{runPath}}')
              if ($run -eq $null -or -not (@($run.GetValueNames()) -contains $name)) {
                  "The startup entry '$name' was not found. It may have been removed already; load the list again."
                  exit 1
              }
              $run.Close()
              """;

        // First byte 2 = on, 3 = off; for "off" the next 8 bytes hold the time it was switched off, as Windows itself writes it.
        string writeFlag = enable
            ? "$bytes[0] = 2"
            : "$bytes[0] = 3; [BitConverter]::GetBytes([DateTime]::UtcNow.ToFileTimeUtc()).CopyTo($bytes, 4)";

        return $$"""
            $name = {{PowerShellLiteral.Quote(entry.Name)}}
            $root = [Microsoft.Win32.Registry]::{{root}}
            {{existsCheck}}
            try {
                $key = $root.CreateSubKey('{{approvedKey}}')
                $bytes = [byte[]]::new(12)
                {{writeFlag}}
                $key.SetValue($name, $bytes, [Microsoft.Win32.RegistryValueKind]::Binary)
                $key.Close()
            } catch {
                'Could not change the startup entry: ' + $_.Exception.Message
                exit 1
            }
            "'$name' is now {{state}} for the next sign-in."
            """;
    }

    private static string Shorten(string name) => name.Length <= 50 ? name : name[..50] + "…";
}
