namespace E4GO.Core.Actions;

/// <summary>
/// Stage 6 - gaming diagnostics for the "Gaming &amp; Crash Fix" page: GPU detection and driver details, official
/// driver links, DirectX, Visual C++ runtimes, shader cache cleanup, overlay troubleshooting and DDU guidance.
/// Everything is read-only except clearing the shader caches. Nothing is downloaded, installed or opened.
/// </summary>
public static class GamingActions
{
    public const string Page = "Gaming & Crash Fix";

    /// <summary>
    /// Per-user shader caches, relative to %LOCALAPPDATA%. These are rebuilt automatically by the driver or by
    /// Windows the next time a game needs them. The preview and the cleanup both use this one list.
    /// </summary>
    public static readonly IReadOnlyList<string> ShaderCacheFolders = new[]
    {
        @"NVIDIA\DXCache", @"NVIDIA\GLCache",
        @"AMD\DxCache", @"AMD\DxcCache", @"AMD\GLCache", @"AMD\VkCache",
        @"Intel\ShaderCache",
        @"D3DSCache"
    };

    public static IEnumerable<ActionDefinition> Create()
    {
        yield return Check("GPU detection",
            "Lists every graphics adapter Windows sees (vendor, memory, status) and flags virtual or remote ones.",
            GpuDetection);

        yield return Check("GPU driver information",
            "Shows each graphics driver's version, date, provider and signature, and flags a missing or failed driver.",
            GpuDriverInfo);

        yield return Check("Official GPU driver download links",
            "Shows the official NVIDIA, AMD or Intel download pages for the GPU in this PC. Nothing is downloaded.",
            DriverLinks);

        yield return Check("DirectX information",
            "Reports the DirectX version, each GPU's Direct3D feature levels and driver model, using Microsoft's dxdiag. " +
            "dxdiag may flash a small window and writes a temporary report that is deleted straight away.",
            DirectXInfo, TimeSpan.FromSeconds(90));

        yield return Check("Visual C++ runtime detection",
            "Shows which Microsoft Visual C++ runtimes (2005 to 2022, 32-bit and 64-bit) are installed. Many games need them.",
            VisualCppRuntimes);

        yield return Check("Preview shader caches",
            "Shows how much space the GPU and Windows shader caches use. Nothing is deleted.",
            ShaderPreviewScript());

        yield return Check("Gaming overlay troubleshooting",
            "Checks Windows game features and finds running overlay or capture programs that often cause crashes and stutter.",
            OverlayTroubleshooting);

        yield return Check("DDU usage guidance",
            "Explains when a Display Driver Uninstaller (DDU) clean reinstall helps and how to do it safely. Nothing is downloaded or run.",
            DduGuidance);

        yield return ActionDefinition.Change(
            Page, "Clear shader caches",
            "Deletes the saved GPU and DirectX shader caches. Games rebuild them. Can help after a driver change or with stutter or graphical glitches.",
            "Deletes every file inside these per-user shader cache folders under your local application data (the 'Preview shader caches' check lists them): " +
            string.Join(", ", ShaderCacheFolders) + ". Games and the graphics driver rebuild the caches automatically, so the first launch of a game afterwards may load slower " +
            "and stutter for a while. Files in use are skipped, so close games and launchers first. Deleted files do not go to the Recycle Bin. The folders themselves, " +
            "game files, saves and graphics settings are not touched.",
            CommandSpec.PowerShell(ShaderClearScript()),
            requiresAdmin: false) with { ActsOnUserProfile = true };
    }

    private static ActionDefinition Check(string title, string description, string script, TimeSpan? timeout = null) =>
        ActionDefinition.ReadOnlyCheck(Page, title, description, script, timeout);

    // ---- Scripts ---------------------------------------------------------------------------------------------

    internal static string GpuDetection => ScriptSnippets.Common + "\n" + GpuDetectionBody;
    internal static string GpuDriverInfo => ScriptSnippets.Common + "\n" + GpuDriverInfoBody;
    internal static string DriverLinks => OfficialLinks.Apply(ScriptSnippets.Common + "\n" + DriverLinksBody);
    internal static string DirectXInfo => OfficialLinks.Apply(ScriptSnippets.Common + "\n" + DirectXBody);
    internal static string VisualCppRuntimes => OfficialLinks.Apply(ScriptSnippets.Common + "\n" + VisualCppBody);
    internal static string OverlayTroubleshooting => ScriptSnippets.Common + "\n" + OverlayBody;
    internal static string DduGuidance => OfficialLinks.Apply(ScriptSnippets.Common + "\n" + DduBody);

    internal static string ShaderPreviewScript() => ShaderHeader() + ShaderPreviewBody;
    internal static string ShaderClearScript() => ShaderHeader() + ShaderClearBody;

    private static string ShaderHeader() =>
        "$ErrorActionPreference = 'Stop'\n$folders = @(" + string.Join(", ", ShaderCacheFolders.Select(f => "'" + f + "'")) + ")\n" + ShaderCommon;

    private const string GpuDetectionBody = """
        function Get-DedicatedVramGB([string]$name) {
            $classKey = 'HKLM:\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11cd-be10-08002be10318}'
            $keys = @(Get-ChildItem -LiteralPath $classKey -ErrorAction SilentlyContinue | Where-Object { $_.PSChildName -match '^\d{4}$' })
            foreach ($key in $keys) {
                $props = Get-ItemProperty -LiteralPath $key.PSPath -ErrorAction SilentlyContinue
                if ($props -and $props.DriverDesc -eq $name -and $props.'HardwareInformation.qwMemorySize') {
                    return [math]::Round([double]$props.'HardwareInformation.qwMemorySize' / 1GB, 1)
                }
            }
            return $null
        }

        '=== GRAPHICS ADAPTERS ==='
        $gpus = @(Safe { Get-CimInstance -ClassName Win32_VideoController })
        if ($gpus.Count -eq 0) {
            if ($script:why) { 'Graphics adapters could not be read: ' + $script:why } else { 'Windows reports no graphics adapters.' }
            exit 1
        }

        $physical = 0; $virtual = 0; $n = 0
        foreach ($gpu in $gpus) {
            $n++
            $isVirtual = Test-VirtualGpu $gpu.Name
            if ($isVirtual) { $virtual++ } else { $physical++ }
            ''
            "Adapter ${n}: $($gpu.Name)"
            Say '  Vendor' (Get-GpuVendor $gpu.PNPDeviceID $gpu.Name)
            $ids = $null
            if ($gpu.PNPDeviceID -match 'VEN_([0-9A-F]{4})&DEV_([0-9A-F]{4})') { $ids = 'VEN_' + $Matches[1] + ' DEV_' + $Matches[2] }
            Say '  Hardware ID' $ids 'not a PCI device'

            $vram = Safe { Get-DedicatedVramGB $gpu.Name }
            $vramText = $null
            if ($null -ne $vram) { $vramText = "$vram GB" }
            elseif ($gpu.AdapterRAM -ge 4293918720) { $vramText = '4 GB or more (Windows reports at most 4 GB through this field)' }
            elseif ($gpu.AdapterRAM -gt 0) { $vramText = ([math]::Round($gpu.AdapterRAM / 1MB)).ToString() + ' MB' }
            Say '  Dedicated video memory' $vramText 'none reported; integrated GPUs share system memory'

            $state = 'Working'
            if ($gpu.ConfigManagerErrorCode -ne 0) { $state = "Device Manager error code $($gpu.ConfigManagerErrorCode)" }
            Say '  Device status' $state
            if ($gpu.CurrentHorizontalResolution) {
                Say '  Current display mode' ('{0} x {1} at {2} Hz' -f $gpu.CurrentHorizontalResolution, $gpu.CurrentVerticalResolution, $gpu.CurrentRefreshRate)
            } else {
                Say '  Current display mode' $null 'no display is attached to this adapter'
            }
            if ($isVirtual) { '  Note: this looks like a virtual, remote or basic adapter, not a physical graphics card.' }
        }

        ''
        "Detected $physical physical and $virtual virtual/basic graphics adapter(s)."
        if ($physical -gt 1) {
            'More than one GPU is present (common on laptops: integrated plus dedicated). If a game runs on the wrong one,'
            'choose the GPU per app in Windows Settings > System > Display > Graphics.'
        }
        """;

    private const string GpuDriverInfoBody = """
        '=== GRAPHICS DRIVERS ==='
        $gpus = @(Safe { Get-CimInstance -ClassName Win32_VideoController })
        if ($gpus.Count -eq 0) {
            if ($script:why) { 'Graphics adapters could not be read: ' + $script:why } else { 'Windows reports no graphics adapters.' }
            exit 1
        }
        $signed = @(Safe { Get-CimInstance -ClassName Win32_PnPSignedDriver -Filter "DeviceClass='DISPLAY'" })
        $signedWhy = $script:why

        $n = 0
        foreach ($gpu in $gpus) {
            $n++
            ''
            "Adapter ${n}: $($gpu.Name)"
            $vendor = Get-GpuVendor $gpu.PNPDeviceID $gpu.Name
            $isBasic = $gpu.Name -match 'Basic Display'
            $isVirtual = Test-VirtualGpu $gpu.Name
            $detail = $signed | Where-Object { $_.DeviceID -eq $gpu.PNPDeviceID } | Select-Object -First 1

            Say '  Windows driver version' $gpu.DriverVersion
            if ($vendor -eq 'NVIDIA') {
                Say '  NVIDIA driver number' (ConvertTo-NvidiaDriverVersion ([string]$gpu.DriverVersion)) 'could not be worked out from the Windows version'
            }
            if ($vendor -eq 'AMD') {
                Say '  AMD Software number' $null 'AMD shows its own number in AMD Software > Settings > System; the Windows version above is different'
            }
            $age = Get-AgeDays $gpu.DriverDate
            $dateText = $null
            if ($null -ne $gpu.DriverDate) { $dateText = '{0} ({1} days old)' -f ([DateTime]$gpu.DriverDate).ToString('yyyy-MM-dd'), $age }
            Say '  Driver date' $dateText
            if ($detail) {
                Say '  Driver provider' $detail.DriverProviderName
                Say '  Driver file (INF)' $detail.InfName
                $sig = $null
                if ($null -ne $detail.IsSigned) { $sig = if ($detail.IsSigned) { 'Yes' } else { 'No' }; if ($detail.Signer) { $sig += " ($($detail.Signer))" } }
                Say '  Digitally signed' $sig
            } else {
                $why = 'no matching driver record'
                if ($signedWhy) { $why = $signedWhy }
                Say '  Driver provider' $null $why
            }
            $state = 'Working'
            if ($gpu.ConfigManagerErrorCode -ne 0) { $state = "Device Manager error code $($gpu.ConfigManagerErrorCode)" }
            Say '  Device status' $state

            if ($isBasic) {
                '  PROBLEM: Windows is using its built-in basic display driver, so games will run very slowly or not at all.'
                '           Install the driver from your GPU vendor or PC maker (see "Official GPU driver download links").'
            }
            if ($gpu.ConfigManagerErrorCode -eq 43) {
                '  PROBLEM: error 43 means Windows stopped this GPU because the driver reported a problem. Reinstall the driver;'
                '           if it returns, check cooling, power cables and the PCIe slot, and see "DDU usage guidance".'
            } elseif ($gpu.ConfigManagerErrorCode -ne 0) {
                '  PROBLEM: Device Manager reports a problem with this adapter. Open Device Manager > Display adapters for details.'
            }
            if (-not $isBasic -and -not $isVirtual -and $null -ne $age -and $age -gt 180) {
                "  Note: this driver is $age days old. Age alone is not a fault. If you have crashes or a new game needs it, check for a newer one."
            }
        }
        ''
        'This check only reports what is installed. It cannot tell you whether a newer driver exists:'
        'use "Official GPU driver download links" and compare with the vendor page.'
        """;

    private const string DriverLinksBody = """
        '=== OFFICIAL GPU DRIVER DOWNLOAD LINKS ==='
        $gpus = @(Safe { Get-CimInstance -ClassName Win32_VideoController })
        $gpuWhy = $script:why
        $vendors = @{}
        foreach ($gpu in $gpus) {
            if (-not (Test-VirtualGpu $gpu.Name)) { $vendors[(Get-GpuVendor $gpu.PNPDeviceID $gpu.Name)] = $true }
        }
        $detected = @($vendors.Keys | Where-Object { $_ -ne 'Other' } | Sort-Object)
        if ($detected.Count -gt 0) {
            'Detected GPU vendor(s): ' + ($detected -join ', ')
        } else {
            if ($gpuWhy) { 'Graphics adapters could not be read: ' + $gpuWhy }
            'No NVIDIA, AMD or Intel graphics adapter was detected, so the pages for all three are listed.'
            $detected = @('AMD', 'Intel', 'NVIDIA')
        }

        foreach ($vendor in $detected) {
            ''
            "--- $vendor ---"
            if ($vendor -eq 'NVIDIA') {
                'Driver search:   @@NVIDIA_DRIVERS@@'
                'NVIDIA app:      @@NVIDIA_APP@@'
            }
            if ($vendor -eq 'AMD') {
                'Drivers and support:   @@AMD_DRIVERS@@'
            }
            if ($vendor -eq 'Intel') {
                'Driver and Support Assistant (finds the right driver):   @@INTEL_AUTODETECT@@'
                'List of Intel graphics drivers:                          @@INTEL_GRAPHICS@@'
            }
        }

        ''
        '--- Microsoft (runtimes that games need) ---'
        'Visual C++ Redistributable:   @@VC_REDIST@@'
        'DirectX 12 is part of Windows and is updated by Windows Update. The older DirectX End-User Runtime below is only for old games'
        'that report a missing d3dx9, xinput1_3 or xaudio2_7 file; it does not change your DirectX version:'
        '                              @@DIRECTX_LEGACY@@'

        ''
        'Tips'
        '  - Laptops and prebuilt PCs: the PC maker sometimes ships a tuned driver. If a generic vendor driver misbehaves, try the maker''s support page.'
        '  - Type or copy the addresses above yourself. Do not use "driver updater" programs or sites that are not the vendor''s or your PC maker''s.'
        '  - E4GO never downloads or installs drivers. Compare your version from "GPU driver information" with the version the vendor page lists.'
        """;

    private const string DirectXBody = """
        function Get-NodeText($node, [string]$name) {
            if ($null -eq $node) { return $null }
            $child = $node.SelectSingleNode($name)
            if ($null -eq $child) { return $null }
            $text = $child.InnerText.Trim()
            if ($text) { return $text }
            return $null
        }

        '=== DIRECTX ==='
        $os = Safe { Get-CimInstance -ClassName Win32_OperatingSystem }
        if ($os) { Say 'Windows' ('{0} (build {1})' -f $os.Caption, $os.BuildNumber) } else { Say 'Windows' $null $script:why }
        'Windows 10 and 11 include the DirectX 12 runtime and update it through Windows Update.'
        'What each graphics card can use depends on the card and its driver, shown below.'
        ''
        $legacy = Safe { (Get-ItemProperty -LiteralPath 'HKLM:\SOFTWARE\Microsoft\DirectX' -ErrorAction Stop).Version }
        if ($legacy) {
            Say 'Legacy registry version' $legacy
            '  (This string stopped changing with DirectX 9.0c and does not show whether DirectX 12 is available.)'
        }

        $dxdiag = $null
        if ($env:SystemRoot) { $dxdiag = Join-Path $env:SystemRoot 'System32\dxdiag.exe' }
        $report = Join-Path ([IO.Path]::GetTempPath()) ('e4go-dxdiag-' + [guid]::NewGuid().ToString('N') + '.xml')
        $doc = $null
        $dxError = $null
        try {
            if (-not $dxdiag -or -not (Test-Path -LiteralPath $dxdiag)) { throw 'dxdiag.exe was not found in the Windows System32 folder.' }
            & $dxdiag /whql:off /x $report | Out-Null
            $deadline = [DateTime]::UtcNow.AddSeconds(60)
            while ($null -eq $doc -and [DateTime]::UtcNow -lt $deadline) {
                if (Test-Path -LiteralPath $report) {
                    try { $candidate = [System.Xml.XmlDocument]::new(); $candidate.Load($report); $doc = $candidate }
                    catch { [System.Threading.Thread]::Sleep(500) }
                } else {
                    [System.Threading.Thread]::Sleep(500)
                }
            }
            if ($null -eq $doc) { throw 'dxdiag did not produce a readable report within 60 seconds.' }
        } catch {
            $dxError = $_.Exception.Message
        } finally {
            # Deletes only the one temporary report this run created (exact path above), nothing else.
            try { if (Test-Path -LiteralPath $report) { [System.IO.File]::Delete($report) } } catch { }
        }

        ''
        if ($doc) {
            $sys = $doc.SelectSingleNode('/DxDiag/SystemInformation')
            Say 'DirectX version' (Get-NodeText $sys 'DirectXVersion') 'not in the dxdiag report'
            $devices = @($doc.SelectNodes('/DxDiag/DisplayDevices/DisplayDevice'))
            if ($devices.Count -eq 0) { 'dxdiag listed no display devices.' }
            foreach ($device in $devices) {
                ''
                'Display adapter: ' + (Get-NodeText $device 'CardName')
                Say '  Driver version' (Get-NodeText $device 'DriverVersion') 'not in the dxdiag report'
                Say '  Driver date' (Get-NodeText $device 'DriverDate') 'not in the dxdiag report'
                Say '  Direct3D feature levels' (Get-NodeText $device 'FeatureLevels') 'not in the dxdiag report'
                Say '  Driver model (WDDM)' (Get-NodeText $device 'DriverModel') 'not in the dxdiag report'
                Say '  Driver interface (DDI)' (Get-NodeText $device 'DDIVersion') 'not in the dxdiag report'
                Say '  Dedicated memory' (Get-NodeText $device 'DedicatedMemory') 'not in the dxdiag report'
                Say '  Shared memory' (Get-NodeText $device 'SharedMemory') 'not in the dxdiag report'
            }
            ''
            'Feature level 12_x means the GPU and driver support DirectX 12 games. A card that tops out at 11_x cannot run games that require DirectX 12.'
        } else {
            'The dxdiag report could not be created: ' + $dxError
            'The Windows information above is still valid. Try again, or run dxdiag yourself from the Start menu.'
        }
        ''
        'Old games that report a missing d3dx9 or xaudio2_7 file need the legacy DirectX End-User Runtime (Microsoft): @@DIRECTX_LEGACY@@'
        if ($dxError) { exit 1 }
        """;

    private const string VisualCppBody = """
        '=== MICROSOFT VISUAL C++ RUNTIMES ==='
        $rows = [System.Collections.Generic.List[object]]::new()

        # 2015-2022 share one runtime (v14). Its install state is recorded here, in the 64-bit and 32-bit registry views.
        foreach ($arch in 'x86', 'x64', 'arm64') {
            foreach ($root in 'HKLM:\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\VisualStudio\14.0\VC\Runtimes\') {
                $item = Safe { Get-ItemProperty -LiteralPath ($root + $arch) -ErrorAction Stop }
                if ($item -and $item.Installed -eq 1) {
                    $rows.Add([pscustomobject]@{ Family = '2015-2022'; Arch = $arch; Version = ([string]$item.Version).TrimStart('v') })
                }
            }
        }

        # 2005-2013 are separate installers that appear in the installed programs list.
        $programs = @(Safe { Get-ItemProperty -Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\*', 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue })
        $programsWhy = $script:why
        foreach ($program in $programs) {
            $family = Get-VcFamily ([string]$program.DisplayName)
            if ($family) { $rows.Add([pscustomobject]@{ Family = $family.Family; Arch = $family.Arch; Version = [string]$program.DisplayVersion }) }
        }

        if ($rows.Count -eq 0 -and $programs.Count -eq 0 -and $programsWhy) {
            'The installed program list could not be read: ' + $programsWhy
            exit 1
        }

        function Get-Cell([string]$family, [string]$arch) {
            $versions = @($rows | Where-Object { $_.Family -eq $family -and $_.Arch -eq $arch } | ForEach-Object { $_.Version } | Where-Object { $_ } | Sort-Object -Unique)
            $found = @($rows | Where-Object { $_.Family -eq $family -and $_.Arch -eq $arch }).Count -gt 0
            if (-not $found) { return 'not found' }
            if ($versions.Count -eq 0) { return 'installed' }
            return ($versions -join ' / ')
        }

        ''
        '{0,-18}{1,-22}{2,-22}{3}' -f 'Runtime', 'x86 (32-bit)', 'x64 (64-bit)', 'ARM64'
        foreach ($family in '2005', '2008', '2010', '2012', '2013', '2015-2022') {
            '{0,-18}{1,-22}{2,-22}{3}' -f $family, (Get-Cell $family 'x86'), (Get-Cell $family 'x64'), (Get-Cell $family 'arm64')
        }

        ''
        $x64 = (Get-Cell '2015-2022' 'x64') -ne 'not found'
        $x86 = (Get-Cell '2015-2022' 'x86') -ne 'not found'
        if ($x64 -and $x86) {
            '[OK] The 2015-2022 runtime is installed for both 64-bit and 32-bit programs. Most current games and launchers need it.'
        } else {
            if (-not $x64) { '[WARNING] The 2015-2022 x64 runtime is missing. Most current games need it.' }
            if (-not $x86) { '[WARNING] The 2015-2022 x86 runtime is missing. Many games and launchers still use the 32-bit one.' }
            'Get the latest supported version from Microsoft: @@VC_REDIST@@'
        }
        ''
        'The older runtimes (2005-2013) only matter for older games. Install one only when an error names its file:'
        '  vcruntime140 / msvcp140 = 2015-2022     msvcp120 / msvcr120 = 2013     msvcp110 / msvcr110 = 2012'
        '  msvcp100 / msvcr100 = 2010              msvcp90 / msvcr90 = 2008       msvcr80 = 2005'
        'Do not remove existing versions: different games depend on different ones. Several can sit side by side safely.'
        """;

    private const string OverlayBody = """
        function Format-Toggle($value, [string]$onValue = '1') {
            if ($null -eq $value) { return 'not set (Windows default)' }
            if ("$value" -eq $onValue) { return 'On' }
            return 'Off'
        }

        '=== WINDOWS GAMING FEATURES ==='
        Say 'Game Mode' (Format-Toggle (Get-RegValue 'HKCU:\Software\Microsoft\GameBar' 'AutoGameModeEnabled'))
        Say 'Game capture (recording)' (Format-Toggle (Get-RegValue 'HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR' 'AppCaptureEnabled'))
        Say 'Game DVR background' (Format-Toggle (Get-RegValue 'HKCU:\System\GameConfigStore' 'GameDVR_Enabled'))
        $policy = Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\GameDVR' 'AllowGameDVR'
        if ($null -ne $policy) { Say 'Game DVR policy' ($(if ("$policy" -eq '0') { 'Blocked by policy' } else { 'Allowed by policy' })) }
        $hags = Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' 'HwSchMode'
        $hagsText = $null
        if ("$hags" -eq '2') { $hagsText = 'On' } elseif ("$hags" -eq '1') { $hagsText = 'Off' }
        Say 'Hardware GPU scheduling' $hagsText 'not set; the GPU or driver may not support it'

        ''
        '=== OVERLAY AND CAPTURE PROGRAMS RUNNING NOW ==='
        $known = @{
            'GameBar' = 'Xbox Game Bar'; 'GameBarFTServer' = 'Xbox Game Bar'; 'GameBarPresenceWriter' = 'Xbox Game Bar'
            'Discord' = 'Discord (in-game overlay)'; 'DiscordPTB' = 'Discord (in-game overlay)'; 'DiscordCanary' = 'Discord (in-game overlay)'
            'steam' = 'Steam (in-game overlay)'; 'GameOverlayUI' = 'Steam (in-game overlay)'
            'NVIDIA Share' = 'NVIDIA overlay'; 'NVIDIA Overlay' = 'NVIDIA overlay'; 'nvsphelper64' = 'NVIDIA overlay'; 'NVIDIA app' = 'NVIDIA app (overlay)'
            'RadeonSoftware' = 'AMD Software (overlay)'; 'AMDRSServ' = 'AMD Software (recording service)'
            'MSIAfterburner' = 'MSI Afterburner'; 'RTSS' = 'RivaTuner Statistics Server (overlay hook)'
            'Overwolf' = 'Overwolf (overlay)'; 'obs64' = 'OBS Studio (game capture hook)'; 'Medal' = 'Medal (capture overlay)'
            'EADesktop' = 'EA app (overlay)'; 'upc' = 'Ubisoft Connect (overlay)'; 'UbisoftConnect' = 'Ubisoft Connect (overlay)'
            'EpicGamesLauncher' = 'Epic Games Launcher (overlay)'; 'GalaxyClient' = 'GOG Galaxy (overlay)'
        }
        $processes = @(Safe { Get-Process })
        if ($processes.Count -eq 0) {
            Say 'Running programs' $null $script:why
        } else {
            $labels = @{}
            foreach ($process in $processes) {
                if ($known.ContainsKey($process.ProcessName)) { $labels[$known[$process.ProcessName]] = $true }
            }
            if ($labels.Count -eq 0) {
                'None of the common overlay or capture programs are running.'
            } else {
                foreach ($label in ($labels.Keys | Sort-Object)) { '  - ' + $label }
                'This shows what is running, not whether its overlay is switched on. Several overlays hooking one game is a common cause of crashes.'
            }
        }

        ''
        '=== WHAT TO TRY (nothing is changed for you) ==='
        '1. Close the overlay programs above, then test the game. If it is stable, turn overlays back on one at a time to find the culprit.'
        '2. Turn an overlay off in its own settings: Steam > Settings > In Game; Discord > User Settings > Game Overlay;'
        '   Xbox Game Bar and Game Mode in Windows Settings > Gaming; NVIDIA, AMD and capture tools in their overlay or recording settings.'
        '3. Crash on launch only with an overlay or monitoring tool running: exit it and start the game first, or check that tool''s per-game list.'
        '4. If Hardware GPU scheduling is On and a game stutters or crashes, test with it Off (Windows Settings > System > Display > Graphics'
        '   > Default graphics settings), then restart. If nothing changes, switch it back.'
        '5. Update the GPU driver ("GPU driver information", "Official GPU driver download links"). A clean reinstall is the last resort ("DDU usage guidance").'
        '6. Look at "Recent application crashes" on this page: the faulting module often names the overlay or driver involved.'
        'Do not turn off your antivirus to test a game.'
        """;

    private const string DduBody = """
        '=== DDU (DISPLAY DRIVER UNINSTALLER) GUIDANCE ==='
        $gpus = @(Safe { Get-CimInstance -ClassName Win32_VideoController })
        $vendors = @{}
        foreach ($gpu in $gpus) {
            if (-not (Test-VirtualGpu $gpu.Name)) { $vendors[(Get-GpuVendor $gpu.PNPDeviceID $gpu.Name)] = $true }
        }
        $found = @($vendors.Keys | Where-Object { $_ -ne 'Other' } | Sort-Object)
        if ($found.Count -gt 0) { 'GPU vendor(s) in this PC: ' + ($found -join ', ') } else { 'GPU vendor could not be detected (' + $script:why + ').' }
        ''
        'What it is'
        '  DDU is a free third-party tool by Wagnardsoft. It is not made by NVIDIA, AMD, Intel, Microsoft or E4GO.'
        '  It removes a graphics driver and its leftovers so a fresh one can be installed. E4GO does not download or run it.'
        ''
        'Use it only when'
        '  - crashes, black screens or artifacts continue after a normal driver update, or the driver installer fails;'
        '  - you are switching GPU brand (for example NVIDIA to AMD);'
        '  - the vendor''s own clean install (below) did not fix it.'
        'Do not use it for routine updates, as a first step, or if you do not know how to start Windows in Safe Mode.'
        'Laptops with two GPUs: follow your PC maker''s driver instructions first, because the maker''s driver may be required.'
        ''
        'Try the vendor''s own clean install first'
        '  NVIDIA: run the driver installer, choose Custom (Advanced), tick "Perform a clean installation".'
        '  AMD:    use the AMD Cleanup Utility: @@AMD_CLEANUP@@'
        '  Intel:  reinstall with Intel Driver and Support Assistant: @@INTEL_AUTODETECT@@'
        ''
        'Steps if you still need DDU'
        '  1. Create a restore point first (System Repair page > Create a restore point).'
        '  2. Download the new driver BEFORE you start, from the official page (see "Official GPU driver download links"), and keep the file.'
        '  3. Download DDU only from its developer''s site: @@DDU@@'
        '  4. Disconnect from the internet (unplug the cable or turn on airplane mode) so Windows Update cannot install a generic driver meanwhile.'
        '  5. Start Windows in Safe Mode: Windows Settings > System > Recovery > Advanced startup > Restart now > Troubleshoot > Advanced options'
        '     > Startup Settings > Restart, then press 4.'
        '  6. Run DDU, pick the device type (GPU) and the vendor, and choose "Clean and restart".'
        '  7. When Windows starts normally, install the driver you downloaded in step 2, then reconnect to the internet.'
        ''
        'If something goes wrong'
        '  A low resolution or black screen after DDU just means no vendor driver is installed yet. Install the downloaded driver,'
        '  or use System Restore to go back to the restore point from step 1.'
        'DDU also removes your graphics settings and profiles for that vendor. Note any custom settings first.'
        """;

    private const string ShaderCommon = """
        $local = $env:LOCALAPPDATA
        if (-not $local -or -not (Test-Path -LiteralPath $local -PathType Container)) {
            'Your local application data folder could not be found, so the shader caches cannot be located.'
            exit 1
        }
        $sep = [System.IO.Path]::DirectorySeparatorChar
        $base = [System.IO.Path]::GetFullPath($local).TrimEnd($sep) + $sep

        # Files only, and never through a link: a junction inside a cache folder must not lead the walk elsewhere.
        function Get-CacheFiles([string]$dir) {
            foreach ($item in Get-ChildItem -LiteralPath $dir -Force -ErrorAction SilentlyContinue) {
                if ($item.Attributes -band [System.IO.FileAttributes]::ReparsePoint) { continue }
                if ($item.PSIsContainer) { Get-CacheFiles $item.FullName } else { $item }
            }
        }
        function Get-CacheRoots {
            foreach ($relative in $folders) {
                $full = [System.IO.Path]::GetFullPath((Join-Path $local $relative.Replace('\', [string]$sep)))
                $item = Get-Item -LiteralPath $full -Force -ErrorAction SilentlyContinue
                # A link anywhere between the local data folder and the cache (for example NVIDIA itself) counts.
                $isLink = $false
                $walk = $local
                foreach ($part in $relative.Split('\')) {
                    $walk = Join-Path $walk $part
                    $step = Get-Item -LiteralPath $walk -Force -ErrorAction SilentlyContinue
                    if ($step -and ($step.Attributes -band [System.IO.FileAttributes]::ReparsePoint)) { $isLink = $true }
                }
                [pscustomobject]@{
                    Name = $relative
                    Path = $full
                    Exists = [bool]$item
                    IsLink = $isLink
                    InsideLocal = $full.StartsWith($base, [System.StringComparison]::OrdinalIgnoreCase)
                }
            }
        }
        """;

    private const string ShaderPreviewBody = """

        '=== SHADER CACHES (per user) ==='
        $totalFiles = 0
        $totalBytes = [int64]0
        foreach ($root in @(Get-CacheRoots)) {
            if (-not $root.InsideLocal) { continue }
            if (-not $root.Exists) { '{0,-22}not present' -f $root.Name; continue }
            if ($root.IsLink) { '{0,-22}skipped (it is a link)' -f $root.Name; continue }
            $files = @(Get-CacheFiles $root.Path)
            $bytes = [int64]0
            foreach ($file in $files) { $bytes += $file.Length }
            $totalFiles += $files.Count
            $totalBytes += $bytes
            '{0,-22}{1,7} files   {2,9} MB' -f $root.Name, $files.Count, [math]::Round($bytes / 1MB, 1)
        }
        ''
        'Total: {0} files, {1} MB. These are rebuilt automatically by the driver and Windows when a game needs them.' -f $totalFiles, [math]::Round($totalBytes / 1MB, 1)
        'Use "Clear shader caches" to delete them (asks first).'
        """;

    private const string ShaderClearBody = """

        $removed = 0
        $skipped = 0
        $bytes = [int64]0
        foreach ($root in @(Get-CacheRoots)) {
            if (-not $root.InsideLocal -or -not $root.Exists) { continue }
            if ($root.IsLink) { 'Skipped {0}: it is a link, not a normal folder.' -f $root.Name; continue }
            'Cleaning ' + $root.Path
            foreach ($file in @(Get-CacheFiles $root.Path)) {
                try {
                    $size = $file.Length
                    Remove-Item -LiteralPath $file.FullName -Force -ErrorAction Stop
                    $removed++
                    $bytes += $size
                } catch {
                    $skipped++
                }
            }
        }
        ''
        if ($removed -eq 0 -and $skipped -eq 0) {
            'No shader cache files were found. Nothing was deleted.'
        } else {
            'Deleted {0} files and freed {1} MB.' -f $removed, [math]::Round($bytes / 1MB, 1)
            if ($skipped -gt 0) { '{0} files were skipped because a game, launcher or the driver is using them. Close those and run this again.' -f $skipped }
            'The first launch of a game may load slower while it rebuilds its shaders.'
        }
        """;
}
