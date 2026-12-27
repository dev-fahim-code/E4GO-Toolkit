using E4GO.Core.Network;
using E4GO.Core.WindowsManagement;

namespace E4GO.Core.Actions;

/// <summary>
/// The fixed (no input needed) entries of the network and Windows management features. Everything that needs a choice, such
/// as an adapter or a service, is built on demand by <see cref="DnsActions"/>, <see cref="ServiceActions"/> and the other factories.
/// </summary>
public static class ManagementCatalog
{
    public static IEnumerable<ActionDefinition> Actions()
    {
        yield return ActionDefinition.ReadOnlyCheck(
            DnsActions.Page, "Network adapter details",
            "Shows each adapter's status, speed, IP address, router, DNS servers and whether it is a virtual adapter.",
            AdapterInventory.DetailsScript);

        yield return ActionDefinition.ReadOnlyCheck(
            DnsActions.Page, "DNS connectivity test",
            "Asks your current DNS and the Cloudflare, Google, Quad9 and AdGuard servers to look up a website name, and shows which answered and how fast.",
            DnsActions.BuildTestScript(
                DnsProviders.All.SelectMany(p => p.Servers.Select(s => (Label: $"{p.Name} {s}", Server: s))).ToList(),
                includeSystemResolver: true),
            TimeSpan.FromSeconds(90));

        yield return ActionDefinition.ReadOnlyCheck(
            DnsActions.Page, "Ping and latency test",
            "Pings your router and one server of each DNS provider four times and shows packet loss and response times.",
            NetworkDiagnostics.PingScript,
            TimeSpan.FromSeconds(90));
    }
}
