using System.Net;
using Lectern.Fetcher.Http;

namespace Lectern.Fetcher.Tests.Http;

public sealed class IpPolicyTests
{
    [Theory]
    // This machine and "this network"
    [InlineData("127.0.0.1")]
    [InlineData("127.255.255.254")]
    [InlineData("0.0.0.0")]
    [InlineData("0.1.2.3")]
    // Link-local, including the cloud metadata endpoint
    [InlineData("169.254.169.254")]
    [InlineData("169.254.0.1")]
    // Multicast, reserved, broadcast
    [InlineData("224.0.0.1")]
    [InlineData("239.255.255.255")]
    [InlineData("240.0.0.1")]
    [InlineData("255.255.255.255")]
    // Private networks
    [InlineData("10.0.0.1")]
    [InlineData("10.255.255.255")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.0.1")]
    [InlineData("192.168.255.255")]
    [InlineData("100.64.0.1")]
    [InlineData("100.127.255.255")]
    // IPv6
    [InlineData("::")]
    [InlineData("::1")]
    [InlineData("fe80::1")]
    [InlineData("febf::1")]
    [InlineData("fc00::1")]
    [InlineData("fd12:3456::1")]
    [InlineData("ff02::1")]
    [InlineData("fec0::1")]
    // Benchmarking, Teredo, local-use NAT64
    [InlineData("198.18.0.1")]
    [InlineData("198.19.255.255")]
    [InlineData("2001:0:4136:e378:8000:63bf:3fff:fdd2")]
    [InlineData("64:ff9b:1::a00:1")]
    // IPv4 hidden in IPv6: mapped, compatible, NAT64 and 6to4 forms
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:10.0.0.1")]
    [InlineData("::ffff:169.254.169.254")]
    [InlineData("::127.0.0.1")]
    [InlineData("64:ff9b::a9fe:a9fe")]
    [InlineData("2002:7f00:1::1")]
    [InlineData("2002:c0a8:101::1")]
    public void BlocksInternalAddresses(string address)
    {
        Assert.True(IpPolicy.IsBlocked(IPAddress.Parse(address), allowPrivateNetworks: false));
    }

    [Theory]
    [InlineData("8.8.8.8")]
    [InlineData("1.1.1.1")]
    [InlineData("93.184.216.34")]
    [InlineData("172.15.255.255")]
    [InlineData("172.32.0.0")]
    [InlineData("100.63.255.255")]
    [InlineData("100.128.0.0")]
    [InlineData("192.169.0.1")]
    [InlineData("2606:4700:4700::1111")]
    [InlineData("2001:4860:4860::8888")]
    [InlineData("198.20.0.1")]
    [InlineData("::ffff:8.8.8.8")]
    [InlineData("64:ff9b::808:808")]
    public void AllowsPublicAddresses(string address)
    {
        Assert.False(IpPolicy.IsBlocked(IPAddress.Parse(address), allowPrivateNetworks: false));
    }

    [Theory]
    [InlineData("10.0.0.1", false)]
    [InlineData("192.168.1.10", false)]
    [InlineData("100.100.1.1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("::ffff:192.168.1.10", false)]
    [InlineData("fec0::1", false)]
    [InlineData("2001:0:4136:e378:8000:63bf:3fff:fdd2", true)]
    [InlineData("127.0.0.1", true)]
    [InlineData("169.254.169.254", true)]
    [InlineData("::1", true)]
    [InlineData("::ffff:127.0.0.1", true)]
    [InlineData("fe80::1", true)]
    public void AllowPrivateNetworks_OpensPrivateRangesOnly(string address, bool stillBlocked)
    {
        Assert.Equal(stillBlocked, IpPolicy.IsBlocked(IPAddress.Parse(address), allowPrivateNetworks: true));
    }
}
