using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Lectern.Fetcher.Http;

namespace Lectern.Fetcher.Tests.Http;

/// <summary>
/// Fake DNS decides where each host "lives"; <see cref="ConnectAsync"/> then sends every connection that passed the
/// IP policy to <see cref="TestSite"/> and records the address it was asked to connect to.
/// </summary>
public sealed class TestNetwork(TestSite site)
{
    private static readonly Dictionary<string, string[]> Hosts = new()
    {
        ["public.test"] = ["93.184.216.34"],
        ["other-public.test"] = ["93.184.216.35"],
        ["private.test"] = ["10.0.0.5"],
        ["metadata.test"] = ["169.254.169.254"],
        ["mixed.test"] = ["93.184.216.34", "127.0.0.1"],
    };

    private readonly ConcurrentQueue<IPEndPoint> _connections = new();

    public IDnsResolver Dns { get; } = new FakeDns();

    public IReadOnlyCollection<IPEndPoint> Connections => _connections;

    public ValueTask<Stream> ConnectAsync(IPEndPoint endpoint, CancellationToken cancellationToken)
    {
        _connections.Enqueue(endpoint);
        return SafeConnector.ConnectSocket(new IPEndPoint(IPAddress.Loopback, site.Port), cancellationToken);
    }

    private sealed class FakeDns : IDnsResolver
    {
        public Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken) =>
            Hosts.TryGetValue(host, out var addresses)
                ? Task.FromResult(addresses.Select(IPAddress.Parse).ToArray())
                : Task.FromException<IPAddress[]>(new SocketException((int)SocketError.HostNotFound));
    }
}
