using System.Net;
using System.Net.Sockets;

namespace FlowForge.Core.Security;

public sealed class OutboundHttpOptions
{
    /// <summary>
    /// When true, nodes may not reach loopback, private, link-local or other internal addresses (SSRF protection).
    /// Enabled in production; development turns it off so you can call APIs on localhost.
    /// </summary>
    public bool BlockPrivateNetworks { get; set; } = true;
}

/// <summary>
/// Blocks outbound connections to internal networks. The check runs inside the socket connect
/// callback, on the exact addresses being dialled, so DNS rebinding cannot get around it.
/// </summary>
public static class NetworkGuard
{
    public static async ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, bool blockPrivate, CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host;
        var addresses = IPAddress.TryParse(host, out var literal)
            ? [literal]
            : await Dns.GetHostAddressesAsync(host, cancellationToken);

        if (blockPrivate && addresses.Any(IsPrivate))
            throw new HttpRequestException($"Requests to internal network addresses are blocked ({host}).");

        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(addresses, context.DnsEndPoint.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public static bool IsPrivate(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return true;

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6UniqueLocal
                || address.IsIPv6Multicast || address.Equals(IPAddress.IPv6Any);
        }

        var b = address.GetAddressBytes();
        return b[0] switch
        {
            0 or 10 or 127 => true,                    // "this" network, private, loopback
            100 => b[1] is >= 64 and <= 127,           // carrier-grade NAT
            169 => b[1] == 254,                        // link-local (incl. cloud metadata 169.254.169.254)
            172 => b[1] is >= 16 and <= 31,            // private
            192 => b[1] == 168 || (b[1] == 0 && b[2] == 0), // private, IETF protocol assignments
            >= 224 => true,                            // multicast and reserved
            _ => false,
        };
    }
}
