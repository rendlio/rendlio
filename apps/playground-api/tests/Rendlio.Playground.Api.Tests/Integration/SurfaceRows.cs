using System.Net;
using System.Text.Json;
using Azure;
using Azure.Data.Tables;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.RateLimiting;

namespace Rendlio.Playground.Api.Tests.Integration;

/// <summary>
/// FS-16 §13 <c>play-samples-gallery</c>: "GET /v1/samples, incl. with <c>PLAY_ENABLED=false</c> |
/// static JSON served in both cases; sample URLs resolve; no Turnstile required".
/// </summary>
/// <remarks>
/// The gallery is what the island falls back TO when the playground is off, so "served in both cases"
/// is the row: a kill switch that took the gallery down with the uploader would leave the site with
/// nothing to show on exactly the day it needs something.
/// </remarks>
[Collection(ServiceIntegrationSuite.Name)]
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
[Trait(PlaygroundFixtures.RowTraitName, PlaygroundFixtures.SamplesGallery)]
public sealed class PlaySamplesGalleryTests(ServiceEmulator emulator)
{
    [ServiceFact]
    public async Task Play_samples_gallery_serves_the_same_document_enabled_and_disabled()
    {
        string enabled = await GalleryAsync(playgroundEnabled: true);
        string disabled = await GalleryAsync(playgroundEnabled: false);

        enabled.ShouldNotBeNullOrWhiteSpace();
        disabled.ShouldBe(enabled, "the gallery is the kill switch's fallback content, not its subject");
    }

    /// <remarks>
    /// One of the three rows that carry the promote gate's DEPLOYED leg (see <see cref="StagingLeg"/>).
    /// The gallery is ungated by construction, so this is the same question against a deployed
    /// revision as against this process's host — and on a promote it is the more interesting one,
    /// because the URLs a deployed revision serves depend on the <c>PLAY_SAMPLES_BASE_URL</c> that
    /// revision was given rather than on the committed document alone.
    /// </remarks>
    [DeployedFact]
    public async Task Play_samples_gallery_every_sample_url_resolves_to_an_absolute_address()
    {
        // "Sample URLs resolve" as a property of the document, not of a network: the island puts
        // these straight into an <a href>, and a relative or malformed one is a dead link on the
        // marketing site rather than a failed request anyone would see in a log.
        PlaygroundUnderTest playground = await emulator.PlaygroundAsync(
            SharedStacks.Api,
            SharedStacks.ApiOptions);

        string document;
        using (HttpResponseMessage response = await playground.Client.GetAsync(
            new Uri(PlaygroundEndpoints.SamplesPath, UriKind.Relative)))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK, playground.ToString());
            document = await response.Content.ReadAsStringAsync();
        }

        using var gallery = JsonDocument.Parse(document);

        JsonElement[] samples = [.. gallery.RootElement.GetProperty("samples").EnumerateArray()];
        samples.ShouldNotBeEmpty(playground.ToString());

        foreach (JsonElement sample in samples)
        {
            // The six members FS-16 §3.3 fixes are id, title, description and these three; the
            // committed document carries PATHS and the endpoint resolves them against
            // PLAY_SAMPLES_BASE_URL, so what a caller receives is what is checked.
            foreach (string field in (string[])["thumbnailUrl", "resultUrl", "reportUrl"])
            {
                string url = sample.GetProperty(field).GetString().ShouldNotBeNull();
                Uri.TryCreate(url, UriKind.Absolute, out Uri? parsed).ShouldBeTrue(url + " @ " + playground);
                parsed.ShouldNotBeNull();
                parsed.Scheme.ShouldBe(Uri.UriSchemeHttps, url + " @ " + playground);
            }
        }
    }

    [ServiceFact]
    public async Task Play_samples_gallery_asks_no_turnstile_question()
    {
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Api, SharedStacks.ApiOptions);
        int asked = stack.SiteVerify.Requests.Count;

        using HttpResponseMessage response = await stack.Client.GetAsync(
            new Uri(PlaygroundEndpoints.SamplesPath, UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");

        stack.SiteVerify.Requests.Count.ShouldBe(
            asked,
            "a GET of the gallery carries no token and must not need one");
    }

    private async Task<string> GalleryAsync(bool playgroundEnabled)
    {
        ServiceStack stack = playgroundEnabled
            ? await emulator.SharedAsync(SharedStacks.Api, SharedStacks.ApiOptions)
            : await emulator.SharedAsync(SharedStacks.Disabled, SharedStacks.DisabledOptions);

        using HttpResponseMessage response = await stack.Client.GetAsync(
            new Uri(PlaygroundEndpoints.SamplesPath, UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.OK, "PLAY_ENABLED=" + playgroundEnabled);
        return await response.Content.ReadAsStringAsync();
    }
}

/// <summary>
/// FS-16 §13 <c>play-diagnose-privacy</c>: "POST /v1/diagnose happy path | <c>done</c> carries
/// <c>reportUrl</c> only — no <c>resultUrl</c>, no <c>thumbnails</c>, no out.pdf blob exists; report
/// is structure-only (ENG-12)".
/// </summary>
/// <remarks>
/// The row is a privacy claim and it has two halves that fail independently: a body that carried a
/// result URL would hand a caller a document, and a blob that existed would mean one was produced
/// whether or not anybody was told. So both are asserted, against a real container.
/// </remarks>
[Collection(ServiceIntegrationSuite.Name)]
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
[Trait(PlaygroundFixtures.RowTraitName, PlaygroundFixtures.DiagnosePrivacy)]
public sealed class PlayDiagnosePrivacyTests(ServiceEmulator emulator)
{
    [ServiceFact]
    public async Task Play_diagnose_privacy_done_carries_a_report_url_and_nothing_else()
    {
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        string jobId = await stack.SubmitAsync(
            StubCliBinary.ThreeSheetWorkbook(),
            path: PlaygroundEndpoints.DiagnosePath);

        using JsonDocument done = await stack.AwaitTerminalAsync(jobId);

        done.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Done);
        done.RootElement.GetProperty("reportUrl").GetString().ShouldNotBeNullOrWhiteSpace();

        done.RootElement.TryGetProperty("resultUrl", out _).ShouldBeFalse("no resultUrl");
        done.RootElement.TryGetProperty("thumbnails", out _).ShouldBeFalse("no thumbnails");

        // And the grant list, which is the same claim one layer down: a route that omitted the field
        // but still minted the URL would have handed the document to whoever read the log.
        stack.GrantsFor(jobId).ShouldHaveSingleItem().BlobName.ShouldBe(JobBlobs.Report(jobId));
    }

    [ServiceFact]
    public async Task Play_diagnose_privacy_writes_no_document_and_no_thumbnail_at_all()
    {
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        string jobId = await stack.SubmitAsync(
            StubCliBinary.ThreeSheetWorkbook(),
            path: PlaygroundEndpoints.DiagnosePath);

        using (JsonDocument done = await stack.AwaitTerminalAsync(jobId))
        {
            done.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Done);
        }

        (await ServiceEmulator.ExistsAsync(JobBlobs.ResultsContainer, JobBlobs.Result(jobId)))
            .ShouldBeFalse("FS-16 §3.4: no out.pdf blob exists");
        (await ServiceEmulator.ExistsAsync(JobBlobs.ResultsContainer, JobBlobs.Thumbnail(jobId, 1)))
            .ShouldBeFalse("and no page image either");

        // The report IS written — the row is "reportUrl only", not "nothing at all".
        (await ServiceEmulator.ExistsAsync(JobBlobs.ResultsContainer, JobBlobs.Report(jobId)))
            .ShouldBeTrue();
    }

    [ServiceFact]
    public async Task Play_diagnose_privacy_the_report_says_it_was_a_diagnose_run()
    {
        // ENG-12's "structure-only" is a property of the report the ENGINE writes, and the CLI seam
        // is what carries the request for it. What this composition can state is that the run really
        // took the diagnose verb rather than a convert that happened to skip its upload — which is
        // the failure that would leave every assertion above green.
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        string jobId = await stack.SubmitAsync(
            StubCliBinary.ThreeSheetWorkbook(),
            path: PlaygroundEndpoints.DiagnosePath);

        using (JsonDocument done = await stack.AwaitTerminalAsync(jobId))
        {
            done.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Done);
        }

        byte[] report = (await ServiceEmulator.ReadAsync(
            JobBlobs.ResultsContainer,
            JobBlobs.Report(jobId))).ShouldNotBeNull();

        using var parsed = JsonDocument.Parse(report);
        parsed.RootElement.GetProperty("mode").GetString().ShouldBe("diagnose");
        parsed.RootElement.GetProperty("pages").GetProperty("count").GetInt32().ShouldBe(
            0,
            "FS-10 §3: diagnose never writes a document, so it paginates nothing");
    }
}

/// <summary>
/// FS-16 §13 <c>play-rate-limit-11th</c>: "11th POST in one hour from one IP | 429 + Retry-After;
/// counter table row hashed, no raw IP".
/// </summary>
/// <remarks>
/// <para>Driven against a REAL Azure Table, which is the half no other row in this lane reaches: the
/// limiter's own suite substitutes the transport, and a store that never wrote a row would satisfy it
/// just as well. Here the eleventh POST is refused because a row in a real table says ten came
/// before it.</para>
/// <para>Ten accepted uploads is what the row costs, and they are real: ten blobs and ten queue
/// messages, all on this stack's own queue and all torn down with it.</para>
/// </remarks>
[Collection(ServiceIntegrationSuite.Name)]
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
[Trait(PlaygroundFixtures.RowTraitName, PlaygroundFixtures.RateLimit11Th)]
public sealed class PlayRateLimit11ThTests(ServiceEmulator emulator)
{
    /// <summary>The caller. A documentation range, so it can never be anybody's real address.</summary>
    private const string Caller = "203.0.113.211";

    [ServiceFact]
    public async Task Play_rate_limit_11th_is_429_with_a_retry_after()
    {
        // Its own stack, and one of only three rows that needs one: the counter table IS the subject,
        // so a table another row had already written would make "the eleventh" arrive somewhere else.
        await using ServiceStack stack = await ServiceStack.StartAsync(emulator);

        PlaygroundSettings.DefaultRatePerHour.ShouldBe(10, "the row's arithmetic is FS-16 §8.2's");

        // SubmitAsync and not PostAsync: it asserts the 202 itself AND registers the job for
        // teardown. ROUND 1 [Medium] — the ten accepted uploads here plus one more in
        // play-killswitch-body were the twelve `uploads/{jobId}/in.xlsx` blobs a run used to leave
        // behind on an ambient emulator, against this row's own claim that they are "all torn down
        // with it".
        for (int request = 1; request <= PlaygroundSettings.DefaultRatePerHour; request++)
        {
            await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook(), address: Caller);
        }

        using HttpResponseMessage refused = await stack.PostAsync(
            ConversionHarness.Body(StubCliBinary.ThreeSheetWorkbook()),
            Caller);

        ((int)refused.StatusCode).ShouldBe(429);

        using JsonDocument body = await PlaygroundServer.BodyAsync(refused);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("rate_limited");

        // The actionable half. Without it the island can only tell the visitor to try again some time.
        refused.Headers.RetryAfter.ShouldNotBeNull();
        (refused.Headers.RetryAfter.Delta ?? TimeSpan.Zero).ShouldBeGreaterThan(TimeSpan.Zero);
    }

    [ServiceFact]
    public async Task Play_rate_limit_11th_the_counter_row_carries_a_digest_and_never_the_address()
    {
        await using ServiceStack stack = await ServiceStack.StartAsync(emulator);

        await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook(), address: Caller);

        TableClient table = ServiceEmulator.Tables().GetTableClient(stack.RateLimitsTable);

        TableEntity[] rows = [];
        await foreach (Page<TableEntity> page in table.QueryAsync<TableEntity>().AsPages())
        {
            rows = [.. rows, .. page.Values];
        }

        rows.ShouldNotBeEmpty("FS-16 §8.2 counts in a table, and this is that table");

        foreach (TableEntity row in rows)
        {
            // 64 lower-case hex characters and nothing else. An address that had merely been
            // *transformed* — reversed, base64'd, prefixed — would still be an address.
            row.PartitionKey.Length.ShouldBe(64);
            row.PartitionKey.ShouldAllBe(character => Uri.IsHexDigit(character) && !char.IsUpper(character));

            string all = row.PartitionKey + "|" + row.RowKey + "|" + string.Join('|', row.Keys);
            all.ShouldNotContain(Caller, Case.Insensitive);
            all.ShouldNotContain("203.0.113", Case.Insensitive);
        }

        // And the digest really is the one the service computes for this caller, rather than any
        // 64-character string: a store that hashed the wrong material would count every caller into
        // one bucket and refuse the whole internet on the eleventh request.
        var window = RateLimitWindow.Hour(stack.Clock.GetUtcNow());
        rows.Select(row => row.PartitionKey)
            .ShouldContain(RateLimitKey.Compute(Caller, window));
    }
}
