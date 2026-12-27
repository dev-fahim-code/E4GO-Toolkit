namespace E4GO.Core.Actions;

/// <summary>
/// Stage 7 - the "Hardware Monitor" page. Every check is a single, short reading taken when the user clicks it:
/// no timers, services or background sampling. Counters that need two readings take three, about 0.7 s apart.
/// Values come from Windows (CIM / WMI classes that are not translated, so they work on any Windows language) or
/// from NVIDIA's own nvidia-smi. Anything Windows cannot report is printed as "Unavailable (reason)", never guessed.
/// </summary>
public static class HardwareActions
{
    public const string Page = "Hardware Monitor";

    public static IEnumerable<ActionDefinition> Create()
    {
        yield return Check("Hardware snapshot",
            "One reading of CPU, memory, GPU, disks and temperatures. Takes a few seconds; nothing keeps running afterwards.",
            Snapshot, TimeSpan.FromSeconds(90));

        yield return Check("CPU usage and processor information",
            "Shows the processor model, cores, clock speed and how busy it is right now.",
            Cpu);

        yield return Check("Memory (RAM) usage",
            "Shows how much memory is used and free, and the installed memory modules.",
            Ram);

        yield return Check("GPU usage and memory",
            "Shows how busy each GPU is and how much video memory is in use, where Windows or the driver reports it.",
            Gpu);

        yield return Check("Disk usage and free space",
            "Shows free space on each drive and how busy the disks are right now.",
            Disk);

        yield return Check("Temperatures",
            "Shows GPU temperature where the driver reports it. Says clearly when a temperature is not available.",
            Temperatures);
    }

    private static ActionDefinition Check(string title, string description, string script, TimeSpan? timeout = null) =>
        ActionDefinition.ReadOnlyCheck(Page, title, description, script, timeout);

    internal static string Cpu => Helpers + CpuBody;
    internal static string Ram => Helpers + RamBody;
    internal static string Gpu => Helpers + GpuBody;
    internal static string Disk => Helpers + DiskBody;
    internal static string Temperatures => Helpers + TemperatureBody;
    internal static string Snapshot => Helpers + string.Join("\n''\n", new[] { CpuBody, RamBody, GpuBody, DiskBody, TemperatureBody });

    /// <summary>The shared helper functions every hardware script starts with (public so tests can call them).</summary>
    public static string Helpers => ScriptSnippets.Common + "\n" + HelperBody + "\n";

    private const string HelperBody = """
        # Counters such as "percent busy" are rates: they need a previous reading. This takes three readings about
        # 0.7 seconds apart and returns the rows of the last two. It runs once, when the user asks, and then ends.
        function Get-Samples([scriptblock]$read) {
            $result = [System.Collections.Generic.List[object]]::new()
            for ($i = 0; $i -lt 3; $i++) {
                $rows = @(& $read)
                if ($i -gt 0) { foreach ($row in $rows) { $result.Add($row) } }
                if ($i -lt 2) { [System.Threading.Thread]::Sleep(700) }
            }
            return $result.ToArray()
        }
        function Get-NvidiaSmiRows {
            # Only the two protected install locations are used, never a search of PATH.
            $paths = @()
            if ($env:SystemRoot) { $paths += (Join-Path $env:SystemRoot 'System32\nvidia-smi.exe') }
            if ($env:ProgramFiles) { $paths += (Join-Path $env:ProgramFiles 'NVIDIA Corporation\NVSMI\nvidia-smi.exe') }
            $exe = $paths | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
            if (-not $exe) { throw 'nvidia-smi was not found, so there is no NVIDIA driver tool on this PC' }
            $lines = @(& $exe '--query-gpu=name,utilization.gpu,temperature.gpu,memory.used,memory.total' '--format=csv,noheader,nounits')
            if ($LASTEXITCODE -ne 0) { throw ('nvidia-smi could not read the GPU: ' + ($lines -join ' ')) }
            foreach ($line in $lines) {
                $f = @($line -split ',' | ForEach-Object { $_.Trim() })
                if ($f.Count -ge 5) { [pscustomobject]@{ Name = $f[0]; Load = $f[1]; Temp = $f[2]; MemUsed = $f[3]; MemTotal = $f[4] } }
            }
        }
        function ConvertTo-SmiNumber([string]$text) {
            $value = 0.0
            if ([double]::TryParse($text, [System.Globalization.NumberStyles]::Float, [System.Globalization.CultureInfo]::InvariantCulture, [ref]$value)) { return $value }
            return $null
        }
        function Format-Percent($value) {
            if ($null -eq $value) { return $null }
            return '{0:N1} %' -f ([math]::Min(100, [double]$value))
        }
        """;

    private const string CpuBody = """
        '=== CPU ==='
        $cpus = @(Safe { Get-CimInstance -ClassName Win32_Processor })
        if ($cpus.Count -eq 0) { Say 'Processor' $null $script:why }
        $architectures = @{ 0 = 'x86'; 5 = 'ARM'; 9 = 'x64'; 12 = 'ARM64' }
        foreach ($cpu in $cpus) {
            Say 'Processor' (($cpu.Name -replace '\s+', ' ').Trim())
            Say '  Manufacturer' $cpu.Manufacturer
            Say '  Cores / logical processors' ('{0} / {1}' -f $cpu.NumberOfCores, $cpu.NumberOfLogicalProcessors)
            $max = $null
            if ($cpu.MaxClockSpeed) { $max = '{0:N0} MHz (rated, as reported by the firmware)' -f $cpu.MaxClockSpeed }
            Say '  Maximum clock' $max
            $l3 = $null
            if ($cpu.L3CacheSize) { $l3 = '{0:N0} KB' -f $cpu.L3CacheSize }
            Say '  L3 cache' $l3 'not reported'
            Say '  Architecture' $architectures[[int]$cpu.Architecture]
            Say '  Socket' $cpu.SocketDesignation
        }

        $samples = @(Safe { Get-Samples {
            $load = $null
            $mhz = $null
            try { $load = (Get-CimInstance -ClassName Win32_PerfFormattedData_PerfOS_Processor -Filter "Name='_Total'" -ErrorAction Stop).PercentProcessorTime } catch { }
            try { $mhz = (Get-CimInstance -ClassName Win32_PerfFormattedData_Counters_ProcessorInformation -Filter "Name='_Total'" -ErrorAction Stop).ProcessorFrequency } catch { }
            [pscustomobject]@{ Load = $load; Mhz = $mhz }
        } })
        $samplesWhy = $script:why
        $load = Get-Mean ($samples | ForEach-Object { $_.Load })
        $mhz = Get-Mean ($samples | ForEach-Object { $_.Mhz })
        $why = 'Windows did not provide this counter'
        if ($samplesWhy) { $why = $samplesWhy }
        Say 'CPU usage (about 1.4 s)' (Format-Percent $load) $why
        $mhzText = $null
        if ($mhz) { $mhzText = '{0:N0} MHz' -f $mhz }
        Say 'Current clock' $mhzText $why
        """;

    private const string RamBody = """
        '=== MEMORY (RAM) ==='
        $os = Safe { Get-CimInstance -ClassName Win32_OperatingSystem }
        if ($null -eq $os) {
            Say 'Memory' $null $script:why
        } else {
            $totalGb = [double]$os.TotalVisibleMemorySize / 1MB
            $freeGb = [double]$os.FreePhysicalMemory / 1MB
            $usedGb = $totalGb - $freeGb
            if ($totalGb -gt 0) {
                Say 'Used' ('{0:N1} GB of {1:N1} GB ({2:N0} %)' -f $usedGb, $totalGb, (100 * $usedGb / $totalGb))
                Say 'Available' ('{0:N1} GB' -f $freeGb)
            } else {
                Say 'Used' $null 'Windows reported no memory size'
            }
            $commitTotal = [double]$os.TotalVirtualMemorySize / 1MB
            $commitUsed = $commitTotal - ([double]$os.FreeVirtualMemory / 1MB)
            if ($commitTotal -gt 0) { Say 'Memory plus page file in use' ('{0:N1} GB of {1:N1} GB' -f $commitUsed, $commitTotal) }
        }
        $types = @{ 24 = 'DDR3'; 26 = 'DDR4'; 30 = 'LPDDR4'; 34 = 'DDR5'; 35 = 'LPDDR5' }
        $modules = @(Safe { Get-CimInstance -ClassName Win32_PhysicalMemory })
        $modulesWhy = $script:why
        if ($modules.Count -eq 0) {
            Say 'Memory modules' $null $(if ($modulesWhy) { $modulesWhy } else { 'not reported (some PCs and virtual machines do not expose them)' })
        }
        foreach ($module in $modules) {
            $speed = $module.ConfiguredClockSpeed
            if (-not $speed) { $speed = $module.Speed }
            $type = $types[[int]$module.SMBIOSMemoryType]
            if (-not $type) { $type = 'type code ' + $module.SMBIOSMemoryType }
            $speedText = 'speed not reported'
            if ($speed) { $speedText = "$speed MHz" }
            'Module {0}: {1:N0} GB {2}, {3}' -f $module.DeviceLocator, ([double]$module.Capacity / 1GB), $type, $speedText
        }
        """;

    private const string GpuBody = """
        '=== GPU ==='
        $adapters = @(Safe { Get-CimInstance -ClassName Win32_VideoController } | Where-Object { -not (Test-VirtualGpu $_.Name) })
        foreach ($adapter in $adapters) { 'Adapter: ' + $adapter.Name }
        if ($adapters.Count -eq 0) { Say 'Adapters' $null 'Windows reported no physical graphics adapter' }

        $nvidia = @(Safe { Get-NvidiaSmiRows })
        $nvidiaWhy = $script:why
        foreach ($row in $nvidia) {
            ''
            'NVIDIA (read from nvidia-smi, the driver''s own tool): ' + $row.Name
            Say '  GPU usage' (Format-Percent (ConvertTo-SmiNumber $row.Load)) 'the driver reported no value'
            $mem = $null
            $used = ConvertTo-SmiNumber $row.MemUsed
            $total = ConvertTo-SmiNumber $row.MemTotal
            if ($null -ne $used -and $null -ne $total) { $mem = '{0:N0} MB of {1:N0} MB' -f $used, $total }
            Say '  Video memory in use' $mem 'the driver reported no value'
        }

        $samples = @(Safe { Get-Samples {
            $engines = @(Get-CimInstance -ClassName Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine -ErrorAction Stop)
            $byEngine = @{}
            foreach ($engine in $engines) {
                if ($engine.Name -match 'luid_(0x[0-9A-Fa-f]+_0x[0-9A-Fa-f]+).*_eng_(\d+)_engtype_(.+)$') {
                    $key = $Matches[1] + '|' + $Matches[2] + '|' + $Matches[3]
                    $byEngine[$key] = [double]$byEngine[$key] + [double]$engine.UtilizationPercentage
                }
            }
            $byAdapter = @{}
            foreach ($key in $byEngine.Keys) {
                $adapterId = $key.Split('|')[0]
                if (-not $byAdapter.ContainsKey($adapterId) -or $byEngine[$key] -gt $byAdapter[$adapterId]) { $byAdapter[$adapterId] = $byEngine[$key] }
            }
            foreach ($adapterId in $byAdapter.Keys) { [pscustomobject]@{ Name = $adapterId; Busy = $byAdapter[$adapterId] } }
        } })
        $samplesWhy = $script:why
        $memory = @(Safe { Get-CimInstance -ClassName Win32_PerfFormattedData_GPUPerformanceCounters_GPUAdapterMemory -ErrorAction Stop })
        ''
        if ($samples.Count -eq 0) {
            $why = 'this Windows version or GPU driver does not provide the GPU performance counters'
            if ($samplesWhy) { $why = $samplesWhy }
            Say 'GPU usage (Windows counters)' $null $why
        } else {
            'GPU usage from Windows performance counters (busiest engine per adapter, about 1.4 s):'
            foreach ($group in ($samples | Group-Object Name)) {
                $busy = Get-Mean ($group.Group | ForEach-Object { $_.Busy })
                $line = '  Adapter {0}: {1}' -f $group.Name, (Format-Percent $busy)
                $mem = @($memory | Where-Object { $_.Name -like ('*' + $group.Name + '*') } | Select-Object -First 1)
                if ($mem.Count -gt 0) { $line += ', dedicated video memory in use {0:N0} MB' -f ([double]$mem[0].DedicatedUsage / 1MB) }
                $line
            }
            '  Windows names GPUs by an internal ID, not by model. With one GPU the line above is it; with several, the one using'
            '  dedicated video memory is usually the discrete card.'
        }
        if ($nvidia.Count -eq 0 -and $samples.Count -eq 0) {
            ''
            'No GPU usage could be read on this PC.'
        }
        if ($nvidia.Count -eq 0 -and $nvidiaWhy -and ($adapters | Where-Object { (Get-GpuVendor $_.PNPDeviceID $_.Name) -eq 'NVIDIA' })) {
            'NVIDIA tool: ' + $nvidiaWhy
        }
        """;

    private const string DiskBody = """
        '=== DISKS ==='
        $drives = @(Safe { Get-CimInstance -ClassName Win32_LogicalDisk -Filter 'DriveType=3' })
        if ($drives.Count -eq 0) {
            Say 'Drives' $null $(if ($script:why) { $script:why } else { 'Windows reported no fixed drives' })
        }
        foreach ($drive in ($drives | Sort-Object DeviceID)) {
            $size = [double]$drive.Size
            $free = [double]$drive.FreeSpace
            if ($size -le 0) { '{0,-6}size not reported' -f $drive.DeviceID; continue }
            $freePercent = 100 * $free / $size
            $note = ''
            if ($freePercent -lt 10 -or $free -lt 10GB) { $note = '   LOW SPACE: games and Windows updates may fail to install' }
            '{0,-6}{1,8:N1} GB free of {2:N1} GB ({3:N0} % used){4}' -f $drive.DeviceID, ($free / 1GB), ($size / 1GB), (100 - $freePercent), $note
        }

        $samples = @(Safe { Get-Samples {
            Get-CimInstance -ClassName Win32_PerfFormattedData_PerfDisk_PhysicalDisk -ErrorAction Stop |
                ForEach-Object { [pscustomobject]@{ Name = $_.Name; Busy = $_.PercentDiskTime; Read = $_.DiskReadBytesPersec; Write = $_.DiskWriteBytesPersec } }
        } })
        $samplesWhy = $script:why
        ''
        if ($samples.Count -eq 0) {
            $why = 'Windows did not provide the disk counters'
            if ($samplesWhy) { $why = $samplesWhy }
            Say 'Disk activity' $null $why
        } else {
            'Disk activity (average over about 1.4 s):'
            foreach ($group in ($samples | Group-Object Name | Sort-Object Name)) {
                $busy = Get-Mean ($group.Group | ForEach-Object { $_.Busy })
                $read = Get-Mean ($group.Group | ForEach-Object { $_.Read })
                $write = Get-Mean ($group.Group | ForEach-Object { $_.Write })
                '  {0,-12}{1,9}   read {2,7:N1} MB/s   write {3,7:N1} MB/s' -f $group.Name, (Format-Percent $busy), ($read / 1MB), ($write / 1MB)
            }
        }
        ''
        'For drive health and SMART status use "Disk health" on the Disk & Storage page.'
        """;

    private const string TemperatureBody = """
        '=== TEMPERATURES ==='
        Say 'CPU temperature' $null 'Windows has no standard CPU temperature sensor, and E4GO installs no driver to read one; use your motherboard or CPU maker''s tool'

        $nvidia = @(Safe { Get-NvidiaSmiRows })
        $nvidiaWhy = $script:why
        $gpus = @(Safe { Get-CimInstance -ClassName Win32_VideoController } | Where-Object { -not (Test-VirtualGpu $_.Name) })
        if ($nvidia.Count -gt 0) {
            foreach ($row in $nvidia) {
                $temp = ConvertTo-SmiNumber $row.Temp
                $text = $null
                if (Test-PlausibleCelsius $temp) { $text = '{0:N0} °C (read from nvidia-smi)' -f $temp }
                Say ('GPU temperature (' + $row.Name + ')') $text 'the driver reported no value'
            }
        } else {
            $vendors = @($gpus | ForEach-Object { Get-GpuVendor $_.PNPDeviceID $_.Name } | Sort-Object -Unique)
            if ($vendors -contains 'NVIDIA') {
                Say 'GPU temperature' $null ('NVIDIA tool not usable: ' + $nvidiaWhy)
            } elseif ($vendors.Count -gt 0) {
                Say 'GPU temperature' $null ('Windows does not expose it for ' + ($vendors -join ' / ') + ' GPUs; use the vendor''s own software (AMD Software, Intel Graphics Software)')
            } else {
                Say 'GPU temperature' $null 'no graphics adapter was detected'
            }
        }

        ''
        'System thermal zones (reported by the PC''s firmware; usually a motherboard or case sensor, NOT the CPU core):'
        $zones = @()
        $zoneRows = @(Safe { Get-CimInstance -ClassName Win32_PerfFormattedData_Counters_ThermalZoneInformation -ErrorAction Stop })
        foreach ($zone in $zoneRows) {
            $tenths = $null
            if ($zone.HighPrecisionTemperature) { $tenths = [double]$zone.HighPrecisionTemperature }
            elseif ($zone.Temperature) { $tenths = [double]$zone.Temperature * 10 }
            if ($null -ne $tenths) { $zones += [pscustomobject]@{ Name = $zone.Name; Celsius = (ConvertFrom-DeciKelvin $tenths) } }
        }
        if ($zones.Count -eq 0) {
            $acpi = @(Safe { Get-CimInstance -Namespace root/wmi -ClassName MSAcpi_ThermalZoneTemperature -ErrorAction Stop })
            foreach ($zone in $acpi) { $zones += [pscustomobject]@{ Name = $zone.InstanceName; Celsius = (ConvertFrom-DeciKelvin ([double]$zone.CurrentTemperature)) } }
        }
        $usable = @($zones | Where-Object { Test-PlausibleCelsius $_.Celsius })
        if ($usable.Count -eq 0) {
            Say '  Thermal zones' $null 'this PC does not expose them to Windows, or administrator rights are needed'
        } else {
            foreach ($zone in $usable) { '  {0,-28}{1:N1} °C' -f $zone.Name, $zone.Celsius }
            '  If these values never change between checks, the firmware is reporting a fixed placeholder and they mean nothing.'
        }
        if ($zones.Count -gt $usable.Count) { '  ' + ($zones.Count - $usable.Count) + ' reading(s) were ignored because they were not a plausible temperature.' }
        """;
}
