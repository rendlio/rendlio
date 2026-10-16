using System.Net;
using System.Text;
using System.Text.Json;
using Rendlio.Playground.Api.Conversions;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// The rules <see cref="UploadForm"/> claims about the body itself — which section wins, what the
/// part order may and may not decide, and where a filename's extension is read from.
/// </summary>
/// <remarks>
/// <para><b>None of these is visible to the ladder suite.</b> Every request there is composed by one
/// helper that writes one <c>file</c>, one <c>turnstileToken</c> and one <c>options</c>, in that
/// order — so the reader's duplicate handling, its indifference to part order and its RFC 5987
/// filename branch are all exercised by nothing. Each is a claim in the reader's own remarks, and
/// each fails silently when it is wrong: a smuggled second section is a workbook that passed no
/// check, a client whose serialiser emits fields before the file is every request from that client,
/// and a mishandled <c>filename*</c> is a 415 for everybody whose filename is not ASCII.</para>
/// <para>The bodies here are composed part by part rather than through
/// <see cref="ConversionHarness.Body"/>, because the point of every one of them is a shape that
/// helper cannot produce.</para>
/// </remarks>
public sealed class ConversionMultipartTests
{
    private const string Boundary = "rendlio-multipart-boundary";
    private const string Crlf = "\r\n";

    [Fact]
    public async Task A_repeated_file_section_cannot_smuggle_a_second_payload_past_the_checks()
    {
        // UploadForm: "The first occurrence of each field wins ... the section that is validated is
        // the section that is uploaded — later ones are drained and discarded." If the two ever came
        // apart, a caller could have step 7 judge one payload and step 10 store another.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        byte[] declared = ConversionHarness.Workbook(1024);
        byte[] smuggled = ConversionHarness.EncryptedWorkbook(2048);

        MultipartBody body = Compose(
            (FilePart("book.xlsx"), declared),
            (FilePart("book.xlsx"), smuggled),
            (FieldPart(UploadForm.TurnstileTokenField), Utf8(ConversionHarness.Token)));

        using HttpResponseMessage response = await harness.PostRawAsync(body.ContentType, body.Bytes);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        using JsonDocument accepted = await PlaygroundServer.BodyAsync(response);
        string jobId = accepted.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();

        harness.Uploads.Count.ShouldBe(1, "two sections, one blob");
        harness.Uploads.Content(jobId).ShouldBe(declared, "the section that was judged is the one stored");
    }

    [Fact]
    public async Task The_repeated_file_section_that_is_judged_is_also_the_one_that_is_refused()
    {
        // The same rule from the other side: a first section that fails step 7 is refused even
        // though a later one would have passed. A reader that judged the LAST section would answer
        // 202 here and store a PDF.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        MultipartBody body = Compose(
            (FilePart("book.xlsx"), "%PDF-1.7 not a workbook"u8.ToArray()),
            (FilePart("book.xlsx"), ConversionHarness.Workbook()),
            (FieldPart(UploadForm.TurnstileTokenField), Utf8(ConversionHarness.Token)));

        using HttpResponseMessage response = await harness.PostRawAsync(body.ContentType, body.Bytes);

        response.StatusCode.ShouldBe(HttpStatusCode.UnsupportedMediaType);
        harness.Uploads.Count.ShouldBe(0);
        harness.Queue.Messages.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_repeated_turnstile_token_is_the_first_one_and_the_second_never_leaves_the_service()
    {
        // A caller who could append a second token would be choosing which of the two Cloudflare
        // judges after seeing the ladder's answer to the first.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        MultipartBody body = Compose(
            (FilePart("book.xlsx"), ConversionHarness.Workbook()),
            (FieldPart(UploadForm.TurnstileTokenField), Utf8(ConversionHarness.Token)),
            (FieldPart(UploadForm.TurnstileTokenField), Utf8("0.a-second-token")));

        using HttpResponseMessage response = await harness.PostRawAsync(body.ContentType, body.Bytes);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        harness.SiteVerify.Requests.ShouldHaveSingleItem()
            .Field("response").ShouldBe(ConversionHarness.Token);
    }

    [Fact]
    public async Task A_repeated_options_field_is_the_first_one()
    {
        // The member that matters is corpusOptIn: a second field overriding the first would be a
        // consent decided by whichever section the reader happened to keep.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        MultipartBody body = Compose(
            (FilePart("book.xlsx"), ConversionHarness.Workbook()),
            (FieldPart(UploadForm.TurnstileTokenField), Utf8(ConversionHarness.Token)),
            (FieldPart(UploadForm.OptionsField), Utf8("""{"corpusOptIn":false,"pdfa":true}""")),
            (FieldPart(UploadForm.OptionsField), Utf8("""{"corpusOptIn":true,"pdfa":false}""")));

        using HttpResponseMessage response = await harness.PostRawAsync(body.ContentType, body.Bytes);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        using var message = JsonDocument.Parse(harness.Queue.Messages.ShouldHaveSingleItem());
        JsonElement sent = message.RootElement.GetProperty("options");

        sent.GetProperty("pdfa").GetBoolean().ShouldBeTrue();
        sent.GetProperty("corpusOptIn").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task A_body_whose_fields_precede_its_file_is_served_the_same_way()
    {
        // A browser's FormData serialises in insertion order, so an island that appended the token
        // before the file sends exactly this — and every request from it would fail if the reader
        // depended on the file arriving first. Nothing else in the suite sends this order.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        byte[] workbook = ConversionHarness.Workbook(4096);

        MultipartBody body = Compose(
            (FieldPart(UploadForm.OptionsField), Utf8("""{"pdfa":true}""")),
            (FieldPart(UploadForm.TurnstileTokenField), Utf8(ConversionHarness.Token)),
            (FilePart("book.xlsx"), workbook));

        using HttpResponseMessage response = await harness.PostRawAsync(body.ContentType, body.Bytes);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        using JsonDocument accepted = await PlaygroundServer.BodyAsync(response);
        string jobId = accepted.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();

        harness.Uploads.Content(jobId).ShouldBe(workbook);
        harness.SiteVerify.Requests.ShouldHaveSingleItem().Field("response").ShouldBe(ConversionHarness.Token);

        using var message = JsonDocument.Parse(harness.Queue.Messages.ShouldHaveSingleItem());
        message.RootElement.GetProperty("options").GetProperty("pdfa").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task The_ladders_order_survives_a_file_section_that_arrives_last()
    {
        // §3.1's order is the FS's and not the client's serialiser's: a body whose file section is
        // read after its token still answers step 5 for a refused token, even though the bytes that
        // fail step 7 were already in hand.
        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            Fakes.StubSiteVerifyHandler.Failing);

        MultipartBody body = Compose(
            (FieldPart(UploadForm.TurnstileTokenField), Utf8(ConversionHarness.Token)),
            (FilePart("book.pdf"), "%PDF-1.7 not a workbook"u8.ToArray()));

        using HttpResponseMessage response = await harness.PostRawAsync(body.ContentType, body.Bytes);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "step 5 is above steps 6 and 7");
        harness.Uploads.Count.ShouldBe(0);
    }

    [Theory]
    [InlineData("UTF-8''%C3%9Cbersicht.xlsx", HttpStatusCode.Accepted)]
    [InlineData("UTF-8''%C3%9Cbersicht.xlsm", HttpStatusCode.Accepted)]
    [InlineData("UTF-8''%C3%9Cbersicht.pdf", HttpStatusCode.UnsupportedMediaType)]
    public async Task An_rfc_5987_filename_is_decoded_before_its_extension_is_read(
        string encoded,
        HttpStatusCode expected)
    {
        // `filename*` is how a non-ASCII name travels, and the reader prefers it exactly as the
        // header's own rule says. Read undecoded, `%C3%9Cbersicht.xlsx` still ends in `.xlsx` and
        // this row would pass for the wrong reason — so the `.pdf` row is what proves the branch is
        // reached at all, and the two accepted rows prove it does not refuse a legitimate name.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        MultipartBody body = Compose(
            ($@"form-data; name=""{UploadForm.FileField}""; filename*={encoded}",
             ConversionHarness.Workbook()),
            (FieldPart(UploadForm.TurnstileTokenField), Utf8(ConversionHarness.Token)));

        using HttpResponseMessage response = await harness.PostRawAsync(body.ContentType, body.Bytes);

        response.StatusCode.ShouldBe(expected, encoded);
    }

    [Fact]
    public async Task A_filename_star_is_preferred_over_the_plain_filename_beside_it()
    {
        // RFC 6266's own precedence, and the reader states it. A section carrying both is what a
        // client sends when it wants an ASCII fallback for old agents; reading the fallback instead
        // would refuse the name the caller actually meant.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        MultipartBody body = Compose(
            ($@"form-data; name=""{UploadForm.FileField}""; filename=""fallback.pdf""; filename*=UTF-8''%C3%9Cbersicht.xlsx",
             ConversionHarness.Workbook()),
            (FieldPart(UploadForm.TurnstileTokenField), Utf8(ConversionHarness.Token)));

        using HttpResponseMessage response = await harness.PostRawAsync(body.ContentType, body.Bytes);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task A_form_field_FS_16_does_not_name_is_ignored_rather_than_refused()
    {
        // §3.1 names three fields and rejects unknown members of `options`; it says nothing about
        // extra FORM fields. The one that matters is a client that posted the consent as a field of
        // its own — it must be ignored, not read, or a caller would be opted in by a spelling §3.1
        // never defined.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        MultipartBody body = Compose(
            (FilePart("book.xlsx"), ConversionHarness.Workbook()),
            (FieldPart(UploadForm.TurnstileTokenField), Utf8(ConversionHarness.Token)),
            (FieldPart("corpusOptIn"), Utf8("true")),
            (FieldPart("marketingOptIn"), Utf8("true")));

        using HttpResponseMessage response = await harness.PostRawAsync(body.ContentType, body.Bytes);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        using var message = JsonDocument.Parse(harness.Queue.Messages.ShouldHaveSingleItem());
        JsonElement sent = message.RootElement.GetProperty("options");

        sent.GetProperty("corpusOptIn").GetBoolean().ShouldBeFalse("a stray form field is not a consent");
        sent.GetProperty("marketingOptIn").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task An_options_field_past_the_field_cap_is_judged_on_its_merits_and_not_on_its_length()
    {
        // The reader truncates a non-file field at MaxFieldBytes rather than refusing it, because
        // §3.1 has no rung for "that field was too long". What must NOT happen is a 500 from the
        // truncation or a 413 borrowed from step 2: the value is simply not the object §3.1
        // specifies, which is step 8's own answer.
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        string overCap = "{\"email\":\""
            + new string('a', UploadForm.MaxFieldBytes + 4096)
            + "@b.example\"}";

        overCap.Length.ShouldBeGreaterThan(UploadForm.MaxFieldBytes);

        MultipartBody body = Compose(
            (FilePart("book.xlsx"), ConversionHarness.Workbook()),
            (FieldPart(UploadForm.TurnstileTokenField), Utf8(ConversionHarness.Token)),
            (FieldPart(UploadForm.OptionsField), Utf8(overCap)));

        using HttpResponseMessage response = await harness.PostRawAsync(body.ContentType, body.Bytes);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using JsonDocument envelope = await PlaygroundServer.BodyAsync(response);
        envelope.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("bad_options");

        harness.Uploads.Count.ShouldBe(0);
        harness.Queue.Messages.ShouldBeEmpty();
    }

    private static string FilePart(string fileName) =>
        $@"form-data; name=""{UploadForm.FileField}""; filename=""{fileName}""" + Crlf
        + "Content-Type: application/octet-stream";

    private static string FieldPart(string name) => $@"form-data; name=""{name}""";

    private static byte[] Utf8(string value) => Encoding.UTF8.GetBytes(value);

    /// <summary>Composes a multipart body from parts, in the order given.</summary>
    /// <param name="parts">
    /// Each part's <c>Content-Disposition</c> value — extra header lines included, separated by
    /// CRLF — and its content.
    /// </param>
    /// <returns>The body and the content type that describes it.</returns>
    private static MultipartBody Compose(params (string Disposition, byte[] Content)[] parts)
    {
        using var body = new MemoryStream();

        foreach ((string disposition, byte[] content) in parts)
        {
            Write(body, "--" + Boundary + Crlf);
            Write(body, "Content-Disposition: " + disposition + Crlf + Crlf);
            body.Write(content, 0, content.Length);
            Write(body, Crlf);
        }

        Write(body, "--" + Boundary + "--" + Crlf);

        return new MultipartBody(body.ToArray(), "multipart/form-data; boundary=" + Boundary);
    }

    private static void Write(MemoryStream body, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        body.Write(bytes, 0, bytes.Length);
    }
}
