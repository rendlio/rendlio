using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Errors;
using Rendlio.Playground.Api.RateLimiting;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// FS-16 §13 fixture <c>play-rate-limit-11th</c>: "11th POST in one hour from one IP | 429 +
/// Retry-After; counter table row hashed, no raw IP".
/// </summary>
/// <remarks>
/// <para>Over real HTTP, through the deployed pipeline. Only the table is substituted — the limiter,
/// the settings, the key derivation, the ladder and the error envelope are all the shipped ones, so
/// what this proves is what the service does rather than what a copy of it does.</para>
/// <para>The address is supplied through <c>CF-Connecting-IP</c>, which is what the resolver reads
/// behind Cloudflare; every request in this suite otherwise arrives from <c>127.0.0.1</c> and would
/// share one counter across test classes.</para>
/// </remarks>
public sealed class RateLimitFixtureTests
{
    private const string Header = PlaygroundSettings.DefaultClientIpHeader;
    private const string Address = "203.0.113.11";

    [Fact]
    public async Task The_eleventh_post_in_one_hour_is_429_with_a_retry_after()
    {
        var store = new InMemoryRateLimitCounterStore();
        await using PlaygroundServer server = await StartAsync(store, "2026-08-24T13:30:00Z");

        for (int i = 1; i <= 10; i++)
        {
            using HttpResponseMessage allowed = await PostAsync(server, PlaygroundEndpoints.ConversionsPath);

            allowed.StatusCode.ShouldBe(
                HttpStatusCode.NotImplemented,
                $"request {i} is inside the hour limit, so it reaches the rest of the ladder");
        }

        using HttpResponseMessage refused = await PostAsync(server, PlaygroundEndpoints.ConversionsPath);

        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);

        // 13:30 is half an hour from the end of the 13:00 window.
        refused.Headers.RetryAfter.ShouldNotBeNull().Delta.ShouldBe(TimeSpan.FromSeconds(1800));

        using JsonDocument body = await PlaygroundServer.BodyAsync(refused);
        body.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(["error"]);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe(ApiErrors.RateLimited);
        body.RootElement.TryGetProperty("killSwitch", out _).ShouldBeFalse(
            "the island switches to the gallery on the kill switch's flag, and a rate limit is not one");
    }

    [Fact]
    public async Task Conversions_and_diagnoses_share_one_counter()
    {
        // FS-16 §8.2: "10/h and 30/day per IP (conversions + diagnoses combined)". Six of one and
        // four of the other is ten, so the eleventh is refused whichever route it arrives on.
        //
        // Here the ten requests are counted on their way to a 501, which is this server's honest
        // answer with no storage account and is what makes the point about the KEY without any
        // storage in the picture. DiagnoseLadderTests has the twin where all ten are ACCEPTED.
        var store = new InMemoryRateLimitCounterStore();
        await using PlaygroundServer server = await StartAsync(store, "2026-08-24T13:30:00Z");

        for (int i = 0; i < 6; i++)
        {
            using HttpResponseMessage response = await PostAsync(server, PlaygroundEndpoints.ConversionsPath);
            response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        }

        for (int i = 0; i < 4; i++)
        {
            using HttpResponseMessage response = await PostAsync(server, PlaygroundEndpoints.DiagnosePath);
            response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        }

        using HttpResponseMessage refused = await PostAsync(server, PlaygroundEndpoints.DiagnosePath);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);

        // Two rows for one caller, not two per route: the endpoint is not part of the key.
        store.Rows.Count.ShouldBe(2);
    }

    [Fact]
    public async Task The_counter_rows_are_hashed_and_hold_no_raw_ip()
    {
        // The second half of the fixture row, read off the rows the service actually wrote.
        var store = new InMemoryRateLimitCounterStore();
        await using PlaygroundServer server = await StartAsync(store, "2026-08-24T13:30:00Z");

        using (HttpResponseMessage response = await PostAsync(server, PlaygroundEndpoints.ConversionsPath))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        }

        store.Rows.Count.ShouldBe(2);
        foreach (KeyValuePair<(string PartitionKey, string RowKey), InMemoryRateLimitCounterStore.Row> row in store.Rows)
        {
            row.Key.PartitionKey.Length.ShouldBe(64, "a SHA-256 digest in lower-case hex");
            row.Key.PartitionKey.ShouldNotContain(Address, Case.Insensitive);
            row.Key.RowKey.ShouldNotContain(Address, Case.Insensitive);
            row.Value.Count.ShouldBe(1);
        }

        // And the partition key is the FS-16 §8.2 digest of THIS caller on THIS UTC date — not just
        // "something 64 characters long".
        string expected = RateLimitKey.Compute(
            Address,
            RateLimitWindow.Day(DateTimeOffset.Parse(
                "2026-08-24T13:30:00Z",
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal)));

        store.Rows.Keys.Select(key => key.PartitionKey).Distinct(StringComparer.Ordinal)
            .ShouldBe([expected]);
    }

    [Fact]
    public async Task The_refusal_body_says_nothing_about_the_caller_or_the_limits()
    {
        // A body publishing the limits would be publishing the abuse budget, and one echoing the
        // address would be returning the very thing §8.2 refuses to store.
        var store = new InMemoryRateLimitCounterStore();
        await using PlaygroundServer server = await StartAsync(store, "2026-08-24T13:30:00Z");

        for (int i = 0; i < 10; i++)
        {
            using HttpResponseMessage allowed = await PostAsync(server, PlaygroundEndpoints.ConversionsPath);
            allowed.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        }

        using HttpResponseMessage refused = await PostAsync(server, PlaygroundEndpoints.ConversionsPath);
        string json = await refused.Content.ReadAsStringAsync();

        json.ShouldNotContain(Address, Case.Insensitive);
        json.ShouldNotContain("203.0.113", Case.Insensitive);

        // "Says nothing about the limits" as a property rather than as two spellings of "10" and
        // "30": no digit reaches the body at all, so neither the allowance nor how much of it is
        // spent can be read out of one — and unlike a search for the two numbers, this keeps
        // holding when the message is reworded or the configured limits change.
        json.Where(char.IsAsciiDigit).ShouldBeEmpty(
            "a digit in the refusal body would be publishing part of the abuse budget");
    }

    [Fact]
    public async Task Two_callers_are_limited_separately_over_http()
    {
        var store = new InMemoryRateLimitCounterStore();
        await using PlaygroundServer server = await StartAsync(store, "2026-08-24T13:30:00Z");

        for (int i = 0; i < 10; i++)
        {
            using HttpResponseMessage allowed = await PostAsync(server, PlaygroundEndpoints.ConversionsPath);
            allowed.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        }

        using HttpResponseMessage refused = await PostAsync(server, PlaygroundEndpoints.ConversionsPath);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);

        using HttpResponseMessage other = await PostAsync(
            server, PlaygroundEndpoints.ConversionsPath, address: "198.51.100.4");

        other.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
    }

    [Fact]
    public async Task The_kill_switch_is_still_above_the_rate_check()
    {
        // FS-16 §3.1's order: step 1 is the switch and step 3 is the rate check. A closed playground
        // answers 503 even to a caller who is out of quota — and touches no counter to do it, which
        // is what stops an incident-response flip from spending everyone's allowance.
        var store = new InMemoryRateLimitCounterStore();
        await using PlaygroundServer server = await StartAsync(store, "2026-08-24T13:30:00Z");

        for (int i = 0; i < 10; i++)
        {
            using HttpResponseMessage allowed = await PostAsync(server, PlaygroundEndpoints.ConversionsPath);
            allowed.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        }

        server.Configuration[PlaygroundSettings.EnabledKey] = "false";

        using HttpResponseMessage closed = await PostAsync(server, PlaygroundEndpoints.ConversionsPath);

        closed.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        closed.Headers.RetryAfter.ShouldBeNull("only the rate limit's refusal carries one");

        using JsonDocument body = await PlaygroundServer.BodyAsync(closed);
        body.RootElement.GetProperty("killSwitch").GetBoolean().ShouldBeTrue();

        store.Rows.Values.Select(row => row.Count).ShouldAllBe(count => count == 10);
    }

    [Fact]
    public async Task The_refusal_is_readable_cross_origin_including_its_retry_after()
    {
        // The island on rendlio.com reads this 429 from api.rendlio.com, which is cross-origin by
        // construction (the host's own CORS comment says so). Two separate things have to be true
        // for it to act on the refusal, and only the first has a precedent test — the kill-switch
        // 503's, which pins the allow-origin header on an error response:
        //
        //   1. Access-Control-Allow-Origin, or the browser drops the whole response.
        //   2. Retry-After has to be EXPOSED. The CORS-safelisted response headers are
        //      Cache-Control, Content-Language, Content-Length, Content-Type, Expires,
        //      Last-Modified and Pragma — Retry-After is not among them, so without
        //      Access-Control-Expose-Headers naming it, response.headers.get('Retry-After')
        //      is null in the browser however correct the wire is.
        //
        // ApiErrors.RateLimitedResult calls the header "the actionable half" and FS-16 §3.1 step 3
        // specifies it. Both are defeated for the one client that matters if it cannot be read.
        var store = new InMemoryRateLimitCounterStore();
        await using PlaygroundServer server = await StartAsync(store, "2026-08-24T13:30:00Z");

        for (int i = 0; i < 10; i++)
        {
            using HttpResponseMessage allowed = await PostAsync(server, PlaygroundEndpoints.ConversionsPath);
            allowed.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Post, new Uri(PlaygroundEndpoints.ConversionsPath, UriKind.Relative));
        request.Headers.Add(Header, Address);
        request.Headers.Add("Origin", PlaygroundSettings.DefaultCorsOrigins);

        using HttpResponseMessage refused = await server.Client.SendAsync(request);

        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        refused.Headers.RetryAfter.ShouldNotBeNull().Delta.ShouldBe(TimeSpan.FromSeconds(1800));

        HeaderOrNull(refused, "Access-Control-Allow-Origin")
            .ShouldBe(PlaygroundSettings.DefaultCorsOrigins, "the browser drops a response it may not read");

        HeaderOrNull(refused, "Access-Control-Expose-Headers")
            .ShouldNotBeNull("Retry-After is not CORS-safelisted, so an unexposed one is invisible to the island")
            .ShouldContain("Retry-After", Case.Insensitive);
    }

    [Fact]
    public async Task The_samples_gallery_is_not_rate_limited()
    {
        // FS-16 §3.3: the gallery is the kill-switch fallback and takes "no rate limit beyond
        // Cloudflare's". A gallery behind the app-layer limit would leave the island with nothing to
        // fall back to precisely when a caller had been refused.
        var store = new InMemoryRateLimitCounterStore();
        await using PlaygroundServer server = await StartAsync(store, "2026-08-24T13:30:00Z");

        for (int i = 0; i < 12; i++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/v1/samples", UriKind.Relative));
            request.Headers.Add(Header, Address);

            using HttpResponseMessage response = await server.Client.SendAsync(request);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        store.Rows.ShouldBeEmpty("the gallery counts against nothing");
    }

    [Fact]
    public async Task With_no_storage_configured_the_ladder_still_answers()
    {
        // The developer loop, and any revision whose storage setting is missing: the limiter allows,
        // the boot warned once, and the playground does not close because its inner layer has no
        // table (FS-16 §8.1 makes the edge rule the authoritative one).
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.EnabledKey, "true"));

        for (int i = 0; i < 12; i++)
        {
            using HttpResponseMessage response = await PostAsync(server, PlaygroundEndpoints.ConversionsPath);
            response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        }
    }

    /// <summary>
    /// The deployed host with its rate-limit STORAGE and its clock substituted, and nothing else.
    /// </summary>
    /// <remarks>
    /// No <c>PLAY_STORAGE_*</c> setting is supplied: the store registered here is what the limiter
    /// resolves, so the fixture needs no account and no emulator. That is also why these
    /// registrations go in before the host's own, which are all <c>TryAdd</c>.
    /// </remarks>
    private static Task<PlaygroundServer> StartAsync(InMemoryRateLimitCounterStore store, string utcNow)
    {
        Action<IServiceCollection> configureServices = services =>
        {
            services.AddSingleton<IRateLimitCounterStore>(store);
            services.AddSingleton<TimeProvider>(new TestClock(utcNow));
        };

        return PlaygroundServer.StartAsync(
            null,
            configureServices,
            (PlaygroundSettings.EnabledKey, "true"));
    }

    /// <summary>One response header's value, or null when the response does not carry it.</summary>
    private static string? HeaderOrNull(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out IEnumerable<string>? values) ? string.Join(", ", values) : null;

    private static async Task<HttpResponseMessage> PostAsync(
        PlaygroundServer server,
        string path,
        string address = Address)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative));
        request.Headers.Add(Header, address);

        return await server.Client.SendAsync(request);
    }
}
