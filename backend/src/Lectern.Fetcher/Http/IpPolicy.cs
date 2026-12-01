using System.Net;
using System.Net.Sockets;

namespace Lectern.Fetcher.Http;

/// <summary>Decides which IP addresses the Fetcher may connect to (SSRF protection).</summary>
public static class IpPolicy
{
    /// <summary>Never reachable: this machine, link-local (incl. cloud metadata 169.254.169.254), multicast, reserved.</summary>
    private static readonly IPNetwork[] AlwaysBlocked = Parse(
        "0.0.0.0/8", "127.0.0.0/8", "169.254.0.0/16", "224.0.0.0/4", "240.0.0.0/4",
        "::/128", "::1/128", "fe80::/10", "ff00::/8");

    /// <summary>Home and company networks. Reachable only with <c>Fetcher:AllowPrivateNetworks</c>.</summary>
    private static readonly IPNetwork[] PrivateNetworks = Parse(
        "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "100.64.0.0/10", "fc00::/7");

    // IPv6 forms that carry an IPv4 address; the embedded IPv4 address is what gets checked.
    private static readonly IPNetwork Nat64 = IPNetwork.Parse("64:ff9b::/96");
    private static readonly IPNetwork Ipv4Compatible = IPNetwork.Parse("::/96");
    private static readonly IPNetwork SixToFour = IPNetwork.Parse("2002::/16");

    public static bool IsBlocked(IPAddress address, bool allowPrivateNetworks)
    {
        var ip = EmbeddedIpv4(address) ?? address;
        return AlwaysBlocked.Any(network => network.Contains(ip))
            || (!allowPrivateNetworks && PrivateNetworks.Any(network => network.Contains(ip)));
    }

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
