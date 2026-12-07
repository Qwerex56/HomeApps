using System.Net;
using System.Net.Sockets;
using Jarvis.Application.Abstractions;

namespace Jarvis.Infrastructure.Events;

/// <summary>
/// household-events 2.15: only public https receivers. The addresses a name resolves to are checked inside the connect
/// callback and the socket goes to exactly the checked address, so DNS cannot answer differently in between.
/// </summary>
internal sealed class SsrfGuard : ISsrfGuard
{
    public bool Allows(Uri url)
    {
        ArgumentNullException.ThrowIfNull(url);
        if (url.Scheme != Uri.UriSchemeHttps || url.UserInfo.Length > 0)
        {
            return false;
        }

        var host = url.IdnHost.TrimEnd('.');
        return IPAddress.TryParse(host, out var address)
            ? IsPublic(address)
            : host.Length > 0 && !host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                && !host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);
    }

    public async Task<bool> AllowsWithDnsAsync(
        Uri url, IReadOnlySet<string> selfHosts, IReadOnlySet<IPAddress> selfIps, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        ArgumentNullException.ThrowIfNull(selfHosts);
        ArgumentNullException.ThrowIfNull(selfIps);
        if (!Allows(url))
        {
            return false;
        }

        var host = url.IdnHost.TrimEnd('.');
        if (selfHosts.Contains(host, StringComparer.OrdinalIgnoreCase))
        {
            return false;
        }

        IPAddress[] addresses;
        try
        {
            addresses = IPAddress.TryParse(host, out var literal) ? [literal] : await Dns.GetHostAddressesAsync(host, cancellationToken);
        }
        catch (SocketException)
        {
            return false;
        }

        return addresses.Length > 0 && addresses.All(a => Normalized(a) is var n && IsPublic(n) && !selfIps.Contains(n) && !selfIps.Contains(a));
    }

    internal static bool IsPublic(IPAddress address)
    {
        var b = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return !(b[0] is 0 or 10 or 127 or >= 224
                || (b[0] == 100 && b[1] is >= 64 and <= 127)
                || (b[0] == 169 && b[1] == 254)
                || (b[0] == 172 && b[1] is >= 16 and <= 31)
                || (b[0] == 192 && (b[1] == 168 || (b[1] == 0 && b[2] is 0 or 2)))
                || (b[0] == 198 && (b[1] is 18 or 19 || (b[1] == 51 && b[2] == 100)))
                || (b[0] == 203 && b[1] == 0 && b[2] == 113));
        }

        // Global unicast (2000::/3) only, without the ranges that carry an IPv4 address inside (6to4, Teredo).
        return address.AddressFamily == AddressFamily.InterNetworkV6
            && (b[0] & 0xE0) == 0x20
            && !(b[0] == 0x20 && b[1] == 0x02)
            && !(b[0] == 0x20 && b[1] == 0x01 && b[2] == 0 && b[3] == 0);
    }

    private static IPAddress Normalized(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

    internal static ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken) =>
        ConnectCoreAsync(context, new HashSet<string>(), cancellationToken);

    /// <summary>The connect callback that also refuses this instance itself: its own hosts, and whatever they resolve to.</summary>
    internal static Func<SocketsHttpConnectionContext, CancellationToken, ValueTask<Stream>> ConnectGuarding(IReadOnlySet<string> selfHosts) =>
        (context, cancellationToken) => ConnectCoreAsync(context, selfHosts, cancellationToken);

    private static async ValueTask<Stream> ConnectCoreAsync(SocketsHttpConnectionContext context, IReadOnlySet<string> selfHosts, CancellationToken cancellationToken)
    {
        var host = context.DnsEndPoint.Host.TrimEnd('.');
        if (selfHosts.Contains(host, StringComparer.OrdinalIgnoreCase))
        {
            throw new SsrfBlockedException("The address is this instance.");
        }

        var addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
        if (addresses.Length == 0 || !addresses.All(a => IsPublic(Normalized(a))))
        {
            throw new SsrfBlockedException("The address is not a public one.");
        }

        if (selfHosts.Count > 0)
        {
            var own = new HashSet<IPAddress>();
            foreach (var self in selfHosts)
            {
                try
                {
                    own.UnionWith((await Dns.GetHostAddressesAsync(self, cancellationToken)).Select(Normalized));
                }
                catch (SocketException)
                {
                    // A name that does not resolve cannot be the way back in.
                }
            }

            if (addresses.Any(a => own.Contains(Normalized(a))))
            {
                throw new SsrfBlockedException("The address is this instance.");
            }
        }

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
}
