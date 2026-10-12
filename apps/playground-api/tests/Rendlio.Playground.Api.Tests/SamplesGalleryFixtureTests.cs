using System.Net;
using System.Text.Json;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// FS-16 §13 row <c>play-samples-gallery</c>: "GET /v1/samples, incl. with
/// <c>PLAY_ENABLED=false</c> | static JSON served in both cases; sample URLs resolve; no Turnstile
/// required".
/// </summary>
public sealed class SamplesGalleryFixtureTests
{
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
        string enabled = await GalleryBodyAsync("true").ConfigureAwait(true);
        string disabled = await GalleryBodyAsync("false").ConfigureAwait(true);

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

    private static async Task<string> GalleryBodyAsync(string enabled)
    {
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.EnabledKey, enabled));

        using HttpResponseMessage response = await server.Client.GetAsync(new Uri("/v1/samples", UriKind.Relative));
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
    }
}
