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
/// <para><b>What this suite can answer, and what it cannot.</b> "The report is structure-only" is a
/// claim about the WORKER, and the end-to-end row against a real <c>rendlio diagnose</c> is B2-18's.
/// What is decidable here is this API's whole half of it, and it is the half a code change could
/// silently break: the POST writes one blob and enqueues one <c>mode: "diagnose"</c> message, and the
/// poll for that job answers <c>reportUrl</c> and nothing else — never having asked for a grant on
/// <c>out.pdf</c> or on a thumbnail at all.</para>
/// <para><b>Driven as the visitor drives it</b>, over real HTTP, through the deployed pipeline: POST,
/// poll while it is queued, poll again once a record exists. The job identifier is never typed here
/// — it is the one the 202 answered with, which is what makes the two halves one row rather than two
/// tests that happen to use the same string.</para>
/// <para><b>The seeded record's thumbnail count is deliberately non-zero.</b> A diagnose job has no
/// thumbnails, so a worker would not write one — but a record that said `0` would let a resolver
/// that had lost the §3.4 branch pass this row by arithmetic instead of by rule.</para>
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
    public async Task Play_diagnose_privacy_a_done_diagnosis_carries_report_url_only()
    {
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

        // ── The worker finishes. ──────────────────────────────────────────────────────────────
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
