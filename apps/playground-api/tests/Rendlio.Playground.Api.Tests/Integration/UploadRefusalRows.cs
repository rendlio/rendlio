using System.Net;
using System.Text.Json;
using Rendlio.Playground.Api.Conversions;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Tests.Integration;

/// <summary>
/// FS-16 §13 <c>play-encrypted-cfb</c>: "Password-protected xlsx (CFB wrapper) | 422
/// <c>encrypted_file</c>; nothing enqueued or stored".
/// </summary>
/// <remarks>
/// <para><b>What this row adds over <c>ConversionFixtureTests</c>' copy of it.</b> That one drives the
/// same ladder over an in-memory store and can therefore count what it holds; this one drives it over
/// the account the service actually writes to, where "nothing stored" is a statement about a shared
/// container. So the assertion is made where it is exact: the run's OWN queue — which nothing outside
/// this suite writes — is empty afterwards, and the refusal carried no job identifier, which is the
/// only thing a blob path can be composed from (<see cref="JobBlobs.Upload"/>). The positive control
/// beside it shows what an ACCEPTED request does to the same two places, so "nothing happened" is
/// measured against a run where something did.</para>
/// </remarks>
[Collection(ServiceIntegrationSuite.Name)]
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
[Trait(PlaygroundFixtures.RowTraitName, PlaygroundFixtures.EncryptedCfb)]
public sealed class PlayEncryptedCfbTests(ServiceEmulator emulator)
{
    [ServiceFact]
    public async Task Play_encrypted_cfb_is_422_encrypted_file_with_nothing_enqueued_or_stored()
    {
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Api, SharedStacks.ApiOptions);
        int before = await Queue.DepthAsync(stack.ConversionsQueue);

        using (HttpResponseMessage response = await stack.PostAsync(
            ConversionHarness.Body(ConversionHarness.EncryptedWorkbook(), "protected.xlsx")))
        {
            ((int)response.StatusCode).ShouldBe(422);

            using JsonDocument body = await PlaygroundServer.BodyAsync(response);
            body.RootElement.GetProperty("error").GetProperty("code").GetString()
                .ShouldBe("encrypted_file");

            // §3.1 asks for a message "telling the user to remove the password" — the one message on
            // this ladder that has to be actionable rather than merely true.
            body.RootElement.GetProperty("error").GetProperty("message").GetString()
                .ShouldNotBeNull()
                .ShouldContain("password", Case.Insensitive);

            body.RootElement.TryGetProperty("jobId", out _).ShouldBeFalse(
                "a refusal mints no identifier, and a blob path is composed from one");
        }

        (await Queue.DepthAsync(stack.ConversionsQueue)).ShouldBe(before, "nothing enqueued");
    }

    [ServiceFact]
    public async Task An_accepted_upload_is_what_the_refusal_is_measured_against()
    {
        // Without this the row above would pass just as well against a service that refused
        // everything, or one whose queue name was wrong and whose messages went nowhere.
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Api, SharedStacks.ApiOptions);
        int before = await Queue.DepthAsync(stack.ConversionsQueue);

        string jobId = await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook());

        (await ServiceEmulator.ExistsAsync(JobBlobs.UploadsContainer, JobBlobs.Upload(jobId)))
            .ShouldBeTrue();
        (await Queue.DepthAsync(stack.ConversionsQueue)).ShouldBe(before + 1);
    }
}

/// <summary>
/// FS-16 §13 <c>play-oversized-11mb</c>: "11 MB upload | 413 <c>file_too_large</c>; stream cap also
/// triggers on lying Content-Length".
/// </summary>
[Collection(ServiceIntegrationSuite.Name)]
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
[Trait(PlaygroundFixtures.RowTraitName, PlaygroundFixtures.Oversized11Mb)]
public sealed class PlayOversized11MbTests(ServiceEmulator emulator)
{
    /// <summary>Eleven megabytes, as the fixture row names it.</summary>
    private const int ElevenMegabytes = 11 * 1024 * 1024;

    [ServiceFact]
    public async Task Play_oversized_11mb_is_413_file_too_large_against_real_storage()
    {
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Api, SharedStacks.ApiOptions);
        int before = await Queue.DepthAsync(stack.ConversionsQueue);

        using (HttpResponseMessage response = await stack.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(ElevenMegabytes))))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);

            using JsonDocument body = await PlaygroundServer.BodyAsync(response);
            body.RootElement.GetProperty("error").GetProperty("code").GetString()
                .ShouldBe("file_too_large");
        }

        (await Queue.DepthAsync(stack.ConversionsQueue)).ShouldBe(
            before,
            "the cap is above step 10, so a refused body never reaches the container or the queue");
    }

    /// <remarks>
    /// A plain <see cref="FactAttribute"/> and not a <see cref="ServiceFactAttribute"/>: this one
    /// asks a constant, so it is one of the two assertions in this suite that must still run on a
    /// leg with no emulator — <c>tools/linux-gate</c>'s, where every other row here skips.
    /// </remarks>
    /// <remarks>
    /// One of the three rows that carry the promote gate's DEPLOYED leg (see <see cref="StagingLeg"/>).
    /// FS-16 §3.1 puts the Content-Length cap at step 2, ABOVE the rate check at step 3 and the
    /// Turnstile call at step 5 — so this is the one upload refusal a caller with no valid token can
    /// still reach at a deployed service, and it costs that service nothing but a header.
    /// <para>The in-process row above keeps the half this cannot ask: that nothing reached the queue.
    /// A caller of a deployed playground cannot see its queue, and this suite must not acquire the
    /// credential that would let it.</para>
    /// </remarks>
    [DeployedFact]
    public async Task Play_oversized_11mb_is_413_file_too_large_at_the_service_under_test()
    {
        PlaygroundUnderTest playground = await emulator.PlaygroundAsync(
            SharedStacks.Api,
            SharedStacks.ApiOptions);

        using HttpResponseMessage response = await playground.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(ElevenMegabytes)));

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge, playground.ToString());

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString()
            .ShouldBe("file_too_large", playground.ToString());
    }

    [Fact]
    public void Play_oversized_11mb_the_cap_is_the_number_FS_16_states()
    {
        // The 11 MB above is a size a caller picks; this is the boundary the service promises, and it
        // is the one thing a retuned constant would move without any row noticing.
        UploadForm.MaxRequestBytes.ShouldBe(10_485_760);
    }
}

/// <summary>
/// FS-16 §13 <c>play-turnstile-invalid</c>: "Bad token (mocked siteverify) | 403
/// <c>turnstile_failed</c>; no blob written".
/// </summary>
[Collection(ServiceIntegrationSuite.Name)]
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
[Trait(PlaygroundFixtures.RowTraitName, PlaygroundFixtures.TurnstileInvalid)]
public sealed class PlayTurnstileInvalidTests(ServiceEmulator emulator)
{
    [ServiceFact]
    public async Task Play_turnstile_invalid_is_403_turnstile_failed_with_nothing_enqueued()
    {
        ServiceStack stack = await emulator.SharedAsync(
            SharedStacks.TurnstileFails,
            SharedStacks.TurnstileFailsOptions);

        int before = await Queue.DepthAsync(stack.ConversionsQueue);
        int asked = stack.SiteVerify.Requests.Count;

        using (HttpResponseMessage response = await stack.PostAsync(
            ConversionHarness.Body(StubCliBinary.ThreeSheetWorkbook())))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

            using JsonDocument body = await PlaygroundServer.BodyAsync(response);
            body.RootElement.GetProperty("error").GetProperty("code").GetString()
                .ShouldBe("turnstile_failed");
        }

        // The mocked siteverify was actually consulted — otherwise this row would pass just as well
        // against a ladder that had no step 5 at all. One MORE than before, because the composition is
        // shared and the recorder counts every request it has ever made.
        stack.SiteVerify.Requests.Count.ShouldBe(asked + 1);

        (await Queue.DepthAsync(stack.ConversionsQueue)).ShouldBe(before, "no blob written, nothing queued");
    }

    /// <remarks>
    /// One of the three rows that carry the promote gate's DEPLOYED leg (see <see cref="StagingLeg"/>),
    /// and the one that leg asserts MORE strongly than the in-process one: there the refusal comes
    /// from a stubbed transport, here it comes from Cloudflare. §13 says "mocked siteverify" because
    /// a suite cannot mint a good token; it says nothing against letting a real service reject a bad
    /// one, which needs no credential at all.
    /// <para>The in-process row above keeps the two halves this cannot ask — that the endpoint was
    /// really consulted, and that nothing reached the queue.</para>
    /// </remarks>
    [DeployedFact]
    public async Task Play_turnstile_invalid_is_403_turnstile_failed_at_the_service_under_test()
    {
        PlaygroundUnderTest playground = await emulator.PlaygroundAsync(
            SharedStacks.TurnstileFails,
            SharedStacks.TurnstileFailsOptions);

        using HttpResponseMessage response = await playground.PostAsync(
            ConversionHarness.Body(StubCliBinary.ThreeSheetWorkbook()));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, playground.ToString());

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString()
            .ShouldBe("turnstile_failed", playground.ToString());

        // The refusal's discretion, on whichever service answered: a deployed one that echoed the
        // token or Cloudflare's error code would be leaking it into every browser console.
        string text = body.RootElement.ToString();
        text.ShouldNotContain(ConversionHarness.Token, Case.Insensitive);
        text.ShouldNotContain("invalid-input-response", Case.Insensitive);
    }
}

/// <summary>
/// FS-16 §13 <c>play-killswitch-body</c>: "POST with <c>PLAY_ENABLED=false</c> | 503
/// <c>temporarily_disabled</c> with top-level <c>killSwitch: true</c>".
/// </summary>
/// <remarks>
/// Driven at BOTH POST routes. §3.4 runs the same ladder under a second path, and a kill switch that
/// covered only <c>/v1/conversions</c> would leave the diagnose route converting on a day the
/// operator had turned the playground off.
/// </remarks>
[Collection(ServiceIntegrationSuite.Name)]
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
[Trait(PlaygroundFixtures.RowTraitName, PlaygroundFixtures.KillswitchBody)]
public sealed class PlayKillswitchBodyTests(ServiceEmulator emulator)
{
    [ServiceFact]
    public async Task Play_killswitch_body_is_503_temporarily_disabled_with_a_top_level_flag()
    {
        ServiceStack stack = await emulator.SharedAsync(
            SharedStacks.Disabled,
            SharedStacks.DisabledOptions);

        int before = await Queue.DepthAsync(stack.ConversionsQueue);

        foreach (string path in (string[])[PlaygroundEndpoints.ConversionsPath, PlaygroundEndpoints.DiagnosePath])
        {
            using HttpResponseMessage response = await stack.PostAsync(
                ConversionHarness.Body(StubCliBinary.ThreeSheetWorkbook()),
                path: path);

            response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable, path);

            using JsonDocument body = await PlaygroundServer.BodyAsync(response);
            body.RootElement.GetProperty("error").GetProperty("code").GetString()
                .ShouldBe("temporarily_disabled", path);

            // Top-level, beside `error` and not inside it: the island reads it to decide whether to
            // show the gallery instead of the uploader, and a flag nested in the envelope would make
            // that a string match on a code.
            body.RootElement.GetProperty("killSwitch").GetBoolean().ShouldBeTrue(path);
        }

        (await Queue.DepthAsync(stack.ConversionsQueue)).ShouldBe(
            before,
            "a disabled playground stores and enqueues nothing at either route");
    }

    [ServiceFact]
    public async Task Play_killswitch_body_the_switch_is_read_per_request_and_not_at_boot()
    {
        // FS-16 §8.3 bounds a flip at 30 seconds, which is a statement about ONE running instance
        // answering differently — not about two revisions. Nothing here caches the setting, and this
        // is what keeps that true.
        //
        // Its own stack, deliberately: this is the one row that MUTATES a setting on a running
        // server, and a shared composition would carry the flip into whatever ran next.
        await using ServiceStack stack = await ServiceStack.StartAsync(emulator);

        // SubmitAsync registers the job for teardown; PostAsync does not. ROUND 1 [Medium].
        await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook());

        stack.Api.Configuration[PlaygroundSettings.EnabledKey] = "false";

        using HttpResponseMessage after = await stack.PostAsync(
            ConversionHarness.Body(StubCliBinary.ThreeSheetWorkbook()));

        after.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }
}
