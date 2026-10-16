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
/// <para><b>⚠️ THIS ROW DOES NOT HOLD END TO END TODAY, AND THAT IS ASSERTED BELOW.</b> The
/// converter worker's <c>done</c> record carries no <c>mode</c> (<c>JobStatus.DoneDocument</c>,
/// "Step 6"), an absent <c>mode</c> is read as <c>convert</c> (<c>[OPEN]</c> 3), and a finished
/// diagnosis therefore answers with <c>resultUrl</c> and <c>thumbnails</c> — exactly what §3.4
/// forbids. The producer fix is its own work item in the worker's lane. Until it lands, the two
/// halves of this suite are: what this API does when the record says <c>diagnose</c>, and what the
/// deployed pipeline actually returns. <b>Do not read the first as the §13 row passing.</b></para>
/// <para><b>What this suite can answer, and what it cannot.</b> "The report is structure-only" is a
/// claim about the WORKER, and the end-to-end row against a real <c>rendlio diagnose</c> is B2-18's.
/// What is decidable here is this API's own half: the POST writes one blob and enqueues one
/// <c>mode: "diagnose"</c> message, and — <i>given a record that says which pipeline ran</i> — the
/// poll answers <c>reportUrl</c> and nothing else, never having asked for a grant on <c>out.pdf</c>
/// or on a thumbnail at all. That conditional is the whole of what the round-1 review found: the
/// resolver is right and the document it needs is written by nothing.</para>
/// <para><b>Driven as the visitor drives it</b>, over real HTTP, through the deployed pipeline: POST,
/// poll while it is queued, poll again once a record exists. The job identifier is never typed here
/// — it is the one the 202 answered with, which is what makes the two halves one row rather than two
/// tests that happen to use the same string.</para>
/// <para><b>Where each seeded record comes from.</b> The <c>mode: "diagnose"</c> one is the shape
/// <c>[OPEN]</c> 3 asks the worker for and is hand-written here; the five-member one is copied from
/// the worker's writer and is what a real job has today. The first one's thumbnail count is
/// deliberately non-zero: a record that said <c>0</c> would let a resolver that had lost the §3.4
/// branch pass by arithmetic instead of by rule.</para>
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
    public async Task Play_diagnose_privacy_does_NOT_hold_yet_because_the_worker_writes_no_mode()
    {
        // The §13 row this work item's acceptance names, driven the way the deployed system runs it:
        // this API enqueues the job as `mode: "diagnose"`, and then the record that comes back is the
        // one the worker actually writes — five members, no `mode`
        // (apps/converter-worker/src/Rendlio.Playground.Worker/Jobs/JobStatus.cs, "Step 6"; its mode
        // branch in JobRunner only decides whether the CLI gets `-o`).
        //
        // The result is the row FAILING: resultUrl, thumbnails, and a read SAS minted on an out.pdf
        // the diagnose pipeline never produced. Nothing is disclosed — the blob does not exist — but
        // §3.4's one privacy property is not kept, and B1's result route will render a download
        // button for a 404.
        //
        // ASSERTED RATHER THAN LEFT UNTESTED, on purpose. The sibling row below shows the resolver is
        // correct GIVEN a record that says which pipeline ran; on its own it reads as the §13 row
        // passing, which is what a hand-seeded `mode: "diagnose"` bought us in round 1. This is the
        // other half, and it is the honest one.
        //
        // The producer fix is `[discovered:RE-246] the worker's status.json omits mode`, in the
        // worker's lane. WHEN IT LANDS, THIS TEST GOES RED AND SHOULD BE DELETED — the sibling below
        // becomes the whole row, and JobStatusModeSeamTests'
        // A_done_record_in_the_shape_the_worker_actually_writes_is_answered_as_a_convert flips with
        // it. Do not "fix" this by seeding a `mode` here; that is precisely the mistake it records.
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

        // The enqueued message DID say diagnose — the loss is entirely on the far side.
        using (var message = JsonDocument.Parse(harness.Queue.Messages.ShouldHaveSingleItem()))
        {
            message.RootElement.GetProperty("mode").GetString().ShouldBe("diagnose");
        }

        jobs.WithRecord(
            jobId,
            """{"status":"done","exitCode":0,"pages":0,"thumbnails":0,"finishedUtc":"2026-08-25T09:16:00Z"}""");

        using HttpResponseMessage done = await PollAsync(harness, jobId);

        using JsonDocument body = await PlaygroundServer.BodyAsync(done);
        body.RootElement.EnumerateObject().Select(property => property.Name)
            .ShouldBe(
                ["status", "resultUrl", "reportUrl", "thumbnails"],
                "§3.4 asks for [status, reportUrl]; this is what the deployed pipeline returns today");

        minter.Grants.Select(grant => grant.BlobName)
            .ShouldBe(
                [JobBlobs.Report(jobId), JobBlobs.Result(jobId)],
                "a grant on out.pdf, for a job that produced no document");
    }

    [Fact]
    public async Task Play_diagnose_privacy_a_done_diagnosis_carries_report_url_only_given_a_record_that_says_so()
    {
        // The resolver's half, and it is correct: GIVEN a record carrying `mode: "diagnose"` — the
        // shape [OPEN] 3 asks the worker for — the answer is reportUrl and nothing else. What no
        // longer rides on this test is the claim that the §13 row passes end to end; the row above
        // owns that, and says it does not.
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
        // Hand-written, and NOT the shape the worker emits today (see the row above). So what this
        // proves is the resolver, against the contract the resolver was built to.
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
