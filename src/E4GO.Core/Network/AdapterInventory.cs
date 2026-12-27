using System.Text.RegularExpressions;
using E4GO.Core.Actions;

namespace E4GO.Core.Network;

/// <summary>One network adapter as Windows reports it. DNS fields are IPv4 only.</summary>
public sealed record NetworkAdapterInfo(
    int InterfaceIndex,
    string Name,
    string Description,
    string Guid,
    string Status,
    string? MacAddress,
    string? LinkSpeed,
    bool HardwareInterface,
    bool VirtualFlag,
    IReadOnlyList<string> Ipv4Addresses,
    string? Gateway,
    IReadOnlyList<string> DnsServers,
    IReadOnlyList<string> StaticDnsServers,
    string? Dhcp)
{
    /// <summary>VPN, virtual machine and similar adapters. These are never changed unless the person asks for them explicitly.</summary>
    public bool IsVirtual => AdapterClassifier.IsVirtual(HardwareInterface, VirtualFlag, Description, Name);

    /// <summary>True when no DNS servers are typed in, so Windows takes them from DHCP (the router).</summary>
    public bool UsesAutomaticDns => StaticDnsServers.Count == 0;

    /// <summary>False only when Windows says DHCP is off for IPv4, i.e. a fixed IP address.</summary>
    public bool? DhcpEnabled => Dhcp is null ? null : string.Equals(Dhcp, "Enabled", StringComparison.OrdinalIgnoreCase);

    public string DnsDescription => UsesAutomaticDns
        ? "Automatic (DHCP)" + (DnsServers.Count > 0 ? " - " + string.Join(", ", DnsServers) : string.Empty)
        : string.Join(", ", StaticDnsServers);

    /// <summary>One line for a list box.</summary>
    public string Summary =>
        $"{Name} - {Description} | {Status} | {(IsVirtual ? "VIRTUAL" : "physical")} | DNS: {DnsDescription}";

    /// <summary>The adapter GUID as Windows writes it ({XXXXXXXX-...}), or null when the text is not a GUID.</summary>
    public static string? NormalizeGuid(string? text) =>
        System.Guid.TryParse(text, out Guid guid) ? guid.ToString("B").ToUpperInvariant() : null;
}

/// <summary>
/// Decides whether an adapter is virtual. When in doubt it says virtual, which only costs the person one extra tick box.
/// </summary>
public static class AdapterClassifier
{
    private static readonly Regex VirtualHints = new(
        "virtual|vethernet|hyper-v|vmware|vbox|virtualbox|vpn|tap-windows|\\btap\\b|wintun|wireguard|tailscale|zerotier|nordlynx|openvpn|anyconnect|fortinet|loopback|npcap|miniport|teredo|isatap|6to4|docker|wsl|pseudo",
        RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static bool IsVirtual(bool hardwareInterface, bool virtualFlag, string description, string name) =>
        virtualFlag || !hardwareInterface || VirtualHints.IsMatch(description ?? string.Empty) || VirtualHints.IsMatch(name ?? string.Empty);
}

/// <summary>Lists the adapters (read-only) and turns the answer into <see cref="NetworkAdapterInfo"/> records.</summary>
public static class AdapterInventory
{
    public const string LoadTitle = "Load network adapters";

    // Shared by the human-readable "Network adapter details" check and the machine-readable list, so both show the same facts.
    // Static DNS comes from the interface's NameServer registry value: it is empty when DNS is automatic (DHCP).
    private const string CollectScript = """
        $rows = foreach ($a in @(Get-NetAdapter -ErrorAction SilentlyContinue | Sort-Object InterfaceIndex)) {
            $index = $a.InterfaceIndex
            $ipv4 = @(Get-NetIPAddress -InterfaceIndex $index -AddressFamily IPv4 -ErrorAction SilentlyContinue | ForEach-Object IPAddress)
            $gateway = (Get-NetRoute -InterfaceIndex $index -DestinationPrefix '0.0.0.0/0' -ErrorAction SilentlyContinue | Sort-Object RouteMetric | Select-Object -First 1).NextHop
            $dns = @((Get-DnsClientServerAddress -InterfaceIndex $index -AddressFamily IPv4 -ErrorAction SilentlyContinue).ServerAddresses)
            $static = @()
            try {
                $ns = (Get-ItemProperty -LiteralPath ('HKLM:\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\' + $a.InterfaceGuid) -Name NameServer -ErrorAction Stop).NameServer
                if ($ns) { $static = @($ns -split '[,;\s]+' | Where-Object { $_ }) }
            } catch { }
            $dhcp = (Get-NetIPInterface -InterfaceIndex $index -AddressFamily IPv4 -ErrorAction SilentlyContinue).Dhcp
            [pscustomobject]@{
                Index = [int]$index
                Name = [string]$a.Name
                Description = [string]$a.InterfaceDescription
                Guid = [string]$a.InterfaceGuid
                Status = [string]$a.Status
                Mac = [string]$a.MacAddress
                LinkSpeed = [string]$a.LinkSpeed
                Hardware = [bool]$a.HardwareInterface
                VirtualFlag = [bool]$a.Virtual
                Ipv4 = $ipv4
                Gateway = [string]$gateway
                Dns = $dns
                StaticDns = $static
                Dhcp = if ($dhcp) { [string]$dhcp } else { $null }
            }
        }
        """;

    /// <summary>Read-only list of adapters for the DNS panel.</summary>
    public static ActionDefinition LoadAction() => ActionDefinition.ReadOnlyCheck(
        DnsActions.Page,
        LoadTitle,
        "Lists the network adapters with their IP and DNS settings.",
        CollectScript + "\n" + ScriptJson.EmitRows);

    /// <summary>Script for the readable "Network adapter details" check.</summary>
    public static string DetailsScript => CollectScript + """

        if (-not $rows) { 'No network adapters were found.' }
        else {
            $rows | Format-List Name, Description, Status, Hardware, VirtualFlag, Mac, LinkSpeed, Ipv4, Gateway, Dns, StaticDns, Dhcp
            'Hardware = False or VirtualFlag = True means a virtual adapter (VPN, virtual machine). StaticDns is empty when DNS comes automatically from the router (DHCP).'
        }
        """;

    public static InventoryResult<NetworkAdapterInfo> Parse(IEnumerable<string> lines) =>
        ScriptJson.ParseArray(lines, "network adapter", element =>
        {
            int index = ScriptJson.GetInt(element, "Index");
            string? name = ScriptJson.GetString(element, "Name");
            string? guid = NetworkAdapterInfo.NormalizeGuid(ScriptJson.GetString(element, "Guid"));
            if (index <= 0 || string.IsNullOrWhiteSpace(name) || guid is null) return null;

            return new NetworkAdapterInfo(
                index,
                name,
                ScriptJson.GetString(element, "Description") ?? string.Empty,
                guid,
                ScriptJson.GetString(element, "Status") ?? "Unknown",
                NullIfEmpty(ScriptJson.GetString(element, "Mac")),
                NullIfEmpty(ScriptJson.GetString(element, "LinkSpeed")),
                ScriptJson.GetBool(element, "Hardware"),
                ScriptJson.GetBool(element, "VirtualFlag"),
                ScriptJson.GetStrings(element, "Ipv4"),
                NullIfEmpty(ScriptJson.GetString(element, "Gateway")),
                ScriptJson.GetStrings(element, "Dns"),
                ScriptJson.GetStrings(element, "StaticDns"),
                NullIfEmpty(ScriptJson.GetString(element, "Dhcp")));
        });

    private static string? NullIfEmpty(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
}
