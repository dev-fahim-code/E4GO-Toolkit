using E4GO.Core.Actions;

namespace E4GO.Core.Network;

/// <summary>
/// Builds the actions that change or test DNS. They are ordinary <see cref="ActionDefinition"/>s, so they run through
/// <see cref="ActionExecutor"/>: the read-only gate, the administrator check, the confirmation dialog, progress and the log.
///
/// Nothing the user typed reaches a script. Addresses are re-built from parsed numbers (<see cref="DnsValidation"/>), the adapter
/// is identified by its integer index plus GUID, and the script checks that both still match before it changes anything.
/// Only one adapter, chosen by the caller, is ever changed: there is no "all adapters" path.
/// </summary>
public static class DnsActions
{
    public const string Page = "Network Tools";

    private const string RegistryRoot = @"HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\";

    /// <summary>Points the adapter at the two servers of a built-in provider.</summary>
    public static ActionRequest SetProvider(NetworkAdapterInfo? adapter, DnsProvider provider, bool allowVirtual)
    {
        ArgumentNullException.ThrowIfNull(provider);
        return SetServers(adapter, provider.Servers, provider.Name, provider.Note, allowVirtual);
    }

    /// <summary>Points the adapter at typed-in servers. The secondary may be blank.</summary>
    public static ActionRequest SetCustom(NetworkAdapterInfo? adapter, string? primary, string? secondary, bool allowVirtual)
    {
        if (!DnsValidation.TryParseServers(primary, secondary, out IReadOnlyList<string> servers, out string error))
            return ActionRequest.Fail(error);

        return SetServers(adapter, servers, "custom DNS", string.Empty, allowVirtual);
    }

    /// <summary>Gives DNS back to DHCP (the router). Refused for a fixed-IP adapter, which would be left with no DNS at all.</summary>
    public static ActionRequest ResetToAutomatic(NetworkAdapterInfo? adapter, bool allowVirtual)
    {
        if (!CheckAdapter(adapter, allowVirtual, out string error)) return ActionRequest.Fail(error);
        NetworkAdapterInfo target = adapter!;

        if (target.DhcpEnabled == false)
            return ActionRequest.Fail($"\"{target.Name}\" uses a fixed IP address, so automatic DNS would leave it with no DNS servers at all. Choose a DNS provider or enter servers instead.");

        string impact =
            $"Switches the DNS of the network adapter \"{target.Name}\" back to automatic: it will use the DNS servers your router hands out (DHCP).\n" +
            $"Now: {target.DnsDescription}.\n" +
            "Only this adapter changes. Your IP address, other adapters and IPv6 settings are not touched." +
            VirtualWarning(target);

        return ActionRequest.Ok(ActionDefinition.Change(
            Page,
            $"Set DNS to automatic (DHCP) on {target.Name}",
            "Restores automatic DNS on the selected adapter.",
            impact,
            CommandSpec.PowerShell(BuildChangeScript(target, null)),
            requiresAdmin: true));
    }

    /// <summary>Puts a saved DNS setting back on the adapter it was saved from.</summary>
    public static ActionRequest Restore(NetworkAdapterInfo? adapter, DnsBackup? backup, bool allowVirtual)
    {
        if (!CheckAdapter(adapter, allowVirtual, out string error)) return ActionRequest.Fail(error);
        if (backup is null) return ActionRequest.Fail("Choose a backup to restore first.");

        NetworkAdapterInfo target = adapter!;
        if (!string.Equals(NetworkAdapterInfo.NormalizeGuid(backup.AdapterGuid), target.Guid, StringComparison.Ordinal))
            return ActionRequest.Fail("That backup was saved from a different adapter, so it will not be applied to this one.");

        if (backup.IsAutomatic) return ResetToAutomatic(target, allowVirtual);

        // The file is user-editable, so the addresses are validated again here.
        if (!DnsValidation.TryNormalizeList(backup.StaticDns, out IReadOnlyList<string> servers, out string problem))
            return ActionRequest.Fail("That backup holds an invalid DNS address and was not applied: " + problem);

        string saved = backup.CreatedUtc.ToLocalTime().ToString("g");
        return SetServers(target, servers, $"the backup from {saved}", string.Empty, allowVirtual, restoring: true);
    }

    /// <summary>Read-only: asks each given server to look up a name, with timing. For checking servers before using them.</summary>
    public static ActionRequest Test(IEnumerable<string?> addresses)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        if (!DnsValidation.TryNormalizeList(addresses, out IReadOnlyList<string> servers, out string error))
            return ActionRequest.Fail(error);

        return ActionRequest.Ok(ActionDefinition.ReadOnlyCheck(
            Page,
            "Test these DNS servers",
            "Asks each server to look up a website name and shows whether it answered and how fast.",
            BuildTestScript(servers.Select(s => (Label: s, Server: s)).ToList(), includeSystemResolver: false)));
    }

    /// <summary>The script behind both the fixed "DNS connectivity test" check and <see cref="Test"/>.</summary>
    public static string BuildTestScript(IReadOnlyList<(string Label, string Server)> servers, bool includeSystemResolver)
    {
        var targets = new List<string>();
        if (includeSystemResolver) targets.Add("@{ Label = 'Windows (the DNS this PC uses now)'; Server = '' }");
        targets.AddRange(servers.Select(s => $"@{{ Label = {PowerShellLiteral.Quote(s.Label)}; Server = {PowerShellLiteral.Quote(s.Server)} }}"));

        return $$"""
            $query = 'example.com'
            $targets = @(
                {{string.Join(",\n    ", targets)}}
            )
            $rows = @()
            $number = 0
            foreach ($t in $targets) {
                $number++
                "Testing $number of $($targets.Count): $($t.Label)..."
                $watch = [System.Diagnostics.Stopwatch]::StartNew()
                try {
                    if ($t.Server) { $answer = Resolve-DnsName -Name $query -Server $t.Server -Type A -DnsOnly -QuickTimeout -ErrorAction Stop }
                    else { $answer = Resolve-DnsName -Name $query -Type A -DnsOnly -ErrorAction Stop }
                    $watch.Stop()
                    $found = @($answer | Where-Object { $_.Type -eq 'A' }).Count -gt 0
                    $rows += [pscustomobject]@{ Server = $t.Label; Result = $(if ($found) { 'Answered' } else { 'Reply had no address' }); 'Time (ms)' = $watch.ElapsedMilliseconds }
                } catch {
                    $watch.Stop()
                    $rows += [pscustomobject]@{ Server = $t.Label; Result = 'No answer'; 'Time (ms)' = $null }
                }
            }
            ''
            $rows | Format-Table -AutoSize
            $answered = @($rows | Where-Object { $_.Result -eq 'Answered' }).Count
            "$answered of $($rows.Count) answered."
            if ($answered -eq 0) { 'No DNS server answered. Check that the internet connection works first.'; exit 1 }
            """;
    }

    private static ActionRequest SetServers(NetworkAdapterInfo? adapter, IReadOnlyList<string> servers, string label, string note, bool allowVirtual, bool restoring = false)
    {
        if (!CheckAdapter(adapter, allowVirtual, out string error)) return ActionRequest.Fail(error);
        if (!DnsValidation.TryNormalizeList(servers, out IReadOnlyList<string> clean, out error)) return ActionRequest.Fail(error);
        NetworkAdapterInfo target = adapter!;

        string verb = restoring ? "Restores" : "Changes";
        string impact =
            $"{verb} the IPv4 DNS servers of the network adapter \"{target.Name}\" ({target.Description}) to {label}: {string.Join(", ", clean)}.\n" +
            $"Now: {target.DnsDescription}.\n" +
            "Only this adapter changes. Your IP address, other adapters and IPv6 settings are not touched.\n" +
            "The setting it has now is saved so you can restore it later; \"Automatic (DHCP)\" always goes back to your router's DNS." +
            (string.IsNullOrEmpty(note) ? string.Empty : "\n" + note) +
            VirtualWarning(target);

        return ActionRequest.Ok(ActionDefinition.Change(
            Page,
            $"Set DNS to {label} on {target.Name}",
            "Changes the DNS servers of the selected adapter.",
            impact,
            CommandSpec.PowerShell(BuildChangeScript(target, clean)),
            requiresAdmin: true));
    }

    /// <summary>The explicit-selection rule: a real, identified adapter, and a virtual one only when the caller allows it.</summary>
    private static bool CheckAdapter(NetworkAdapterInfo? adapter, bool allowVirtual, out string error)
    {
        if (adapter is null)
        {
            error = "Choose a network adapter first.";
            return false;
        }

        if (adapter.InterfaceIndex <= 0 || NetworkAdapterInfo.NormalizeGuid(adapter.Guid) is null)
        {
            error = "That adapter could not be identified. Load the adapter list again.";
            return false;
        }

        if (adapter.IsVirtual && !allowVirtual)
        {
            error = $"\"{adapter.Name}\" is a virtual adapter (VPN, virtual machine or similar). Tick \"Include virtual adapters\" and select it again if you really mean to change it.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static string VirtualWarning(NetworkAdapterInfo adapter) => adapter.IsVirtual
        ? "\nWARNING: this is a VIRTUAL adapter (VPN or virtual machine). Changing its DNS can break that connection."
        : string.Empty;

    // The only values written into the script are an integer, a GUID that parsed as one, and addresses rebuilt from numbers.
    private static string BuildChangeScript(NetworkAdapterInfo adapter, IReadOnlyList<string>? servers)
    {
        string guid = NetworkAdapterInfo.NormalizeGuid(adapter.Guid)!;
        string serverList = servers is null ? "@()" : PowerShellLiteral.Array(servers);

        string dhcpGuard = servers is null
            ? """
              $dhcp = (Get-NetIPInterface -InterfaceIndex $index -AddressFamily IPv4 -ErrorAction SilentlyContinue).Dhcp
              if ("$dhcp" -eq 'Disabled') { 'This adapter uses a fixed IP address, so automatic DNS would leave it with no DNS servers. Nothing was changed. Choose a DNS provider or enter servers instead.'; exit 1 }
              """
            : string.Empty;

        string apply = servers is null
            ? "Set-DnsClientServerAddress -InterfaceIndex $index -ResetServerAddresses -ErrorAction Stop"
            : "Set-DnsClientServerAddress -InterfaceIndex $index -ServerAddresses $servers -ErrorAction Stop";

        string verify = servers is null
            ? "'Done. DNS now comes from your router (DHCP)."
            : """
              if (($now -join ',') -ne ($servers -join ',')) { 'Windows reports different DNS servers than the ones requested. A VPN or security program may be overriding them.'; exit 1 }
              'Done.
              """;

        return $$"""
            $index = {{adapter.InterfaceIndex}}
            $expectedGuid = {{PowerShellLiteral.Quote(guid)}}
            $servers = {{serverList}}
            $adapter = Get-NetAdapter -InterfaceIndex $index -ErrorAction SilentlyContinue
            if (-not $adapter -or $adapter.InterfaceGuid -ne $expectedGuid) {
                'The selected network adapter is no longer there (or its number changed), so nothing was changed. Load the adapter list again and retry.'
                exit 1
            }
            "Adapter: $($adapter.Name)"
            {{dhcpGuard}}
            $before = @()
            try {
                $ns = (Get-ItemProperty -LiteralPath ({{PowerShellLiteral.Quote(RegistryRoot)}} + $expectedGuid) -Name NameServer -ErrorAction Stop).NameServer
                if ($ns) { $before = @($ns -split '[,;\s]+' | Where-Object { $_ }) }
            } catch { }
            '{{ScriptJson.Marker}}' + (ConvertTo-Json -InputObject @{ StaticDns = @($before) } -Compress)
            try {
                {{apply}}
            } catch {
                'DNS could not be changed: ' + $_.Exception.Message
                exit 1
            }
            $now = @((Get-DnsClientServerAddress -InterfaceIndex $index -AddressFamily IPv4 -ErrorAction SilentlyContinue).ServerAddresses)
            if ($now.Count) { 'DNS servers now in use on this adapter: ' + ($now -join ', ') } else { 'No DNS servers are in use on this adapter right now (it may be disconnected).' }
            {{verify}} If a website still behaves the old way, run "Flush DNS cache".'
            """;
    }
}
