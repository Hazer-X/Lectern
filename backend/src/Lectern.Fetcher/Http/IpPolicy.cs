using System.Net;
using System.Net.Sockets;

namespace Lectern.Fetcher.Http;

/// <summary>Decides which IP addresses the Fetcher may connect to (SSRF protection).</summary>
public static class IpPolicy
{
    /// <summary>
    /// Never reachable: this machine, link-local (incl. cloud metadata 169.254.169.254), multicast, reserved,
    /// benchmarking, Teredo tunnels and local-use NAT64 (which can translate to any internal IPv4 address).
    /// </summary>
    private static readonly IPNetwork[] AlwaysBlocked = Parse(
        "0.0.0.0/8", "127.0.0.0/8", "169.254.0.0/16", "198.18.0.0/15", "224.0.0.0/4", "240.0.0.0/4",
        "::/128", "::1/128", "fe80::/10", "ff00::/8", "2001::/32", "64:ff9b:1::/48");

    /// <summary>Home and company networks (incl. deprecated IPv6 site-local). Reachable only with <c>Fetcher:AllowPrivateNetworks</c>.</summary>
    private static readonly IPNetwork[] PrivateNetworks = Parse(
        "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "100.64.0.0/10", "fc00::/7", "fec0::/10");

    // IPv6 forms that carry an IPv4 address; the embedded IPv4 address is what gets checked.
    private static readonly IPNetwork Nat64 = IPNetwork.Parse("64:ff9b::/96");
    private static readonly IPNetwork Ipv4Compatible = IPNetwork.Parse("::/96");
    private static readonly IPNetwork SixToFour = IPNetwork.Parse("2002::/16");

    /// <summary>Checks the address itself and, for IPv6 forms that carry one, the embedded IPv4 address.</summary>
    public static bool IsBlocked(IPAddress address, bool allowPrivateNetworks) =>
        IsBlockedAs(address, allowPrivateNetworks)
        || (EmbeddedIpv4(address) is { } embedded && IsBlockedAs(embedded, allowPrivateNetworks));

    private static bool IsBlockedAs(IPAddress ip, bool allowPrivateNetworks) =>
        AlwaysBlocked.Any(network => network.Contains(ip))
        || (!allowPrivateNetworks && PrivateNetworks.Any(network => network.Contains(ip)));

    private static IPAddress? EmbeddedIpv4(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return null;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            return address.MapToIPv4();
        }

        var bytes = address.GetAddressBytes();
        if (Nat64.Contains(address) || Ipv4Compatible.Contains(address))
        {
            return new IPAddress(bytes.AsSpan(12, 4));
        }

        return SixToFour.Contains(address) ? new IPAddress(bytes.AsSpan(2, 4)) : null;
    }

    private static IPNetwork[] Parse(params string[] networks) => [.. networks.Select(network => IPNetwork.Parse(network))];
}
