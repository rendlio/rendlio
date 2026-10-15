using System.Net;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The API's own CORS policy — an FS-16 [OPEN], implemented as the documented fallback.
/// </summary>
/// <remarks>
/// FS-16 §6 specifies Storage CORS ("allow origin <c>https://rendlio.com</c>, method GET, for the
/// pdf.js/report fetches") and says nothing about this API's, yet the island on <c>rendlio.com</c>
/// calls <c>api.rendlio.com</c>, which is cross-origin by construction. Until FS-16 answers, the
/// fallback is <see cref="PlaygroundSettings.CorsOriginsKey"/> defaulting to the flagship origin
/// alone, GET and POST, no credentials.
/// </remarks>
public sealed class CorsPolicyTests
{
    [Fact]
    public void The_default_origin_list_is_the_flagship_site_alone()
    {
        // Staging and preview origins are added by configuration on the environment that needs
        // them, never by widening the default — a preview origin allowed in production is a
        // permanently open door.
        PlaygroundSettings.DefaultCorsOrigins.ShouldBe("https://rendlio.com");
    }

    [Fact]
    public async Task The_flagship_origin_is_allowed_on_the_gallery()
    {
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        using HttpResponseMessage response = await GetWithOrigin(server, "/v1/samples", "https://rendlio.com");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        Header(response, "Access-Control-Allow-Origin").ShouldBe("https://rendlio.com");
    }

    [Fact]
    public async Task An_unlisted_origin_gets_no_allow_header()
    {
        // The response still arrives — CORS is enforced by the browser, not by the server — but
        // without the header, so a page on another origin cannot read it.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        using HttpResponseMessage response = await GetWithOrigin(
            server, "/v1/samples", "https://not-the-site.example");

        Header(response, "Access-Control-Allow-Origin").ShouldBeNull();
    }

    [Fact]
    public async Task A_configured_origin_is_allowed_and_the_default_still_is_not_implied()
    {
        // PLAY_CORS_ORIGINS replaces the default rather than extending it: an environment that
        // lists its own origins says exactly which they are.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.CorsOriginsKey, "https://rendlio.pages.dev, https://staging.rendlio.com"));

        using HttpResponseMessage preview = await GetWithOrigin(server, "/v1/samples", "https://rendlio.pages.dev");
        using HttpResponseMessage production = await GetWithOrigin(server, "/v1/samples", "https://rendlio.com");

        Header(preview, "Access-Control-Allow-Origin").ShouldBe("https://rendlio.pages.dev");
        Header(production, "Access-Control-Allow-Origin").ShouldBeNull();
    }

    [Fact]
    public async Task The_preflight_for_the_islands_post_is_allowed()
    {
        // The island POSTs cross-origin; without this the browser never issues the POST at all.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        using var request = new HttpRequestMessage(HttpMethod.Options, new Uri("/v1/conversions", UriKind.Relative));
        request.Headers.Add("Origin", "https://rendlio.com");
        request.Headers.Add("Access-Control-Request-Method", "POST");
        request.Headers.Add("Access-Control-Request-Headers", "content-type");

        using HttpResponseMessage response = await server.Client.SendAsync(request);

        ((int)response.StatusCode).ShouldBeLessThan(300);
        Header(response, "Access-Control-Allow-Origin").ShouldBe("https://rendlio.com");
        Header(response, "Access-Control-Allow-Methods").ShouldNotBeNull().ShouldContain("POST");
    }

    [Theory]
    [InlineData("https://rendlio.com/")]        // a trailing slash — an Origin header never has one
    [InlineData("https://Rendlio.com")]         // browsers lower-case the host
    [InlineData("https://rendlio.com:443")]     // and drop the scheme's default port
    [InlineData("  https://rendlio.com  ")]     // whitespace around a comma-separated entry
    public async Task A_configured_origin_is_canonicalised_the_way_a_browser_serialises_one(string configured)
    {
        // Each of these would pass validation and then match nothing at all, because the CORS
        // middleware compares the Origin header ordinally. The failure would surface as "CORS is
        // broken in production", not as a bad setting.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.CorsOriginsKey, configured));

        using HttpResponseMessage response = await GetWithOrigin(server, "/v1/samples", "https://rendlio.com");

        Header(response, "Access-Control-Allow-Origin").ShouldBe("https://rendlio.com");
    }

    [Fact]
    public async Task A_non_default_port_survives_canonicalisation()
    {
        // The other half of the same rule: dropping a port that is NOT the scheme's default would
        // widen the policy to a different origin.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.CorsOriginsKey, "http://localhost:5173"));

        using HttpResponseMessage matching = await GetWithOrigin(server, "/v1/samples", "http://localhost:5173");
        using HttpResponseMessage other = await GetWithOrigin(server, "/v1/samples", "http://localhost");

        Header(matching, "Access-Control-Allow-Origin").ShouldBe("http://localhost:5173");
        Header(other, "Access-Control-Allow-Origin").ShouldBeNull();
    }

    [Fact]
    public async Task The_kill_switch_503_carries_the_allow_origin_header()
    {
        // The single most load-bearing cross-origin fact in this work item: the island reads
        // killSwitch: true out of a CROSS-ORIGIN response. Without the allow-origin header the
        // browser drops the body and the island never reaches the gallery — and every other CORS
        // test here would stay green, because they all assert on GET /v1/samples and on preflight.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.EnabledKey, "false"));

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/v1/conversions", UriKind.Relative));
        request.Headers.Add("Origin", "https://rendlio.com");

        using HttpResponseMessage response = await server.Client.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        Header(response, "Access-Control-Allow-Origin").ShouldBe("https://rendlio.com");
    }

    [Fact]
    public async Task The_gallery_response_varies_by_origin()
    {
        // A single-origin policy makes ASP.NET Core omit Vary, and this response genuinely varies by
        // Origin. Behind Cloudflare that is a shared cache away from serving the island a response
        // with no allow-origin header — breaking the gallery exactly when the kill switch sent the
        // island to it.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        using HttpResponseMessage response = await GetWithOrigin(server, "/v1/samples", "https://rendlio.com");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        Header(response, "Vary").ShouldNotBeNull().ShouldContain("Origin");
    }

    [Fact]
    public async Task Credentials_are_never_allowed()
    {
        // This API takes no cookie and no browser-managed auth, so allowing credentials would
        // widen the policy for nothing — and would forbid the wildcard-free origin list from ever
        // being relaxed safely.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        using HttpResponseMessage response = await GetWithOrigin(server, "/v1/samples", "https://rendlio.com");

        Header(response, "Access-Control-Allow-Credentials").ShouldBeNull();
    }

    [Fact]
    public async Task Exactly_one_response_header_is_exposed_and_it_is_not_a_wildcard()
    {
        // The sibling of Credentials_are_never_allowed: what the policy REFUSES to widen.
        // RateLimitFixtureTests.The_refusal_is_readable_cross_origin_including_its_retry_after pins
        // that Retry-After is exposed — the thing the island needs. This pins the other half, that
        // nothing else is, which no assertion of the form "contains Retry-After" can see:
        //
        //   * "*" exposes every response header this API will ever set, without anyone deciding to.
        //     It is also silently inert the moment credentials are ever allowed, so it would fail
        //     open in one deployment and closed in the next.
        //   * a second entry added alongside Retry-After is a widening of what cross-origin script
        //     may read, and belongs in a review rather than in a `params` list nobody re-reads.
        //
        // Exposure is emitted on actual responses, not on preflight, so this asserts on a GET.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        using HttpResponseMessage response = await GetWithOrigin(server, "/v1/samples", "https://rendlio.com");

        Header(response, "Access-Control-Expose-Headers")
            .ShouldNotBeNull()
            .ShouldBe("Retry-After");
    }

    [Theory]
    [InlineData("not-a-url")]
    [InlineData("rendlio.com")]
    [InlineData("ftp://rendlio.com")]
    [InlineData("https://rendlio.com/playground")]
    [InlineData("https://rendlio.com/?x=1")]
    public async Task A_malformed_origin_list_fails_the_boot(string origins)
    {
        // An origin the browser will never send is an entry that silently matches nothing — the
        // failure would surface as "CORS is broken in production" long after the deploy.
        InvalidOperationException thrown = await Should.ThrowAsync<InvalidOperationException>(
            () => PlaygroundServer.StartAsync((PlaygroundSettings.CorsOriginsKey, origins)));

        thrown.Message.ShouldContain(PlaygroundSettings.CorsOriginsKey);
    }

    [Theory]
    [InlineData("https://rendlio.com,not-a-url")]
    [InlineData("not-a-url,https://rendlio.com")]
    [InlineData("https://rendlio.com,https://rendlio.com/playground")]
    public async Task A_malformed_entry_anywhere_in_the_list_fails_the_boot(string origins)
    {
        // The single-entry cases above only ever exercise the first position. A list whose FIRST
        // entry is valid is the realistic shape of this mistake — somebody appends a staging origin
        // to a working production value — and a validator that stopped at the first entry would let
        // the rest through to match nothing.
        InvalidOperationException thrown = await Should.ThrowAsync<InvalidOperationException>(
            () => PlaygroundServer.StartAsync((PlaygroundSettings.CorsOriginsKey, origins)));

        thrown.Message.ShouldContain(PlaygroundSettings.CorsOriginsKey);
    }

    [Theory]
    [InlineData(",")]
    [InlineData(" , ")]
    [InlineData(",,")]
    public async Task A_list_of_nothing_but_separators_fails_the_boot(string origins)
    {
        // Not the same as unset: a set-but-empty value is a deploy that MEANT to configure origins.
        // Falling back to the flagship default there would silently re-allow an origin the operator
        // was in the middle of removing, so it fails instead.
        InvalidOperationException thrown = await Should.ThrowAsync<InvalidOperationException>(
            () => PlaygroundServer.StartAsync((PlaygroundSettings.CorsOriginsKey, origins)));

        thrown.Message.ShouldContain(PlaygroundSettings.CorsOriginsKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_unset_or_blank_list_falls_back_to_the_flagship_origin(string? configured)
    {
        // The README's Settings table publishes https://rendlio.com as the default. A revision that
        // never set PLAY_CORS_ORIGINS still has to serve the island, so this is the shape production
        // runs in until an environment needs more.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.CorsOriginsKey, configured));

        using HttpResponseMessage response = await GetWithOrigin(server, "/v1/samples", "https://rendlio.com");

        Header(response, "Access-Control-Allow-Origin").ShouldBe(PlaygroundSettings.DefaultCorsOrigins);
    }

    [Fact]
    public async Task Every_origin_in_a_configured_list_is_allowed_not_just_the_first()
    {
        // The existing multi-origin test asserts the first entry and that the default is not
        // implied; the second entry is never checked. A canonicalisation loop that overwrote rather
        // than filled its array — or a WithOrigins call handed only origins[0] — would leave the
        // staging origin silently blocked, which is a CORS failure only that environment sees.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.CorsOriginsKey,
             "https://rendlio.com, https://rendlio.pages.dev, https://staging.rendlio.com"));

        foreach (string origin in new[]
        {
            "https://rendlio.com",
            "https://rendlio.pages.dev",
            "https://staging.rendlio.com",
        })
        {
            using HttpResponseMessage response = await GetWithOrigin(server, "/v1/samples", origin);
            Header(response, "Access-Control-Allow-Origin").ShouldBe(origin);
        }
    }

    private static async Task<HttpResponseMessage> GetWithOrigin(PlaygroundServer server, string path, string origin)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Add("Origin", origin);
        return await server.Client.SendAsync(request).ConfigureAwait(false);
    }

    private static string? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out IEnumerable<string>? values)
            ? string.Join(", ", values)
            : null;
}
