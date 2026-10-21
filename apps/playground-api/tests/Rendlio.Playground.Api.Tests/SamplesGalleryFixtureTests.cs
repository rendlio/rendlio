using System.Net;
using System.Text.Json;
using Rendlio.Playground.Api.Samples;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// FS-16 §13 row <c>play-samples-gallery</c>: "GET /v1/samples, incl. with
/// <c>PLAY_ENABLED=false</c> | static JSON served in both cases; sample URLs resolve; no Turnstile
/// required".
/// </summary>
public sealed class SamplesGalleryFixtureTests
{
    /// <summary>What minimal APIs serialise with, and therefore what a consumer must read with.</summary>
    private static readonly JsonSerializerOptions WebDefaults = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData(null)]
    [InlineData("true")]
    [InlineData("false")]
    public async Task The_gallery_is_served_whatever_the_kill_switch_says(string? enabled)
    {
        // §3.3, verbatim: "It keeps working when PLAY_ENABLED=false — the gallery is exactly what
        // the site falls back to when the kill switch is on (PLAY-40)." A gallery behind the kill
        // switch would leave the island with nothing to fall back TO.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.EnabledKey, enabled));

        using HttpResponseMessage response = await server.Client.GetAsync(new Uri("/v1/samples", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("samples").GetArrayLength().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task The_body_is_byte_identical_with_the_switch_on_and_off()
    {
        // "static JSON served in both cases" — not merely two successful responses, the same
        // document. A gallery that quietly degraded under the kill switch would still pass a
        // status-code check.
        string enabled = await GalleryBodyAsync("true");
        string disabled = await GalleryBodyAsync("false");

        disabled.ShouldBe(enabled);
    }

    [Fact]
    public async Task No_turnstile_and_no_credential_is_required()
    {
        // §3.3: "no Turnstile, no rate-limit beyond Cloudflare defaults, no queue". The observable
        // form of that here is a bare GET with no header of any kind answering 200 — and no
        // challenge coming back.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/v1/samples", UriKind.Relative));
        using HttpResponseMessage response = await server.Client.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.WwwAuthenticate.ShouldBeEmpty();
        response.Headers.Contains("cf-mitigated").ShouldBeFalse();
    }

    [Fact]
    public async Task Every_sample_url_in_the_served_body_is_an_absolute_https_url()
    {
        // The "sample URLs resolve" half of the row, asserted on the wire rather than on the
        // loader's output. Structural, and offline: apps-ci.yml's header forbids reaching a cloud
        // endpoint, and the assets themselves only exist after B2-17 runs.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.SamplesBaseUrlKey, "https://assets.example.test/samples/"));

        using HttpResponseMessage response = await server.Client.GetAsync(new Uri("/v1/samples", UriKind.Relative));
        using JsonDocument body = await PlaygroundServer.BodyAsync(response);

        JsonElement[] samples = [.. body.RootElement.GetProperty("samples").EnumerateArray()];
        samples.ShouldNotBeEmpty();

        foreach (JsonElement sample in samples)
        {
            foreach (string field in new[] { "thumbnailUrl", "resultUrl", "reportUrl" })
            {
                string url = sample.GetProperty(field).GetString().ShouldNotBeNull();
                url.ShouldStartWith("https://assets.example.test/samples/");
                Uri.TryCreate(url, UriKind.Absolute, out _).ShouldBeTrue(url);
            }
        }
    }

    [Fact]
    public async Task The_path_is_the_one_FS_16_names()
    {
        // /v1/samples and nothing else: no /api/ prefix, no trailing-slash variant, no engine token
        // in the path. B1's island fetches this exact string.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        using HttpResponseMessage found = await server.Client.GetAsync(new Uri("/v1/samples", UriKind.Relative));
        using HttpResponseMessage prefixed = await server.Client.GetAsync(new Uri("/api/v1/samples", UriKind.Relative));

        found.StatusCode.ShouldBe(HttpStatusCode.OK);
        prefixed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_malformed_samples_base_fails_the_boot_rather_than_the_request()
    {
        // The gallery is the fallback surface, so it must be the one least able to break at run
        // time: a bad PLAY_SAMPLES_BASE_URL is a deploy mistake and belongs in the startup log.
        InvalidOperationException thrown = await Should.ThrowAsync<InvalidOperationException>(
            () => PlaygroundServer.StartAsync((PlaygroundSettings.SamplesBaseUrlKey, "https://example.test/samples")));

        thrown.Message.ShouldContain(PlaygroundSettings.SamplesBaseUrlKey);
    }

    [Fact]
    public async Task The_cacheable_no_origin_variant_declares_Vary_Origin_too()
    {
        // CorsPolicyTests pins Vary on a request that HAS an Origin. This is the other variant, and
        // it is the one that matters: a shared cache stores the response with no allow-origin header
        // and, without Vary, would then hand it to the island. That breaks the gallery in the
        // browser precisely when the kill switch has sent the island to it (PLAY-40), and no
        // Origin-carrying request would ever reveal it.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        using HttpResponseMessage response = await server.Client.GetAsync(new Uri("/v1/samples", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.Contains("Access-Control-Allow-Origin").ShouldBeFalse(
            "a request with no Origin is the variant a cache stores");
        response.Headers.TryGetValues("Vary", out IEnumerable<string>? vary).ShouldBeTrue(
            "without Vary a shared cache has one entry for two genuinely different responses");
        string.Join(", ", vary ?? []).ShouldContain("Origin");
    }

    [Fact]
    public async Task Serving_the_startup_composed_response_does_not_change_it()
    {
        // §3.3's document is composed once at startup and handed to every request, so it is shared
        // state on the hot path — and this is the surface that has to keep answering while the
        // playground is disabled and the site is pointing everyone at it. Eight requests to the SAME
        // server catch the two ways serving it could stop being idempotent: a later change that
        // resolved asset URLs per request, or one that accumulated onto the response object instead
        // of onto the per-request response headers.
        //
        // Sequential on purpose. An earlier version of this test issued the eight requests
        // simultaneously, and that destabilised the whole assembly: sixteen in-flight loopback
        // requests on top of xUnit's parallel collections starved the process badly enough to stall
        // unrelated tests on other servers past the deadline of the day — then HttpClient's
        // 100-second default, now PlaygroundServer.RequestTimeout — roughly two runs in five.
        // Concurrency safety here is a property of an immutable record handed to
        // TypedResults.Ok — the framework's, not this code's — so buying it with a flaky suite was a
        // bad trade. Idempotence is the part that is ours, and it does not need parallelism to show.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        var bodies = new List<string>(8);
        for (int i = 0; i < 8; i++)
        {
            using HttpResponseMessage response = await server.Client.GetAsync(new Uri("/v1/samples", UriKind.Relative));
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            bodies.Add(await response.Content.ReadAsStringAsync());
        }

        bodies.Distinct(StringComparer.Ordinal).Count().ShouldBe(1);
    }

    [Fact]
    public async Task The_served_body_round_trips_into_the_contract_it_was_serialised_from()
    {
        // The existing assertions read the JSON member by member; this reads it the way a consumer
        // does. B1's island and every later WI in this lane deserialise this body into the shape the
        // service serialised, and a name that matched on only one side of that pair — a JSON
        // attribute added to one record, a naming policy changed on one side — would still pass a
        // member-name assertion while handing a consumer nulls.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        using HttpResponseMessage response = await server.Client.GetAsync(new Uri("/v1/samples", UriKind.Relative));
        string json = await response.Content.ReadAsStringAsync();

        SampleGalleryResponse? parsed = JsonSerializer.Deserialize<SampleGalleryResponse>(json, WebDefaults);

        parsed.ShouldNotBeNull();
        parsed.Samples.ShouldNotBeEmpty();
        foreach (GallerySample sample in parsed.Samples)
        {
            sample.Id.ShouldNotBeNullOrWhiteSpace();
            sample.Title.ShouldNotBeNullOrWhiteSpace();
            sample.Description.ShouldNotBeNullOrWhiteSpace();
            sample.ThumbnailUrl.ShouldStartWith("https://");
            sample.ResultUrl.ShouldStartWith("https://");
            sample.ReportUrl.ShouldStartWith("https://");
        }
    }

    private static async Task<string> GalleryBodyAsync(string enabled)
    {
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.EnabledKey, enabled));

        using HttpResponseMessage response = await server.Client.GetAsync(new Uri("/v1/samples", UriKind.Relative));
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
    }
}
