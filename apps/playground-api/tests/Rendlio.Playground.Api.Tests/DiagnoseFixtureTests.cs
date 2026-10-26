using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Rendlio.Playground.Api.Endpoints;
using Rendlio.Playground.Api.Jobs;
using Rendlio.Playground.Api.Tests.Fakes;

namespace Rendlio.Playground.Api.Tests;

/// <summary>
/// FS-16 §13 row <c>play-diagnose-privacy</c>: "POST /v1/diagnose happy path | <c>done</c> carries
/// <c>reportUrl</c> only — no <c>resultUrl</c>, no <c>thumbnails</c>, no <c>out.pdf</c> blob exists;
/// report is structure-only (ENG-12)".
/// </summary>
/// <remarks>
/// <para><b>The API half of this row holds, and it did not until RE-424.</b> The converter worker's
/// <c>done</c> record used to carry no <c>mode</c> (<c>JobStatus.DoneDocument</c>, "Step 6"), an
/// absent <c>mode</c> is read as <c>convert</c> (<c>[OPEN]</c> 3), and a finished diagnosis therefore
/// answered with <c>resultUrl</c> and <c>thumbnails</c> — exactly what §3.4 forbids. The producer now
/// names the pipeline, and the row below that used to assert the breakage now asserts the contract,
/// against a literal copied from that writer rather than invented here.</para>
/// <para><b>What this suite can answer, and what it cannot.</b> "The report is structure-only" is a
/// claim about the WORKER, and the end-to-end row against a real <c>rendlio sheets diagnose</c> is
/// B2-18's.
/// What is decidable here is this API's own half: the POST writes one blob and enqueues one
/// <c>mode: "diagnose"</c> message, and the poll answers <c>reportUrl</c> and nothing else, never
/// having asked for a grant on <c>out.pdf</c> or on a thumbnail at all — both for the record the
/// worker emits and for the minimal one <c>[OPEN]</c> 3 describes.</para>
/// <para><b>Driven as the visitor drives it</b>, over real HTTP, through the deployed pipeline: POST,
/// poll while it is queued, poll again once a record exists. The job identifier is never typed here
/// — it is the one the 202 answered with, which is what makes the two halves one row rather than two
/// tests that happen to use the same string.</para>
/// <para><b>Where each seeded record comes from.</b> The three-member one is the minimal shape
/// <c>[OPEN]</c> 3 asks the worker for and is hand-written here; the six-member one is copied from
/// the worker's writer and is what a real job has. The first one's thumbnail count is deliberately
/// non-zero: a record that said <c>0</c> would let a resolver that had lost the §3.4 branch pass by
/// arithmetic instead of by rule. Keep both — a shape no component emits is what let RE-246's defect
/// sit green through a round of review.</para>
/// </remarks>
public sealed class DiagnoseFixtureTests
{
    [Fact]
    public async Task Play_diagnose_privacy_the_post_stores_one_upload_and_queues_one_diagnosis()
    {
        await using ConversionHarness harness = await ConversionHarness.StartAsync();

        using HttpResponseMessage response = await harness.PostValidAsync(
            path: PlaygroundEndpoints.DiagnosePath);

        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

        using JsonDocument accepted = await PlaygroundServer.BodyAsync(response);
        string jobId = accepted.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();

        harness.Uploads.JobIds.ShouldBe([jobId], "uploads/{jobId}/in.xlsx, and nothing else");

        using var message = JsonDocument.Parse(harness.Queue.Messages.ShouldHaveSingleItem());
        message.RootElement.GetProperty("mode").GetString().ShouldBe("diagnose");
        message.RootElement.GetProperty("jobId").GetString().ShouldBe(jobId);
        message.RootElement.GetProperty("inputBlob").GetString()
            .ShouldBe("uploads/" + jobId + "/in.xlsx");
    }

    [Fact]
    public async Task Play_diagnose_privacy_holds_with_the_record_the_worker_actually_writes()
    {
        // The §13 row, driven the way the deployed system runs it: this API enqueues the job as
        // `mode: "diagnose"`, and the record that comes back is the one the worker actually writes —
        // six members, `mode` second
        // (apps/converter-worker/src/Rendlio.Playground.Worker/Jobs/JobStatus.cs, "Step 6").
        //
        // Until RE-424 this row asserted the opposite, and said so in its name: the worker wrote §5
        // step 6's five members for BOTH pipelines, an absent `mode` reads as convert ([OPEN] 3), and
        // a finished diagnosis therefore answered with resultUrl, thumbnails and a read SAS on an
        // out.pdf nobody wrote. Nothing was disclosed — the blob does not exist — but §3.4's one
        // privacy property was not kept, and B1's result route would have rendered a download button
        // for a 404.
        //
        // WHAT MAKES THIS ROW DIFFERENT FROM THE SIBLING BELOW, and why both exist: the sibling seeds
        // the MINIMAL record [OPEN] 3 describes and proves the resolver. This one seeds the record
        // the PRODUCER emits, verbatim, and proves the pipeline. A hand-seeded shape no component
        // writes is what let the defect sit green through round 1 — so do not simplify this literal
        // to match the sibling's. The two lanes are held to the same spelling by the worker's own
        // suite (StatusAndReportTests reads this lane's ParseMode off disk).
        var jobs = new InMemoryJobStore();
        var minter = new RecordingSasMinter();

        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            also: services =>
            {
                services.AddSingleton<IJobStore>(jobs);
                services.AddSingleton<IArtefactSasMinter>(minter);
            });

        string jobId;
        using (HttpResponseMessage response = await harness.PostValidAsync(
            path: PlaygroundEndpoints.DiagnosePath))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

            using JsonDocument accepted = await PlaygroundServer.BodyAsync(response);
            jobId = accepted.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();
        }

        // The enqueued message says diagnose, and now so does the record that comes back.
        using (var message = JsonDocument.Parse(harness.Queue.Messages.ShouldHaveSingleItem()))
        {
            message.RootElement.GetProperty("mode").GetString().ShouldBe("diagnose");
        }

        jobs.WithRecord(
            jobId,
            """
            {"status":"done","mode":"diagnose","exitCode":0,"pages":0,"thumbnails":0,"finishedUtc":"2026-08-25T09:16:00Z"}
            """);

        using HttpResponseMessage done = await PollAsync(harness, jobId);
        string json = await done.Content.ReadAsStringAsync();

        using var body = JsonDocument.Parse(json);
        body.RootElement.EnumerateObject().Select(property => property.Name)
            .ShouldBe(
                ["status", "reportUrl"],
                "§3.4: reportUrl only — never resultUrl, never thumbnails");

        json.ShouldNotContain("out.pdf", Case.Insensitive);
        json.ShouldNotContain("thumb-", Case.Insensitive);

        minter.Grants.Select(grant => grant.BlobName)
            .ShouldBe(
                [JobBlobs.Report(jobId)],
                "the report, and no grant on a document the diagnose pipeline never produced");
    }

    [Fact]
    public async Task Play_diagnose_privacy_a_done_diagnosis_carries_report_url_only_given_a_record_that_says_so()
    {
        // The resolver's half: GIVEN a record carrying `mode: "diagnose"` — the minimal shape
        // [OPEN] 3 asks the worker for — the answer is reportUrl and nothing else. It also walks the
        // `queued` rung, which the producer-shaped row above does not. What does NOT ride on this
        // test is the claim that the pipeline agrees on the record; the row above owns that.
        var jobs = new InMemoryJobStore();
        var minter = new RecordingSasMinter();

        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            also: services =>
            {
                services.AddSingleton<IJobStore>(jobs);
                services.AddSingleton<IArtefactSasMinter>(minter);
            });

        // ── The visitor uploads. ──────────────────────────────────────────────────────────────
        string jobId;
        using (HttpResponseMessage response = await harness.PostValidAsync(
            path: PlaygroundEndpoints.DiagnosePath))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

            using JsonDocument accepted = await PlaygroundServer.BodyAsync(response);
            jobId = accepted.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();
        }

        // ── The visitor polls while the worker has not started. ───────────────────────────────
        // Seeded here because the POST's upload port and the status route's read port are two fakes
        // over what is one storage account in the deployed shape; this is that account catching up.
        jobs.WithUpload(jobId);

        using (HttpResponseMessage queued = await PollAsync(harness, jobId))
        {
            queued.StatusCode.ShouldBe(HttpStatusCode.OK);

            using JsonDocument body = await PlaygroundServer.BodyAsync(queued);
            body.RootElement.EnumerateObject().Select(property => property.Name).ShouldBe(["status"]);
            body.RootElement.GetProperty("status").GetString().ShouldBe("queued");
        }

        minter.Grants.ShouldBeEmpty("nothing is minted for a job that is not done");

        // ── The worker finishes — writing the record `[OPEN]` 3 asks it for. ──────────────────
        // Hand-written, and deliberately narrower than what the worker emits (see the row above,
        // which uses that). So what this proves is the resolver, against the contract it was built
        // to: the three members it reads, and no help from the three it ignores.
        jobs.WithRecord(jobId, """{"status":"done","mode":"diagnose","thumbnails":3}""");

        using HttpResponseMessage done = await PollAsync(harness, jobId);
        string json = await done.Content.ReadAsStringAsync();

        done.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var doneBody = JsonDocument.Parse(json);
        doneBody.RootElement.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["status", "reportUrl"], "§3.4: reportUrl only — never resultUrl or thumbnails");
        doneBody.RootElement.GetProperty("status").GetString().ShouldBe("done");

        json.ShouldNotContain("out.pdf", Case.Insensitive);
        json.ShouldNotContain("thumb-", Case.Insensitive);

        // Never minted, not merely omitted from the body. A grant IS the authorisation to read the
        // blob, so a link that was signed and then dropped from the response would still have been
        // signed — and the report's grant must name the report.
        ArtefactGrant grant = minter.Grants.ShouldHaveSingleItem();
        grant.Container.ShouldBe(JobBlobs.ResultsContainer);
        grant.BlobName.ShouldBe(JobBlobs.Report(jobId));
    }

    [Fact]
    public async Task Play_diagnose_privacy_the_same_record_as_a_convert_job_would_carry_the_renderings()
    {
        // The control. Without it, a resolver that had stopped minting ANYTHING would satisfy the row
        // above — so the identical record with `mode` set to convert has to produce the three URLs,
        // which is what makes the diagnose answer a consequence of the mode rather than of a bug.
        var jobs = new InMemoryJobStore();
        var minter = new RecordingSasMinter();

        await using ConversionHarness harness = await ConversionHarness.StartAsync(
            also: services =>
            {
                services.AddSingleton<IJobStore>(jobs);
                services.AddSingleton<IArtefactSasMinter>(minter);
            });

        string jobId;
        using (HttpResponseMessage response = await harness.PostValidAsync(
            path: PlaygroundEndpoints.ConversionsPath))
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Accepted);

            using JsonDocument accepted = await PlaygroundServer.BodyAsync(response);
            jobId = accepted.RootElement.GetProperty("jobId").GetString().ShouldNotBeNull();
        }

        jobs.WithRecord(jobId, """{"status":"done","mode":"convert","thumbnails":3}""");

        using HttpResponseMessage done = await PollAsync(harness, jobId);

        using JsonDocument body = await PlaygroundServer.BodyAsync(done);
        body.RootElement.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["status", "resultUrl", "reportUrl", "thumbnails"]);
        body.RootElement.GetProperty("thumbnails").GetArrayLength().ShouldBe(3);

        minter.Grants.Count.ShouldBe(5, "the report, the PDF and one per thumbnail");
    }

    private static Task<HttpResponseMessage> PollAsync(ConversionHarness harness, string jobId) =>
        harness.Server.Client.GetAsync(
            new Uri(PlaygroundEndpoints.ConversionsPath + "/" + jobId, UriKind.Relative));
}
