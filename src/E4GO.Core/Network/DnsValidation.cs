using System.Globalization;
using System.Text.RegularExpressions;

namespace E4GO.Core.Network;

/// <summary>
/// Every DNS address that reaches a command goes through here first. Only four dotted decimal numbers are accepted, and
/// what comes out is rebuilt from the parsed numbers, so no character the user typed is ever copied into a script.
/// </summary>
public static class DnsValidation
{
    /// <summary>Windows takes more, but four is plenty and keeps the confirmation text readable.</summary>
    public const int MaxServers = 4;

    // [0-9], not \d: \d also matches digits of other scripts.
    private static readonly Regex Dotted = new(@"^([0-9]{1,3})\.([0-9]{1,3})\.([0-9]{1,3})\.([0-9]{1,3})\z",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Accepts an ordinary unicast IPv4 address. Private (192.168.x.x) and loopback (127.x) addresses are allowed on purpose:
    /// a router, Pi-hole or local resolver is a real DNS server. Refused: 0.x.x.x, link-local 169.254.x.x (no DNS server
    /// lives there), and 224.0.0.0 upwards (multicast, reserved and the broadcast address).
    /// </summary>
    public static bool TryNormalizeIPv4(string? text, out string normalized, out string error)
    {
        normalized = string.Empty;
        string value = text?.Trim() ?? string.Empty;
        if (value.Length == 0)
        {
            error = "Enter an IPv4 address such as 1.1.1.1.";
            return false;
        }

        Match match = Dotted.Match(value);
        if (!match.Success)
        {
            error = $"\"{Shorten(value)}\" is not an IPv4 address. Use four numbers from 0 to 255 separated by dots, for example 1.1.1.1.";
            return false;
        }

        var octets = new int[4];
        for (int i = 0; i < 4; i++)
        {
            string part = match.Groups[i + 1].Value;
            // "01" is read as octal by some tools, so it is ambiguous. Ask for the plain number instead.
            if (part.Length > 1 && part[0] == '0')
            {
                error = $"\"{value}\": remove the leading zero from \"{part}\".";
                return false;
            }

            octets[i] = int.Parse(part, CultureInfo.InvariantCulture);
            if (octets[i] > 255)
            {
                error = $"\"{value}\": {octets[i]} is not allowed. Each number must be from 0 to 255.";
                return false;
            }
        }

        if (octets[0] == 0)
        {
            error = $"\"{value}\" is not a usable DNS server address (it starts with 0).";
            return false;
        }

        if (octets[0] >= 224)
        {
            error = $"\"{value}\" is not a usable DNS server address (multicast, reserved and broadcast addresses start at 224).";
            return false;
        }

        if (octets[0] == 169 && octets[1] == 254)
        {
            error = $"\"{value}\" is a link-local address (169.254.x.x), which Windows only assigns when it found no network. It is not a DNS server.";
            return false;
        }

        normalized = string.Join('.', octets);
        error = string.Empty;
        return true;
    }

    /// <summary>The primary server is required, the secondary may be blank. Duplicates are refused.</summary>
    public static bool TryParseServers(string? primary, string? secondary, out IReadOnlyList<string> servers, out string error)
    {
        var inputs = new List<string?> { primary };
        if (!string.IsNullOrWhiteSpace(secondary)) inputs.Add(secondary);
        return TryNormalizeList(inputs, out servers, out error);
    }

    /// <summary>One to <see cref="MaxServers"/> distinct valid addresses, in the given order.</summary>
    public static bool TryNormalizeList(IEnumerable<string?> addresses, out IReadOnlyList<string> servers, out string error)
    {
        ArgumentNullException.ThrowIfNull(addresses);
        servers = Array.Empty<string>();
        var result = new List<string>();

        foreach (string? address in addresses)
        {
            if (!TryNormalizeIPv4(address, out string normalized, out error))
                return false;

            if (result.Contains(normalized, StringComparer.Ordinal))
            {
                error = $"{normalized} is entered twice. Use two different servers, or leave the second one empty.";
                return false;
            }

            result.Add(normalized);
        }

        if (result.Count == 0)
        {
            error = "Enter at least one DNS server address.";
            return false;
        }

        if (result.Count > MaxServers)
        {
            error = $"At most {MaxServers} DNS servers can be set at once.";
            return false;
        }

        servers = result;
        error = string.Empty;
        return true;
    }

    private static string Shorten(string value)
    {
        string clean = new(value.Where(c => !char.IsControl(c)).ToArray());
        return clean.Length <= 40 ? clean : clean[..40] + "…";
    }
}
