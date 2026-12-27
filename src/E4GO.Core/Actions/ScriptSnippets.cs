namespace E4GO.Core.Actions;

/// <summary>
/// PowerShell helpers that the gaming, security and hardware scripts start with. They are kept here, as one
/// string, so tests can load exactly the text the app runs and call the pure functions with sample values.
/// Read-only rules apply: no cmdlet that changes anything (a test checks every read-only script).
/// </summary>
public static class ScriptSnippets
{
    /// <summary>
    /// Safe runs a block and turns any error into <c>$script:why</c> instead of a red error, so a PC that
    /// lacks a feature (older Windows, another vendor's driver, no administrator rights) gets a clear
    /// "Unavailable" line. Say prints one aligned "Label: value" line and states plainly when there is no value.
    /// </summary>
    public const string Common = """
        $ErrorActionPreference = 'Stop'
        $script:why = ''
        function Safe([scriptblock]$block) {
            $script:why = ''
            try { & $block } catch {
                if ($_.Exception -is [System.Management.Automation.CommandNotFoundException]) {
                    # Typical on Windows Home or trimmed installs: the module that answers this question is not there.
                    $script:why = 'this PC does not have the ' + $_.Exception.CommandName + ' command'
                } else {
                    $script:why = ($_.Exception.Message -split "`r?`n")[0].Trim()
                }
            }
        }
        function Get-RegValue([string]$path, [string]$name) {
            $item = Safe { Get-ItemProperty -LiteralPath $path -Name $name -ErrorAction Stop }
            if ($null -eq $item) { return $null }
            return $item.$name
        }
        function Say([string]$label, $value, [string]$reason = 'not reported by this PC') {
            $text = if ($null -ne $value -and "$value".Trim() -ne '') { "$value" } else { "Unavailable ($reason)" }
            '{0,-28} {1}' -f ($label + ':'), $text
        }
        function Get-GpuVendor([string]$pnpId, [string]$name) {
            if ($pnpId -match 'VEN_10DE') { return 'NVIDIA' }
            if ($pnpId -match 'VEN_1002|VEN_1022') { return 'AMD' }
            if ($pnpId -match 'VEN_8086') { return 'Intel' }
            if ($name -match 'NVIDIA|GeForce|Quadro') { return 'NVIDIA' }
            if ($name -match 'AMD|Radeon') { return 'AMD' }
            if ($name -match 'Intel|\bUHD\b|\bIris\b|\bArc\b') { return 'Intel' }
            return 'Other'
        }
        function Test-VirtualGpu([string]$name) {
            return [bool]($name -match 'Basic (Display|Render)|Remote Display|Hyper-V|VMware|VirtualBox|Virtual Display|Parsec|Citrix|Indirect Display|DisplayLink|Meta Virtual')
        }
        function ConvertTo-NvidiaDriverVersion([string]$windowsVersion) {
            # Windows stores NVIDIA's 551.23 as 31.0.15.5123: the last five digits of the last two groups.
            $parts = @($windowsVersion -split '\.')
            if ($parts.Count -ne 4) { return $null }
            $digits = ($parts[2] + $parts[3]) -replace '\D', ''
            if ($digits.Length -lt 5) { return $null }
            $last = $digits.Substring($digits.Length - 5)
            return $last.Substring(0, 3) + '.' + $last.Substring(3)
        }
        function Get-AgeDays($date) {
            if ($null -eq $date) { return $null }
            return [int][math]::Floor(([DateTime]::Now - [DateTime]$date).TotalDays)
        }
        function Get-VcFamily([string]$displayName) {
            if ($displayName -notmatch 'Visual C\+\+') { return $null }
            $family = $null
            if ($displayName -match 'C\+\+ (2005|2008|2010|2012|2013)\b') { $family = $Matches[1] }
            elseif ($displayName -match 'C\+\+ (2015|2017|2019|2022)|C\+\+ v14') { $family = '2015-2022' }
            if (-not $family) { return $null }
            # Old installers name only x64 (and ARM64); a name without an architecture is the 32-bit one.
            $arch = 'x86'
            if ($displayName -match 'arm64') { $arch = 'arm64' } elseif ($displayName -match 'x64') { $arch = 'x64' }
            return [pscustomobject]@{ Family = $family; Arch = $arch }
        }
        function ConvertFrom-DeciKelvin([double]$tenthsOfKelvin) {
            return [math]::Round(($tenthsOfKelvin / 10) - 273.15, 1)
        }
        function Test-PlausibleCelsius($celsius) {
            if ($null -eq $celsius) { return $false }
            # Cast first: an untyped value could arrive as text, and text compares alphabetically.
            $value = [double]$celsius
            return ($value -gt -20) -and ($value -lt 130)
        }
        function Get-Mean($numbers) {
            $list = @($numbers | Where-Object { $null -ne $_ })
            if ($list.Count -eq 0) { return $null }
            return ($list | Measure-Object -Average).Average
        }
        """;
}
