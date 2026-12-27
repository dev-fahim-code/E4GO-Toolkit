namespace E4GO.Core.Network;

/// <summary>A public DNS service with its primary and secondary IPv4 servers.</summary>
public sealed record DnsProvider(string Name, string Primary, string Secondary, string Note)
{
    public IReadOnlyList<string> Servers => new[] { Primary, Secondary };
}

/// <summary>
/// The providers offered as one-click choices. Addresses are the ones each provider publishes for ordinary use
/// (checked against their own documentation); the filtered variants (malware, adult content) are deliberately not included.
/// </summary>
public static class DnsProviders
{
    public static readonly DnsProvider Cloudflare = new("Cloudflare", "1.1.1.1", "1.0.0.1",
        "Fast general-purpose DNS that does not filter anything.");

    public static readonly DnsProvider Google = new("Google", "8.8.8.8", "8.8.4.4",
        "General-purpose DNS that does not filter anything.");

    public static readonly DnsProvider Quad9 = new("Quad9", "9.9.9.9", "149.112.112.112",
        "Blocks domains known to host malware and phishing.");

    public static readonly DnsProvider AdGuard = new("AdGuard DNS", "94.140.14.14", "94.140.15.15",
        "Blocks ads and trackers at the DNS level, which can occasionally block a site or app that you want.");

    public static IReadOnlyList<DnsProvider> All { get; } = new[] { Cloudflare, Google, Quad9, AdGuard };
}
