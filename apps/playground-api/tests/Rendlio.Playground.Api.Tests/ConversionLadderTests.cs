using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Api.Conversions;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.RateLimiting;
using Rendlio.Playground.Api.Tests.Fakes;
using Rendlio.Playground.Api.Turnstile;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// <c>POST /v1/conversions</c> — the FS-16 §3.1 ladder, rung by rung and in §3.1's order, over real
/// HTTP.
/// </summary>
/// <remarks>
/// <para>Only four things are substituted: the two storage ports, the clock, and the siteverify
/// TRANSPORT. The ladder, the multipart reader, the Turnstile verifier, the error envelope, the CORS
/// policy and the routing are all the shipped ones — so what these assert is what the service does
/// rather than what a copy of it does.</para>
/// <para><b>The order tests are the point.</b> §3.1 says "in order (fail fast, first failure wins)",
/// which is only a real requirement if a request that would fail at two rungs is observably answered
/// by the earlier one. Each of those cases is written below with both failures present.</para>
/// </remarks>
public sealed class ConversionLadderTests
{
    /// <summary>A body one byte over FS-16 §3.1 step 2's cap, before the multipart envelope.</summary>
    private const int OverTheCap = (int)UploadForm.MaxRequestBytes + 1;

    /// <summary>
    /// A workbook big enough that a withheld body stays withheld when the answer is a refusal.
    /// </summary>
    /// <remarks>
    /// Measured, and the reason is the CLIENT's and not this service's:
    /// <see cref="SocketsHttpHandler"/> suppresses the body of an <c>Expect: 100-continue</c> request
    /// when the answer is an error only above a size threshold of its own — at the harness's default
    /// 512-byte workbook (about 900 bytes on the wire) it sends the body regardless, and at about
    /// 2 KB it does not. That it is the client's choice was settled by removing the server's drain
    /// entirely: the 900-byte body was still sent, so nothing here had asked for it. A row asserting
    /// what the SERVER asks for therefore has to sit above the threshold, where every real upload is.
    /// </remarks>
    private const int AboveTheClientsSendAnywayThreshold = 4096;

    [Fact]
    public async Task Step_1_a_closed_playground_answers_503_and_touches_nothing()
    {
        // The gate stays above everything: a closed playground answers a perfectly valid upload
        // without touching storage, the queue or siteverify, which is what the three assertions
        // below have always been about.
        //
        // Renamed from "…and reads nothing", which stopped being true (RE-564). This rung now
        // answers first and then drains what it refused, because a 503 the caller loses to a reset
        // socket is not an answer at all — and this rung's 503 is the one carrying the island's
        // `killSwitch` cue. EarlyRefusalDrainTests is where that is measured. Reading and discarding
        // spends nothing and keeps nothing, so not one claim this row makes has changed.
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            settings: [(PlaygroundSettings.EnabledKey, "false")]);

        using HttpResponseMessage response = await harness.PostValidAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        await ShouldCarryCode(response, "temporarily_disabled");

        harness.SiteVerify.Requests.ShouldBeEmpty();
        harness.Uploads.Count.ShouldBe(0);
        harness.Queue.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Step_1_refuses_a_client_that_waits_for_100_continue_without_asking_for_the_body()
    {
        // The whole argument for draining THIS rung rests here. §8.3 makes the kill switch an
        // incident lever, and the cheapest possible refusal is much of the point of a lever — a
        // closed playground that asked every caller for their upload before saying no would be doing
        // the work it was closed to avoid. It does not ask: Kestrel emits the `100 Continue` on the
        // first read of a body and only while nothing of the response has been written, so a rung
        // that answers before it drains can never ask for what it has already refused, and a rung
        // that drained first always would.
        //
        // Beside step 1 rather than with the drain rows, because the property is this rung's: it is
        // what makes reading a refused upload acceptable on an incident lever at all, and until
        // RE-564 it was only ever prose. The row below measures the same order on the same helper for
        // step 2, which is where RE-549 needed it; one green twin on another rung is not this claim.
        //
        // Nothing here is a duration — the flag says whether the body was asked for, not how long
        // anything took. Under the deployed data rate, because a caller who stops sending is the
        // whole shape and the fixture nulls the only thing that drops one: see
        // ConversionHarness.DeployedRequestBodyDataRate and PostWithheldAsync. And over a body above
        // AboveTheClientsSendAnywayThreshold, because below it the client sends what it was never
        // asked for and the row would be measuring SocketsHttpHandler rather than this ladder.
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            also: ConversionHarness.DeployedRequestBodyDataRate,
            settings: [(PlaygroundSettings.EnabledKey, "false")]);

        WithheldPost post = await harness.PostWithheldAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(AboveTheClientsSendAnywayThreshold)));

        using HttpResponseMessage response = post.Response;

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        await ShouldCarryCode(response, "temporarily_disabled");

        post.BodyWasSent.ShouldBeFalse(
            "a caller who waits to be told whether to send must be refused without sending");

        harness.SiteVerify.Requests.ShouldBeEmpty();
        harness.Uploads.Count.ShouldBe(0);
        harness.Queue.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Step_2_a_content_length_over_the_cap_is_413()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(OverTheCap)));

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        await ShouldCarryCode(response, "file_too_large");

        harness.Uploads.Count.ShouldBe(0);
        harness.Queue.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Step_2_the_stream_cap_catches_a_request_that_declared_no_length()
    {
        // The other half of step 2, and the half the fixture row calls out: "stream cap also
        // triggers on lying Content-Length". A chunked request declares no length at all, so the
        // header check cannot fire and only the bytes decide. One byte over the cap, so the server
        // can still drain what this refuses and hand the caller the 413 — see the fixture suite's
        // twin for why the size matters to the assertion.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(OverTheCap)), chunked: true);

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        await ShouldCarryCode(response, "file_too_large");

        harness.Uploads.Count.ShouldBe(0);
        harness.Queue.Messages.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Step_2_answers_a_caller_who_is_still_sending_when_it_answers(bool chunked)
    {
        // RE-549. Both rows above post a body that has already arrived in full by the time the
        // handler runs, because ByteArrayContent over loopback hands it over in one write — and that
        // is the one thing a real caller never does. A rung that refuses before it has read the body
        // keeps its answer only while the server finishes reading what it refused, and the framework
        // gives its own drain of an unread body FIVE SECONDS before it aborts the connection
        // (ConversionHarness.AutomaticDrainWindow, and Kestrel's log names it). No ordinary uplink
        // delivers 10 MB in five seconds, so on the header half that 413 was reachable only by a
        // caller who had already finished sending: what everyone else got was a reset socket, which
        // is not a status code and cannot be told apart from the site being down.
        //
        // Both halves, because both refuse mid-body and both call the same drain: the header half
        // with nothing read, the stream half with the cap read and the tail still coming.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostSlowlyAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(OverTheCap)), chunked: chunked);

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        await ShouldCarryCode(response, "file_too_large");

        harness.Uploads.Count.ShouldBe(0);
        harness.Queue.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Step_2_refuses_a_client_that_waits_for_100_continue_without_asking_for_the_body()
    {
        // The other half of RE-549, and the half no row above can see: not THAT the refused body is
        // read, but WHEN. Kestrel emits the 100 Continue on the first read of a body and only while
        // nothing of the response has been written — so a rung that answers first can never ask a
        // waiting client for the upload it has already rejected, and a rung that drains first always
        // does, all 10 MB of it. Over the harness's ordinary client both orders end with the same 413
        // in hand, which is exactly why this row exists.
        //
        // Nothing here is a duration — the flag says whether the body was asked for, not how long
        // anything took. Under the deployed data rate, because a caller who stops sending is the
        // whole shape and the fixture nulls the only thing that drops one: see
        // ConversionHarness.DeployedRequestBodyDataRate and PostWithheldAsync.
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            also: ConversionHarness.DeployedRequestBodyDataRate);

        WithheldPost post = await harness.PostWithheldAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(OverTheCap)));

        using HttpResponseMessage response = post.Response;

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        await ShouldCarryCode(response, "file_too_large");

        post.BodyWasSent.ShouldBeFalse(
            "a caller who waits to be told whether to send must be refused without sending");

        harness.Uploads.Count.ShouldBe(0);
        harness.Queue.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Step_3_a_caller_out_of_quota_is_429_before_the_body_is_read()
    {
        // The rate check is above the parse, so a caller who is out of allowance is refused without
        // this service reading their upload — which is what stops a refused caller from costing
        // anything to refuse.
        var store = new InMemoryRateLimitCounterStore();

        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            also: services => services.AddSingleton<IRateLimitCounterStore>(store));

        for (int i = 1; i <= 10; i++)
        {
            using HttpResponseMessage allowed = await harness.PostValidAsync();
            allowed.StatusCode.ShouldBe(HttpStatusCode.Accepted, $"request {i} is inside the hour limit");
        }

        using HttpResponseMessage refused = await harness.PostValidAsync();

        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        refused.Headers.RetryAfter.ShouldNotBeNull();

        harness.Uploads.Count.ShouldBe(10, "the eleventh request never reached step 10");
        harness.Queue.Messages.Count.ShouldBe(10);
    }

    [Theory]
    [InlineData(false, ConversionHarness.Token)]
    [InlineData(true, null)]
    [InlineData(true, "")]
    [InlineData(true, "   ")]
    public async Task Step_4_a_missing_file_or_token_is_400_missing_field(bool withFile, string? token)
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(withFile ? ConversionHarness.Workbook() : null, token: token));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await ShouldCarryCode(response, "missing_field");

        harness.Uploads.Count.ShouldBe(0);
        harness.Queue.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Step_4_a_body_that_is_not_multipart_at_all_is_400_missing_field()
    {
        // Not 415: on this ladder that code means "not a workbook" (steps 6 and 7), and reusing it
        // here would make two different failures indistinguishable to the island.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostRawAsync(
            "application/json", """{"file":"nope"}"""u8.ToArray());

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await ShouldCarryCode(response, "missing_field");

        harness.Uploads.Count.ShouldBe(0);
    }

    [Theory]
    [InlineData("multipart/form-data")]
    [InlineData("multipart/form-data; boundary=")]
    [InlineData("")]
    public async Task Step_4_a_multipart_declaration_with_no_usable_boundary_is_400(string contentType)
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostRawAsync(
            contentType, ConversionHarness.Body(ConversionHarness.Workbook()).Bytes);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, contentType);
        await ShouldCarryCode(response, "missing_field");
    }

    [Fact]
    public async Task Step_4_a_truncated_multipart_body_is_400_and_not_a_500()
    {
        // An unterminated section is an InvalidDataException out of the reader. It is step 4's
        // answer — no field arrived — rather than the envelope's 500.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        MultipartBody whole = ConversionHarness.Body(ConversionHarness.Workbook());
        byte[] truncated = whole.Bytes[..(whole.Bytes.Length / 2)];

        using HttpResponseMessage response = await harness.PostRawAsync(whole.ContentType, truncated);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await ShouldCarryCode(response, "missing_field");
    }

    [Fact]
    public async Task Step_5_a_refused_token_is_403_and_nothing_is_written()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            StubSiteVerifyHandler.Failing);

        using HttpResponseMessage response = await harness.PostValidAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await ShouldCarryCode(response, "turnstile_failed");

        harness.Uploads.Count.ShouldBe(0);
        harness.Queue.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Step_5_sends_the_secret_the_token_and_the_callers_address_to_the_endpoint_FS_16_names()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostValidAsync();
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        RecordedSiteVerify verify = harness.SiteVerify.Requests.ShouldHaveSingleItem();

        verify.Uri.ToString().ShouldBe(TurnstileVerifier.SiteVerifyUrl);
        verify.Field("secret").ShouldBe(ConversionHarness.TestSecret);
        verify.Field("response").ShouldBe(ConversionHarness.Token);
        verify.Field("remoteip").ShouldBe(ConversionHarness.Address);
    }

    [Fact]
    public async Task Step_5_a_revision_with_no_secret_refuses_every_upload_without_calling_out()
    {
        // Fail closed, and without an outbound request per attacker request. A boot failure was the
        // alternative and would have taken GET /v1/samples — the island's fallback — down with it.
        await using ConversionHarness harness = await ConversionHarness.StartAsync(secret: null);

        using HttpResponseMessage response = await harness.PostValidAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await ShouldCarryCode(response, "turnstile_failed");

        harness.SiteVerify.Requests.ShouldBeEmpty();
        harness.Uploads.Count.ShouldBe(0);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadRequest)]
    public async Task Step_5_a_siteverify_that_does_not_answer_success_is_a_refusal(HttpStatusCode status)
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            () => StubSiteVerifyHandler.Answering(status));

        using HttpResponseMessage response = await harness.PostValidAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Step_5_an_unreachable_siteverify_is_a_refusal_and_not_a_500()
    {
        // Fail closed rather than fail open, and the caller gets §3.1's code rather than the
        // envelope's 500 — an outage at Cloudflare must not read as "this service is broken", and
        // it certainly must not read as "come on in".
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            StubSiteVerifyHandler.Unreachable);

        using HttpResponseMessage response = await harness.PostValidAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await ShouldCarryCode(response, "turnstile_failed");
    }

    [Theory]
    [InlineData("book.pdf")]
    [InlineData("book.xls")]
    [InlineData("book.xlsx.exe")]
    [InlineData("book")]
    [InlineData(".xlsx.")]
    public async Task Step_6_an_extension_outside_the_two_is_415(string fileName)
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(), fileName));

        response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
        await ShouldCarryCode(response, "unsupported_type");

        harness.Uploads.Count.ShouldBe(0);
    }

    [Theory]
    [InlineData("book.xlsx")]
    [InlineData("book.xlsm")]
    [InlineData("BOOK.XLSX")]
    [InlineData("Book.XlSm")]
    [InlineData("a.b.c.xlsx")]
    public async Task Step_6_both_extensions_are_accepted_case_insensitively(string fileName)
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(), fileName));

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted, fileName);
        harness.Uploads.Count.ShouldBe(1);
        harness.Queue.Messages.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Step_6_a_file_part_with_no_filename_is_415()
    {
        // A part that declares no name declares no extension. Letting it through on its bytes alone
        // would put step 7 above step 6 for exactly the callers who omitted the name.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(), fileName: null));

        response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
        harness.Uploads.Count.ShouldBe(0);
    }

    [Fact]
    public async Task Step_7_bytes_that_are_neither_zip_nor_cfb_are_415()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body("%PDF-1.7 not a workbook"u8.ToArray()));

        response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
        await ShouldCarryCode(response, "unsupported_type");

        harness.Uploads.Count.ShouldBe(0);
    }

    [Fact]
    public async Task Step_7_an_empty_file_part_is_415()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(ConversionHarness.Body([]));

        response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
        harness.Uploads.Count.ShouldBe(0);
    }

    [Theory]
    [InlineData("""{"pdfa":true}""", true, null, false, false)]
    [InlineData("""{"email":"a@b.example"}""", false, "a@b.example", false, false)]
    [InlineData("""{"marketingOptIn":true,"corpusOptIn":true}""", false, null, true, true)]
    [InlineData("{}", false, null, false, false)]
    [InlineData("", false, null, false, false)]
    public async Task Step_8_a_valid_options_object_reaches_the_queue_message(
        string options,
        bool pdfa,
        string? email,
        bool marketing,
        bool corpus)
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostValidAsync(options);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        using var message = JsonDocument.Parse(harness.Queue.Messages.ShouldHaveSingleItem());
        JsonElement sent = message.RootElement.GetProperty("options");

        sent.GetProperty("pdfa").GetBoolean().ShouldBe(pdfa);
        sent.GetProperty("marketingOptIn").GetBoolean().ShouldBe(marketing);
        sent.GetProperty("corpusOptIn").GetBoolean().ShouldBe(corpus);

        if (email is null)
        {
            sent.GetProperty("email").ValueKind.ShouldBe(JsonValueKind.Null);
        }
        else
        {
            sent.GetProperty("email").GetString().ShouldBe(email);
        }
    }

    [Theory]
    [InlineData("""{"unknown":true}""")]
    [InlineData("""{"PDFA":true}""")]
    [InlineData("""{"pdfa":"true"}""")]
    [InlineData("""{"pdfa":1}""")]
    [InlineData("""{"email":"not-an-address"}""")]
    [InlineData("""{"email":42}""")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    public async Task Step_8_an_options_value_outside_the_object_FS_16_specifies_is_400(string options)
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostValidAsync(options);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, options);
        await ShouldCarryCode(response, "bad_options");

        harness.Uploads.Count.ShouldBe(0, "step 8 is above step 10");
        harness.Queue.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Step_9_the_job_identifier_is_the_grammar_the_status_route_answers_to()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostValidAsync();
        using JsonDocument body = await PlaygroundServer.BodyAsync(response);

        string jobId = body.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();

        JobId.IsWellFormed(jobId).ShouldBeTrue("§3.1 step 9: a lower-case hyphenated GUID");
        jobId.ShouldBe(jobId.ToLowerInvariant());
        Guid.TryParseExact(jobId, "D", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Two_conversions_get_two_identifiers()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using (HttpResponseMessage first = await harness.PostValidAsync())
        {
            first.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        }

        using (HttpResponseMessage second = await harness.PostValidAsync())
        {
            second.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        }

        harness.Uploads.JobIds.Distinct(StringComparer.Ordinal).Count().ShouldBe(2);
    }

    [Fact]
    public async Task Step_10_writes_the_uploaded_bytes_under_the_job_it_answered_with()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        byte[] workbook = ConversionHarness.Workbook(4096);

        using HttpResponseMessage response = await harness.PostAsync(ConversionHarness.Body(workbook));

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        string jobId = body.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();

        harness.Uploads.Content(jobId).ShouldBe(workbook);
    }

    [Fact]
    public async Task Step_12_answers_202_with_the_two_members_and_the_relative_status_url()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostValidAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);

        body.RootElement.EnumerateObject().Select(property => property.Name)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["jobId", "statusUrl"]);

        string jobId = body.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();
        string statusUrl = body.RootElement.GetProperty("statusUrl").GetString().ShouldNotBeNull();

        statusUrl.ShouldBe("/v1/conversions/" + jobId);
        Uri.TryCreate(statusUrl, UriKind.Relative, out _).ShouldBeTrue("§3.1 writes statusUrl relative");

        // No Location header. §3.1 step 12 gives the body and nothing else, and a Location would be
        // a second place the job identifier appears — a capability duplicated into a header proxies
        // and browser tooling log by default.
        response.Headers.Location.ShouldBeNull();
    }

    [Fact]
    public async Task The_status_url_is_a_path_the_service_actually_serves()
    {
        // A 202 whose statusUrl 404s would be a contract that only looks kept. The status route
        // answers 501 until its blob adapter is registered — which is a different answer from "no
        // such path", and that difference is the assertion.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage accepted = await harness.PostValidAsync();
        using JsonDocument body = await PlaygroundServer.BodyAsync(accepted);
        string statusUrl = body.RootElement.GetProperty("statusUrl").GetString().ShouldNotBeNull();

        using HttpResponseMessage polled = await harness.Server.Client.GetAsync(
            new Uri(statusUrl, UriKind.Relative));

        polled.StatusCode.ShouldNotBe(HttpStatusCode.NotFound);
        polled.StatusCode.ShouldNotBe(HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task With_no_storage_configured_the_route_answers_501_rather_than_blaming_the_caller()
    {
        // The local loop, and any revision whose storage setting is missing. 501 is what this route
        // answered before the ladder landed and what the lane README documents; a 4xx would tell a
        // caller their perfectly good request was the problem.
        await using PlaygroundServer server = await PlaygroundServer.StartAsync(
            (PlaygroundSettings.EnabledKey, "true"));

        using HttpResponseMessage response = await server.Client.PostAsync(
            new Uri("/v1/conversions", UriKind.Relative), content: null);

        response.StatusCode.ShouldBe(HttpStatusCode.NotImplemented);
        await ShouldCarryCode(response, "not_implemented");
    }

    [Fact]
    public async Task A_failure_at_step_10_is_the_envelopes_500_and_nothing_is_enqueued()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            uploadStore: new FailingUploadStore());

        using HttpResponseMessage response = await harness.PostValidAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        await ShouldCarryCode(response, "error");

        harness.Queue.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failure_at_step_11_is_the_envelopes_500_and_never_a_202()
    {
        // The blob is written and the queue is not, which leaves an orphan for the TTL sweep — but
        // the caller is told the truth. A 202 here would hand out a job identifier for work no
        // worker will ever see.
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            jobQueue: new FailingConvertJobQueue());

        using HttpResponseMessage response = await harness.PostValidAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        harness.Uploads.Count.ShouldBe(1);
    }

    // ── Order. Each of these has TWO failures present; the answer names the earlier rung. ─────────

    [Fact]
    public async Task Order_an_oversized_request_with_a_bad_token_is_413_and_not_403()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            StubSiteVerifyHandler.Failing);

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(OverTheCap)));

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        harness.SiteVerify.Requests.ShouldBeEmpty("step 2 is above step 5");
    }

    [Fact]
    public async Task Order_a_closed_playground_beats_an_oversized_request()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            settings: [(PlaygroundSettings.EnabledKey, "false")]);

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(OverTheCap)));

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task Order_a_missing_token_beats_a_wrong_extension_and_wrong_bytes()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body("not a workbook"u8.ToArray(), "book.pdf", token: null));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        await ShouldCarryCode(response, "missing_field");
    }

    [Fact]
    public async Task Order_a_bad_token_beats_a_wrong_extension()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            StubSiteVerifyHandler.Failing);

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(), "book.pdf"));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Order_a_wrong_extension_beats_an_encrypted_file()
    {
        // A password-protected workbook renamed to .pdf is 415, not 422: step 6 is above step 7, so
        // the caller is told about the thing they got wrong first.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.EncryptedWorkbook(), "book.pdf"));

        response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
    }

    [Fact]
    public async Task Order_bad_magic_bytes_beat_bad_options()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body("not a workbook"u8.ToArray(), options: """{"unknown":1}"""));

        response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
    }

    // ── Privacy. What the ladder must not keep. ───────────────────────────────────────────────────

    [Fact]
    public async Task The_original_filename_reaches_neither_the_blob_nor_the_queue_message()
    {
        // §3.1 step 10: "the original filename is NOT persisted anywhere and NOT passed onward".
        // The upload port has nowhere to put one, so the assertion that can fail is the message's.
        const string FileName = "quarterly-forecast-CONFIDENTIAL.xlsx";

        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(), FileName));

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        string message = Encoding.UTF8.GetString(harness.Queue.Messages.ShouldHaveSingleItem());
        message.ShouldNotContain("quarterly", Case.Insensitive);
        message.ShouldNotContain("CONFIDENTIAL", Case.Insensitive);

        string body = await response.Content.ReadAsStringAsync();
        body.ShouldNotContain("quarterly", Case.Insensitive);
    }

    [Fact]
    public async Task The_202_body_says_nothing_but_the_job()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostValidAsync(
            """{"email":"someone@example.test"}""");

        string body = await response.Content.ReadAsStringAsync();

        body.ShouldNotContain("someone@example.test", Case.Insensitive);
        body.ShouldNotContain(ConversionHarness.Address, Case.Insensitive);
        body.ShouldNotContain(ConversionHarness.Token, Case.Insensitive);
        body.ShouldNotContain("uploads/", Case.Insensitive);
    }

    [Fact]
    public async Task Nothing_the_caller_sent_reaches_the_log()
    {
        // The lane's rule, held against the sink rather than against a reading of the code: only the
        // job identifier, the codes and counts may be logged — never the filename, the bytes, the
        // address, the email or the token.
        using var logs = new CapturingLoggerProvider();

        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            also: services => services.AddSingleton<ILoggerProvider>(logs));

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(
                ConversionHarness.Workbook(),
                "payroll-2026.xlsx",
                options: """{"email":"someone@example.test"}"""));

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        string written = string.Join('\n', logs.Lines.Select(line => line.Message));
        written.ShouldNotContain("payroll", Case.Insensitive);
        written.ShouldNotContain("someone@example.test", Case.Insensitive);
        written.ShouldNotContain(ConversionHarness.Address, Case.Insensitive);
        written.ShouldNotContain(ConversionHarness.Token, Case.Insensitive);
        written.ShouldNotContain(ConversionHarness.TestSecret, Case.Insensitive);
    }

    private static async Task ShouldCarryCode(HttpResponseMessage response, string code)
    {
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);

        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe(code);
        body.RootElement.GetProperty("error").GetProperty("message").GetString().ShouldNotBeNullOrWhiteSpace();
        body.RootElement.TryGetProperty("killSwitch", out _)
            .ShouldBe(code == "temporarily_disabled", "only the kill switch carries the island's cue");
    }
}
