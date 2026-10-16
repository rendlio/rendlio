using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Api.Conversions;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.RateLimiting;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// <c>POST /v1/diagnose</c> — FS-16 §3.4, over real HTTP.
/// </summary>
/// <remarks>
/// <para><b>§3.4 is mostly a statement about §3.1</b>: "identical fields and identical validation
/// ladder to §3.1 (kill switch, size, rate limit, Turnstile, extension, magic bytes, options — same
/// guards, same error codes)". So the first suite below is not a second copy of
/// <see cref="ConversionLadderTests"/> — it sends BYTE-FOR-BYTE the same request to both routes and
/// asserts the two answers agree, rung by rung and including the order pairs. That is the claim
/// §3.4 actually makes, and it is the one a future edit could break.</para>
/// <para><b>Then the three differences, each on its own.</b> The queue message's <c>mode</c>, the
/// <c>options.pdfa</c> refusal, and the §8.2 allowance the two routes share. Everything else §3.4
/// mentions is a property of a job rather than of this POST — the <c>done</c> body's
/// <c>reportUrl</c>-only shape is <see cref="JobStatusModeSeamTests"/>' and
/// <see cref="DiagnoseFixtureTests"/>' — and the end-to-end row with the real worker is B2-18's.</para>
/// </remarks>
public sealed class DiagnoseLadderTests
{
    private const string ClosedGate = "step 1: the kill switch";
    private const string OversizedHeader = "step 2: a Content-Length over the cap";
    private const string NoToken = "step 4: no turnstileToken";
    private const string NotMultipart = "step 4: a body that is not a form";
    private const string RefusedToken = "step 5: a token siteverify refuses";
    private const string WrongExtension = "step 6: an extension outside the two";
    private const string WrongMagic = "step 7: bytes that are not a workbook";
    private const string EncryptedWorkbook = "step 7: the CFB wrapper";
    private const string UnknownOption = "step 8: an unknown options member";
    private const string GateBeatsSize = "order: step 1 beats step 2";
    private const string SizeBeatsToken = "order: step 2 beats step 5";
    private const string TokenBeatsExtension = "order: step 4 beats step 6";
    private const string TurnstileBeatsExtension = "order: step 5 beats step 6";
    private const string ExtensionBeatsEncrypted = "order: step 6 beats step 7";
    private const string MagicBeatsOptions = "order: step 7 beats step 8";

    /// <summary>A body one byte over FS-16 §3.1 step 2's cap, before the multipart envelope.</summary>
    private const int OverTheCap = (int)UploadForm.MaxRequestBytes + 1;

    /// <summary>Which harness a probe needs — the only thing the rows differ by beyond their bytes.</summary>
    private enum Setup
    {
        /// <summary>A passing siteverify and an open playground.</summary>
        Open,

        /// <summary><c>PLAY_ENABLED=false</c>.</summary>
        Closed,

        /// <summary>A siteverify that answers failure.</summary>
        RefusingTurnstile,
    }

    // ── §3.4's "identical validation ladder … same guards, same error codes". ─────────────────────

    [Theory]
    [InlineData(ClosedGate)]
    [InlineData(OversizedHeader)]
    [InlineData(NoToken)]
    [InlineData(NotMultipart)]
    [InlineData(RefusedToken)]
    [InlineData(WrongExtension)]
    [InlineData(WrongMagic)]
    [InlineData(EncryptedWorkbook)]
    [InlineData(UnknownOption)]
    [InlineData(GateBeatsSize)]
    [InlineData(SizeBeatsToken)]
    [InlineData(TokenBeatsExtension)]
    [InlineData(TurnstileBeatsExtension)]
    [InlineData(ExtensionBeatsEncrypted)]
    [InlineData(MagicBeatsOptions)]
    public async Task A_rung_answers_a_diagnose_request_exactly_as_it_answers_a_conversion(string rung)
    {
        // Both posts go to ONE server, and the conversions one goes first: if the diagnose route had
        // its own ladder, the row would still name the rung that answered — and the assertion that
        // fails is the comparison, which is what §3.4 is about. Nothing is stored by any of these,
        // so the two posts cannot interfere; the rate limiter is unconfigured in this harness and
        // allows both (its own row is below).
        LadderProbe probe = Probe(rung);

        Func<StubSiteVerifyHandler>? siteVerify =
            probe.Setup == Setup.RefusingTurnstile ? StubSiteVerifyHandler.Failing : null;

        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            siteVerify,
            settings: probe.Setup == Setup.Closed ? [(PlaygroundSettings.EnabledKey, "false")] : []);

        using HttpResponseMessage viaConversions = await harness.PostRawAsync(
            probe.ContentType, probe.Bytes, path: PlaygroundEndpoints.ConversionsPath);
        using HttpResponseMessage viaDiagnose = await harness.PostRawAsync(
            probe.ContentType, probe.Bytes, path: PlaygroundEndpoints.DiagnosePath);

        viaConversions.StatusCode.ShouldBe(probe.Status, rung + ", via /v1/conversions");
        viaDiagnose.StatusCode.ShouldBe(probe.Status, rung + ", via /v1/diagnose");

        (await CodeOf(viaConversions)).ShouldBe(probe.Code, rung + ", via /v1/conversions");
        (await CodeOf(viaDiagnose)).ShouldBe(probe.Code, rung + ", via /v1/diagnose");

        harness.Uploads.Count.ShouldBe(0, rung + ": nothing is stored above step 10");
        harness.Queue.Messages.ShouldBeEmpty(rung + ": nothing is enqueued above step 11");
    }

    [Fact]
    public async Task The_kill_switch_refusal_carries_the_islands_flag_on_this_route_too()
    {
        // The one refusal whose body has a member the others must not have. The island switches to
        // the §3.3 gallery on it, and it is the same island whichever route it had posted to.
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            settings: [(PlaygroundSettings.EnabledKey, "false")]);

        using HttpResponseMessage response = await harness.PostValidAsync(
            path: PlaygroundEndpoints.DiagnosePath);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("killSwitch").GetBoolean().ShouldBeTrue();

        harness.SiteVerify.Requests.ShouldBeEmpty("the gate is above step 5 on both routes");
    }

    // ── Difference 1: the §4 message's `mode`. ────────────────────────────────────────────────────

    [Fact]
    public async Task Step_11_enqueues_mode_diagnose()
    {
        // §3.4: "the queue message carries mode: 'diagnose' (§4); the worker runs `rendlio
        // diagnose` (§5)". The discriminator is the whole of how the worker knows, so it is read off
        // the bytes that went on the queue rather than off a type.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostValidAsync(
            path: PlaygroundEndpoints.DiagnosePath);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        using var message = JsonDocument.Parse(harness.Queue.Messages.ShouldHaveSingleItem());
        message.RootElement.GetProperty("mode").GetString().ShouldBe("diagnose");
    }

    [Fact]
    public async Task The_diagnose_message_differs_from_the_conversion_one_in_the_mode_and_the_job_alone()
    {
        // The same clock, the same options, the same workbook — so every member except `jobId` and
        // the two things derived from it should be identical. A message that started carrying
        // something else per mode (a different container, a dropped options object) fails here rather
        // than at the worker, which reads §4 from the FS and not from this repository.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using (HttpResponseMessage converted = await harness.PostValidAsync(
            path: PlaygroundEndpoints.ConversionsPath))
        {
            converted.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        }

        using (HttpResponseMessage diagnosed = await harness.PostValidAsync(
            path: PlaygroundEndpoints.DiagnosePath))
        {
            diagnosed.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        }

        harness.Queue.Messages.Count.ShouldBe(2);

        using var convert = JsonDocument.Parse(harness.Queue.Messages[0]);
        using var diagnose = JsonDocument.Parse(harness.Queue.Messages[1]);

        diagnose.RootElement.EnumerateObject().Select(property => property.Name)
            .ShouldBe([.. convert.RootElement.EnumerateObject().Select(property => property.Name)]);

        convert.RootElement.GetProperty("mode").GetString().ShouldBe("convert");
        diagnose.RootElement.GetProperty("mode").GetString().ShouldBe("diagnose");

        diagnose.RootElement.GetProperty("schemaVersion").GetInt32()
            .ShouldBe(convert.RootElement.GetProperty("schemaVersion").GetInt32());
        diagnose.RootElement.GetProperty("enqueuedUtc").GetString()
            .ShouldBe(convert.RootElement.GetProperty("enqueuedUtc").GetString());
        diagnose.RootElement.GetProperty("options").GetRawText()
            .ShouldBe(convert.RootElement.GetProperty("options").GetRawText());

        // And the input blob is the same container and the same name under each job's own prefix —
        // there is no `diagnose-uploads`.
        string diagnoseJob = diagnose.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();
        diagnose.RootElement.GetProperty("inputBlob").GetString()
            .ShouldBe("uploads/" + diagnoseJob + "/in.xlsx");
    }

    // ── Difference 2: `options.pdfa`. ─────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("""{"pdfa":true}""")]
    [InlineData("""{"pdfa":true,"email":"a@b.example"}""")]
    [InlineData("""{"corpusOptIn":true,"pdfa":true}""")]
    public async Task Step_8_a_diagnose_request_for_pdfa_is_400_bad_options(string options)
    {
        // §3.4: "options.pdfa is rejected (400 bad_options)". The SAME body is posted to
        // /v1/conversions in the second half, and is accepted there — which is what makes this a
        // mode rule rather than a new parse rule, and what would fail if the refusal had been put in
        // ConversionOptions.TryParse instead.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage refused = await harness.PostValidAsync(
            options, path: PlaygroundEndpoints.DiagnosePath);

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest, options);
        (await CodeOf(refused)).ShouldBe("bad_options");

        harness.Uploads.Count.ShouldBe(0, "step 8 is above step 10");
        harness.Queue.Messages.ShouldBeEmpty();

        using HttpResponseMessage accepted = await harness.PostValidAsync(
            options, path: PlaygroundEndpoints.ConversionsPath);

        accepted.StatusCode.ShouldBe(HttpStatusCode.Accepted, options + " is a conversion's business");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    [InlineData("""{"pdfa":false}""")]
    [InlineData("""{"pdfa":false,"email":"a@b.example","marketingOptIn":true,"corpusOptIn":true}""")]
    public async Task Step_8_a_diagnose_request_that_did_not_ask_for_pdfa_is_accepted(string? options)
    {
        // `pdfa: false` in particular. §3.4 says "options.pdfa is rejected" without saying whether
        // the MEMBER or the REQUEST is what is rejected; the reading here is the request, so the
        // island can post one options object to both routes (an FS-16 §3.4 [OPEN] in the lane
        // README). The other three rows are the shapes a form that has no pdfa checkbox sends.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostValidAsync(
            options, path: PlaygroundEndpoints.DiagnosePath);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted, options ?? "no options field");

        using var message = JsonDocument.Parse(harness.Queue.Messages.ShouldHaveSingleItem());
        JsonElement sent = message.RootElement.GetProperty("options");

        sent.GetProperty("pdfa").GetBoolean().ShouldBeFalse("a diagnose job never asks for PDF/A");

        // The other three members are untouched by §3.4 and reach the message as they would on the
        // other route — including the URS COR-03 consent, which a diagnose job carries too.
        sent.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["pdfa", "email", "marketingOptIn", "corpusOptIn"]);
    }

    [Fact]
    public async Task Step_8_says_nothing_about_which_of_its_two_rules_refused()
    {
        // An unknown member is rejected precisely so a caller cannot probe what this service
        // accepts. A pdfa refusal that were distinguishable from an unknown-member one would answer
        // that probe on the diagnose route, so the two share a code, a message and a §9 reason.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage pdfa = await harness.PostValidAsync(
            """{"pdfa":true}""", path: PlaygroundEndpoints.DiagnosePath);
        using HttpResponseMessage unknown = await harness.PostValidAsync(
            """{"unknown":true}""", path: PlaygroundEndpoints.DiagnosePath);

        pdfa.StatusCode.ShouldBe(unknown.StatusCode);
        (await pdfa.Content.ReadAsStringAsync()).ShouldBe(await unknown.Content.ReadAsStringAsync());
    }

    // ── Difference 3 (which is not a difference): one allowance for both routes. ──────────────────

    [Fact]
    public async Task The_two_routes_spend_one_FS_16_section_8_2_allowance()
    {
        // §8.2: "10/h and 30/day per IP (conversions + diagnoses combined)". Five accepted
        // conversions and five accepted diagnoses is ten, so the eleventh is refused whichever route
        // it arrives on — and this is the version of that assertion where the ten requests were
        // actually ACCEPTED, rather than counted on their way to a 501.
        var store = new InMemoryRateLimitCounterStore();

        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            also: services => services.AddSingleton<IRateLimitCounterStore>(store));

        for (int i = 1; i <= 5; i++)
        {
            using HttpResponseMessage converted = await harness.PostValidAsync(
                path: PlaygroundEndpoints.ConversionsPath);
            converted.StatusCode.ShouldBe(HttpStatusCode.Accepted, $"conversion {i}");

            using HttpResponseMessage diagnosed = await harness.PostValidAsync(
                path: PlaygroundEndpoints.DiagnosePath);
            diagnosed.StatusCode.ShouldBe(HttpStatusCode.Accepted, $"diagnosis {i}");
        }

        using HttpResponseMessage refused = await harness.PostValidAsync(
            path: PlaygroundEndpoints.DiagnosePath);

        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        refused.Headers.RetryAfter.ShouldNotBeNull();

        harness.Uploads.Count.ShouldBe(10, "the eleventh request never reached step 10");

        // Two rows for one caller — the hour window and the day window — and not two per route: the
        // endpoint is not part of the key.
        store.Rows.Count.ShouldBe(2);
    }

    // ── Step 12, and the one status route. ────────────────────────────────────────────────────────

    [Fact]
    public async Task Step_12_answers_the_conversions_status_url_and_the_service_serves_it()
    {
        // §3.4: "status is polled via the same GET /v1/conversions/{jobId}". A statusUrl under
        // /v1/diagnose/ would 404 — there is deliberately no such route — so the 202 would be a
        // contract that only looked kept.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostValidAsync(
            path: PlaygroundEndpoints.DiagnosePath);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);

        body.RootElement.EnumerateObject().Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["jobId", "statusUrl"]);

        string jobId = body.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();
        string statusUrl = body.RootElement.GetProperty("statusUrl").GetString().ShouldNotBeNull();

        statusUrl.ShouldBe("/v1/conversions/" + jobId);
        JobId.IsWellFormed(jobId).ShouldBeTrue("§3.1 step 9: a lower-case hyphenated GUID");

        using HttpResponseMessage polled = await harness.Server.Client.GetAsync(
            new Uri(statusUrl, UriKind.Relative));

        polled.StatusCode.ShouldNotBe(HttpStatusCode.NotFound);
        polled.StatusCode.ShouldNotBe(HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task A_diagnose_job_and_a_conversion_share_one_identifier_namespace()
    {
        // Nothing about a job identifier says which pipeline minted it, and that is the point: the
        // record says, and the status route reads it there. An identifier a caller could classify
        // would also be an identifier this API could be asked to classify without a lookup.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage diagnosed = await harness.PostValidAsync(
            path: PlaygroundEndpoints.DiagnosePath);
        using HttpResponseMessage converted = await harness.PostValidAsync(
            path: PlaygroundEndpoints.ConversionsPath);

        using JsonDocument first = await PlaygroundServer.BodyAsync(diagnosed);
        using JsonDocument second = await PlaygroundServer.BodyAsync(converted);

        string diagnoseJob = first.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();
        string convertJob = second.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();

        diagnoseJob.ShouldNotBe(convertJob);
        Guid.TryParseExact(diagnoseJob, "D", out _).ShouldBeTrue();

        harness.Uploads.JobIds.Order(StringComparer.Ordinal)
            .ShouldBe(new[] { diagnoseJob, convertJob }.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task With_no_storage_configured_the_diagnose_route_answers_501_as_the_other_one_does()
    {
        // The local loop, and any revision whose storage setting is missing. This is also what this
        // route answered before the ladder landed, so nothing an operator or the site island had
        // learned about it has changed.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.EnabledKey, "true"));

        using HttpResponseMessage response = await server.Client.PostAsync(
            new Uri(PlaygroundEndpoints.DiagnosePath, UriKind.Relative), content: null);

        response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        (await CodeOf(response)).ShouldBe("not_implemented");
    }

    // ── Privacy, which is the whole reason §3.4 exists. ───────────────────────────────────────────

    [Fact]
    public async Task A_diagnose_request_writes_the_upload_and_nothing_else()
    {
        // §13's play-diagnose-privacy, on the POST side: "no out.pdf blob exists". This service has
        // exactly one port that writes — IUploadStore, which takes a job identifier and bytes — so
        // the assertion is that step 10 used it once and that the container holds that one name.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostValidAsync(
            path: PlaygroundEndpoints.DiagnosePath);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        string jobId = body.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();

        harness.Uploads.Count.ShouldBe(1);
        harness.Uploads.JobIds.ShouldBe([jobId]);
        harness.Uploads.Content(jobId).ShouldNotBeNull();

        // And the queue message names that one blob and no artefact path.
        string message = Encoding.UTF8.GetString(harness.Queue.Messages.ShouldHaveSingleItem());
        message.ShouldContain("uploads/" + jobId + "/in.xlsx", Case.Sensitive);
        message.ShouldNotContain("out.pdf", Case.Insensitive);
        message.ShouldNotContain("thumb", Case.Insensitive);
        message.ShouldNotContain("report", Case.Insensitive);
    }

    [Fact]
    public async Task The_filename_and_the_email_survive_a_diagnose_request_no_better_than_a_conversion()
    {
        // The same two assertions ConversionLadderTests makes, on the other route: §3.1 step 10's
        // "the original filename is NOT persisted anywhere and NOT passed onward" is a property of
        // the ladder, and §3.4 shares the ladder — but a diagnose request is the one where a caller
        // has handed us a workbook they specifically did not want rendered, so it is asserted here
        // too rather than left to follow.
        using var logs = new CapturingLoggerProvider();

        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            also: services => services.AddSingleton<ILoggerProvider>(logs));

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(
                ConversionHarness.Workbook(),
                "payroll-2026-CONFIDENTIAL.xlsx",
                options: """{"email":"someone@example.test"}"""),
            path: PlaygroundEndpoints.DiagnosePath);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        string message = Encoding.UTF8.GetString(harness.Queue.Messages.ShouldHaveSingleItem());
        message.ShouldNotContain("payroll", Case.Insensitive);
        message.ShouldNotContain("CONFIDENTIAL", Case.Insensitive);

        string body = await response.Content.ReadAsStringAsync();
        body.ShouldNotContain("payroll", Case.Insensitive);
        body.ShouldNotContain("someone@example.test", Case.Insensitive);

        string written = string.Join('\n', logs.Lines.Select(line => line.Message));
        written.ShouldNotContain("payroll", Case.Insensitive);
        written.ShouldNotContain("someone@example.test", Case.Insensitive);
        written.ShouldNotContain(ConversionHarness.Address, Case.Insensitive);
        written.ShouldNotContain(ConversionHarness.Token, Case.Insensitive);
        written.ShouldNotContain(ConversionHarness.TestSecret, Case.Insensitive);
    }

    [Fact]
    public async Task The_accepted_log_line_names_the_mode_and_nothing_else_about_the_request()
    {
        // The mode is the ONE thing about a request this ladder may name, because it is the route
        // rather than anything the caller chose — and it has to be named somewhere, since §9's
        // counters carry no `mode` label (an FS-16 §9 [OPEN]): without this line an operator watching
        // rejections rise could not tell which endpoint was being hammered. Spelled as §4 spells it,
        // so one token matches the log and the queue message.
        using var logs = new CapturingLoggerProvider();

        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            also: services => services.AddSingleton<ILoggerProvider>(logs));

        using (HttpResponseMessage diagnosed = await harness.PostValidAsync(
            path: PlaygroundEndpoints.DiagnosePath))
        {
            diagnosed.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        }

        using (HttpResponseMessage converted = await harness.PostValidAsync(
            path: PlaygroundEndpoints.ConversionsPath))
        {
            converted.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        }

        string written = string.Join('\n', logs.Lines.Select(line => line.Message));

        written.ShouldContain("diagnose mode", Case.Sensitive);
        written.ShouldContain("convert mode", Case.Sensitive);
    }

    [Fact]
    public async Task The_202_is_readable_cross_origin_on_this_route_too()
    {
        // The island posts here from rendlio.com, which is cross-origin by construction. Without the
        // allow-origin header the browser drops the body and the island never learns the job
        // identifier — and no other test in this file sends an Origin.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook()),
            origin: PlaygroundSettings.DefaultCorsOrigins,
            path: PlaygroundEndpoints.DiagnosePath);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        response.Headers.GetValues("Access-Control-Allow-Origin").ShouldHaveSingleItem()
            .ShouldBe(PlaygroundSettings.DefaultCorsOrigins);
    }

    private static async Task<string?> CodeOf(HttpResponseMessage response)
    {
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);

        body.RootElement.GetProperty("error").GetProperty("message").GetString()
            .ShouldNotBeNullOrWhiteSpace();

        return body.RootElement.GetProperty("error").GetProperty("code").GetString();
    }

    private static LadderProbe Probe(string rung) => rung switch
    {
        ClosedGate => Multipart(
            Setup.Closed, Valid(), HttpStatusCode.ServiceUnavailable, "temporarily_disabled"),

        OversizedHeader => Multipart(
            Setup.Open,
            ConversionHarness.Body(ConversionHarness.Workbook(OverTheCap)),
            HttpStatusCode.RequestEntityTooLarge,
            "file_too_large"),

        NoToken => Multipart(
            Setup.Open,
            ConversionHarness.Body(ConversionHarness.Workbook(), token: null),
            HttpStatusCode.BadRequest,
            "missing_field"),

        // The one row that is not a form at all: §3.1 step 4's [OPEN], answered the same way on
        // both routes.
        NotMultipart => new LadderProbe(
            Setup.Open,
            "application/json",
            """{"file":"nope"}"""u8.ToArray(),
            HttpStatusCode.BadRequest,
            "missing_field"),

        RefusedToken => Multipart(
            Setup.RefusingTurnstile, Valid(), HttpStatusCode.Forbidden, "turnstile_failed"),

        WrongExtension => Multipart(
            Setup.Open,
            ConversionHarness.Body(ConversionHarness.Workbook(), "book.pdf"),
            HttpStatusCode.UnsupportedMediaType,
            "unsupported_type"),

        WrongMagic => Multipart(
            Setup.Open,
            ConversionHarness.Body("%PDF-1.7 not a workbook"u8.ToArray()),
            HttpStatusCode.UnsupportedMediaType,
            "unsupported_type"),

        EncryptedWorkbook => Multipart(
            Setup.Open,
            ConversionHarness.Body(ConversionHarness.EncryptedWorkbook(), "protected.xlsx"),
            HttpStatusCode.UnprocessableEntity,
            "encrypted_file"),

        UnknownOption => Multipart(
            Setup.Open,
            ConversionHarness.Body(ConversionHarness.Workbook(), options: """{"unknown":true}"""),
            HttpStatusCode.BadRequest,
            "bad_options"),

        // ── The order pairs. Each of these has TWO failures present. ──────────────────────────
        GateBeatsSize => Multipart(
            Setup.Closed,
            ConversionHarness.Body(ConversionHarness.Workbook(OverTheCap)),
            HttpStatusCode.ServiceUnavailable,
            "temporarily_disabled"),

        SizeBeatsToken => Multipart(
            Setup.RefusingTurnstile,
            ConversionHarness.Body(ConversionHarness.Workbook(OverTheCap)),
            HttpStatusCode.RequestEntityTooLarge,
            "file_too_large"),

        TokenBeatsExtension => Multipart(
            Setup.Open,
            ConversionHarness.Body("not a workbook"u8.ToArray(), "book.pdf", token: null),
            HttpStatusCode.BadRequest,
            "missing_field"),

        TurnstileBeatsExtension => Multipart(
            Setup.RefusingTurnstile,
            ConversionHarness.Body(ConversionHarness.Workbook(), "book.pdf"),
            HttpStatusCode.Forbidden,
            "turnstile_failed"),

        ExtensionBeatsEncrypted => Multipart(
            Setup.Open,
            ConversionHarness.Body(ConversionHarness.EncryptedWorkbook(), "book.pdf"),
            HttpStatusCode.UnsupportedMediaType,
            "unsupported_type"),

        MagicBeatsOptions => Multipart(
            Setup.Open,
            ConversionHarness.Body("not a workbook"u8.ToArray(), options: """{"unknown":1}"""),
            HttpStatusCode.UnsupportedMediaType,
            "unsupported_type"),

        _ => throw new ArgumentOutOfRangeException(nameof(rung), rung, "no such probe"),
    };

    private static MultipartBody Valid() => ConversionHarness.Body(ConversionHarness.Workbook());

    private static LadderProbe Multipart(
        Setup setup,
        MultipartBody body,
        HttpStatusCode status,
        string code) =>
        new(setup, body.ContentType, body.Bytes, status, code);

    /// <summary>One request, and the one answer both routes owe it.</summary>
    /// <param name="Setup">Which harness the row needs.</param>
    /// <param name="ContentType">The <c>Content-Type</c> to declare.</param>
    /// <param name="Bytes">The body, byte for byte, for both posts.</param>
    /// <param name="Status">The status FS-16 §3.1 gives the rung.</param>
    /// <param name="Code">The <c>error.code</c> §3.1 gives the rung.</param>
    private readonly record struct LadderProbe(
        Setup Setup,
        string ContentType,
        byte[] Bytes,
        HttpStatusCode Status,
        string Code);
}
