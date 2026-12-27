namespace E4GO.Core.Network;

/// <summary>Read-only network scripts that do not change anything and need no input.</summary>
public static class NetworkDiagnostics
{
    /// <summary>
    /// Pings the router and one server of each built-in provider four times and prints loss and min/avg/max time. It uses
    /// the .NET Ping class rather than Test-Connection, whose result properties differ between Windows PowerShell and PowerShell 7.
    /// </summary>
    public static string PingScript { get; } = BuildPingScript();

    // One PowerShell line per built-in provider, built from constants in DnsProviders (no user input is involved).
    private static string ProviderTargets() => string.Join("\n",
        DnsProviders.All.Select(p => "$targets += @{ Label = '" + p.Name + "'; Address = '" + p.Primary + "' }"));

    private static string BuildPingScript() => $$"""
        $targets = @()
        $gateway = (Get-NetRoute -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Sort-Object { $_.RouteMetric + $_.InterfaceMetric } | Select-Object -First 1).NextHop
        if ($gateway -and $gateway -ne '0.0.0.0') { $targets += @{ Label = 'Router (default gateway)'; Address = [string]$gateway } }
        {{ProviderTargets()}}
        $ping = [System.Net.NetworkInformation.Ping]::new()
        $rows = @()
        $number = 0
        foreach ($t in $targets) {
            $number++
            "Pinging $($t.Label) ($($t.Address)) - $number of $($targets.Count)..."
            $times = @()
            for ($i = 0; $i -lt 4; $i++) {
                try { $reply = $ping.Send($t.Address, 2000); if ($reply.Status -eq 'Success') { $times += [int]$reply.RoundtripTime } } catch { }
            }
            $stats = if ($times.Count) { $times | Measure-Object -Minimum -Maximum -Average } else { $null }
            $rows += [pscustomobject]@{
                Target = $t.Label
                Address = $t.Address
                Sent = 4
                Received = $times.Count
                'Loss %' = [int](100 * (4 - $times.Count) / 4)
                'Min ms' = if ($stats) { [int]$stats.Minimum } else { $null }
                'Avg ms' = if ($stats) { [int][math]::Round($stats.Average) } else { $null }
                'Max ms' = if ($stats) { [int]$stats.Maximum } else { $null }
            }
        }
        $ping.Dispose()
        ''
        $rows | Format-Table -AutoSize
        'Reading the result: a missing or slow router points at your own network (Wi-Fi, cable, router). A good router but missing or slow internet targets points at your provider or the connection beyond it.'
        if (-not @($rows | Where-Object { $_.Received -gt 0 }).Count) { 'No target replied at all. Check that the PC is connected to a network.'; exit 1 }
        """;
}
