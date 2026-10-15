using System.Net;
using System.Net.Sockets;

namespace Rendlio.Playground.Api.RateLimiting;

/// <summary>
/// Which address FS-16 §8.2's "clientIp" is, behind Cloudflare.
/// </summary>
/// <remarks>
/// <para><b>An FS-16 [OPEN].</b> §8.2 says "clientIp" and never names the header. §1 puts this
/// service on ACA behind Cloudflare with ingress allow-listed to Cloudflare's ranges, so the socket
/// peer is Cloudflare and the socket address alone would give every caller in the world the same
/// counter. The documented fallback until FS-16 answers: read
/// <see cref="PlaygroundSettings.ClientIpHeaderKey"/> (default <c>CF-Connecting-IP</c>) when it is
/// present, otherwise the socket address.</para>
/// <para><b>The header is trusted, and that is a deployment property rather than a hope.</b> Any
/// caller can send <c>CF-Connecting-IP</c>; what stops a spoofed one counting is that the only
/// clients able to reach the ingress are Cloudflare's edge nodes, which overwrite the header on
/// every hop. The allow-list is therefore load-bearing for this code, which is why it is written
/// down here as well as in the ops repo: an ingress opened to the internet turns the rate limiter
/// into an opt-in one. The setting exists so a deployment that fronts this service differently can
/// name its own header — or name none, by setting it blank, and get the socket address.</para>
/// <para><b>Normalised, so one caller is one counter.</b> <c>::ffff:10.0.0.1</c> and
/// <c>10.0.0.1</c> are the same host, <c>2001:DB8::1</c> and <c>2001:db8::1</c> are the same
/// address written twice, and <c>fe80::1%12</c> carries the receiving machine's interface index
/// rather than anything about the caller. All three would otherwise be separate keys, each with its
/// own quota.</para>
/// <para><b>Nothing here is logged.</b> The return value is the material
/// <see cref="RateLimitKey.Compute"/> hashes and is never written anywhere else — not to a row, not
/// to a log line, not to a metric dimension (SEC-04, FS-16 §8.2).</para>
/// </remarks>
internal static class ClientIp
{
    /// <summary>
    /// The counter every request with no usable address shares.
    /// </summary>
    /// <remarks>
    /// One bucket rather than one per request, deliberately. A request with neither the header nor
    /// a socket address is not a normal request on this deployment — the ingress always supplies
    /// both — so the safe reading of it is "unattributable", and unattributable requests are
    /// rate-limited together rather than each being handed a fresh quota. It is not a legal
    /// <see cref="IPAddress"/> rendering, so it cannot collide with a real caller's key.
    /// </remarks>
    internal const string Unattributed = "unattributed";

    /// <summary>The caller's address for rate-limiting purposes.</summary>
    /// <param name="context">The request.</param>
    /// <param name="headerName">
    /// The header carrying the real client address, or blank to use the socket address alone.
    /// </param>
    /// <returns>
    /// A normalised address, or <see cref="Unattributed"/>. Never null, never blank — the return
    /// value is hashed, and a blank key would put every caller in one bucket by accident rather
    /// than by decision.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
    internal static string Resolve(HttpContext context, string headerName)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!string.IsNullOrEmpty(headerName)
            && TryFromHeader(context.Request.Headers[headerName], out string? fromHeader))
        {
            return fromHeader;
        }

        IPAddress? peer = context.Connection.RemoteIpAddress;
        return peer is null ? Unattributed : Normalise(peer);
    }

    /// <summary>
    /// The address a configured header carries, if it carries one this code can make sense of.
    /// </summary>
    /// <remarks>
    /// A header that is absent, blank or unparseable falls through to the socket address rather
    /// than to <see cref="Unattributed"/>: the socket address is still an address, and pooling
    /// every malformed header into one bucket would let one caller sending garbage exhaust the
    /// quota of every other caller doing the same. The first comma-separated entry is taken because
    /// <c>CF-Connecting-IP</c> carries exactly one address but a deployment naming
    /// <c>X-Forwarded-For</c> instead would get a list whose first entry is the original client.
    /// </remarks>
    private static bool TryFromHeader(string? value, out string address)
    {
        address = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        int comma = value.IndexOf(',', StringComparison.Ordinal);
        ReadOnlySpan<char> first = (comma < 0 ? value : value[..comma]).AsSpan().Trim();

        if (!IPAddress.TryParse(first, out IPAddress? parsed))
        {
            return false;
        }

        address = Normalise(parsed);
        return true;
    }

    /// <summary>One rendering per host: IPv4-mapped addresses unwrapped, scope ids dropped.</summary>
    private static string Normalise(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            return address.MapToIPv4().ToString();
        }

        // ScopeId is the RECEIVING machine's interface index, not a property of the caller, and it
        // is part of ToString(). Rebuilding from the bytes is what drops it; there is no setter
        // that removes one.
        return address.AddressFamily == AddressFamily.InterNetworkV6 && address.ScopeId != 0
            ? new IPAddress(address.GetAddressBytes()).ToString()
            : address.ToString();
    }
}
