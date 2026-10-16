using System.Net;
using System.Text;
using System.Text.Json;
using Rendlio.Playground.Api.Conversions;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The three FS-16 §13 rows this work item is accountable for, quoted and answered.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><c>play-oversized-11mb</c> — "11 MB upload | 413 <c>file_too_large</c>; stream cap also
/// triggers on lying Content-Length".</item>
/// <item><c>play-encrypted-cfb</c> — "Password-protected xlsx (CFB wrapper) | 422
/// <c>encrypted_file</c>; nothing enqueued or stored".</item>
/// <item><c>play-turnstile-invalid</c> — "Bad token (mocked siteverify) | 403
/// <c>turnstile_failed</c>; no blob written".</item>
/// </list>
/// <para>Each row's SECOND clause is the half that is easy to lose: a status code can be right while
/// a blob has already been written. So every case here asserts on the storage and the queue as well
/// as on the response.</para>
/// </remarks>
public sealed class ConversionFixtureTests
{
    /// <summary>Eleven megabytes, as the fixture row names it.</summary>
    private const int ElevenMegabytes = 11 * 1024 * 1024;

    [Fact]
    public async Task Play_oversized_11mb_is_413_file_too_large()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(ElevenMegabytes)));

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("file_too_large");

        harness.Uploads.Count.ShouldBe(0, "nothing is stored above step 10");
        harness.Queue.Messages.ShouldBeEmpty("nothing is enqueued above step 11");
    }

    [Fact]
    public async Task Play_oversized_11mb_the_stream_cap_triggers_when_the_header_does_not_say()
    {
        // The row's second clause. A chunked request carries no Content-Length at all, so step 2's
        // header comparison cannot fire — the strongest form of "lying Content-Length" a client can
        // actually send, and the one the cap has to survive.
        //
        // 64 KB over the cap rather than the row's 11 MB, deliberately, and the 11 MB figure is
        // covered by the honest-header case above. What can be asserted here is that the caller
        // RECEIVES the 413, and that is only true while the server can still drain what it refused
        // (UploadForm.DrainAllowanceBytes): a caller who is megabytes over is cut off mid-body and
        // whether their client reads the response first is a race the protocol does not settle. So
        // this pins the outcome that is a contract, at the size the contract holds for.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook((int)UploadForm.MaxRequestBytes + (64 * 1024))),
            chunked: true);

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("file_too_large");

        harness.Uploads.Count.ShouldBe(0);
        harness.Queue.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Play_encrypted_cfb_is_422_encrypted_file_with_nothing_enqueued_or_stored()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        // A genuine .xlsx name — which is what a password-protected workbook has. That is the whole
        // reason step 7 exists separately from step 6.
        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.EncryptedWorkbook(), "protected.xlsx"));

        ((int)response.StatusCode).ShouldBe(422);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("encrypted_file");

        // §3.1 asks for a message "telling the user to remove the password", which is the one
        // message on this ladder that has to say something actionable rather than merely true.
        body.RootElement.GetProperty("error").GetProperty("message").GetString()
            .ShouldNotBeNull()
            .ShouldContain("password", Case.Insensitive);

        harness.Uploads.Count.ShouldBe(0);
        harness.Queue.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task Play_turnstile_invalid_is_403_turnstile_failed_with_no_blob_written()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            StubSiteVerifyHandler.Failing);

        using HttpResponseMessage response = await harness.PostValidAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("turnstile_failed");

        harness.Uploads.Count.ShouldBe(0, "no blob written");
        harness.Queue.Messages.ShouldBeEmpty();

        // The mocked siteverify was actually consulted — otherwise this row would pass just as well
        // against a ladder that had no step 5 at all.
        harness.SiteVerify.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Play_turnstile_invalid_the_refusal_says_nothing_about_the_token()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            StubSiteVerifyHandler.Failing);

        using HttpResponseMessage response = await harness.PostValidAsync();
        string body = await response.Content.ReadAsStringAsync();

        body.ShouldNotContain(ConversionHarness.Token, Case.Insensitive);
        body.ShouldNotContain("invalid-input-response", Case.Insensitive);
        body.ShouldNotContain(ConversionHarness.TestSecret, Case.Insensitive);
    }

    [Fact]
    public async Task A_valid_upload_is_accepted_stored_and_enqueued_exactly_once()
    {
        // The positive row the three refusals are measured against: without it, a ladder that
        // refused everything would satisfy all three.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostValidAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        harness.Uploads.Count.ShouldBe(1);
        harness.Queue.Messages.Count.ShouldBe(1);

        using JsonDocument accepted = await PlaygroundServer.BodyAsync(response);
        string jobId = accepted.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();

        using var message = JsonDocument.Parse(harness.Queue.Messages[0]);
        message.RootElement.GetProperty("jobId").GetString().ShouldBe(jobId);
        message.RootElement.GetProperty("inputBlob").GetString()
            .ShouldBe("uploads/" + jobId + "/in.xlsx", "the message names the blob step 10 wrote");
    }

    [Fact]
    public async Task The_refusals_are_readable_cross_origin()
    {
        // The island reads every one of these from api.rendlio.com, which is cross-origin by
        // construction. Without the allow-origin header the browser drops the body and the island
        // cannot map the code to its copy (FS-17 §6) — and every other test in this file would stay
        // green, because none of them sends an Origin.
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            StubSiteVerifyHandler.Failing);

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook()),
            origin: PlaygroundSettings.DefaultCorsOrigins);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        response.Headers.GetValues("Access-Control-Allow-Origin").ShouldHaveSingleItem()
            .ShouldBe(PlaygroundSettings.DefaultCorsOrigins);
    }

    [Fact]
    public async Task The_202_is_readable_cross_origin_too()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook()),
            origin: PlaygroundSettings.DefaultCorsOrigins);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        response.Headers.GetValues("Access-Control-Allow-Origin").ShouldHaveSingleItem()
            .ShouldBe(PlaygroundSettings.DefaultCorsOrigins);
    }

    [Fact]
    public async Task The_uploaded_bytes_are_the_bytes_that_reach_the_container_unchanged()
    {
        // A multipart reader that dropped a trailing CRLF, decoded the part as text, or truncated at
        // a chunk boundary would still return 202 and would corrupt every workbook the service ever
        // converted. Nothing else in this suite would notice.
        byte[] workbook = ConversionHarness.Workbook(300_000);

        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(ConversionHarness.Body(workbook));

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        string jobId = body.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();

        byte[] stored = harness.Uploads.Content(jobId).ShouldNotBeNull();
        stored.Length.ShouldBe(workbook.Length);
        stored.ShouldBe(workbook);
    }

    [Fact]
    public async Task A_body_just_under_the_cap_is_accepted()
    {
        // §3.1's rule is "> 10 485 760", not ">=", and the number is a constant in one place. The
        // envelope's own bytes count toward it — which is what Content-Length measures — so this is
        // the boundary as a caller meets it.
        UploadForm.MaxRequestBytes.ShouldBe(10_485_760);

        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        MultipartBody body = ConversionHarness.Body(
            ConversionHarness.Workbook((int)UploadForm.MaxRequestBytes - 4096));

        body.Bytes.Length.ShouldBeLessThanOrEqualTo((int)UploadForm.MaxRequestBytes);

        using HttpResponseMessage response = await harness.PostAsync(body);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        harness.Uploads.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_body_of_exactly_the_cap_is_accepted_and_one_byte_more_is_not()
    {
        // §3.1 step 2 is "Content-Length > 10 485 760", not ">=" — so the cap itself is a legal
        // upload and the byte after it is not. A `>=` would refuse a caller who sent exactly what
        // the site told them they could, and no other row in this suite sits on the boundary: the
        // one above it is comfortably under and the oversized rows are megabytes over.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        // The envelope's own bytes count toward Content-Length, so the file is sized to make the
        // WHOLE body land on the cap rather than the part.
        int envelope = ConversionHarness.Body(ConversionHarness.Workbook(1024)).Bytes.Length - 1024;

        MultipartBody atCap = ConversionHarness.Body(
            ConversionHarness.Workbook((int)UploadForm.MaxRequestBytes - envelope));

        atCap.Bytes.Length.ShouldBe((int)UploadForm.MaxRequestBytes);

        using (HttpResponseMessage accepted = await harness.PostAsync(atCap))
        {
            accepted.StatusCode.ShouldBe(HttpStatusCode.Accepted, "the cap itself is inside the limit");
        }

        MultipartBody pastCap = ConversionHarness.Body(
            ConversionHarness.Workbook((int)UploadForm.MaxRequestBytes - envelope + 1));

        pastCap.Bytes.Length.ShouldBe((int)UploadForm.MaxRequestBytes + 1);

        using HttpResponseMessage refused = await harness.PostAsync(pastCap);

        refused.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);

        using JsonDocument body = await PlaygroundServer.BodyAsync(refused);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("file_too_large");

        harness.Uploads.Count.ShouldBe(1, "the body on the cap was stored and the one past it was not");
    }

    [Fact]
    public async Task Nothing_in_this_lane_writes_the_uploaded_bytes_into_the_queue_message()
    {
        // §4 lists six members and the workbook is not among them. A message carrying the file would
        // put a caller's spreadsheet in a queue nobody expects to hold one — and queues are read by
        // more things than containers are.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostAsync(
            ConversionHarness.Body(ConversionHarness.Workbook(2048)));

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        byte[] message = harness.Queue.Messages.ShouldHaveSingleItem();
        message.Length.ShouldBeLessThan(1024);
        Encoding.UTF8.GetString(message).ShouldNotContain("PK", Case.Sensitive);
    }
}
