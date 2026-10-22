using System.Text;
using System.Text.Json;
using Rendlio.Playground.Api.Jobs;

namespace Rendlio.Playground.Api.Tests.Integration;

/// <summary>
/// FS-16 §13 <c>play-happy-basic</c>: "Full happy path with a 3-page workbook | 202 → done; out.pdf
/// written; report ungated fetch OK; SAS expiry ≈ 1h".
/// </summary>
/// <remarks>
/// <para>The row every other worker row is measured against. It is the only one in this suite that
/// goes all the way through: a real multipart POST, a real blob in <c>uploads</c>, a real message on
/// the <c>conversions</c> queue, a real consumer, a real child process, real artefacts in
/// <c>results</c>, and the §3.2 status route reading them back.</para>
/// <para><b>"Report ungated fetch OK" is asserted as three facts, not one.</b> The lane's emulator
/// cannot issue a user-delegation key (see <see cref="ServiceStack"/>), so nothing here can GET a
/// signed URL and read bytes off it. What CAN be stated, and is: the <c>done</c> body carries a
/// <c>reportUrl</c>; the grant the endpoint asked for names the <c>results</c> container and the
/// report blob and nothing else; and the report blob really is there and really is schema v1. A
/// signature that Azure accepts is the staging leg's.</para>
/// </remarks>
[Collection(ServiceIntegrationSuite.Name)]
[Trait(PlaygroundFixtures.SuiteTraitName, PlaygroundFixtures.SuiteTraitValue)]
[Trait(PlaygroundFixtures.RowTraitName, PlaygroundFixtures.HappyBasic)]
public sealed class PlayHappyBasicTests(ServiceEmulator emulator)
{
    /// <summary>The FS-15 §9 evaluation-watermark warning the row names.</summary>
    internal const string WatermarkWarning = "W9001";

    /// <summary>
    /// The banner the CLI under test stamps on every page while it is licence-less.
    /// </summary>
    /// <remarks>
    /// The stub's spelling today, and the assertion is deliberately on the <b>document</b> rather
    /// than only on the report: FS-16 §1 runs every playground conversion in watermark mode, and a
    /// report that said W9001 over an unwatermarked PDF would misrepresent the product to exactly the
    /// people the playground exists to convince. At swap day the engine's own banner replaces this
    /// constant, which is why it is a constant.
    /// </remarks>
    internal const string WatermarkBanner = "RENDLIO EVALUATION";

    [ServiceFact]
    public async Task Play_happy_basic_reaches_done_with_a_watermarked_document_and_a_report()
    {
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        string jobId = await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook());

        using JsonDocument done = await stack.AwaitTerminalAsync(jobId);

        done.RootElement.GetProperty("status").GetString().ShouldBe(
            JobStatusWire.Done,
            "a three-sheet workbook is the row's happy path");

        // The document. Read out of the real container rather than through the URL, because the URL
        // is a stub signature — see the class remarks.
        byte[] pdf = (await ServiceEmulator.ReadAsync(
            JobBlobs.ResultsContainer,
            JobBlobs.Result(jobId))).ShouldNotBeNull("FS-16 §5 step 6 uploads out.pdf");

        Encoding.ASCII.GetString(pdf).ShouldContain(WatermarkBanner, Case.Sensitive);

        // The report.
        byte[] report = (await ServiceEmulator.ReadAsync(
            JobBlobs.ResultsContainer,
            JobBlobs.Report(jobId))).ShouldNotBeNull("FS-16 §5 step 6 uploads report.json");

        using var parsed = JsonDocument.Parse(report);
        parsed.RootElement.GetProperty("schemaVersion").GetString().ShouldBe("1.0");

        string[] codes =
        [
            .. parsed.RootElement.GetProperty("warnings").EnumerateArray()
                .Select(warning => warning.GetProperty("code").GetString() ?? string.Empty),
        ];

        codes.ShouldContain(WatermarkWarning, "FS-16 §1: the playground converts in watermark mode");
    }

    [ServiceFact]
    public async Task Play_happy_basic_the_done_body_carries_a_report_url_and_the_grant_behind_it()
    {
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        string jobId = await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook());

        using JsonDocument done = await stack.AwaitTerminalAsync(jobId);

        done.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Done);
        done.RootElement.GetProperty("reportUrl").GetString().ShouldNotBeNullOrWhiteSpace();
        done.RootElement.GetProperty("resultUrl").GetString().ShouldNotBeNullOrWhiteSpace();

        // Exactly what was granted, and over what. A route that minted a container-wide grant would
        // answer the same body and hand a caller every other job's artefacts.
        IReadOnlyList<ArtefactGrant> granted = stack.GrantsFor(jobId);

        granted.ShouldAllBe(grant => grant.Container == JobBlobs.ResultsContainer);
        granted.Select(grant => grant.BlobName).ShouldContain(JobBlobs.Report(jobId));
        granted.Select(grant => grant.BlobName).ShouldContain(JobBlobs.Result(jobId));
    }

    [ServiceFact]
    public async Task Play_happy_basic_every_url_in_the_done_body_expires_one_hour_after_the_get()
    {
        // "SAS expiry ≈ 1h", as an equality rather than a tolerance. The hour is a contract with the
        // caller (FAMILY-CONTRACTS: "result links die at 1h TTL by design") and a few seconds of slop
        // would pass just as happily on fifty-nine minutes.
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Worker, SharedStacks.WorkerOptions);

        string jobId = await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook());

        using JsonDocument done = await stack.AwaitTerminalAsync(jobId);
        done.RootElement.GetProperty("status").GetString().ShouldBe(JobStatusWire.Done);

        DateTimeOffset expected = stack.Clock.GetUtcNow() + JobStatusResolver.SasLifetime;

        stack.GrantsFor(jobId).ShouldNotBeEmpty("a done body is made of minted URLs");
        stack.GrantsFor(jobId).ShouldAllBe(grant => grant.ExpiresAt == expected);
    }

    /// <remarks>
    /// A plain <see cref="FactAttribute"/>, like the cap in <c>play-oversized-11mb</c> and the
    /// backstop in <c>play-timeout-file</c>: the hour is a constant, so this is one of the
    /// assertions in this suite that still runs on a leg with no emulator.
    /// </remarks>
    [Fact]
    public void Play_happy_basic_the_sas_expiry_is_the_hour_FS_16_names()
    {
        // The row above pins that every URL in one body carries ONE expiry and that it is the one
        // the endpoint computed — but it derives its expectation from SasLifetime itself, so it is
        // silent about the LENGTH. Measured rather than supposed: with SasLifetime cut to
        // fifty-nine minutes, all four of this class's rows stay green.
        //
        // The hour is a contract with the caller (FAMILY-CONTRACTS: "result links die at 1h TTL by
        // design"). Two assertions elsewhere in this assembly do pin it — ArtefactSasPolicyTests
        // and LaneDocumentationTests — but neither class carries the suite trait, and the promote
        // gate selects on that trait alone. So without this line a revision that shipped a
        // five-minute SAS would pass the gate, which is the same failure the other two constant
        // rows exist against.
        JobStatusResolver.SasLifetime.ShouldBe(TimeSpan.FromHours(1));
    }

    [ServiceFact]
    public async Task Play_happy_basic_the_upload_reaches_the_container_and_the_queue_names_it()
    {
        // The two rungs between the 202 and the worker, over real storage. Everything downstream is
        // green only if these are, and a suite that never looked would report the worker's silence as
        // a timeout instead of as a missing blob.
        // The consumer-less composition, so the message is still there to be read. Shared with the
        // refusal rows, which is why the message is found by job id rather than by being the only one.
        ServiceStack stack = await emulator.SharedAsync(SharedStacks.Api, SharedStacks.ApiOptions);

        string jobId = await stack.SubmitAsync(StubCliBinary.ThreeSheetWorkbook());

        byte[] stored = (await ServiceEmulator.ReadAsync(
            JobBlobs.UploadsContainer,
            JobBlobs.Upload(jobId))).ShouldNotBeNull("FS-16 §3.1 step 10 writes uploads/{jobId}/in.xlsx");

        stored.ShouldBe(StubCliBinary.ThreeSheetWorkbook());

        string[] enqueued = await Queue.BodiesForAsync(stack.ConversionsQueue, jobId);
        string body = enqueued.ShouldHaveSingleItem("FS-16 §3.1 step 11 enqueues exactly one message");

        using var message = JsonDocument.Parse(body);
        message.RootElement.GetProperty("inputBlob").GetString()
            .ShouldBe(JobBlobs.UploadsContainer + "/" + JobBlobs.Upload(jobId));
    }
}

/// <summary>Reading a run's own queue without consuming it.</summary>
/// <remarks>
/// Peek and never receive: a row that received would take the message the consumer is waiting for,
/// and several rows in this suite run a consumer.
/// </remarks>
internal static class Queue
{
    /// <summary>Every visible message on a queue, up to the service's peek ceiling.</summary>
    /// <param name="name">The queue.</param>
    /// <returns>The messages, oldest first.</returns>
    internal static async Task<Azure.Storage.Queues.Models.PeekedMessage[]> PeekAsync(string name)
    {
        Azure.Response<Azure.Storage.Queues.Models.PeekedMessage[]> peeked =
            await ServiceEmulator.Queues().GetQueueClient(name).PeekMessagesAsync(maxMessages: 32)
                .ConfigureAwait(false);

        return peeked.Value;
    }

    /// <summary>The bodies of the messages on a queue that name one job.</summary>
    /// <param name="name">The queue.</param>
    /// <param name="jobId">The job.</param>
    /// <returns>The bodies, oldest first.</returns>
    /// <remarks>
    /// Rows share a queue when they share a stack, so "exactly one message" is a claim about a JOB.
    /// Matched on the wire text rather than by deserialising, because the two queues this is used on
    /// carry two different message shapes and both spell the member <c>jobId</c>.
    /// </remarks>
    internal static async Task<string[]> BodiesForAsync(string name, string jobId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        Azure.Storage.Queues.Models.PeekedMessage[] peeked = await PeekAsync(name).ConfigureAwait(false);

        return
        [
            .. peeked.Select(message => message.Body.ToString())
                .Where(body => body.Contains("\"jobId\":\"" + jobId + "\"", StringComparison.Ordinal)),
        ];
    }

    /// <summary>How many messages a queue holds, visible or not.</summary>
    /// <param name="name">The queue.</param>
    /// <returns>The service's approximate count, which is exact on an idle queue.</returns>
    internal static async Task<int> DepthAsync(string name)
    {
        Azure.Response<Azure.Storage.Queues.Models.QueueProperties> properties =
            await ServiceEmulator.Queues().GetQueueClient(name).GetPropertiesAsync()
                .ConfigureAwait(false);

        return properties.Value.ApproximateMessagesCount;
    }
}
