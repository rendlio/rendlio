using System.Net;
using System.Text.Json;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// How the <c>mode</c> discriminator is read out of <c>status.json</c>, asserted where getting it
/// wrong would show: the body a <c>done</c> job answers with.
/// </summary>
/// <remarks>
/// <para><b>Why this is its own class.</b> <see cref="JobStatusDocumentTests"/> pins what
/// <c>JobStatusDocument.Parse</c> returns; the leak FS-16 §3.4 forbids happens one layer further
/// out, when a mode that was not understood becomes a convert body carrying <c>resultUrl</c> and
/// <c>thumbnails</c> for a workbook somebody asked us to look at rather than to render. So the
/// assertions here are on the response.</para>
/// <para><b>Two spellings, two different rules, and both of them matter.</b> The reader is
/// <see cref="JsonSerializerDefaults.Web"/>, which matches member NAMES case-insensitively and
/// VALUES exactly. Both halves fail safe, and neither is obvious from reading the type — the name
/// half because a worker serialising with a different options object still has its
/// <c>diagnose</c> honoured, and the value half because an unrecognised spelling is refused rather
/// than defaulted. This class is what would notice either of them changing: turning off
/// case-insensitive names would silently drop a <c>"Mode"</c> member and publish a diagnose job's
/// rendering.</para>
/// <para><b>And the ABSENT case, which used to be the only one the deployed system produced.</b>
/// Both rules above are about a <c>mode</c> that arrived; until RE-424 the worker sent none, so
/// every finished diagnosis fell to <c>[OPEN]</c> 3's absent-means-convert fallback and was answered
/// with a rendering's URLs. The producer now names the pipeline
/// (<see cref="A_done_record_in_the_shape_the_worker_actually_writes_carries_its_own_mode"/>), and
/// the fallback stays for the records that legitimately still reach it — an old replica mid-swap, and
/// §5 step 6's list itself. <see cref="A_done_record_with_no_mode_at_all_is_still_answered_as_a_convert"/>
/// is that case, pinned rather than approved; read its comment before touching it.</para>
/// </remarks>
public sealed class JobStatusModeSeamTests
{
    private const string JobIdentifier = "2f681b04-1c0e-4b41-9c3d-6a1f5e7d8a90";

    private static readonly DateTimeOffset Now = new(2026, 8, 24, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("""{"Status":"done","Mode":"diagnose","Thumbnails":4}""")]
    [InlineData("""{"STATUS":"done","MODE":"diagnose","THUMBNAILS":4}""")]
    [InlineData("""{"status":"done","Mode":"diagnose","thumbnails":4}""")]
    public async Task A_worker_writing_its_members_in_another_case_still_has_its_diagnose_honoured(string record)
    {
        // The worker is a separate service written against the README's table, and the table names
        // the members in camelCase. A worker that serialises with default (PascalCase) options is
        // still writing that document — and the direction of the failure is what makes this worth a
        // test rather than a shrug: an unmatched `Mode` member does not fail, it defaults to
        // convert, and a diagnose job answers with a rendering of the visitor's workbook.
        //
        // The third row is the one that isolates it. There, `status` binds either way, so a reader
        // that stopped matching names case-insensitively would not refuse the record — it would
        // serve it, as a convert job, with the visitor's PDF attached.
        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await StartAsync(record, minter);

        using HttpResponseMessage response = await GetAsync(server);
        string json = await response.Content.ReadAsStringAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["status", "reportUrl"]);

        // Never minted, not merely dropped — the record's thumbnail count is deliberately non-zero.
        json.ShouldNotContain("out.pdf", Case.Insensitive);
        json.ShouldNotContain("thumb-", Case.Insensitive);
        minter.Grants.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_done_record_in_the_shape_the_worker_actually_writes_carries_its_own_mode()
    {
        // The row RE-246's review asked for, now flipped by the producer (RE-424). It used to assert
        // ["status", "resultUrl", "reportUrl", "thumbnails"] — because `JobStatus.DoneDocument` in
        // the converter worker wrote §5 step 6's five members for BOTH pipelines, so a finished
        // DIAGNOSIS reached this reader with no discriminator, fell to [OPEN] 3's absent-means-convert
        // fallback, and was answered with a resultUrl and a read SAS on an out.pdf nobody wrote.
        //
        // The literal below is still copied from that writer rather than invented here, which is the
        // whole point of the row: six members now, `mode` second
        // (apps/converter-worker/src/Rendlio.Playground.Worker/Jobs/JobStatus.cs, "Step 6"). What
        // holds the two lanes to it is the worker's own suite, which reads THIS file's ParseMode off
        // disk and fails when either lane respells the member or a value alone
        // (StatusAndReportTests.Given_the_APIs_own_reader_When_it_is_compared_Then_it_understands_the_modes_this_worker_writes).
        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await StartAsync(
            """
            {"status":"done","mode":"diagnose","exitCode":0,"pages":0,"thumbnails":0,"finishedUtc":"2026-08-24T12:00:00Z"}
            """,
            minter);

        using HttpResponseMessage response = await GetAsync(server);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.EnumerateObject().Select(property => property.Name)
            .ShouldBe(
                ["status", "reportUrl"],
                "§3.4: the done response carries reportUrl only — never resultUrl, never thumbnails");

        body.RootElement.GetProperty("status").GetString().ShouldBe("done");

        // Never minted, not merely dropped from the body. The grant IS the authorisation, so a link
        // that was signed and then omitted would still have been signed.
        minter.Grants.Select(grant => grant.BlobName).ShouldBe([JobBlobs.Report(JobIdentifier)]);
    }

    [Fact]
    public async Task A_done_record_with_no_mode_at_all_is_still_answered_as_a_convert()
    {
        // ⚠️ THIS IS THE FALLBACK PINNED, NOT THE FALLBACK APPROVED — but it is no longer a defect,
        // and the difference is worth reading before touching it.
        //
        // Until RE-424 this was the shape the worker wrote for BOTH pipelines, which made the
        // fallback a live leak of the convert branch onto diagnose jobs. The producer now names the
        // pipeline, so the only records reaching this arm are ones written to §5 step 6's list
        // exactly — which that list defines as convert — and, for the length of a rolling
        // deployment, ones from a replica that has not been swapped yet.
        //
        // That is why the answer stays convert and must not be reversed: a swap that read every
        // old-shape record as a diagnosis would withhold real conversions' PDFs from the visitors
        // who asked for them, for as long as the swap took. The unrecognised case is refused instead
        // (the row below) because there the record is not §5 step 6's list and nothing defines it.
        var minter = new RecordingSasMinter();
        await using PlaygroundServer server = await StartAsync(
            """{"status":"done","exitCode":0,"pages":0,"thumbnails":0,"finishedUtc":"2026-08-24T12:00:00Z"}""",
            minter);

        using HttpResponseMessage response = await GetAsync(server);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["status", "resultUrl", "reportUrl", "thumbnails"]);

        // `thumbnails: 0` in the record, so the array is present and empty.
        body.RootElement.GetProperty("thumbnails").GetArrayLength().ShouldBe(0);

        minter.Grants.Select(grant => grant.BlobName)
            .ShouldBe([JobBlobs.Report(JobIdentifier), JobBlobs.Result(JobIdentifier)]);
    }

    [Theory]
    [InlineData("Diagnose")]
    [InlineData("DIAGNOSE")]
    [InlineData("Convert")]
    [InlineData(" diagnose")]
    [InlineData("diagnose ")]
    public async Task A_mode_spelled_outside_the_contract_is_refused_rather_than_read_as_convert(string mode)
    {
        // Values are matched exactly, and the two capitalised diagnose spellings are why that has to
        // stay true in the refusing direction. `Convert` is in the list for the same reason from the
        // other side: it is the harmless one, and if it were quietly accepted the switch would have
        // grown a case-insensitive comparison — which would then also accept `Diagnose`, and the day
        // a worker wrote something else the default would be a leak instead of a 500.
        await using PlaygroundServer server = await StartAsync(
            $$"""{"status":"done","mode":"{{mode}}","thumbnails":2}""",
            new RecordingSasMinter());

        using HttpResponseMessage response = await GetAsync(server);
        string json = await response.Content.ReadAsStringAsync();

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError, mode);
        json.ShouldNotContain("out.pdf", Case.Insensitive);
        json.ShouldNotContain("thumb-", Case.Insensitive);

        using JsonDocument body = await PlaygroundServer.BodyAsync(response);
        body.RootElement.GetProperty("error").GetProperty("code").GetString().ShouldBe("error");
    }

    private static Task<PlaygroundServer> StartAsync(string record, RecordingSasMinter minter) =>
        PlaygroundServer.StartWithJobsAsync(
            new InMemoryJobStore().WithRecord(JobIdentifier, record),
            minter,
            new StubTimeProvider(Now));

    private static Task<HttpResponseMessage> GetAsync(PlaygroundServer server) =>
        server.Client.GetAsync(
            new Uri(PlaygroundEndpoints.ConversionsPath + "/" + JobIdentifier, UriKind.Relative));
}
