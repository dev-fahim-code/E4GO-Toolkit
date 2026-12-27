namespace E4GO.Core.Actions;

/// <summary>
/// Stage 7 - security, for the "Security &amp; Defender" page. The summary and the audit only read. The scan actions
/// ask Microsoft Defender to scan and never change a setting. Nothing here turns protection off, edits a policy,
/// or changes a firewall or Defender preference: the audit only tells the user what to review in Windows Security.
/// </summary>
public static class SecurityActions
{
    public const string Page = "Security & Defender";

    public static IEnumerable<ActionDefinition> Create()
    {
        yield return ActionDefinition.ReadOnlyCheck(Page, "Defender protection summary",
            "Shows whether Microsoft Defender is active, its protection switches, signature age, versions and last scans, with plain advice.",
            DefenderSummary);

        yield return ActionDefinition.ReadOnlyCheck(Page, "Windows security audit",
            "Checks common weak spots (antivirus, firewall, UAC, SmartScreen, accounts, Remote Desktop, SMB1, encryption, updates) and lists safe recommendations. Changes nothing.",
            SecurityAudit, TimeSpan.FromSeconds(120));

        yield return ActionDefinition.Change(
            Page, "Defender quick scan",
            "Asks Microsoft Defender to run a quick scan of the places malware usually hides. Takes a few minutes.",
            "Starts a Microsoft Defender quick scan. Defender does the scanning and follows its own settings for what it finds: it may quarantine or remove files it " +
            "considers malicious. The scan uses some CPU and disk while it runs. E4GO changes no Defender setting. Cancel closes E4GO's connection to the scan, but " +
            "Windows may keep scanning in the background; use 'Stop a running Defender scan' to end it.",
            CommandSpec.PowerShell(ScanScript(scanType: 1, label: "quick")),
            requiresAdmin: true);

        yield return ActionDefinition.Change(
            Page, "Defender full scan",
            "Asks Microsoft Defender to scan every file on the PC. Thorough, but it can take an hour or more.",
            "Starts a Microsoft Defender full scan of all files. This can take an hour or more and noticeably slows the PC meanwhile. Defender follows its own settings for " +
            "what it finds: it may quarantine or remove files it considers malicious. E4GO changes no Defender setting. Cancel closes E4GO's connection to the scan, but " +
            "Windows may keep scanning in the background; use 'Stop a running Defender scan' to end it.",
            CommandSpec.PowerShell(ScanScript(scanType: 2, label: "full")),
            requiresAdmin: true);

        yield return ActionDefinition.Change(
            Page, "Stop a running Defender scan",
            "Stops a quick or full Defender scan that is still running. Real-time protection is not affected.",
            "Asks Microsoft Defender to cancel the quick or full scan that is running now (MpCmdRun -Scan -Cancel). Real-time protection and every Defender setting stay as they are. " +
            "If no scan is running, nothing happens.",
            CommandSpec.PowerShell(StopScanScript),
            requiresAdmin: true);
    }

    internal static string DefenderSummary => ScriptSnippets.Common + "\n" + DefenderSummaryBody;
    internal static string SecurityAudit => ScriptSnippets.Common + "\n" + SecurityAuditBody;
    internal static string ScanScript(int scanType, string label) =>
        ScanTemplate.Replace("@@TYPE@@", scanType.ToString(), StringComparison.Ordinal).Replace("@@LABEL@@", label, StringComparison.Ordinal);
    internal static string StopScanScript => StopScanBody;

    private const string DefenderSummaryBody = """
        function Format-OnOff($value) {
            if ($null -eq $value) { return $null }
            if ($value) { return 'On' }
            return 'Off'
        }
        function Format-Scan($endTime) {
            if ($null -eq $endTime) { return $null }
            return '{0} ({1} days ago)' -f ([DateTime]$endTime).ToString('yyyy-MM-dd HH:mm'), (Get-AgeDays $endTime)
        }

        '=== MICROSOFT DEFENDER ==='
        $s = Safe { Get-MpComputerStatus }
        $statusWhy = $script:why
        if ($null -ne $s) {
            Say 'Antivirus service' (Format-OnOff $s.AMServiceEnabled)
            Say 'Antivirus protection' (Format-OnOff $s.AntivirusEnabled)
            Say 'Running mode' $s.AMRunningMode
            Say 'Real-time protection' (Format-OnOff $s.RealTimeProtectionEnabled)
            Say 'Behavior monitoring' (Format-OnOff $s.BehaviorMonitorEnabled)
            Say 'Download and file scanning' (Format-OnOff $s.IoavProtectionEnabled)
            Say 'Network inspection' (Format-OnOff $s.NISEnabled)
            Say 'Tamper Protection' (Format-OnOff $s.IsTamperProtected)
            Say 'Product version' $s.AMProductVersion
            Say 'Engine version' $s.AMEngineVersion
            Say 'Signature version' $s.AntivirusSignatureVersion
            Say 'Signatures updated' (Format-Scan $s.AntivirusSignatureLastUpdated)
            Say 'Last quick scan' (Format-Scan $s.QuickScanEndTime) 'no quick scan recorded'
            Say 'Last full scan' (Format-Scan $s.FullScanEndTime) 'no full scan recorded'
        } else {
            'Microsoft Defender status could not be read: ' + $statusWhy
            'Defender may be removed or replaced by another antivirus, or this PC may not support the query.'
        }

        ''
        '=== SECURITY PRODUCTS REGISTERED WITH WINDOWS ==='
        $products = @(Safe { Get-CimInstance -Namespace root/SecurityCenter2 -ClassName AntiVirusProduct } | ForEach-Object { $_.displayName } | Sort-Object -Unique)
        $productsWhy = $script:why
        if ($products.Count -gt 0) { foreach ($name in $products) { '  - ' + $name } } else { Say 'Antivirus products' $null $(if ($productsWhy) { $productsWhy } else { 'none registered' }) }

        ''
        '=== ASSESSMENT ==='
        if ($null -eq $s) {
            '[UNKNOWN] Defender could not be assessed. Open Windows Security > Virus & threat protection to see what protects this PC.'
            exit 1
        }
        if (-not ($s.AMServiceEnabled -and $s.AntivirusEnabled)) {
            '[WARNING] Microsoft Defender Antivirus is not active. If another antivirus is installed and up to date that is normal.'
            '          If not, open Windows Security > Virus & threat protection so this PC is not left unprotected. E4GO will not change it for you.'
        } elseif ($s.AMRunningMode -and $s.AMRunningMode -ne 'Normal') {
            '[INFO] Defender is in ' + $s.AMRunningMode + ' mode, which usually means another antivirus is the main one.'
        } else {
            if ($s.RealTimeProtectionEnabled) { '[OK] Real-time protection is on.' }
            else { '[WARNING] Real-time protection is off. Review it in Windows Security > Virus & threat protection > Manage settings.' }
            if ($null -eq $s.IsTamperProtected) { '[INFO] Tamper Protection state was not reported by this Windows version.' }
            elseif ($s.IsTamperProtected) { '[OK] Tamper Protection is on, so other programs cannot quietly switch Defender off.' }
            else { '[WARNING] Tamper Protection is off. Turn it on in Windows Security > Virus & threat protection > Manage settings.' }
            $age = $s.AntivirusSignatureAge
            if ($null -eq $age) { '[INFO] Signature age was not reported.' }
            elseif ($age -le 3) { "[OK] Signatures are current ($age days old)." }
            else { "[WARNING] Signatures are $age days old. Check for updates in Windows Security > Virus & threat protection > Protection updates." }
            if ($null -eq $s.FullScanEndTime -and $null -eq $s.QuickScanEndTime) { '[INFO] No scan is recorded. Run a quick scan from this page when convenient.' }
        }
        if ($products.Count -gt 1) {
            '[INFO] More than one security product is registered. Running two real-time antivirus programs can slow the PC and cause conflicts; keep one active.'
        }
        ''
        'E4GO only reads these values. It never turns Defender or any protection off, and it does not change settings.'
        """;

    private const string SecurityAuditBody = """
        $script:counts = @{ OK = 0; WARNING = 0; INFO = 0; UNKNOWN = 0 }
        $script:fixFirst = [System.Collections.Generic.List[string]]::new()
        $script:consider = [System.Collections.Generic.List[string]]::new()
        function Report([string]$level, [string]$area, [string]$text, [string]$advice = '') {
            $script:counts[$level]++
            '[{0}] {1}: {2}' -f $level, $area, $text
            if ($advice -and $level -eq 'WARNING') { $script:fixFirst.Add($area + ' - ' + $advice) }
            if ($advice -and $level -eq 'INFO') { $script:consider.Add($area + ' - ' + $advice) }
        }

        $isAdmin = [bool](Safe { ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator) })
        '=== WINDOWS SECURITY AUDIT ==='
        'Administrator rights: ' + $(if ($isAdmin) { 'yes' } else { 'no (a few checks below need them and will say so)' })

        ''
        '-- Windows --'
        $os = Safe { Get-CimInstance -ClassName Win32_OperatingSystem }
        if ($os) {
            $build = [int]$os.BuildNumber
            if ($build -lt 22000 -and $os.Caption -match 'LTSC|LTSB') {
                Report 'INFO' 'Windows version' "Windows 10 long-term servicing edition (build $build)." 'Long-term servicing editions have their own end-of-support dates; check Microsoft''s lifecycle page for yours.'
            } elseif ($build -lt 22000) {
                Report 'WARNING' 'Windows version' "Windows 10 (build $build) reached end of support on 14 October 2025 and no longer gets regular security updates." 'Move to Windows 11 if this PC supports it (Windows Settings > Windows Update), or read Microsoft''s information on Extended Security Updates.'
            } else {
                Report 'INFO' 'Windows version' "Windows 11 (build $build)." 'Keep installing Windows updates (Windows Settings > Windows Update); each Windows 11 version has its own end-of-support date.'
            }
        } else {
            Report 'UNKNOWN' 'Windows version' ('could not be read: ' + $script:why)
        }
        $wuStart = Safe { (Get-Service -Name wuauserv -ErrorAction Stop).StartType }
        $wuWhy = $script:why
        $noAuto = Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' 'NoAutoUpdate'
        if ("$wuStart" -eq 'Disabled' -or "$noAuto" -eq '1') {
            Report 'WARNING' 'Windows Update' 'automatic updates are disabled (service or policy).' 'Re-allow updates in Windows Settings > Windows Update. Unpatched Windows is the most common way PCs get infected.'
        } elseif ($null -ne $wuStart) {
            Report 'OK' 'Windows Update' 'the update service is not disabled.'
        } else {
            Report 'UNKNOWN' 'Windows Update' ('service state could not be read: ' + $wuWhy)
        }

        ''
        '-- Antivirus --'
        $products = @(Safe { Get-CimInstance -Namespace root/SecurityCenter2 -ClassName AntiVirusProduct } | ForEach-Object { $_.displayName } | Sort-Object -Unique)
        $otherAntivirus = @($products | Where-Object { $_ -notmatch 'Windows Defender|Microsoft Defender' })
        $mp = Safe { Get-MpComputerStatus }
        $mpWhy = $script:why
        if ($null -eq $mp) {
            Report 'UNKNOWN' 'Microsoft Defender' ('status could not be read: ' + $mpWhy)
        } elseif (-not ($mp.AMServiceEnabled -and $mp.AntivirusEnabled)) {
            if ($otherAntivirus.Count -gt 0) {
                Report 'INFO' 'Microsoft Defender' ('not active; another antivirus is registered: ' + ($otherAntivirus -join ', ') + '.') 'Check in that program that protection is on and up to date.'
            } else {
                Report 'WARNING' 'Microsoft Defender' 'antivirus is not active and no other antivirus is registered.' 'Open Windows Security > Virus & threat protection and make sure exactly one antivirus is active and up to date.'
            }
        } else {
            $normal = (-not $mp.AMRunningMode) -or ($mp.AMRunningMode -eq 'Normal')
            if (-not $normal) {
                Report 'INFO' 'Microsoft Defender' ('running in ' + $mp.AMRunningMode + ' mode (another antivirus is probably the main one).')
            } else {
                Report 'OK' 'Microsoft Defender' 'antivirus is active.'
                if ($mp.RealTimeProtectionEnabled) { Report 'OK' 'Real-time protection' 'on.' }
                else { Report 'WARNING' 'Real-time protection' 'off.' 'Turn it on in Windows Security > Virus & threat protection > Manage settings.' }
                if ($null -eq $mp.IsTamperProtected) { Report 'UNKNOWN' 'Tamper Protection' 'not reported by this Windows version.' }
                elseif ($mp.IsTamperProtected) { Report 'OK' 'Tamper Protection' 'on.' }
                else { Report 'WARNING' 'Tamper Protection' 'off, so other programs could switch Defender off.' 'Turn it on in Windows Security > Virus & threat protection > Manage settings.' }
                $age = $mp.AntivirusSignatureAge
                if ($null -eq $age) { Report 'UNKNOWN' 'Defender signatures' 'age not reported.' }
                elseif ($age -le 3) { Report 'OK' 'Defender signatures' "current ($age days old)." }
                else { Report 'WARNING' 'Defender signatures' "$age days old." 'Check for updates in Windows Security > Virus & threat protection > Protection updates.' }

                $pref = Safe { Get-MpPreference }
                if ($null -ne $pref) {
                    if ("$($pref.MAPSReporting)" -eq '0') { Report 'INFO' 'Cloud-delivered protection' 'off.' 'Turn it on in Windows Security > Virus & threat protection > Manage settings; it catches new threats faster.' }
                    if ("$($pref.PUAProtection)" -eq '0') { Report 'INFO' 'Unwanted app blocking' 'off.' 'Consider turning on Potentially unwanted app blocking in Windows Security > App & browser control > Reputation-based protection.' }
                    $listed = @()
                    $hidden = $false
                    foreach ($property in 'ExclusionPath', 'ExclusionExtension', 'ExclusionProcess') {
                        $values = @($pref.$property | Where-Object { $_ })
                        if ($values.Count -eq 1 -and "$($values[0])" -match '^N/A') { $hidden = $true }
                        else { foreach ($value in $values) { $listed += ($property -replace '^Exclusion', '') + ': ' + $value } }
                    }
                    if ($hidden) { Report 'UNKNOWN' 'Defender exclusions' 'administrator rights are needed to read them.' }
                    elseif ($listed.Count -gt 0) {
                        Report 'INFO' 'Defender exclusions' ("$($listed.Count) exclusion(s) hide files from scanning.") 'Remove any exclusion you do not recognise in Windows Security > Virus & threat protection > Manage settings > Exclusions; malware sometimes adds its own.'
                        foreach ($entry in $listed) { '       ' + $entry }
                    } else {
                        Report 'OK' 'Defender exclusions' 'none.'
                    }
                }
            }
        }
        if ($products.Count -gt 1) { Report 'INFO' 'Security products' ('several antivirus products are registered: ' + ($products -join ', ') + '.') 'Keep one real-time antivirus active; two together slow the PC and conflict.' }

        ''
        '-- Firewall and app protection --'
        $profiles = @(Safe { Get-NetFirewallProfile })
        if ($profiles.Count -eq 0) { Report 'UNKNOWN' 'Windows Firewall' ('could not be read: ' + $script:why) }
        foreach ($fw in $profiles) {
            if ("$($fw.Enabled)" -ne 'True') { Report 'WARNING' 'Windows Firewall' "$($fw.Name) profile is off." 'Turn the firewall on in Windows Security > Firewall & network protection.' }
            elseif ("$($fw.DefaultInboundAction)" -eq 'Allow') { Report 'WARNING' 'Windows Firewall' "$($fw.Name) profile allows inbound connections by default." 'Review the firewall in Windows Security > Firewall & network protection.' }
            else { Report 'OK' 'Windows Firewall' "$($fw.Name) profile is on." }
        }
        $policies = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System'
        $lua = Get-RegValue $policies 'EnableLUA'
        $consent = Get-RegValue $policies 'ConsentPromptBehaviorAdmin'
        if ("$lua" -eq '0') { Report 'WARNING' 'User Account Control' 'off.' 'Turn UAC back on in Windows Settings (search for "Change User Account Control settings"), then restart.' }
        elseif ("$consent" -eq '0') { Report 'WARNING' 'User Account Control' 'administrators are elevated without any prompt.' 'Raise the UAC level in Windows Settings (search for "Change User Account Control settings").' }
        elseif ($null -eq $lua) { Report 'UNKNOWN' 'User Account Control' 'setting could not be read.' }
        else { Report 'OK' 'User Account Control' 'on.' }
        $smartScreen = Get-RegValue 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer' 'SmartScreenEnabled'
        $smartPolicy = Get-RegValue 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'EnableSmartScreen'
        if ("$smartScreen" -eq 'Off' -or "$smartPolicy" -eq '0') { Report 'WARNING' 'SmartScreen' 'off.' 'Turn on Check apps and files in Windows Security > App & browser control > Reputation-based protection.' }
        elseif ($null -eq $smartScreen -and $null -eq $smartPolicy) { Report 'INFO' 'SmartScreen' 'no explicit setting, so the Windows default applies.' }
        else { Report 'OK' 'SmartScreen' 'on.' }

        ''
        '-- Accounts and remote access --'
        $guest = Safe { Get-LocalUser | Where-Object { $_.SID.Value -like '*-501' } | Select-Object -First 1 }
        if ($guest) {
            if ($guest.Enabled) { Report 'WARNING' 'Guest account' 'enabled.' 'Disable the built-in Guest account unless you need it (Computer Management > Local Users and Groups).' }
            else { Report 'OK' 'Guest account' 'disabled.' }
        } else {
            Report 'UNKNOWN' 'Guest account' ('could not be read: ' + $script:why)
        }
        $winlogon = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon'
        $autoLogon = Get-RegValue $winlogon 'AutoAdminLogon'
        $passwordStored = $null -ne (Get-RegValue $winlogon 'DefaultPassword')
        if ("$autoLogon" -eq '1') {
            $extra = ''
            if ($passwordStored) { $extra = ' A password is stored in plain text in the registry.' }
            Report 'WARNING' 'Automatic sign-in' ('on, so anyone who turns on this PC gets in.' + $extra) 'Turn it off: run netplwiz and tick "Users must enter a user name and password", or use Windows Settings > Accounts > Sign-in options.'
        } else {
            Report 'OK' 'Automatic sign-in' 'off.'
        }
        $admins = @(Safe { Get-LocalGroupMember -SID 'S-1-5-32-544' })
        $me = $env:USERDOMAIN + '\' + $env:USERNAME
        if ($admins.Count -gt 0 -and @($admins | Where-Object { $_.Name -eq $me }).Count -gt 0) {
            Report 'INFO' 'Everyday account' 'your account is an administrator.' 'A standard account for daily use limits the damage malware can do; keep a separate administrator account for changes.'
        }
        $rdp = Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Terminal Server' 'fDenyTSConnections'
        if ("$rdp" -eq '0') {
            $nla = Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\Terminal Server\WinStations\RDP-Tcp' 'UserAuthentication'
            if ("$nla" -eq '0') { Report 'WARNING' 'Remote Desktop' 'on and network-level authentication is off.' 'If you do not use Remote Desktop, turn it off in Windows Settings > System > Remote Desktop; otherwise require network-level authentication.' }
            else { Report 'WARNING' 'Remote Desktop' 'on.' 'If you do not use Remote Desktop, turn it off in Windows Settings > System > Remote Desktop. Never expose it directly to the internet.' }
        } elseif ("$rdp" -eq '1') {
            Report 'OK' 'Remote Desktop' 'off.'
        }
        $smb = Safe { Get-SmbServerConfiguration }
        if ($null -ne $smb) {
            if ($smb.EnableSMB1Protocol) { Report 'WARNING' 'SMB1' 'the old, insecure SMB1 file-sharing protocol is on.' 'Turn off "SMB 1.0/CIFS File Sharing Support" in Windows Features unless an old device needs it.' }
            else { Report 'OK' 'SMB1' 'off.' }
        } else {
            Report 'UNKNOWN' 'SMB1' ('could not be read (administrator rights are usually needed): ' + $script:why)
        }

        ''
        '-- Device protection --'
        $secureBoot = Safe { Confirm-SecureBootUEFI }
        if ($null -eq $secureBoot) { Report 'UNKNOWN' 'Secure Boot' ('could not be read (legacy BIOS mode, or administrator rights are needed): ' + $script:why) }
        elseif ($secureBoot) { Report 'OK' 'Secure Boot' 'on.' }
        else { Report 'INFO' 'Secure Boot' 'off.' 'Secure Boot protects the boot process, and some anti-cheat software requires it. Turn it on in the PC firmware (UEFI) settings if your setup allows.' }
        $tpm = Safe { Get-Tpm }
        if ($null -eq $tpm) { Report 'UNKNOWN' 'TPM' ('could not be read: ' + $script:why) }
        elseif ($tpm.TpmPresent -and $tpm.TpmReady) { Report 'OK' 'TPM' 'present and ready.' }
        elseif ($tpm.TpmPresent) { Report 'INFO' 'TPM' 'present but not ready.' 'Open tpm.msc to see its status, or check the PC firmware settings.' }
        else { Report 'INFO' 'TPM' 'not found.' 'Windows 11 needs a TPM 2.0 (often called fTPM or PTT in the PC firmware settings).' }
        $hvci = Get-RegValue 'HKLM:\SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity' 'Enabled'
        if ("$hvci" -eq '1') { Report 'OK' 'Memory integrity' 'on.' }
        elseif ("$hvci" -eq '0') { Report 'INFO' 'Memory integrity' 'off.' 'Memory integrity (Windows Security > Device security > Core isolation) blocks a class of attacks. Some people turn it off for a small speed gain; leaving it on is safer.' }
        else { Report 'INFO' 'Memory integrity' 'no explicit setting.' }
        $drive = $env:SystemDrive
        $bitLocker = Safe { Get-BitLockerVolume -MountPoint $drive }
        if ($null -eq $bitLocker) { Report 'UNKNOWN' 'Drive encryption' ('could not be read (administrator rights are needed, and BitLocker is not in Windows Home): ' + $script:why) }
        elseif ("$($bitLocker.ProtectionStatus)" -match '^(On|1)$') { Report 'OK' 'Drive encryption' 'BitLocker protects the system drive.' }
        else { Report 'INFO' 'Drive encryption' 'the system drive is not encrypted.' 'On a laptop, encrypting the drive (BitLocker or device encryption in Windows Settings > Privacy & security) protects your files if it is lost. Back up the recovery key first.' }

        ''
        '=== SUMMARY ==='
        '{0} OK, {1} warning(s), {2} to consider, {3} could not be checked.' -f $script:counts.OK, $script:counts.WARNING, $script:counts.INFO, $script:counts.UNKNOWN
        if ($script:fixFirst.Count -gt 0) {
            ''
            'WHAT TO FIX FIRST (nothing has been changed for you)'
            $i = 0
            foreach ($item in $script:fixFirst) { $i++; "  $i. $item" }
        }
        if ($script:consider.Count -gt 0) {
            ''
            'WORTH CONSIDERING'
            foreach ($item in $script:consider) { '  - ' + $item }
        }
        ''
        'E4GO only reads these settings. It never changes security settings or turns protection off.'
        'This is a configuration check, not a malware scan: a clean result does not prove the PC is free of malware, and a warning is not proof of infection.'
        'Use "Defender quick scan" to look for malware.'
        """;

    private const string ScanTemplate = """
        $ErrorActionPreference = 'Stop'
        $mp = $null
        if ($env:ProgramFiles) { $mp = Join-Path $env:ProgramFiles 'Windows Defender\MpCmdRun.exe' }
        if (-not $mp -or -not (Test-Path -LiteralPath $mp)) {
            'Microsoft Defender''s scan tool (MpCmdRun.exe) was not found, so no scan was started.'
            exit 1
        }
        $status = $null
        try { $status = Get-MpComputerStatus } catch { }
        if ($status -and (-not $status.AMServiceEnabled -or -not $status.AntivirusEnabled)) {
            'Microsoft Defender Antivirus is not the active antivirus on this PC (it is off, or another product is in charge), so no Defender scan was started.'
            'E4GO never turns Defender or other protection on or off. Use the antivirus program that protects this PC.'
            exit 1
        }

        $started = Get-Date
        'Starting a @@LABEL@@ scan with Microsoft Defender at ' + $started.ToString('HH:mm:ss') + '. Defender does the scanning and follows its own settings.'
        & $mp -Scan -ScanType @@TYPE@@
        $code = $LASTEXITCODE
        ''

        $names = @{}
        try { foreach ($threat in @(Get-MpThreat)) { $names[[string]$threat.ThreatID] = $threat.ThreatName } } catch { }
        $found = @()
        try { $found = @(Get-MpThreatDetection | Where-Object { $_.InitialDetectionTime -ge $started }) } catch { }
        if ($found.Count -gt 0) {
            'Defender reported {0} detection(s) during this scan:' -f $found.Count
            foreach ($detection in $found) {
                $name = $names[[string]$detection.ThreatID]
                if (-not $name) { $name = 'threat ' + $detection.ThreatID }
                '  - {0}: {1}' -f $name, (@($detection.Resources) -join '; ')
            }
            'Review them and choose what to do in Windows Security > Virus & threat protection > Protection history. E4GO does not delete or restore anything.'
            exit 0
        }
        if ($code -eq 0) {
            'Scan finished. Defender reported no threats.'
            exit 0
        }
        'The scan did not finish normally (exit code {0}). You can try again or run the scan from Windows Security.' -f $code
        # MpCmdRun also uses 2 for "found something it could not remove", so it must not read as harmless.
        if ($code -eq 2) { 'This can also mean Defender found a threat it could not remove: check Windows Security > Virus & threat protection > Protection history.' }
        exit 1
        """;

    private const string StopScanBody = """
        $ErrorActionPreference = 'Stop'
        $mp = $null
        if ($env:ProgramFiles) { $mp = Join-Path $env:ProgramFiles 'Windows Defender\MpCmdRun.exe' }
        if (-not $mp -or -not (Test-Path -LiteralPath $mp)) {
            'Microsoft Defender''s scan tool (MpCmdRun.exe) was not found, so there is nothing to stop.'
            exit 1
        }
        $lines = @(& $mp -Scan -Cancel)
        $code = $LASTEXITCODE
        $lines
        if ($code -eq 0) { exit 0 }
        'Defender returned exit code {0}. If no scan was running, that is expected. Real-time protection was not touched.' -f $code
        exit $code
        """;
}
