using System.Net;
using System.Net.Sockets;

namespace Lectern.Fetcher.Http;

/// <summary>Opens a connection to an address that has already passed <see cref="IpPolicy"/>.</summary>
public delegate ValueTask<Stream> CheckedAddressConnector(IPEndPoint endpoint, CancellationToken cancellationToken);

/// <summary>Thrown when a host resolves to an address the Fetcher may not reach.</summary>
public sealed class BlockedAddressException : Exception
{
    public BlockedAddressException()
    {
    }

    public BlockedAddressException(string message)
        : base(message)
    {
    }

    public BlockedAddressException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// The ConnectCallback for every outgoing connection, including redirects: resolves the host, checks every address,
/// then connects to a checked address, so a DNS answer can't change between the check and the connection.
/// </summary>
public sealed class SafeConnector(IDnsResolver resolver, bool allowPrivateNetworks, CheckedAddressConnector connect)
{
    public static readonly CheckedAddressConnector ConnectSocket = async (endpoint, cancellationToken) =>
    {
        var socket = new Socket(endpoint.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(endpoint, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    };

    public async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        var addresses = IPAddress.TryParse(host, out var literal) ? [literal] : await resolver.ResolveAsync(host, cancellationToken);
        if (addresses.Length == 0)
        {
            throw new SocketException((int)SocketError.HostNotFound);
        }

        // One blocked answer blocks the host, so mixing a public and a private record (DNS rebinding) doesn't work.
        if (addresses.Any(address => IpPolicy.IsBlocked(address, allowPrivateNetworks)))
        {
            throw new BlockedAddressException($"'{host}' resolves to an address that is not allowed.");
        }

        SocketException? lastError = null;
        foreach (var address in addresses)
        {
            try
            {
                return await connect(new IPEndPoint(address, context.DnsEndPoint.Port), cancellationToken);
            }
            catch (SocketException error)
            {
                lastError = error;
            }
        }

        throw lastError!;
    }
}
