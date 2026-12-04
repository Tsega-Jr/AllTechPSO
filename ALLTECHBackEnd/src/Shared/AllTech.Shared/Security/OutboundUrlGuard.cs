using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AllTech.Shared.Security;

/// <summary>
/// SSRF defence for requests AllTech's servers make to merchant-supplied URLs (webhooks, test pings).
/// <para>
/// Checking a URL when it is saved is not enough: a hostname that resolved to a public address
/// then can later resolve to 127.0.0.1, a private network or the cloud metadata address
/// (169.254.169.254), the classic DNS-rebinding bypass. This handler resolves the host itself on every
/// connection and connects only to public addresses. Redirects are never followed, so a public URL
/// can't bounce the request inward either.
/// </para>
/// </summary>
public static class OutboundUrlGuard
{
    /// <summary>Named HttpClient for calls to merchant URLs.</summary>
    public const string ClientName = "AllTech-merchant-outbound";

    /// <summary>
    /// Registers a guarded named client. Private and loopback targets are allowed only in the
    /// Development environment (local receivers); everywhere else they are refused.
    /// </summary>
    public static IHttpClientBuilder AddMerchantOutboundHttpClient(this IServiceCollection services, string name = ClientName)
        => services.AddHttpClient(name)
            .ConfigurePrimaryHttpMessageHandler(sp => CreateHandler(sp.GetRequiredService<IHostEnvironment>().IsDevelopment()));

    public static SocketsHttpHandler CreateHandler(bool allowPrivateTargets) => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(5),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectCallback = async (context, ct) =>
        {
            var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, ct);
            var allowed = allowPrivateTargets ? addresses : addresses.Where(IsPublic).ToArray();
            if (allowed.Length == 0)
            {
                throw new HttpRequestException(
                    $"Refusing to connect to '{context.DnsEndPoint.Host}': it does not resolve to a public internet address.");
            }

            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(allowed, context.DnsEndPoint.Port, ct);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }
    };

    /// <summary>
    /// False for loopback, private (10/8, 172.16/12, 192.168/16), link-local (169.254/16, incl. cloud
    /// metadata), carrier-grade NAT (100.64/10), "this network", multicast/reserved, and the IPv6
    /// equivalents (link-local, site-local, unique-local fc00::/7, multicast), including IPv4-mapped IPv6.
    /// </summary>
    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) ||
            address.Equals(IPAddress.None) || address.Equals(IPAddress.IPv6None))
        {
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return !(b[0] == 10 ||
                     (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
                     (b[0] == 192 && b[1] == 168) ||
                     (b[0] == 169 && b[1] == 254) ||
                     (b[0] == 100 && b[1] >= 64 && b[1] <= 127) ||
                     b[0] == 0 || b[0] >= 224);
        }

        return !(address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast ||
                 (address.GetAddressBytes()[0] & 0xFE) == 0xFC);
    }
}
