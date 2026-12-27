using System.Text.RegularExpressions;
using E4GO.Core.Actions;
using static E4GO.Core.Tests.Stage67Support;

namespace E4GO.Core.Tests;

/// <summary>
/// Runs the app's real scripts with stand-in Windows cmdlets (a function always wins over a cmdlet of the same name),
/// so the code that handles actual data runs on any machine. The made-up values exist only in this test file;
/// the app itself only ever prints what Windows or the GPU driver reports.
/// </summary>
public sealed class Stage67ScriptBehaviorTests
{
    private const string Stubs = """
        $stubReg = @{
            'HKLM:\SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11cd-be10-08002be10318}\0000' = @{ DriverDesc = 'NVIDIA GeForce RTX 4070'; 'HardwareInformation.qwMemorySize' = [long]12884901888 }
            'HKLM:\SOFTWARE\Microsoft\VisualStudio\14.0\VC\Runtimes\x64' = @{ Installed = 1; Version = 'v14.38.33135.00' }
            'HKCU:\Software\Microsoft\GameBar' = @{ AutoGameModeEnabled = 1 }
            'HKCU:\Software\Microsoft\Windows\CurrentVersion\GameDVR' = @{ AppCaptureEnabled = 0 }
            'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' = @{ HwSchMode = 2 }
            'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System' = @{ EnableLUA = 1; ConsentPromptBehaviorAdmin = 0 }
            'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer' = @{ SmartScreenEnabled = 'Off' }
            'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon' = @{ AutoAdminLogon = '1'; DefaultPassword = 'SuperSecret123' }
            'HKLM:\SYSTEM\CurrentControlSet\Control\Terminal Server' = @{ fDenyTSConnections = 0 }
            'HKLM:\SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations\RDP-Tcp' = @{ UserAuthentication = 0 }
            'HKLM:\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity' = @{ Enabled = 0 }
        }
        $stubAntivirus = @('Windows Defender')
        $stubCaption = 'Microsoft Windows 10 Home'
        $stubPrograms = @(
            [pscustomobject]@{ DisplayName = 'Microsoft Visual C++ 2013 Redistributable (x86) - 12.0.40664'; DisplayVersion = '12.0.40664.0' }
            [pscustomobject]@{ DisplayName = 'Microsoft Visual C++ 2010  x64 Redistributable - 10.0.40219'; DisplayVersion = '10.0.40219' }
            [pscustomobject]@{ DisplayName = 'Some Game'; DisplayVersion = '1.0' }
        )
        function Get-ItemProperty { param($LiteralPath, $Path, $Name)
            if ($Path) { return $stubPrograms }
            $values = $stubReg[[string]$LiteralPath]
            if ($null -eq $values) { throw "Cannot find path '$LiteralPath'." }
            if ($Name -and -not $values.ContainsKey($Name)) { throw "Property $Name does not exist." }
            return [pscustomobject]$values
        }
        function Get-ChildItem { param($LiteralPath)
            if ([string]$LiteralPath -like '*{4d36e968*') { [pscustomobject]@{ PSChildName = '0000'; PSPath = ($LiteralPath + '\0000') } }
        }
        function Get-CimInstance { param($ClassName, $Filter, $Namespace)
            switch ($ClassName) {
                'Win32_VideoController' {
                    [pscustomobject]@{ Name = 'NVIDIA GeForce RTX 4070'; PNPDeviceID = 'PCI\VEN_10DE&DEV_2786&SUBSYS_1'; AdapterRAM = [uint32]4293918720; ConfigManagerErrorCode = 0
                        CurrentHorizontalResolution = 2560; CurrentVerticalResolution = 1440; CurrentRefreshRate = 165; DriverVersion = '31.0.15.5123'; DriverDate = [DateTime]::Now.AddDays(-200.5) }
                    [pscustomobject]@{ Name = 'Microsoft Basic Display Adapter'; PNPDeviceID = 'ROOT\BASICDISPLAY\0000'; AdapterRAM = 0; ConfigManagerErrorCode = 43; DriverVersion = '10.0.26100.1'; DriverDate = $null }
                }
                'Win32_PnPSignedDriver' { [pscustomobject]@{ DeviceID = 'PCI\VEN_10DE&DEV_2786&SUBSYS_1'; DriverProviderName = 'NVIDIA'; InfName = 'oem42.inf'; IsSigned = $true; Signer = 'Test Publisher' } }
                'Win32_OperatingSystem' { [pscustomobject]@{ Caption = $stubCaption; BuildNumber = '19045'; TotalVisibleMemorySize = 16777216; FreePhysicalMemory = 8388608; TotalVirtualMemorySize = 20971520; FreeVirtualMemory = 10485760 } }
                'Win32_PhysicalMemory' { foreach ($slot in 'DIMM_A1', 'DIMM_B1') { [pscustomobject]@{ DeviceLocator = $slot; Capacity = 8GB; ConfiguredClockSpeed = 3200; Speed = 3600; SMBIOSMemoryType = 26 } } }
                'Win32_Processor' { [pscustomobject]@{ Name = 'Test CPU   8-Core Processor'; Manufacturer = 'TestVendor'; NumberOfCores = 8; NumberOfLogicalProcessors = 16; MaxClockSpeed = 4200; L3CacheSize = 32768; Architecture = 9; SocketDesignation = 'AM5' } }
                'Win32_PerfFormattedData_PerfOS_Processor' { [pscustomobject]@{ PercentProcessorTime = 25 } }
                'Win32_PerfFormattedData_Counters_ProcessorInformation' { [pscustomobject]@{ ProcessorFrequency = 4050 } }
                'Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine' {
                    foreach ($row in @(@('pid_1_luid_0x00000000_0x0000AAAA_phys_0_eng_0_engtype_3D', 30), @('pid_2_luid_0x00000000_0x0000AAAA_phys_0_eng_0_engtype_3D', 25),
                                       @('pid_1_luid_0x00000000_0x0000AAAA_phys_0_eng_1_engtype_Copy', 10), @('pid_3_luid_0x00000000_0x0000BBBB_phys_0_eng_0_engtype_3D', 5))) {
                        [pscustomobject]@{ Name = $row[0]; UtilizationPercentage = $row[1] }
                    }
                }
                'Win32_PerfFormattedData_GPUPerformanceCounters_GPUAdapterMemory' { [pscustomobject]@{ Name = 'luid_0x00000000_0x0000AAAA_phys_0'; DedicatedUsage = 2GB } }
                'Win32_LogicalDisk' { [pscustomobject]@{ DeviceID = 'D:'; Size = 2000GB; FreeSpace = 1000GB }; [pscustomobject]@{ DeviceID = 'C:'; Size = 1000GB; FreeSpace = 50GB } }
                'Win32_PerfFormattedData_PerfDisk_PhysicalDisk' { [pscustomobject]@{ Name = '_Total'; PercentDiskTime = 150; DiskReadBytesPersec = 10MB; DiskWriteBytesPersec = 5MB } }
                'Win32_PerfFormattedData_Counters_ThermalZoneInformation' {
                    [pscustomobject]@{ Name = 'TZ00'; HighPrecisionTemperature = 3131.5; Temperature = 313 }
                    [pscustomobject]@{ Name = 'TZ01'; HighPrecisionTemperature = 2000; Temperature = 200 }
                }
                'AntiVirusProduct' { foreach ($n in $stubAntivirus) { [pscustomobject]@{ displayName = $n } } }
            }
        }
        function Get-MpComputerStatus { [pscustomobject]@{ AMServiceEnabled = $true; AntivirusEnabled = $true; AMRunningMode = 'Normal'; RealTimeProtectionEnabled = $false; BehaviorMonitorEnabled = $true
            IoavProtectionEnabled = $true; NISEnabled = $true; IsTamperProtected = $false; AntivirusSignatureAge = 10; AntivirusSignatureLastUpdated = [DateTime]::Now.AddDays(-10)
            AMProductVersion = '4.18.1'; AMEngineVersion = '1.1.1'; AntivirusSignatureVersion = '1.2.3'; QuickScanEndTime = $null; FullScanEndTime = $null } }
        function Get-MpPreference { [pscustomobject]@{ MAPSReporting = 0; PUAProtection = 0; ExclusionPath = @('C:\Temp\odd'); ExclusionExtension = $null; ExclusionProcess = $null } }
        function Get-NetFirewallProfile { [pscustomobject]@{ Name = 'Domain'; Enabled = 'True'; DefaultInboundAction = 'Block' }; [pscustomobject]@{ Name = 'Public'; Enabled = 'False'; DefaultInboundAction = 'Block' } }
        function Get-LocalUser { [pscustomobject]@{ SID = [pscustomobject]@{ Value = 'S-1-5-21-1-2-3-501' }; Enabled = $true } }
        function Get-LocalGroupMember { param($SID) [pscustomobject]@{ Name = 'TESTPC\tester' } }
        function Get-Service { param($Name) [pscustomobject]@{ StartType = 'Manual' } }
        function Get-SmbServerConfiguration { [pscustomobject]@{ EnableSMB1Protocol = $true } }
        function Confirm-SecureBootUEFI { $false }
        function Get-Tpm { [pscustomobject]@{ TpmPresent = $true; TpmReady = $true } }
        function Get-BitLockerVolume { param($MountPoint) [pscustomobject]@{ ProtectionStatus = 'Off' } }
        function Get-Process { foreach ($n in 'explorer', 'Discord', 'steam', 'Steam') { [pscustomobject]@{ ProcessName = $n } } }
        [System.Threading.Thread]::CurrentThread.CurrentCulture = [System.Globalization.CultureInfo]::InvariantCulture

        """;

    [Test]
    public void GPU_detection_and_driver_information_report_what_Windows_says()
    {
        string detect = Run(GamingActions.Page, "GPU detection");
        Assert.Contains("Adapter 1: NVIDIA GeForce RTX 4070", detect);
        Assert.Contains("VEN_10DE DEV_2786", detect);
        Assert.Contains("12 GB", detect, "Real video memory comes from the registry, not the 4 GB-limited field.");
        Assert.Contains("2560 x 1440 at 165 Hz", detect);
        Assert.Contains("Detected 1 physical and 1 virtual/basic", detect);
        Assert.Contains("Device Manager error code 43", detect);

        string drivers = Run(GamingActions.Page, "GPU driver information");
        Assert.Contains("551.23", drivers);
        Assert.Contains("(200 days old)", drivers);
        Assert.Contains("oem42.inf", drivers);
        Assert.Contains("Yes (Test Publisher)", drivers);
        Assert.Contains("built-in basic display driver", drivers);
        Assert.Contains("error 43", drivers);
        Assert.Contains("this driver is 200 days old", drivers);
    }

    [Test]
    public void Driver_links_and_DDU_guidance_follow_the_detected_vendor()
    {
        string links = Run(GamingActions.Page, "Official GPU driver download links");
        Assert.Contains("Detected GPU vendor(s): NVIDIA", links);
        Assert.Contains(OfficialLinks.NvidiaDrivers, links);
        Assert.False(links.Contains(OfficialLinks.AmdDrivers), "Only the vendor in the PC should be listed: " + links);

        Assert.Contains("GPU vendor(s) in this PC: NVIDIA", Run(GamingActions.Page, "DDU usage guidance"));
    }

    [Test]
    public void Visual_cpp_detection_shows_what_is_installed_and_what_is_missing()
    {
        string output = Run(GamingActions.Page, "Visual C++ runtime detection");
        Assert.Contains("14.38.33135.00", output);
        Assert.Contains("12.0.40664.0", output);
        Assert.Contains("10.0.40219", output);
        Assert.Contains("[WARNING] The 2015-2022 x86 runtime is missing", output);
        Assert.False(output.Contains("x64 runtime is missing"), output);
    }

    [Test]
    public void Overlay_check_lists_running_overlays_and_feature_states()
    {
        string output = Run(GamingActions.Page, "Gaming overlay troubleshooting");
        Assert.Contains("- Discord (in-game overlay)", output);
        Assert.Contains("- Steam (in-game overlay)", output);
        Assert.False(output.Contains("explorer"), output);
        Assert.Contains("Hardware GPU scheduling:     On", output);
        Assert.Contains("Game Mode:                   On", output);
        Assert.Contains("Game capture (recording):    Off", output);
    }

    [Test]
    public void The_audit_flags_weak_settings_and_never_reveals_the_stored_password()
    {
        string output = Run(SecurityActions.Page, "Windows security audit");
        foreach (string finding in new[]
        {
            "[WARNING] Windows version: Windows 10 (build 19045)", "[WARNING] Real-time protection", "[WARNING] Tamper Protection",
            "[WARNING] Defender signatures: 10 days old", "[INFO] Defender exclusions: 1 exclusion(s)", "Path: C:\\Temp\\odd",
            "[WARNING] Windows Firewall: Public profile is off", "[OK] Windows Firewall: Domain profile is on",
            "[WARNING] User Account Control: administrators are elevated without any prompt", "[WARNING] SmartScreen",
            "[WARNING] Guest account", "[WARNING] Automatic sign-in", "A password is stored in plain text",
            "[WARNING] Remote Desktop: on and network-level authentication is off", "[WARNING] SMB1", "[INFO] Secure Boot",
            "[OK] TPM", "[INFO] Memory integrity", "[INFO] Drive encryption", "[INFO] Everyday account", "WHAT TO FIX FIRST"
        })
            Assert.Contains(finding, output);
        Assert.False(output.Contains("SuperSecret123"), "The stored password must never be printed.");
    }

    [Test]
    public void A_third_party_antivirus_is_not_reported_as_missing_protection()
    {
        const string defenderOff = "function Get-MpComputerStatus { [pscustomobject]@{ AMServiceEnabled = $false; AntivirusEnabled = $false } }\n";

        string withOther = Run(SecurityActions.Page, "Windows security audit", moreStubs: defenderOff + "$stubAntivirus = @('Windows Defender', 'Other AV')\n");
        Assert.Contains("[INFO] Microsoft Defender: not active; another antivirus is registered: Other AV", withOther);
        Assert.False(withOther.Contains("[WARNING] Microsoft Defender"), withOther);

        string alone = Run(SecurityActions.Page, "Windows security audit", moreStubs: defenderOff);
        Assert.Contains("[WARNING] Microsoft Defender: antivirus is not active and no other antivirus is registered", alone);
    }

    [Test]
    public void A_long_term_servicing_edition_of_Windows_10_is_not_called_end_of_support()
    {
        const string ltsc = "$stubCaption = 'Microsoft Windows 10 Enterprise LTSC 2021'\n";
        string output = Run(SecurityActions.Page, "Windows security audit", moreStubs: ltsc);
        Assert.Contains("[INFO] Windows version: Windows 10 long-term servicing edition", output);
        Assert.False(output.Contains("reached end of support"), output);
    }

    [Test]
    public void The_Defender_summary_assesses_the_reported_state()
    {
        string output = Run(SecurityActions.Page, "Defender protection summary");
        Assert.Contains("[WARNING] Real-time protection is off", output);
        Assert.Contains("[WARNING] Tamper Protection is off", output);
        Assert.Contains("[WARNING] Signatures are 10 days old", output);
        Assert.Contains("no quick scan recorded", output);
    }

    [Test]
    public void Hardware_readings_are_calculated_from_what_Windows_reports()
    {
        string cpu = Run(HardwareActions.Page, "CPU usage and processor information");
        Assert.Contains("Test CPU 8-Core Processor", cpu);
        Assert.Contains("8 / 16", cpu);
        Assert.Contains("25.0 %", cpu);
        Assert.Contains("4,050 MHz", cpu);

        string ram = Run(HardwareActions.Page, "Memory (RAM) usage");
        Assert.Contains("8.0 GB of 16.0 GB (50 %)", ram);
        Assert.Contains("Module DIMM_B1: 8 GB DDR4, 3200 MHz", ram);

        string gpu = Run(HardwareActions.Page, "GPU usage and memory");
        // Two processes on the same 3D engine add up (30 + 25); the adapter shows its busiest engine.
        Assert.Contains("Adapter 0x00000000_0x0000AAAA: 55.0 %, dedicated video memory in use 2,048 MB", gpu);
        Assert.Contains("Adapter 0x00000000_0x0000BBBB: 5.0 %", gpu);

        string disk = Run(HardwareActions.Page, "Disk usage and free space");
        Assert.True(disk.IndexOf("C:", StringComparison.Ordinal) < disk.IndexOf("D:", StringComparison.Ordinal), "Drives are sorted.");
        Assert.Contains("50.0 GB free of 1,000.0 GB (95 % used)   LOW SPACE", disk);
        Assert.Contains("100.0 %", disk, "Busy time above 100 % is capped.");

        string temps = Run(HardwareActions.Page, "Temperatures");
        Assert.Contains("40.0 °C", temps);
        Assert.Contains("1 reading(s) were ignored", temps);
        Assert.False(temps.Contains("TZ01"), "An implausible reading must not be shown as a temperature.");
    }

    [Test]
    public void The_hardware_snapshot_runs_every_section_with_data()
    {
        string output = Run(HardwareActions.Page, "Hardware snapshot");
        foreach (string part in new[] { "25.0 %", "(50 %)", "0x0000AAAA", "LOW SPACE", "40.0 °C" })
            Assert.Contains(part, output);
    }

    [Test]
    public void NVIDIA_usage_and_temperature_come_from_nvidia_smi_when_present()
    {
        RequireUnixStandIns();
        WithStandIn(Path.Combine("NVIDIA Corporation", "NVSMI", "nvidia-smi.exe"), "#!/bin/sh\necho 'NVIDIA GeForce RTX 4070, 37, 61, 2048, 12282'\n", "ProgramFiles", env =>
        {
            string gpu = Run(HardwareActions.Page, "GPU usage and memory", env);
            Assert.True(Regex.IsMatch(gpu, @"GPU usage:\s+37\.0 %"), gpu);
            Assert.Contains("2,048 MB of 12,282 MB", gpu);
            Assert.Contains("61 °C (read from nvidia-smi)", Run(HardwareActions.Page, "Temperatures", env));
        });

        // A sensor the driver does not support is reported as unavailable, never as 0.
        WithStandIn(Path.Combine("NVIDIA Corporation", "NVSMI", "nvidia-smi.exe"), "#!/bin/sh\necho 'Old GPU, [N/A], [N/A], 10, 1024'\n", "ProgramFiles", env =>
        {
            string temps = Run(HardwareActions.Page, "Temperatures", env);
            Assert.Contains("GPU temperature (Old GPU):", temps);
            Assert.Contains("Unavailable (the driver reported no value)", temps);
        });
    }

    [Test]
    public void DirectX_details_are_read_from_the_dxdiag_report_which_is_then_deleted()
    {
        RequireUnixStandIns();
        // Stand-in dxdiag: arguments are /whql:off /x <report>. It also records the report path so the test can check it is gone.
        const string fake = """
            #!/bin/sh
            echo "$3" > "$0.lastreport"
            cat > "$3" <<'XML'
            <?xml version="1.0"?>
            <DxDiag><SystemInformation><DirectXVersion>DirectX 12</DirectXVersion></SystemInformation>
            <DisplayDevices><DisplayDevice><CardName>Test Card</CardName><FeatureLevels>12_2,12_1,11_0</FeatureLevels><DriverModel>WDDM 3.1</DriverModel></DisplayDevice></DisplayDevices></DxDiag>
            XML
            """;
        WithStandIn(Path.Combine("System32", "dxdiag.exe"), fake.Replace("\r\n", "\n") + "\n", "SystemRoot", env =>
        {
            string output = Run(GamingActions.Page, "DirectX information", env);
            Assert.Contains("DirectX 12", output);
            Assert.Contains("Display adapter: Test Card", output);
            Assert.Contains("12_2,12_1,11_0", output);
            Assert.Contains("WDDM 3.1", output);
            Assert.Contains("Unavailable (not in the dxdiag report)", output, "Missing fields are stated, not filled in.");

            string report = File.ReadAllText(Path.Combine(env["SystemRoot"]!, "System32", "dxdiag.exe.lastreport")).Trim();
            Assert.Contains("e4go-dxdiag-", report);
            Assert.False(File.Exists(report), "The temporary report must be deleted.");
        });
    }

    [Test]
    public void Every_catalog_command_fits_within_the_Windows_command_line_limit()
    {
        // CreateProcess allows 32,767 characters. Long PowerShell scripts are passed as one argument, so leave headroom for quoting.
        foreach (var action in ActionCatalog.Create().Values.SelectMany(a => a))
        {
            int length = action.AllSteps.Max(s => s.Command.Arguments.Sum(a => a.Length + 3));
            Assert.True(length < 28_000, $"'{action.Title}' is {length} characters long.");
        }
    }

    private static string Run(string page, string title, IDictionary<string, string?>? extra = null, string moreStubs = "")
    {
        PowerShellHost.RequireOrSkip();
        var environment = new Dictionary<string, string?> { ["USERDOMAIN"] = "TESTPC", ["USERNAME"] = "tester", ["SystemDrive"] = "C:" };
        foreach (var (key, value) in extra ?? new Dictionary<string, string?>()) environment[key] = value;

        var result = PowerShellHost.Run(new[] { "-NoLogo", "-NoProfile", "-NonInteractive", "-Command", Stubs + moreStubs + Script(Get(page, title)) },
            TimeSpan.FromSeconds(80), environment);
        Assert.False(result.TimedOut, $"'{title}' did not finish.");
        Assert.True(result.StdErr.Trim().Length == 0, $"'{title}' wrote raw errors: {result.StdErr}");
        return result.StdOut;
    }

    private static void RequireUnixStandIns()
    {
        PowerShellHost.RequireOrSkip();
        if (OperatingSystem.IsWindows())
            throw new SkipException("uses Unix-style stand-ins for Windows programs; on Windows the real programs run instead");
    }

    private static void WithStandIn(string relativePath, string shellScript, string variable, Action<Dictionary<string, string?>> test)
    {
        if (OperatingSystem.IsWindows()) return;
        string root = Path.Combine(Path.GetTempPath(), "e4go-standin-" + Guid.NewGuid().ToString("N"));
        try
        {
            string tool = Path.Combine(root, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(tool)!);
            File.WriteAllText(tool, shellScript);
            File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            test(new Dictionary<string, string?> { [variable] = root });
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }
}
