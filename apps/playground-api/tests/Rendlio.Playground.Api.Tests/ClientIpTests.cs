using System.Net;
using Microsoft.AspNetCore.Http;
using Rendlio.Playground.Api.RateLimiting;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// Which address a request counts against — the FS-16 [OPEN] this work item resolves with a
/// documented fallback.
/// </summary>
/// <remarks>
/// Two things are being pinned. That the configured header wins when it carries a usable address,
/// because behind Cloudflare the socket peer is Cloudflare and every caller in the world would
/// otherwise share one counter. And that one host produces one key however its address is written,
/// because an IPv4-mapped address, an upper-case IPv6 address and a scope-suffixed one would
/// otherwise each get a full quota of their own.
/// </remarks>
public sealed class ClientIpTests
{
    private const string Header = PlaygroundSettings.DefaultClientIpHeader;

    [Fact]
    public void The_configured_header_wins_over_the_socket()
    {
        ClientIp.Resolve(Request("203.0.113.7", peer: "198.51.100.4"), Header).ShouldBe("203.0.113.7");
    }

    [Fact]
    public void A_header_named_by_configuration_is_the_one_that_is_read()
    {
        // PLAY_CLIENT_IP_HEADER exists so a deployment fronted by something other than Cloudflare
        // can name its own; a resolver that only ever read CF-Connecting-IP would make the setting
        // decorative.
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Real-IP"] = "203.0.113.7";
        context.Connection.RemoteIpAddress = IPAddress.Parse("198.51.100.4");

        ClientIp.Resolve(context, "X-Real-IP").ShouldBe("203.0.113.7");
        ClientIp.Resolve(context, Header).ShouldBe("198.51.100.4");
    }

    [Fact]
    public void An_empty_header_name_means_the_socket_address_alone()
    {
        // The deployment that is NOT behind a proxy. Trusting a header there would let any caller
        // choose their own rate-limit bucket by sending one.
        ClientIp.Resolve(Request("203.0.113.7", peer: "198.51.100.4"), string.Empty)
            .ShouldBe("198.51.100.4");
    }

    [Theory]
    [InlineData(null)]              // no header at all
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-an-address")]
    [InlineData("203.0.113.7.8")]
    public void An_absent_or_unusable_header_falls_back_to_the_socket(string? headerValue)
    {
        // To the socket rather than to "unattributed": the socket address is still an address, and
        // pooling every malformed header into one bucket would let one caller sending garbage
        // exhaust the quota of every other caller doing the same.
        ClientIp.Resolve(Request(headerValue, peer: "198.51.100.4"), Header).ShouldBe("198.51.100.4");
    }

    [Fact]
    public void A_comma_separated_header_takes_the_first_entry()
    {
        // CF-Connecting-IP carries exactly one address, but a deployment naming X-Forwarded-For
        // gets a list whose first entry is the original client.
        ClientIp.Resolve(Request("203.0.113.7, 198.51.100.4, 192.0.2.9", peer: null), Header)
            .ShouldBe("203.0.113.7");
    }

    [Theory]
    [InlineData("::ffff:203.0.113.7", "203.0.113.7")]   // the same host, written as IPv4-mapped IPv6
    [InlineData("2001:DB8::1", "2001:db8::1")]          // case is not part of an address
    [InlineData("2001:0db8:0000::0001", "2001:db8::1")] // nor is a long-hand rendering
    [InlineData("  203.0.113.7  ", "203.0.113.7")]
    public void One_host_is_one_counter_however_its_address_is_written(string configured, string expected)
    {
        ClientIp.Resolve(Request(configured, peer: null), Header).ShouldBe(expected);
    }

    [Fact]
    public void An_ipv6_scope_id_is_dropped()
    {
        // The scope id is the RECEIVING machine's interface index and is part of ToString(), so a
        // link-local caller arriving on two interfaces would otherwise get two quotas — and the
        // index says nothing about the caller at all.
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("fe80::1%12");

        ClientIp.Resolve(context, Header).ShouldBe("fe80::1");
    }

    [Fact]
    public void A_request_with_neither_a_header_nor_a_socket_address_is_unattributed()
    {
        // One shared bucket rather than one fresh quota each: this is not a normal request on this
        // deployment, and the safe reading of an unattributable request is that it is limited
        // together with the others.
        ClientIp.Resolve(Request(null, peer: null), Header).ShouldBe(ClientIp.Unattributed);
        ClientIp.Unattributed.ShouldNotBeNullOrWhiteSpace();

        // Not a legal address rendering, so it cannot collide with a real caller's key.
        IPAddress.TryParse(ClientIp.Unattributed, out _).ShouldBeFalse();
    }

    [Fact]
    public void A_null_context_is_a_programming_error()
    {
        Should.Throw<ArgumentNullException>(() => ClientIp.Resolve(null!, Header));
    }

    private static DefaultHttpContext Request(string? headerValue, string? peer)
    {
        var context = new DefaultHttpContext();
        if (headerValue is not null)
        {
            context.Request.Headers[Header] = headerValue;
        }

        if (peer is not null)
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(peer);
        }
        else
        {
            // DefaultHttpContext has no peer of its own, but say so rather than rely on it: the
            // "unattributed" case is the one this must be exact about.
            context.Connection.RemoteIpAddress = null;
        }

        return context;
    }
}
