using System.Net;
using System.Text.Json;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// FS-16 §13 row <c>play-killswitch-body</c>: "POST with <c>PLAY_ENABLED=false</c> | 503
/// <c>temporarily_disabled</c> with top-level <c>killSwitch: true</c>".
/// </summary>
/// <remarks>
/// The flag is the island's cue (FS-17 §6, PLAY-40): on seeing it the island leaves the upload state
/// and shows the §3.3 gallery. So the assertion is on the exact member the island looks for, at the
/// top level, and on the status code the drill in B2-19 will look for.
/// </remarks>
public sealed class KillSwitchBodyFixtureTests
{
    private static readonly string[] PostPaths = ["/v1/conversions", "/v1/diagnose"];

    [Theory]
    [InlineData("/v1/conversions")]
    [InlineData("/v1/diagnose")]
    public async Task A_post_with_the_switch_off_is_503_temporarily_disabled_with_the_flag(string path)
    {
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.EnabledKey, "false"));

        using HttpResponseMessage response = await Post(server, path);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.EnumerateObject().Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["error", "killSwitch"]);
        body.RootElement.GetProperty("killSwitch").GetBoolean().ShouldBeTrue();
        body.RootElement.GetProperty("error").GetProperty("code").GetString()
            .ShouldBe("temporarily_disabled");
        body.RootElement.GetProperty("error").GetProperty("message").GetString()
            .ShouldNotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("True")]
    [InlineData("1")]
    public async Task Any_value_that_is_not_the_string_true_closes_the_post_surface(string? enabled)
    {
        // §3.1 step 1 is `PLAY_ENABLED != "true"`. An unset variable is the state a revision that
        // never configured the switch is in, and it must be closed rather than open — a playground
        // that came up enabled because nobody set the flag is the failure §8.3 exists to prevent.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.EnabledKey, enabled));

        foreach (string path in PostPaths)
        {
            using HttpResponseMessage response = await Post(server, path);
            response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable, path);
        }
    }

    [Theory]
    [InlineData("/v1/conversions")]
    [InlineData("/v1/diagnose")]
    public async Task With_the_switch_on_the_gate_is_open_and_the_ladder_is_honest(string path)
    {
        // B2-07 is step 1 of the ladder only: the gate, then a refusal that says so. 501 rather
        // than a fabricated 202 — claiming to have accepted a conversion would be a lie the caller
        // could not detect. B2-08 and B2-10 replace this arm, below the gate, never above it.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.EnabledKey, "true"));

        using HttpResponseMessage response = await Post(server, path);

        response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("not_implemented");
        body.RootElement.TryGetProperty("killSwitch", out _).ShouldBeFalse(
            "killSwitch is what the island switches on; only the kill switch may set it");
    }

    [Fact]
    public async Task The_probe_answers_while_the_switch_is_off()
    {
        // Deliberate: if the kill switch failed the container probe, flipping it would kill the
        // revision and take the §3.3 gallery — the fallback — down with the playground.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.EnabledKey, "false"));

        using HttpResponseMessage response = await server.Client.GetAsync(new Uri("/health", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("status").GetString().ShouldBe("ok");
        body.RootElement.GetProperty("service").GetString().ShouldBe("playground-api");
        body.RootElement.GetProperty("version").GetString().ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task The_probe_leaks_no_configuration()
    {
        // An anonymous endpoint that echoed settings would be an unauthenticated read of the app's
        // configuration.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync();

        using HttpResponseMessage response = await server.Client.GetAsync(new Uri("/health", UriKind.Relative));
        string json = await response.Content.ReadAsStringAsync();

        json.ShouldNotContain("PLAY_", Case.Sensitive);
        json.ShouldNotContain("secret", Case.Insensitive);
        json.ShouldNotContain("token", Case.Insensitive);

        using var body = JsonDocument.Parse(json);
        body.RootElement.EnumerateObject().Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["service", "status", "version"]);
    }

    private static Task<HttpResponseMessage> Post(PlaygroundServer server, string path) =>
        server.Client.PostAsync(new Uri(path, UriKind.Relative), content: null);
}
