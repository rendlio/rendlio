using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// How the service actually receives its settings, and what a bad one does at boot.
/// </summary>
/// <remarks>
/// FS-16 spells every switch as an environment variable — §3.1 step 1 is literally
/// <c>env PLAY_ENABLED</c> — while every other test in this suite supplies <c>PLAY_*</c> as
/// in-memory configuration, because that is the only way two tests can hold two different values at
/// once. That leaves the mechanism itself unpinned, which is what the first test here closes. The
/// rest is the boot-time validation of the two settings that are read once per revision: the README
/// promises a malformed one fails the boot, and only one of its several ways of being malformed was
/// covered.
/// </remarks>
public sealed class HostConfigurationTests
{
    /// <summary>
    /// A probe name in neither namespace on purpose: it is not a service flag, so it belongs to
    /// neither the engine's <c>RENDLIO_*</c> family nor the lane's <c>PLAY_*</c> one.
    /// </summary>
    private const string ProbeVariable = "PLAYGROUND_API_TEST_ENV_PROBE";

    private static readonly string[] SettingKeys =
    [
        PlaygroundSettings.EnabledKey,
        PlaygroundSettings.CorsOriginsKey,
        PlaygroundSettings.SamplesBaseUrlKey,
        PlaygroundSettings.RateLimitsTableKey,
        PlaygroundSettings.RatePerHourKey,
        PlaygroundSettings.RatePerDayKey,
        PlaygroundSettings.ClientIpHeaderKey,
        PlaygroundSettings.StorageAccountKey,
        PlaygroundSettings.StorageEmulatorKey,
    ];

    [Fact]
    public void A_bare_environment_variable_reaches_the_configuration_the_settings_are_read_from()
    {
        // The mechanism, not a value. Every PLAY_* setting arrives as an un-prefixed environment
        // variable on the ACA revision; swap WebApplication.CreateBuilder for CreateEmptyBuilder,
        // or give the environment provider a prefix, and PLAY_ENABLED stops being readable in
        // production while every other test in this suite stays green — they all inject
        // configuration directly and never touch the provider chain.
        //
        // Probed under a unique name rather than under PLAY_ENABLED itself: environment variables
        // are process-global, so setting the real key would race the "unset" cases in
        // KillSwitchBodyFixtureTests, which xUnit runs in a parallel collection.
        Environment.SetEnvironmentVariable(ProbeVariable, "reached");
        try
        {
            using WebApplication app = PlaygroundApiHost.Build([]);

            app.Configuration[ProbeVariable].ShouldBe(
                "reached",
                "an un-prefixed environment variable is how every PLAY_* setting arrives");
        }
        finally
        {
            Environment.SetEnvironmentVariable(ProbeVariable, null);
        }
    }

    [Fact]
    public void Every_setting_key_is_spelled_the_way_an_environment_variable_can_be()
    {
        // A configuration key containing ':' is a section path, which an environment variable can
        // only supply through the double-underscore spelling — so an operator following FS-16 §8.3
        // or the README's table would set a variable this service never reads. The names are also
        // the lane's namespace rather than the engine's (FS-00 §2).
        foreach (string key in SettingKeys)
        {
            key.ShouldStartWith("PLAY_");
            key.ShouldNotContain(":");
            key.All(character =>
                    char.IsAsciiLetterUpper(character) || char.IsAsciiDigit(character) || character == '_')
                .ShouldBeTrue(key + " is not an environment-variable name");
        }

        SettingKeys.Distinct(StringComparer.Ordinal).Count().ShouldBe(SettingKeys.Length);
    }

    [Theory]
    [InlineData("http://assets.example.test/samples/")]      // plain http is blocked as mixed content
    [InlineData("ftp://assets.example.test/samples/")]
    [InlineData("assets.example.test/samples/")]             // not absolute
    [InlineData("/samples/")]
    [InlineData("not a url")]
    [InlineData("https://assets.example.test/samples/?v=1")] // a base carries no query
    [InlineData("https://assets.example.test/samples/#top")] // nor a fragment
    public async Task A_malformed_samples_base_fails_the_boot(string configured)
    {
        // The README publishes "fails the boot, on purpose" for this setting; only the
        // missing-trailing-slash case was pinned. Each value here would otherwise produce a gallery
        // of URLs a browser cannot fetch — and the gallery is the kill-switch fallback, so it is
        // the one surface that must not be able to break at request time.
        InvalidOperationException thrown = await Should.ThrowAsync<InvalidOperationException>(
            () => PlaygroundServer.StartAsync((PlaygroundSettings.SamplesBaseUrlKey, configured)));

        thrown.Message.ShouldContain(PlaygroundSettings.SamplesBaseUrlKey);
    }

    [Theory]
    [InlineData(PlaygroundSettings.SamplesBaseUrlKey, "/samples/", "not an absolute https URL")]
    [InlineData(PlaygroundSettings.SamplesBaseUrlKey, "\\\\assets\\samples\\", "not an absolute https URL")]
    [InlineData(PlaygroundSettings.CorsOriginsKey, "/rendlio.com", "/rendlio.com is not an absolute http(s) URL")]
    [InlineData(PlaygroundSettings.CorsOriginsKey, "C:/rendlio.com", "C:/rendlio.com is not an absolute http(s) URL")]
    public void A_path_like_setting_value_is_refused_with_the_same_reason_on_every_platform(
        string key, string configured, string reason)
    {
        // Each value above parses as an absolute `file:` URI on exactly ONE of the two platforms —
        // a rooted POSIX path on Unix, a UNC or drive-letter path on Windows — so each reaches its
        // reader's guard down a different arm depending on where the suite runs. That is
        // b156759c next door in the sample gallery: two arms, two messages, and only the Linux CI
        // leg ever saw the second one, three pushes after it landed.
        //
        // Both readers here answer "did not parse" and "parsed as something that is not http(s)"
        // with ONE message, which is what makes them platform-invariant. The sibling theories in
        // this file and in CorsPolicyTests assert only that the key is named, so they would stay
        // green through a split; this one asserts the whole sentence, so a split is a red test on
        // exactly one platform — which is what `tools/linux-gate` exists to run.
        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal) { [key] = configured })
            .Build();

        InvalidOperationException thrown =
            Should.Throw<InvalidOperationException>(() => PlaygroundSettings.Read(configuration));

        thrown.Message.ShouldBe($"{key}={configured} is not usable: {reason}.");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task An_unset_or_blank_samples_base_serves_the_documented_default(string? configured)
    {
        // The README's Settings table publishes https://rendlio.com/samples/ as the default and its
        // gallery example shows URLs under it. A default that drifted from the table would leave an
        // operator reading a document that describes a different service.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.SamplesBaseUrlKey, configured));

        using HttpResponseMessage response = await server.Client.GetAsync(new Uri("/v1/samples", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        JsonElement[] samples = [.. body.RootElement.GetProperty("samples").EnumerateArray()];
        samples.ShouldNotBeEmpty();

        foreach (JsonElement sample in samples)
        {
            foreach (string field in new[] { "thumbnailUrl", "resultUrl", "reportUrl" })
            {
                sample.GetProperty(field).GetString().ShouldNotBeNull()
                    .ShouldStartWith(PlaygroundSettings.DefaultSamplesBaseUrl);
            }
        }
    }
}
