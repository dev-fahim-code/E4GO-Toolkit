using E4GO.Core.Maintenance;
using E4GO.Core.WindowsManagement;

namespace E4GO.Core.Actions;

/// <summary>
/// Every action the app can run. The read-only diagnostics contain no user-supplied PowerShell fragments.
/// Anything that changes the PC is declared with <see cref="ActionDefinition.Change"/>, so it is gated,
/// confirmed and logged by <see cref="ActionExecutor"/>.
/// </summary>
public static class ActionCatalog
{
    // winget refreshes its package sources before it lists upgrades or installed apps, which can take well over a
    // minute on a slow connection, so those two checks get a longer limit than the 60-second default.
    private static readonly TimeSpan WingetCheckTimeout = TimeSpan.FromMinutes(3);

    private sealed record Check(string Title, string Description, string Script, TimeSpan? Timeout = null);

    /// <summary>Creates a restore point. Shown on System Repair, and offered before the repairs that change Windows.</summary>
    public static ActionDefinition RestorePointAction { get; } = ActionDefinition.Change(
        "System Repair", "Create a restore point",
        "Saves a Windows restore point so you can roll system files and settings back if a repair or cleanup goes wrong.",
        "Creates one restore point named \"E4GO Toolkit restore point\". Nothing else changes. It does not turn System Protection on: if it is off for the Windows drive, or Windows already made a restore point in the last 24 hours, no restore point is created and the reason is shown.",
        CommandSpec.PowerShell("""
            try {
                Checkpoint-Computer -Description 'E4GO Toolkit restore point' -RestorePointType MODIFY_SETTINGS -ErrorAction Stop -WarningAction Stop
                'Restore point created.'
            } catch {
                'No restore point was created: ' + $_.Exception.Message
                'System Protection may be turned off for the Windows drive, or Windows already created a restore point in the last 24 hours.'
                exit 1
            }
            """),
        requiresAdmin: true);

    /// <param name="environment">Where the cache cleaners look; null means this PC. Tests pass a temporary folder.</param>
    public static IReadOnlyDictionary<string, IReadOnlyList<ActionDefinition>> Create(MaintenanceEnvironment? environment = null)
    {
        var pages = new Dictionary<string, IReadOnlyList<ActionDefinition>>(StringComparer.Ordinal);

        foreach (var (page, checks) in ReadOnlyChecks())
            pages[page] = checks.Select(c => ActionDefinition.ReadOnlyCheck(page, c.Title, c.Description, c.Script, c.Timeout)).ToList();

        // Each factory owns its own entries; this is the only place they are added to the pages.
        foreach (ActionDefinition action in ChangingActions()
                     .Concat(MaintenanceActions.All(environment ?? MaintenanceEnvironment.Current()))
                     .Concat(ManagementCatalog.Actions())
                     .Concat(GamingActions.Create())
                     .Concat(SecurityActions.Create())
                     .Concat(HardwareActions.Create()))
        {
            var list = pages.TryGetValue(action.Page, out var existing) ? existing.ToList() : new List<ActionDefinition>();
            list.Add(action);
            pages[action.Page] = list;
        }

        return pages;
    }

    private static IEnumerable<ActionDefinition> ChangingActions()
    {
        yield return ActionDefinition.Change(
            "Network Tools", "Flush DNS cache",
            "Clears Windows' saved DNS lookups. Useful when a site will not load after a network change.",
            "Clears the DNS resolver cache. Windows rebuilds it automatically as you browse, so nothing is lost and no settings change.",
            new CommandSpec("ipconfig.exe", new[] { "/flushdns" }),
            requiresAdmin: true);

        yield return ActionDefinition.Change(
            "Network Tools", "Release and renew IP address",
            "Gives up the address your router assigned and asks for a new one. Fixes \"limited connectivity\" and address conflicts without a restart.",
            "Your network connection drops for a few seconds while the PC releases its current IP address (on adapters that get their address automatically) and asks your router for a new one. " +
            "Adapters with a fixed IP address are not changed. If the router does not answer, the connection stays down until you reconnect the network or restart the PC. Nothing is deleted.",
            CommandSpec.PowerShell(RenewIpScript),
            requiresAdmin: true);

        // Same two commands as the batch toolkit's network reset. Destructive because it cannot be undone and
        // can remove network layers added by VPN or security software; a restart is needed to finish.
        yield return ActionDefinition.Sequence(
            "Network Tools", "Reset Winsock and TCP/IP (restart required)",
            "Resets Windows' network stack to its defaults. Use it when connections keep failing and the simpler fixes did not help. You must restart the PC afterwards.",
            "Runs two resets, one after the other, after this single confirmation:\n" +
            "1. Reset Winsock. Returns the Windows network socket catalog to its defaults. VPN, antivirus or firewall software that added its own network layer loses it and may need to be repaired or reinstalled.\n" +
            "2. Reset TCP/IP. Rewrites the TCP/IP settings to their defaults. Custom network settings such as a fixed IP address or custom DNS servers may be removed, so note them down first.\n" +
            "If step 1 fails, step 2 is not run. This cannot be undone, and the network may behave oddly until you restart the PC.",
            new[]
            {
                new ActionStep("Reset Winsock", new CommandSpec("netsh.exe", new[] { "winsock", "reset" })),
                new ActionStep("Reset TCP/IP", new CommandSpec("netsh.exe", new[] { "int", "ip", "reset" }))
            },
            requiresAdmin: true,
            destructive: true) with { SuggestsRestorePoint = true };

        // System Repair. No time limit: these run for many minutes and the user stops them with Cancel.
        // Titles match the batch toolkit's log wording. sfc.exe writes UTF-16 even when redirected.
        yield return ActionDefinition.Change(
            "System Repair", "SFC: scan and repair system files",
            "Checks protected Windows files and replaces damaged ones. Takes 10 minutes or more. If it reports files it could not repair, run \"DISM: restore image health\" first, then run this again.",
            "Scans every protected system file and replaces any damaged file with the copy Windows keeps in its component store. Nothing is changed if no problems are found. Details go to Windows' CBS.log. Cancel stops the scan; run it again later to finish.",
            new CommandSpec("sfc.exe", new[] { "/scannow" }, System.Text.Encoding.Unicode),
            requiresAdmin: true) with { SuggestsRestorePoint = true };

        yield return ActionDefinition.Change(
            "System Repair", "DISM: check image health",
            "Quickly checks whether Windows has already flagged its component store as damaged.",
            "Only checks; it does not repair anything. It writes details to the DISM and CBS logs.",
            new CommandSpec("dism.exe", new[] { "/Online", "/Cleanup-Image", "/CheckHealth" }),
            requiresAdmin: true);

        yield return ActionDefinition.Change(
            "System Repair", "DISM: scan image health",
            "Scans the Windows component store for damage. Takes several minutes.",
            "Only scans; it does not repair anything. It writes details to the DISM and CBS logs. Cancel stops the scan.",
            new CommandSpec("dism.exe", new[] { "/Online", "/Cleanup-Image", "/ScanHealth" }),
            requiresAdmin: true);

        yield return ActionDefinition.Change(
            "System Repair", "DISM: restore image health",
            "Repairs the Windows component store. Can take 10 to 30 minutes or more and may need an internet connection.",
            "Repairs damaged parts of the Windows component store. If Windows cannot repair them from local files, it may download replacements from Windows Update. Cancel stops it; run it again to finish.",
            new CommandSpec("dism.exe", new[] { "/Online", "/Cleanup-Image", "/RestoreHealth" }),
            requiresAdmin: true) with { SuggestsRestorePoint = true };

        // The recommended order when Windows files are damaged: repair the component store first, then the files.
        yield return ActionDefinition.Sequence(
            "System Repair", "Guided repair: DISM restore, then SFC",
            "Runs the two repairs in the recommended order: first the Windows component store, then the system files. Stops if the first one fails. Can take 30 to 60 minutes or more.",
            "Runs two repairs, one after the other, after this single confirmation:\n" +
            "1. DISM: restore image health. Repairs the Windows component store; if Windows cannot repair it from local files it may download replacements from Windows Update.\n" +
            "2. SFC: scan and repair system files. Replaces any damaged protected file with the copy from the (now repaired) component store.\n" +
            "If step 1 fails, step 2 is not run. Cancel stops the step that is running and skips the rest; run it again later to finish.",
            new[]
            {
                new ActionStep("DISM: restore image health",
                    new CommandSpec("dism.exe", new[] { "/Online", "/Cleanup-Image", "/RestoreHealth" })),
                new ActionStep("SFC: scan and repair system files",
                    new CommandSpec("sfc.exe", new[] { "/scannow" }, System.Text.Encoding.Unicode))
            },
            requiresAdmin: true) with { SuggestsRestorePoint = true };

        // Repair-Volume -Scan is Microsoft's equivalent of "chkdsk /scan": online, reports only. It is used because some PCs
        // refuse to let the app start chkdsk.exe ("Access is denied").
        yield return ActionDefinition.Change(
            "System Repair", "CHKDSK: scan the system drive (no repairs)",
            "Scans the file system of the Windows drive for errors while Windows keeps running. It only reports problems. An exit code of 0 means none were found; 3 means the result needs attention; 1 means the scan could not run.",
            "Runs an online scan of the system drive's file system. It does not repair anything and does not schedule a repair at the next restart. It can slow the PC down while it runs. Cancel stops waiting for the result; Windows may finish the scan in the background.",
            CommandSpec.PowerShell($$"""
                try {
                    'Scanning {{SystemDrive()}} (report only). This can take several minutes...'
                    $result = Repair-Volume -DriveLetter {{SystemDrive()[0]}} -Scan -ErrorAction Stop
                    "Scan result: $result"
                    if ("$result" -ne 'NoErrorsFound') { exit 3 }
                } catch {
                    'The scan could not run: ' + $_.Exception.Message
                    exit 1
                }
                """),
            requiresAdmin: true);

        yield return RestorePointAction;

        // Windows Update reset. Destructive because it resets a Windows component; the old folders are renamed, not deleted.
        yield return ActionDefinition.Change(
            "Updates & Packages", "Reset Windows Update components",
            "Fixes Windows Update that is stuck or keeps failing. The update cache folders are renamed (kept as backups), and Windows rebuilds them.",
            "Stops the Windows Update, Background Intelligent Transfer, Cryptographic and Windows Installer services, renames the folders C:\\Windows\\SoftwareDistribution and C:\\Windows\\System32\\catroot2 by adding .bak and the date and time, then starts the services again. " +
            "Your installed updates are not removed, but Windows Update history and any downloaded, not yet installed updates are re-created. The .bak folders can be large; you can delete them later.",
            CommandSpec.PowerShell(WindowsUpdateResetScript),
            requiresAdmin: true,
            destructive: true) with { SuggestsRestorePoint = true };

        // Cleanup. Both only touch files not modified for two days, in a fixed folder, and skip junctions and links.
        yield return ActionDefinition.Change(
            "Cleanup & Optimization", "Delete old files from your temp folder",
            "Deletes files that have not been modified for 2 days from your own temp folder (AppData\\Local\\Temp). Run \"Preview old temp files\" first to see how much that is.",
            "Permanently deletes files in your temp folder that have not been modified for at least 2 days. Newer files, files in use and folders that are links are left alone. Deleted files do not go to the Recycle Bin.",
            CommandSpec.PowerShell(DeleteOldFilesScript("Join-Path $env:LOCALAPPDATA 'Temp'")),
            requiresAdmin: false,
            destructive: true) with { ActsOnUserProfile = true };

        yield return ActionDefinition.Change(
            "Cleanup & Optimization", "Delete old files from the Windows temp folder",
            "Deletes files that have not been modified for 2 days from the Windows temp folder (C:\\Windows\\Temp). Needs administrator rights.",
            "Permanently deletes files in the Windows temp folder that have not been modified for at least 2 days. Newer files, files in use and folders that are links are left alone. Deleted files do not go to the Recycle Bin.",
            CommandSpec.PowerShell(DeleteOldFilesScript("Join-Path $env:SystemRoot 'Temp'")),
            requiresAdmin: true,
            destructive: true);
    }

    /// <summary>The drive Windows is installed on, for tools that need a drive letter. Anything unexpected falls back to C:.</summary>
    private static string SystemDrive()
    {
        string? drive = Environment.GetEnvironmentVariable("SystemDrive")?.Trim();
        return drive is { Length: 2 } && char.IsAsciiLetter(drive[0]) && drive[1] == ':' ? drive.ToUpperInvariant() : "C:";
    }

    // Shared by the temp-file preview and the two delete actions, so the preview counts exactly what the delete removes.
    // Walks the folder by hand and never enters a junction or symbolic link, so it cannot leave the temp folder.
    private const string OldFilesHelper = """
        $cutoff = (Get-Date).AddDays(-2)
        function Get-OldFiles([string]$dir) {
            foreach ($item in Get-ChildItem -LiteralPath $dir -Force -ErrorAction SilentlyContinue) {
                if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
                # .net is where running single-file apps (E4GO included) keep the libraries they unpacked.
                if ($item.PSIsContainer) { if ($item.Name -ne '.net') { Get-OldFiles $item.FullName } }
                elseif ($item.LastWriteTime -lt $cutoff) { $item }
            }
        }
        """;

    // rootExpression is one of two fixed expressions written in this file, never user input. The folder must be
    // called "Temp" and exist, so an odd environment can never point the delete at anything else.
    private static string DeleteOldFilesScript(string rootExpression) => OldFilesHelper + "\n" + $$"""
        try { $root = [IO.Path]::GetFullPath(({{rootExpression}})) } catch { $root = '' }
        if (-not $root -or (Split-Path -Leaf $root) -ne 'Temp' -or -not (Test-Path -LiteralPath $root -PathType Container)) {
            'The temp folder could not be located, so nothing was deleted.'
            exit 1
        }
        # With admin rights, a Temp folder swapped for a link could point the delete anywhere on the PC.
        $elevated = $false
        try { $elevated = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) } catch { }
        if ($elevated -and ((Get-Item -LiteralPath $root -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            'The temp folder is a link, so it is not cleaned with administrator rights. Nothing was deleted. Run this without "Restart as administrator".'
            exit 1
        }
        # The file list can be old by the time a file's turn comes, and any user can create folders in Windows\Temp. So check
        # again, right before each delete, that no folder between the file and $root has since become a link.
        function Test-NoLinkAbove([IO.DirectoryInfo]$folder) {
            while ($folder -and $folder.FullName.Length -gt $root.Length) {
                $folder.Refresh()
                if ($folder.Attributes -band [IO.FileAttributes]::ReparsePoint) { return $false }
                $folder = $folder.Parent
            }
            $true
        }
        "Cleaning $root (files not modified since $($cutoff.ToString('yyyy-MM-dd HH:mm')))"
        $removed = 0; $skipped = 0; $bytes = [int64]0
        foreach ($file in @(Get-OldFiles $root)) {
            if (-not (Test-NoLinkAbove $file.Directory)) { $skipped++; continue }
            try {
                $size = $file.Length
                Remove-Item -LiteralPath $file.FullName -Force -ErrorAction Stop
                $removed++; $bytes += $size
            } catch { $skipped++ }
        }
        '{0} files deleted, {1} MB freed. {2} files were skipped because they are in use or protected.' -f $removed, [math]::Round($bytes / 1MB, 1), $skipped
        """;

    // One script instead of two steps on purpose: a two-step sequence stops at the first non-zero exit code, and
    // /release can exit non-zero (for example when one adapter has a fixed IP) after it already dropped another
    // adapter's address. Renew must therefore always run, or the user could be left offline.
    // The full System32 path is used because a bare name inside a script is not pinned by ExecutableResolver.
    private const string RenewIpScript = """
        $ipconfig = Join-Path $env:SystemRoot 'System32\ipconfig.exe'
        'Releasing the current IP address...'
        & $ipconfig /release
        $releaseExit = $LASTEXITCODE
        'Asking the router for a new IP address...'
        & $ipconfig /renew
        $renewExit = $LASTEXITCODE
        if ($renewExit -ne 0) {
            "No new IP address was obtained (exit code $renewExit). If the connection does not come back, disconnect and reconnect the network, or restart the PC."
            exit 1
        }
        if ($releaseExit -ne 0) { "ipconfig /release reported exit code $releaseExit for at least one adapter; the renew itself succeeded." }
        'A new IP address was requested. Run "IP configuration" to see it.'
        """;

    private const string WindowsUpdateResetScript = """
        $names = 'wuauserv', 'bits', 'cryptsvc', 'msiserver'
        # Only services that are running now are stopped, and only those are started again afterwards.
        $running = @(Get-Service -Name $names -ErrorAction SilentlyContinue | Where-Object Status -eq 'Running' | ForEach-Object Name)
        # Stop-Service -Force also stops whatever depends on these, so those are noted and started again too.
        $dependents = @(foreach ($n in $running) { @((Get-Service -Name $n -ErrorAction SilentlyContinue).DependentServices) | Where-Object Status -eq 'Running' | ForEach-Object Name })
        $dependents = @($dependents | Where-Object { $running -notcontains $_ } | Select-Object -Unique)
        $stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
        $failed = $false
        $renamed = 0
        try {
            foreach ($name in $running) {
                "Stopping $name..."
                Stop-Service -Name $name -Force -ErrorAction Stop
            }
            $folders = @(
                @{ Name = 'SoftwareDistribution'; Path = (Join-Path $env:SystemRoot 'SoftwareDistribution') },
                @{ Name = 'catroot2'; Path = (Join-Path $env:SystemRoot 'System32\catroot2') }
            )
            foreach ($folder in $folders) {
                if (Test-Path -LiteralPath $folder.Path) {
                    $backup = $folder.Name + '.bak-' + $stamp
                    "Renaming $($folder.Path) to $backup"
                    Rename-Item -LiteralPath $folder.Path -NewName $backup -ErrorAction Stop
                    $renamed++
                } else {
                    "$($folder.Name) was not found; skipped."
                }
            }
            'Windows Update components were reset. Windows re-creates both folders the next time it checks for updates.'
        } catch {
            $failed = $true
            'Reset failed: ' + $_.Exception.Message
        } finally {
            foreach ($name in $running) {
                try { Start-Service -Name $name -ErrorAction Stop; "Started $name." }
                catch { $failed = $true; "Could not start $name again: " + $_.Exception.Message }
            }
            foreach ($name in $dependents) {
                try { Start-Service -Name $name -ErrorAction Stop; "Started $name." }
                catch { "$name did not start again. Windows starts it when it is needed, or after a restart." }
            }
        }
        if ($failed) { exit 1 }
        if ($renamed) { 'The old folders were kept with a .bak suffix. You can delete them later to free disk space.' }
        """;

    private static IReadOnlyDictionary<string, IReadOnlyList<Check>> ReadOnlyChecks() =>
        new Dictionary<string, IReadOnlyList<Check>>(StringComparer.Ordinal)
        {
            ["System Information"] =
            [
                new("Windows and hardware summary", "Windows edition, CPU, RAM, motherboard and BIOS.", """
                    $os = Get-CimInstance Win32_OperatingSystem
                    $cs = Get-CimInstance Win32_ComputerSystem
                    $cpu = Get-CimInstance Win32_Processor | Select-Object -First 1
                    $bios = Get-CimInstance Win32_BIOS
                    [pscustomobject]@{
                        Computer = $env:COMPUTERNAME
                        Windows = $os.Caption
                        Version = $os.Version
                        Build = $os.BuildNumber
                        Architecture = $os.OSArchitecture
                        Manufacturer = $cs.Manufacturer
                        Model = $cs.Model
                        Processor = $cpu.Name
                        Cores = $cpu.NumberOfCores
                        LogicalProcessors = $cpu.NumberOfLogicalProcessors
                        InstalledMemoryGB = [math]::Round($cs.TotalPhysicalMemory / 1GB, 1)
                        BIOS = $bios.SMBIOSBIOSVersion
                    } | Format-List
                    """),
                new("Graphics adapters", "Detected GPU names and driver versions.", """
                    Get-CimInstance Win32_VideoController |
                        Select-Object Name, DriverVersion, DriverDate, AdapterRAM, VideoModeDescription |
                        Format-List
                    """),
                new("Recent Windows updates", "The 25 most recently installed hotfixes reported by Windows.", """
                    Get-HotFix -ErrorAction SilentlyContinue |
                        Sort-Object InstalledOn -Descending |
                        Select-Object -First 25 HotFixID, Description, InstalledOn |
                        Format-Table -AutoSize
                    """),
                new("Installed drivers", "A read-only list of signed Plug and Play drivers.", """
                    Get-CimInstance Win32_PnPSignedDriver -ErrorAction SilentlyContinue |
                        Sort-Object DeviceName |
                        Select-Object -First 60 DeviceName, DriverVersion, DriverDate, Manufacturer |
                        Format-Table -Wrap -AutoSize
                    """),
                new("Installed applications", "Uses winget list when winget is available; does not install or update anything.", WingetUpdates.ResolveScript + "\n" + """
                    if ($wingetPath) {
                        # Same flag as the update check: the app closes stdin, so winget's first-use terms prompt can never be answered.
                        winget list --accept-source-agreements
                    } else {
                        'winget is not installed or is not available for this account.'
                        Get-ItemProperty HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*, HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\* -ErrorAction SilentlyContinue |
                            Where-Object DisplayName |
                            Select-Object DisplayName, DisplayVersion, Publisher |
                            Sort-Object DisplayName |
                            Format-Table -AutoSize
                    }
                    """, WingetCheckTimeout),
            ],

            ["Network Tools"] =
            [
                new("IP configuration", "Addresses, gateways and DNS settings for network adapters.", """
                    Get-NetIPConfiguration -ErrorAction SilentlyContinue |
                        Format-List InterfaceAlias, InterfaceDescription, NetProfile, IPv4Address, IPv4DefaultGateway, DNSServer
                    """),
                new("Network adapters", "Adapter status, link speed and MAC addresses.", """
                    Get-NetAdapter -ErrorAction SilentlyContinue |
                        Sort-Object Name |
                        Format-Table Name, InterfaceDescription, Status, LinkSpeed, MacAddress -AutoSize -Wrap
                    """),
                new("Active TCP connections", "Shows current established TCP connections and owning process names.", """
                    Get-NetTCPConnection -State Established -ErrorAction SilentlyContinue |
                        Select-Object -First 60 LocalAddress, LocalPort, RemoteAddress, RemotePort,
                            @{Name='Process';Expression={(Get-Process -Id $_.OwningProcess -ErrorAction SilentlyContinue).ProcessName}} |
                        Format-Table -AutoSize
                    """),
                new("Saved Wi-Fi profile names", "Lists saved Wi-Fi profile names only. It does not reveal stored passwords.", """
                    # Full path: a bare name inside a script would be looked up on PATH.
                    & (Join-Path $env:SystemRoot 'System32\netsh.exe') wlan show profiles
                    """),
                new("Connectivity check", "Sends four ICMP echo requests to Cloudflare DNS. Firewalls may block ping.", """
                    # Windows PowerShell 5.1 turns every failed ping into a hidden error and returns no object, so a blocked
                    # or offline connection would otherwise end with an empty result marked [OK].
                    $replies = @(Test-Connection -ComputerName 1.1.1.1 -Count 4 -ErrorAction SilentlyContinue)
                    if ($replies.Count -gt 0) {
                        $replies | Format-Table Address, StatusCode, ResponseTime -AutoSize
                    } else {
                        'No replies from 1.1.1.1. The internet may be down, or a firewall, VPN or router may be blocking ping (ICMP).'
                        'Blocked ping alone does not mean websites are blocked: try the DNS server configuration check or open a website.'
                        exit 1
                    }
                    """),
                new("DNS server configuration", "DNS server addresses configured on each network interface.", """
                    Get-DnsClientServerAddress -ErrorAction SilentlyContinue |
                        Where-Object ServerAddresses |
                        Format-Table InterfaceAlias, AddressFamily, ServerAddresses -Wrap -AutoSize
                    """),
            ],

            ["Processes & Services"] =
            [
                new("Top processes by memory", "The 25 processes currently using the most working memory.", """
                    Get-Process -ErrorAction SilentlyContinue |
                        Sort-Object WorkingSet64 -Descending |
                        Select-Object -First 25 Name, Id,
                            @{Name='MemoryMB';Expression={[math]::Round($_.WorkingSet64 / 1MB, 1)}}, CPU |
                        Format-Table -AutoSize
                    """),
                new("Running services", "Lists services currently running. No service is started or stopped.", """
                    Get-Service -ErrorAction SilentlyContinue |
                        Where-Object Status -eq 'Running' |
                        Sort-Object DisplayName |
                        Format-Table Status, Name, DisplayName -AutoSize -Wrap
                    """),
                new("Startup entries", "Lists applications registered to start with Windows.", """
                    Get-CimInstance Win32_StartupCommand -ErrorAction SilentlyContinue |
                        Select-Object Name, Command, Location, User |
                        Format-List
                    """),
            ],

            ["Disk & Storage"] =
            [
                new("Drive space", "Capacity and free space for fixed local drives.", """
                    Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' |
                        Select-Object DeviceID, VolumeName, FileSystem,
                            @{Name='SizeGB';Expression={[math]::Round($_.Size / 1GB, 1)}},
                            @{Name='FreeGB';Expression={[math]::Round($_.FreeSpace / 1GB, 1)}},
                            @{Name='FreePercent';Expression={if ($_.Size) {[math]::Round(100 * $_.FreeSpace / $_.Size, 1)} else {0}}} |
                        Format-Table -AutoSize
                    """),
                new("Physical disk health", "Displays health information when the storage driver exposes it to Windows.", """
                    try {
                        Get-PhysicalDisk -ErrorAction Stop |
                            Select-Object FriendlyName, MediaType, HealthStatus, OperationalStatus,
                                @{Name='SizeGB';Expression={[math]::Round($_.Size / 1GB, 1)}} |
                            Format-Table -AutoSize -Wrap
                    } catch {
                        'Physical disk health is not exposed by this storage driver or device.'
                        $_.Exception.Message
                    }
                    """),
                new("Volumes", "File systems, labels, sizes and free space.", """
                    Get-Volume -ErrorAction SilentlyContinue |
                        Where-Object DriveLetter |
                        Select-Object DriveLetter, FileSystemLabel, FileSystem, HealthStatus,
                            @{Name='SizeGB';Expression={[math]::Round($_.Size / 1GB, 1)}},
                            @{Name='FreeGB';Expression={[math]::Round($_.SizeRemaining / 1GB, 1)}} |
                        Format-Table -AutoSize
                    """),
            ],

            ["Security & Defender"] =
            [
                new("Microsoft Defender status", "Protection state and signature freshness, when Defender is available.", """
                    try {
                        Get-MpComputerStatus -ErrorAction Stop |
                            Select-Object AntivirusEnabled, AMServiceEnabled, RealTimeProtectionEnabled,
                                BehaviorMonitorEnabled, IoavProtectionEnabled, AntivirusSignatureLastUpdated,
                                QuickScanEndTime, FullScanEndTime |
                            Format-List
                    } catch {
                        'Defender status could not be read. Another antivirus product or access restrictions may be present.'
                        $_.Exception.Message
                    }
                    """),
                new("Windows Firewall status", "Enabled state for Domain, Private and Public firewall profiles.", """
                    Get-NetFirewallProfile -ErrorAction SilentlyContinue |
                        Format-Table Name, Enabled, DefaultInboundAction, DefaultOutboundAction -AutoSize
                    """),
                new("Local administrator members", "Lists members of the local Administrators group. Names alone do not indicate compromise.", """
                    try {
                        Get-LocalGroupMember -Group 'Administrators' -ErrorAction Stop |
                            Format-Table Name, ObjectClass, PrincipalSource -AutoSize -Wrap
                    } catch {
                        'Unable to read the local Administrators group with the current account.'
                        $_.Exception.Message
                    }
                    """),
            ],

            ["Intrusion Check"] =
            [
                new("Read-only security overview", "Checks listeners, startup entries, non-Microsoft scheduled tasks and processes in user-writable paths.", """
                    'E4GO Toolkit - READ-ONLY SECURITY OVERVIEW'
                    'Indicators are not proof of compromise. Verify unfamiliar entries before taking action.'
                    ''
                    '=== TCP LISTENERS ==='
                    try {
                        Get-NetTCPConnection -State Listen -ErrorAction Stop |
                            Select-Object LocalAddress, LocalPort,
                                @{Name='Process';Expression={(Get-Process -Id $_.OwningProcess -ErrorAction SilentlyContinue).ProcessName}} |
                            Sort-Object LocalPort |
                            Format-Table -AutoSize
                    } catch { 'Listener details are unavailable: ' + $_.Exception.Message }
                    ''
                    '=== STARTUP ENTRIES ==='
                    Get-CimInstance Win32_StartupCommand -ErrorAction SilentlyContinue |
                        Select-Object Name, Command, Location, User |
                        Format-List
                    ''
                    '=== NON-MICROSOFT SCHEDULED TASKS ==='
                    try {
                        Get-ScheduledTask -ErrorAction Stop |
                            Where-Object { $_.TaskPath -notlike '\Microsoft\*' -and $_.State -ne 'Disabled' } |
                            Select-Object -First 60 TaskName, TaskPath, State |
                            Format-Table -AutoSize -Wrap
                    } catch { 'Scheduled task details are unavailable: ' + $_.Exception.Message }
                    ''
                    '=== PROCESSES RUNNING FROM APPDATA OR TEMP ==='
                    Get-Process -ErrorAction SilentlyContinue |
                        Where-Object { $_.Path -match '\\AppData\\|\\Temp\\' } |
                        Select-Object Name, Id, Path |
                        Format-Table -AutoSize -Wrap
                    ''
                    '=== RECENT DEFENDER DETECTIONS ==='
                    try {
                        Get-MpThreatDetection -ErrorAction Stop |
                            Sort-Object InitialDetectionTime -Descending |
                            Select-Object -First 10 InitialDetectionTime, ThreatID, Resources |
                            Format-List
                    } catch { 'Defender detection history is unavailable: ' + $_.Exception.Message }
                    ''
                    '=== REVIEW NOTE ==='
                    'A clean-looking report cannot prove that Windows is malware-free. Use Microsoft Defender Offline or a trusted security product if compromise is suspected.'
                    """),
            ],

            ["Updates & Packages"] =
            [
                new("Windows Update services", "State and start type of the services Windows Update depends on.", """
                    Get-Service -Name wuauserv, bits, cryptsvc, UsoSvc, msiserver -ErrorAction SilentlyContinue |
                        Format-Table Name, DisplayName, Status, StartType -AutoSize -Wrap
                    """),
                new("Pending restart check", "Reports whether Windows is waiting for a restart to finish installing something.", """
                    $keys = [ordered]@{
                        'Windows component servicing' = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending'
                        'Windows Update'              = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired'
                    }
                    $rows = foreach ($entry in $keys.GetEnumerator()) {
                        [pscustomobject]@{ Source = $entry.Key; RestartPending = (Test-Path -LiteralPath $entry.Value) }
                    }
                    $renames = (Get-ItemProperty 'HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager' -Name PendingFileRenameOperations -ErrorAction SilentlyContinue).PendingFileRenameOperations
                    $rows += [pscustomobject]@{ Source = 'Pending file operations'; RestartPending = [bool]$renames }
                    $rows | Format-Table -AutoSize
                    'A restart is pending when any line says True.'
                    """),
                new("Available app updates (winget)", "Lists apps that have a newer version available through winget. Nothing is installed or updated.", WingetUpdates.ResolveScript + "\n" + """
                    if ($wingetPath) {
                        winget upgrade --accept-source-agreements
                    } else {
                        'winget is not installed or is not available for this account.'
                    }
                    """, WingetCheckTimeout),
            ],

            ["Cleanup & Optimization"] =
            [
                new("Preview old temp files", "Shows how many files and how much space the two temp-file cleanups would remove. Deletes nothing.", OldFilesHelper + "\n" + """
                    $targets = @(
                        [pscustomobject]@{ Location = 'Your temp folder'; Path = (Join-Path $env:LOCALAPPDATA 'Temp') },
                        [pscustomobject]@{ Location = 'Windows temp folder'; Path = (Join-Path $env:SystemRoot 'Temp') }
                    )
                    $rows = foreach ($target in $targets) {
                        if (-not (Test-Path -LiteralPath $target.Path -PathType Container)) { continue }
                        $files = @(Get-OldFiles $target.Path)
                        $sum = ($files | Measure-Object -Property Length -Sum).Sum
                        [pscustomobject]@{
                            Location = $target.Location
                            Folder   = $target.Path
                            OldFiles = $files.Count
                            SizeMB   = [math]::Round([double]$sum / 1MB, 1)
                        }
                    }
                    $rows | Format-Table -AutoSize -Wrap
                    'Only files not modified for 2 days are counted. Files that are in use cannot be deleted later and are skipped. Nothing was deleted.'
                    """),
            ],

            ["Gaming & Crash Fix"] =
            [
                new("Recent application crashes", "Applications that crashed or stopped responding in the last 14 days, from the Windows Application event log.", """
                    try {
                        Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'Application Error', 'Application Hang'; StartTime = (Get-Date).AddDays(-14) } -MaxEvents 40 -ErrorAction Stop |
                            ForEach-Object {
                                [pscustomobject]@{
                                    Time        = $_.TimeCreated
                                    Event       = $_.ProviderName
                                    Application = $_.Properties[0].Value
                                    Module      = if ($_.Id -eq 1000) { $_.Properties[3].Value } else { '' }
                                }
                            } | Format-Table -AutoSize -Wrap
                        'The same application or module appearing repeatedly points to the cause. A game crashing with a graphics driver module usually means a driver problem.'
                    } catch {
                        if ($_.FullyQualifiedErrorId -like 'NoMatchingEventsFound*') {
                            'No application crashes or hangs were recorded in the last 14 days.'
                        } else {
                            'Crash events could not be read: ' + $_.Exception.Message
                        }
                    }
                    """),
            ],
        };
}