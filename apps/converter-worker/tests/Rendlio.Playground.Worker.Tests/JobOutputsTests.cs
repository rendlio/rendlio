using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Worker.Cli;
using Rendlio.Playground.Worker.Jobs;
using Rendlio.Playground.Worker.Outputs;
using Rendlio.Playground.Worker.Tests.Fakes;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// FS-16 §5 steps 5, 6 (the artefacts) and 8, and the §3.1 corpus copy, driven through the real
/// runner and the real stub binary.
/// </summary>
/// <remarks>
/// These rows use <c>publish: true</c>, which wires the <see cref="JobOutputs"/> the host registers
/// over the in-memory ports. The thumbnail run is therefore a real second child process against a real
/// binary — the same reason the rest of this suite runs the stub rather than a fake: CONFORMANCE.md row
/// C3 is only meaningfully tested against something that really writes PNGs.
/// </remarks>
public sealed class JobOutputsTests
{
    /// <summary>The PNG signature, so "a thumbnail was uploaded" means a thumbnail and not a stub.</summary>
    private static readonly byte[] PngSignature = [0x89, (byte)'P', (byte)'N', (byte)'G'];

    [Fact]
    public async Task Given_a_convert_job_When_it_succeeds_Then_the_step_5_child_is_row_C3()
    {
        // CliContractTests pins the C3 array; this pins that a successful convert job is what routes to
        // it, with the settings' dpi and page selection and the job's own directory. Two separate lines
        // of code, and an array is not an invocation.
        using WorkerScenario scenario = Create(
            nameof(Given_a_convert_job_When_it_succeeds_Then_the_step_5_child_is_row_C3),
            recordInvocations: true);

        await scenario.RunAsync(JobMessages.Body());

        scenario.ThumbnailInvocations!.SingleVector().ShouldBe(
        [
            "sheets", "convert",
            Path.Combine(scenario.JobDirectory(), JobMessage.InputFileName),
            "-o",
            Path.Combine(scenario.JobDirectory(), CliInvocation.ThumbnailDirectoryName),
            "--format", "png",
            "--dpi", "96",
            "--pages", "1-3",
            "--png-pattern", "thumb-{page}.png",
        ]);

        // The same workbook the C1 run converted, and the convert binary — C3 is a `convert`
        // invocation, so PLAY_CLI_DIAGNOSE has no business here.
        scenario.ThumbnailInvocations.Runs.ShouldHaveSingleItem().Executable.ShouldBe(StubCli.Path);
    }

    [Fact]
    public async Task Given_a_convert_job_When_it_succeeds_Then_step_6_uploads_the_document_the_report_and_the_thumbnails()
    {
        // FS-16 §5 step 6, quoted: "Upload results/{jobId}/out.pdf, report.json, thumb-N.png; write
        // final status.json". §6's layout is flat, so the thumbnails produced into thumbs/ land beside
        // the document rather than under a second prefix.
        using WorkerScenario scenario = Create(
            nameof(Given_a_convert_job_When_it_succeeds_Then_step_6_uploads_the_document_the_report_and_the_thumbnails));

        await scenario.RunAsync(JobMessages.Body());

        string prefix = $"results/{JobMessages.JobId}/";
        scenario.Blobs.Uploads.Select(upload => upload.BlobPath).ShouldBe(
        [
            prefix + "out.pdf",
            prefix + "report.json",
            prefix + "thumb-1.png",
            prefix + "thumb-2.png",
            prefix + "thumb-3.png",
        ]);

        // Bytes, not just paths: a worker that uploaded the report three times under three names would
        // satisfy the list above.
        scenario.Blobs.Uploads[0].Content.Take(4).ShouldBe("%PDF"u8.ToArray());
        foreach ((string path, byte[] content) in scenario.Blobs.Uploads.Where(u => u.BlobPath.EndsWith(".png", StringComparison.Ordinal)))
        {
            content.Take(4).ShouldBe(PngSignature, $"{path} is not a PNG");
        }

        scenario.Status().GetProperty("thumbnails").GetInt32().ShouldBe(3);
    }

    [Fact]
    public async Task Given_a_convert_job_When_it_succeeds_Then_the_artefacts_go_up_before_the_done_document()
    {
        // The order is the contract. A browser polling status.json (FS-16 §3.2) treats `done` as "the
        // artefacts are there", so a done document published ahead of them is a broken download link
        // for however long the uploads take — and on a crash in between, forever.
        using WorkerScenario scenario = Create(
            nameof(Given_a_convert_job_When_it_succeeds_Then_the_artefacts_go_up_before_the_done_document));

        await scenario.RunAsync(JobMessages.Body());

        string prefix = $"results/{JobMessages.JobId}/";
        scenario.Blobs.Operations.ShouldBe(
        [
            $"write {prefix}status.json",
            $"upload {prefix}out.pdf",
            $"upload {prefix}report.json",
            $"upload {prefix}thumb-1.png",
            $"upload {prefix}thumb-2.png",
            $"upload {prefix}thumb-3.png",
            $"write {prefix}status.json",
        ]);
    }

    [Fact]
    public async Task Given_an_upload_that_fails_When_the_job_runs_Then_no_done_document_is_written_and_the_message_is_left()
    {
        // The other half of that order, and the only failure in this work item that IS allowed to fail
        // the job: step 6's uploads run before the terminal document, so an upload that throws leaves
        // the job with `running` on it and its message on the queue for the FS-16 §4 redelivery. A
        // `done` status pointing at artefacts that are not there would be worse than an unanswered job.
        using WorkerScenario scenario = Create(
            nameof(Given_an_upload_that_fails_When_the_job_runs_Then_no_done_document_is_written_and_the_message_is_left));
        scenario.Blobs.FailUpload = new IOException("the storage endpoint blinked");

        await Should.ThrowAsync<IOException>(() => scenario.RunAsync(JobMessages.Body()));

        scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Running);
        scenario.Queue.Deleted.ShouldBeEmpty();
        scenario.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_diagnose_job_When_it_completes_Then_only_the_report_and_the_status_document_exist()
    {
        // FS-16 §3.4 / §5 step 3, and the `play-diagnose-privacy` acceptance criterion: "steps 5-6
        // upload only report.json + status.json". No document is asked for, none is produced, and step 5
        // does not run AT ALL — not "runs and produces nothing", which would still mean a second child
        // process had rendered pages of a workbook the submitter asked us not to render (§3.4: "no PDF,
        // no thumbnails, no cell content is ever rendered or stored").
        using WorkerScenario scenario = Create(
            nameof(Given_a_diagnose_job_When_it_completes_Then_only_the_report_and_the_status_document_exist),
            recordInvocations: true);

        await scenario.RunAsync(JobMessages.Body(mode: "diagnose"));

        scenario.ThumbnailInvocations!.Runs.ShouldBeEmpty("step 5 ran for a diagnose job");
        scenario.Blobs.Uploads.Select(upload => upload.BlobPath)
            .ShouldBe([$"results/{JobMessages.JobId}/report.json"]);

        JsonElement status = scenario.Status();
        status.GetProperty("status").GetString().ShouldBe(JobStatus.Done);
        status.GetProperty("thumbnails").GetInt32().ShouldBe(0);

        // And nothing was written to the tmpfs that a later change could start uploading either.
        Directory.Exists(Path.Combine(scenario.JobDirectory(), CliInvocation.ThumbnailDirectoryName))
            .ShouldBeFalse();
    }

    [Fact]
    public async Task Given_a_retuned_page_selection_When_the_job_completes_Then_that_is_what_reaches_the_output()
    {
        // FS-16 OPEN-2's whole point: retuning the thumbnail count is a revision setting, not a release.
        // A non-default PLAY_THUMB_PAGES has to reach the C3 vector AND change what is uploaded and
        // counted — with both at the default, a setting the worker read and then ignored would be
        // invisible.
        using WorkerScenario scenario = Create(
            nameof(Given_a_retuned_page_selection_When_the_job_completes_Then_that_is_what_reaches_the_output),
            recordInvocations: true,
            thumbnailPages: "1-2");

        await scenario.RunAsync(JobMessages.Body());

        scenario.ThumbnailInvocations!.SingleVector().ShouldContain("1-2");

        scenario.Status().GetProperty("thumbnails").GetInt32().ShouldBe(2);
        scenario.Blobs.Uploads.Select(upload => upload.BlobPath).ShouldBe(
        [
            $"results/{JobMessages.JobId}/out.pdf",
            $"results/{JobMessages.JobId}/report.json",
            $"results/{JobMessages.JobId}/thumb-1.png",
            $"results/{JobMessages.JobId}/thumb-2.png",
        ]);
    }

    [Theory]
    [InlineData(ExitCodes.InvalidInput, false)]
    [InlineData(ExitCodes.InternalError, false)]
    [InlineData(ExitCodes.Warnings, true)]
    public async Task Given_a_thumbnail_run_that_fails_When_the_job_is_published_Then_the_job_is_unaffected(
        int exitCode,
        bool hardKilled)
    {
        // "A thumbnail failure does not fail the job (status done with thumbnails: 0, logged by code
        // only)." Driven against the publisher directly because the failure has to be the step 5 child
        // and not the conversion: both read PLAY_CLI_CONVERT, so a stub hook that broke one would break
        // the other, and the row would prove nothing about which run failed.
        //
        // The runner writes TWO thumbnails and then reports the failure, which is the whole point: a
        // child that is killed or that exits 3 has usually already flushed something, and a row whose
        // runner left an empty directory would pass whether the publisher salvaged those files or not.
        using var work = new ScratchJob(nameof(Given_a_thumbnail_run_that_fails_When_the_job_is_published_Then_the_job_is_unaffected) + exitCode);

        int thumbnails = await work.PublishAsync(new WritingCliRunner(2, exitCode, hardKilled));

        // Nothing is salvaged. B2-09 mints one SAS URL per page from 1 to this count, so the count is a
        // promise that thumb-1..thumb-N exist AND are complete — and a child killed mid-write leaves a
        // torn PNG that satisfies neither. "No preview" beats "a wrong preview the submitter cannot
        // tell is wrong".
        thumbnails.ShouldBe(0);

        // Step 6 still happened for the two artefacts that ARE the submitter's, and the salvageable
        // thumbnails are not among the uploads.
        work.Blobs.Uploads.Select(upload => upload.BlobPath).ShouldBe(
        [
            $"results/{JobMessages.JobId}/out.pdf",
            $"results/{JobMessages.JobId}/report.json",
        ]);

        // The files really were there to be salvaged, so the row cannot pass by the runner having
        // written nothing.
        Directory.EnumerateFiles(Path.Combine(work.JobDirectory, CliInvocation.ThumbnailDirectoryName))
            .Count().ShouldBe(2);

        work.Logs.Lines.ShouldContain(line => line.Contains("thumbnails incomplete", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_a_thumbnail_run_that_succeeds_When_the_job_is_published_Then_what_it_wrote_is_published()
    {
        // The positive control for the theory above, and the reason it can be trusted: the SAME runner,
        // the SAME two files, differing only in the reported outcome. Without this row "thumbnails
        // .ShouldBe(0)" would hold just as well for a publisher that never read the directory at all.
        using var work = new ScratchJob(nameof(Given_a_thumbnail_run_that_succeeds_When_the_job_is_published_Then_what_it_wrote_is_published));

        int thumbnails = await work.PublishAsync(
            new WritingCliRunner(2, ExitCodes.Warnings, hardKilled: false));

        thumbnails.ShouldBe(2);
        work.Blobs.Uploads.Select(upload => upload.BlobPath).ShouldBe(
        [
            $"results/{JobMessages.JobId}/out.pdf",
            $"results/{JobMessages.JobId}/report.json",
            $"results/{JobMessages.JobId}/thumb-1.png",
            $"results/{JobMessages.JobId}/thumb-2.png",
        ]);
    }

    [Theory]
    [InlineData(1, "1-1")]
    [InlineData(2, "1-2")]
    [InlineData(3, "1-3")]
    [InlineData(40, "1-3")]
    public async Task Given_a_document_shorter_than_the_selection_When_step_5_runs_Then_the_selection_is_clamped_to_it(
        int pages,
        string expected)
    {
        // FS-10 OPEN-10 refuses a `--pages` selection naming a page the document has not got —
        // exit 3, nothing written — so the FS-16 §5 step 5 line sent verbatim published
        // `"thumbnails": 0` for every one- and two-page workbook, which are the commonest sizes
        // there are. Measured on the real binary before this: `--pages '1-3' selects page 3, and
        // this workbook paginates to 2 pages`, zero images. The count comes from the report the
        // convert run already wrote, which is why no second CLI call is needed to learn it.
        using var work = new ScratchJob(
            nameof(Given_a_document_shorter_than_the_selection_When_step_5_runs_Then_the_selection_is_clamped_to_it)
            + pages.ToString(CultureInfo.InvariantCulture));

        var runner = new WritingCliRunner(Math.Min(3, pages), ExitCodes.Warnings, hardKilled: false);

        int thumbnails = await work.PublishAsync(runner, pages);

        thumbnails.ShouldBe(Math.Min(3, pages));

        IReadOnlyList<string> vector = runner.Vector.ShouldNotBeNull();
        int at = vector.ToList().IndexOf("--pages");
        at.ShouldBeGreaterThanOrEqualTo(0, "the C3 vector carries no --pages");
        vector[at + 1].ShouldBe(expected);

        // The acceptance half a count alone would not carry: a job whose document the CLI converted
        // must not log the incomplete-thumbnails warning, because nothing about it was incomplete.
        work.Logs.Lines.ShouldNotContain(line => line.Contains("thumbnails incomplete", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_a_successful_thumbnail_run_that_wrote_nothing_When_the_job_is_published_Then_the_count_is_zero()
    {
        // An ANOMALY of the binary, and no longer a consequence of the selection: the row above
        // clamps --pages to the page count step 3 reported, so every page this run was asked for
        // exists and a successful exit that wrote nothing is the CLI disagreeing with its own
        // report. That is exactly why the count in the done document is read off the directory
        // rather than taken from the selection — the site never offers a thumbnail it cannot fetch
        // — and why this run KEEPS the incomplete-thumbnails log line the clamped row forbids:
        // there, fewer was expected; here, nothing was. Still a done job either way, because FS-16
        // makes step 5 non-fatal.
        using var work = new ScratchJob(nameof(Given_a_successful_thumbnail_run_that_wrote_nothing_When_the_job_is_published_Then_the_count_is_zero));

        int thumbnails = await work.PublishAsync(
            new WritingCliRunner(0, ExitCodes.Warnings, hardKilled: false));

        thumbnails.ShouldBe(0);
        work.Blobs.Uploads.Count.ShouldBe(2);
        work.Logs.Lines.ShouldContain(line => line.Contains("thumbnails incomplete", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_a_step_5_child_that_cannot_start_When_the_job_is_published_Then_the_job_is_unaffected()
    {
        // The open-ended half of the same rule: a missing binary, a full tmpfs, whatever a future
        // runtime throws. The FS says one thing about all of it — carry on with no thumbnails — so the
        // catch is broad, and this row is what says so out loud.
        using var work = new ScratchJob(nameof(Given_a_step_5_child_that_cannot_start_When_the_job_is_published_Then_the_job_is_unaffected));

        int thumbnails = await work.PublishAsync(new ThrowingCliRunner(new IOException("no space left on device")));

        thumbnails.ShouldBe(0);
        work.Blobs.Uploads.Count.ShouldBe(2);
        work.Logs.Lines.ShouldContain(line => line.Contains("thumbnails could not be produced", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_a_cancelled_publication_When_step_5_is_reached_Then_the_cancellation_is_not_swallowed()
    {
        // Cancellation is the one thing that must cross the step 5 catch. It means the replica is
        // shutting down, and the runner needs it to propagate so the message goes back for redelivery
        // rather than being retired as a job that finished — a broad catch that ate it would turn a
        // rolling deployment into a wave of jobs marked done with no artefacts.
        using var work = new ScratchJob(nameof(Given_a_cancelled_publication_When_step_5_is_reached_Then_the_cancellation_is_not_swallowed));

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            () => work.PublishAsync(
                new FixedCliRunner(ExitCodes.Warnings, hardKilled: false),
                cancellationToken: cancelled.Token));

        work.Blobs.Uploads.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_done_job_with_an_email_When_it_completes_Then_one_message_is_enqueued_in_the_FS16_shape()
    {
        // FS-16 §7, quoted: "{ jobId, email, template: "playground-report", context: { pages,
        // resultStatus, warningCount, featureSummary } }". The four outer fields are the FS's; the
        // context's types and values are this work item's, and this row is the contract B2-13 reads.
        using WorkerScenario scenario = Create(
            nameof(Given_a_done_job_with_an_email_When_it_completes_Then_one_message_is_enqueued_in_the_FS16_shape));

        await scenario.RunAsync(JobMessages.Body(email: "someone@example.invalid"));

        JsonElement message = JsonDocument.Parse(scenario.Emails.Sent.ShouldHaveSingleItem())
            .RootElement.Clone();

        message.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["jobId", "email", "template", "context"]);
        message.GetProperty("jobId").GetString().ShouldBe(JobMessages.JobId);
        message.GetProperty("email").GetString().ShouldBe("someone@example.invalid");
        message.GetProperty("template").GetString().ShouldBe("playground-report");

        JsonElement context = message.GetProperty("context");
        context.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["pages", "resultStatus", "warningCount", "featureSummary"]);

        // The stub's 3-page document, its empty warnings[], and the report's own result.status —
        // result.status — not the worker's `done`, which step 8's gate already implies.
        context.GetProperty("pages").GetInt32().ShouldBe(3);
        context.GetProperty("resultStatus").GetString().ShouldBe("warnings");
        context.GetProperty("warningCount").GetInt32().ShouldBe(1);

        JsonElement features = context.GetProperty("featureSummary");
        features.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["rendered", "approximated", "unsupported", "skipped"]);
        foreach (JsonProperty count in features.EnumerateObject())
        {
            count.Value.GetInt32().ShouldBeGreaterThanOrEqualTo(0);
        }
    }

    [Fact]
    public async Task Given_a_done_job_with_an_email_When_it_completes_Then_the_page_count_agrees_with_the_status_document()
    {
        // One number, two places a submitter can read it: the status endpoint (B2-09) and the e-mail.
        // Both come from the outcome rather than each re-reading the report, so they cannot disagree.
        using WorkerScenario scenario = Create(
            nameof(Given_a_done_job_with_an_email_When_it_completes_Then_the_page_count_agrees_with_the_status_document));

        await scenario.RunAsync(JobMessages.Body(email: "someone@example.invalid"));

        JsonDocument.Parse(scenario.Emails.Sent.ShouldHaveSingleItem())
            .RootElement.GetProperty("context").GetProperty("pages").GetInt32()
            .ShouldBe(scenario.Status().GetProperty("pages").GetInt32());
    }

    [Fact]
    public async Task Given_a_done_job_with_an_email_When_it_completes_Then_the_enqueue_happens_after_the_status_document()
    {
        // Step 8 is numbered after step 6 and it is implemented in that order for a reason that is
        // about exactly-once: an e-mail sent BEFORE a status write that then failed would leave the
        // message on the queue, and the redelivery would send it again.
        using WorkerScenario scenario = Create(
            nameof(Given_a_done_job_with_an_email_When_it_completes_Then_the_enqueue_happens_after_the_status_document));

        string? statusWhenEnqueued = null;
        scenario.Emails.BeforeSend = () => statusWhenEnqueued = scenario.Blobs.Read(JobStatus.BlobPath(JobMessages.JobId));

        await scenario.RunAsync(JobMessages.Body(email: "someone@example.invalid"));

        statusWhenEnqueued.ShouldNotBeNull("step 8 ran before any status document was written");
        statusWhenEnqueued.ShouldContain($"\"{JobStatus.Done}\"");
    }

    [Fact]
    public async Task Given_a_done_job_without_an_email_When_it_completes_Then_nothing_is_enqueued()
    {
        using WorkerScenario scenario = Create(
            nameof(Given_a_done_job_without_an_email_When_it_completes_Then_nothing_is_enqueued));

        await scenario.RunAsync(JobMessages.Body(email: null));

        scenario.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_failed_job_with_an_email_When_it_completes_Then_nothing_is_enqueued()
    {
        // Both halves of step 8's gate: "if options.email present AND status done". A submitter must
        // not be e-mailed a report for a conversion that did not happen.
        using WorkerScenario scenario = Create(
            nameof(Given_a_failed_job_with_an_email_When_it_completes_Then_nothing_is_enqueued),
            environment: StubCli.WithHooks((StubCli.ExitHook, "5")));

        await scenario.RunAsync(JobMessages.Body(email: "someone@example.invalid"));

        scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Failed);
        scenario.Emails.Sent.ShouldBeEmpty();
        scenario.Blobs.Uploads.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_an_emails_queue_that_throws_When_the_job_completes_Then_the_job_is_still_retired()
    {
        // The alternative would be letting the exception out: the message would stay on the queue, the
        // workbook would be converted again, and the recipient would be at risk of two e-mails — which
        // is the opposite of the criterion this step is held to. So the drop is recorded at error level
        // and the job keeps its outcome.
        using WorkerScenario scenario = Create(
            nameof(Given_an_emails_queue_that_throws_When_the_job_completes_Then_the_job_is_still_retired));
        scenario.Emails.FailSend = new IOException("the queue endpoint blinked");

        await scenario.RunAsync(JobMessages.Body(email: "someone@example.invalid"));

        scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Done);
        scenario.Queue.Deleted.ShouldHaveSingleItem();
        scenario.Logs.Lines.ShouldContain(
            line => line.Contains("notification could not be enqueued", StringComparison.Ordinal));

        // No ops alert: FS-16 §5 step 4 pairs alerts with exit 5 and the hard kill, and a third
        // occasion would be adding to the contract rather than implementing it.
        scenario.Alerts.Alerts.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_corpus_opt_in_and_an_enabled_inbox_When_the_job_completes_Then_the_workbook_is_copied_by_job_id()
    {
        // FS-16 §3.1, quoted: "only when true is the upload copied to the access-controlled
        // corpus-inbox container at path xlsx/{jobId} before cleanup (format-prefixed …)". The bytes
        // are the ones that were converted, and the name is the job id alone — the submitter's filename
        // never entered this process, so it cannot reach the one store that is never wiped.
        using WorkerScenario scenario = Create(
            nameof(Given_corpus_opt_in_and_an_enabled_inbox_When_the_job_completes_Then_the_workbook_is_copied_by_job_id),
            corpusInboxEnabled: true);

        await scenario.RunAsync(JobMessages.Body(corpusOptIn: true));

        (string blobPath, byte[] content) = scenario.Corpus.Copies.ShouldHaveSingleItem();
        blobPath.ShouldBe($"xlsx/{JobMessages.JobId}");
        content.ShouldBe(StubCli.ValidWorkbook());

        blobPath.ShouldNotContain(".xlsx");
        blobPath.ShouldNotContain(JobMessage.InputFileName);
    }

    [Fact]
    public void Given_the_workbook_fixture_When_it_is_built_twice_Then_the_bytes_are_identical()
    {
        // The guard behind the row above, and behind every other row that compares stored bytes to a
        // freshly built fixture. ZipArchive stamps each entry's LastWriteTime from the current instant
        // by default and writes it into the headers, so two calls either side of a second boundary
        // returned different bytes — a coin flip on a two-second test, and it failed about one run in
        // three before StubCli.FixtureInstant pinned it. This row is what keeps it pinned.
        StubCli.ValidWorkbook().ShouldBe(StubCli.ValidWorkbook());
    }

    [Fact]
    public async Task Given_corpus_opt_in_When_the_inbox_is_disabled_Then_nothing_is_copied()
    {
        // B2-OPEN-1's default: off until the container exists. A playground deployed before it must not
        // fail jobs reaching for a store that is not there, and must not accumulate anything either.
        using WorkerScenario scenario = Create(
            nameof(Given_corpus_opt_in_When_the_inbox_is_disabled_Then_nothing_is_copied));

        await scenario.RunAsync(JobMessages.Body(corpusOptIn: true));

        scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Done);
        scenario.Corpus.Copies.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_no_corpus_opt_in_When_the_inbox_is_enabled_Then_nothing_is_copied()
    {
        // The gate that is NOT a setting. corpusOptIn is the URS COR-03/PLAY-22 checkbox and it is the
        // whole of PLAY-22's "the only path from playground into the corpus": no configuration may turn
        // a submitter's "no" into a copy, so this row is asserted with the inbox switched ON.
        using WorkerScenario scenario = Create(
            nameof(Given_no_corpus_opt_in_When_the_inbox_is_enabled_Then_nothing_is_copied),
            corpusInboxEnabled: true,
            corpusCopyFailed: true);

        await scenario.RunAsync(JobMessages.Body(corpusOptIn: false));

        scenario.Corpus.Copies.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task Given_a_failed_conversion_that_opted_in_When_copy_failed_is_flipped_Then_that_is_what_decides(
        bool copyFailed,
        int expectedCopies)
    {
        // B2-OPEN-1's open half, and the reason it is a flag: "whether failed conversions are copied
        // (arguably the most valuable ones)" is C1's decision, and the proposed default while it is open
        // is successes only. This row is the flip working in both positions, so the answer C1 returns is
        // a revision setting rather than an edit.
        using WorkerScenario scenario = Create(
            $"{nameof(Given_a_failed_conversion_that_opted_in_When_copy_failed_is_flipped_Then_that_is_what_decides)}-{copyFailed}",
            environment: StubCli.WithHooks((StubCli.ExitHook, "5")),
            corpusInboxEnabled: true,
            corpusCopyFailed: copyFailed);

        await scenario.RunAsync(JobMessages.Body(corpusOptIn: true));

        scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Failed);
        scenario.Corpus.Copies.Count.ShouldBe(expectedCopies);
    }

    [Fact]
    public async Task Given_a_corpus_copy_that_throws_When_the_job_completes_Then_the_job_is_still_retired()
    {
        // Same reasoning as the e-mail, and more so: the copy has no consumer waiting for it at all
        // until C1 answers B2-OPEN-1, so a redelivery to retry it would convert the same workbook again
        // for nothing. The opt-in is not lost silently — it is a log line naming the job.
        using WorkerScenario scenario = Create(
            nameof(Given_a_corpus_copy_that_throws_When_the_job_completes_Then_the_job_is_still_retired),
            corpusInboxEnabled: true);
        scenario.Corpus.FailCopy = new IOException("the corpus container is not reachable");

        await scenario.RunAsync(JobMessages.Body(corpusOptIn: true));

        scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Done);
        scenario.Queue.Deleted.ShouldHaveSingleItem();
        scenario.Logs.Lines.ShouldContain(
            line => line.Contains("could not be copied to the corpus inbox", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_an_opted_in_poison_message_When_it_is_retired_Then_nothing_reaches_the_corpus()
    {
        // The poison path retires a message the worker never ran a conversion for, so there is nothing
        // to have opted in ABOUT — no local workbook, no outcome, and B2-OPEN-1's "whether failed
        // conversions are copied" is about conversions that ran and failed. Deliberate, not an
        // omission: the corpus is the one store that is never wiped.
        using WorkerScenario scenario = Create(
            nameof(Given_an_opted_in_poison_message_When_it_is_retired_Then_nothing_reaches_the_corpus),
            corpusInboxEnabled: true,
            corpusCopyFailed: true);

        await scenario.RunAsync(JobMessages.Body(corpusOptIn: true), dequeueCount: 4);

        scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Failed);
        scenario.Corpus.Copies.ShouldBeEmpty();
        scenario.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_an_opted_in_job_When_it_completes_Then_the_copy_happened_before_the_tmpfs_was_deleted()
    {
        // "before cleanup" (FS-16 §3.1) is the whole of why the copy reads the local file: step 9's
        // `finally` deletes the directory immediately after, and the fake reads the bytes DURING the
        // call for exactly that reason. Non-empty content is the proof — a copier that ran after
        // cleanup would have thrown FileNotFoundException, and one that ran before but read lazily
        // would have nothing to show.
        using WorkerScenario scenario = Create(
            nameof(Given_an_opted_in_job_When_it_completes_Then_the_copy_happened_before_the_tmpfs_was_deleted),
            corpusInboxEnabled: true);

        await scenario.RunAsync(JobMessages.Body(corpusOptIn: true));

        scenario.Corpus.Copies.ShouldHaveSingleItem().Content.ShouldNotBeEmpty();
        Directory.Exists(scenario.JobDirectory()).ShouldBeFalse();
    }

    [Fact]
    public async Task Given_a_retuned_dpi_When_the_job_completes_Then_that_is_what_reaches_the_C3_vector()
    {
        // The other half of FS-16 OPEN-2 — "config, default 3 @ 96 dpi". PLAY_THUMB_PAGES is pinned
        // above; PLAY_THUMB_DPI had nothing between WorkerSettingsTests (the value is READ) and
        // CliContractTests (the vector spells whatever it is HANDED), so a settings property the
        // publisher never passed on would have been invisible in both.
        using WorkerScenario scenario = Create(
            nameof(Given_a_retuned_dpi_When_the_job_completes_Then_that_is_what_reaches_the_C3_vector),
            recordInvocations: true,
            thumbnailDpi: 150);

        await scenario.RunAsync(JobMessages.Body());

        IReadOnlyList<string> vector = scenario.ThumbnailInvocations!.SingleVector();
        vector.ShouldBe(
        [
            "sheets", "convert",
            Path.Combine(scenario.JobDirectory(), JobMessage.InputFileName),
            "-o",
            Path.Combine(scenario.JobDirectory(), CliInvocation.ThumbnailDirectoryName),
            "--format", "png",
            "--dpi", "150",
            "--pages", "1-3",
            "--png-pattern", "thumb-{page}.png",
        ]);

        // Still a done job with its thumbnails: a retune changes the images, not the outcome.
        scenario.Status().GetProperty("thumbnails").GetInt32().ShouldBe(3);
    }

    [Fact]
    public async Task Given_more_than_nine_thumbnails_When_they_are_published_Then_they_go_up_in_page_order()
    {
        // `Produced` orders by PAGE NUMBER and not by name, and past nine that is the difference between
        // 1, 2, 3 ... 12 and 1, 10, 11, 12, 2, 3 ... — `thumb-10.png` sorts before `thumb-2.png` as
        // text. A leading contiguous `PLAY_THUMB_PAGES` of `1-12` is a legal setting (OPEN-2 may retune
        // upwards), so this is a reachable configuration and not a hypothetical, and the count that
        // reaches the done document is what B2-09 mints thumb-1 .. thumb-N from.
        using var work = new ScratchJob(nameof(Given_more_than_nine_thumbnails_When_they_are_published_Then_they_go_up_in_page_order));

        int thumbnails = await work.PublishAsync(
            new WritingCliRunner(12, ExitCodes.Clean, hardKilled: false));

        thumbnails.ShouldBe(12);
        work.Blobs.Uploads
            .Select(upload => upload.BlobPath)
            .Where(path => path.EndsWith(".png", StringComparison.Ordinal))
            .ShouldBe(Enumerable.Range(1, 12).Select(page => $"results/{JobMessages.JobId}/thumb-{page}.png"));
    }

    [Fact]
    public async Task Given_a_file_that_is_not_a_thumbnail_beside_them_When_the_job_is_published_Then_it_is_neither_counted_nor_uploaded()
    {
        // The count is the count of THUMBNAILS, not of files in the directory — B2-09 turns it into one
        // SAS URL per page, so anything else the directory picked up would advertise a page that does
        // not exist. `CliContractTests` pins the name reader in isolation; this pins that the publisher
        // is the thing that uses it, on names a CLI could plausibly leave behind (a sidecar, a temp file,
        // a page-less spelling of the pattern).
        using var work = new ScratchJob(nameof(Given_a_file_that_is_not_a_thumbnail_beside_them_When_the_job_is_published_Then_it_is_neither_counted_nor_uploaded));

        int thumbnails = await work.PublishAsync(
            new WritingCliRunner(
                2,
                ExitCodes.Clean,
                hardKilled: false,
                alsoWrite: ["thumb-.png", "thumb-0.png", "thumb-1.png.tmp", "manifest.json"]));

        thumbnails.ShouldBe(2);
        work.Blobs.Uploads.Select(upload => upload.BlobPath).ShouldBe(
        [
            $"results/{JobMessages.JobId}/out.pdf",
            $"results/{JobMessages.JobId}/report.json",
            $"results/{JobMessages.JobId}/thumb-1.png",
            $"results/{JobMessages.JobId}/thumb-2.png",
        ]);

        // The row cannot pass by the runner having written nothing: six files, two of them thumbnails.
        Directory.EnumerateFiles(Path.Combine(work.JobDirectory, CliInvocation.ThumbnailDirectoryName))
            .Count().ShouldBe(6);
    }

    [Fact]
    public async Task Given_a_done_job_whose_document_is_missing_When_it_is_published_Then_the_rest_of_step_6_still_happens()
    {
        // The deliberate decision at JobOutputs' "a missing artefact is logged, not thrown": on `done`
        // the CLI has written what FS-10 §4 says it writes, so an absent out.pdf is a CLI-contract
        // violation and not a storage problem — re-running it would produce the same outcome three more
        // times. So the one upload is skipped, NAMED in the log, and the rest of step 6 proceeds. It is
        // reasoned about in the file and in the README and nothing measured it.
        using var work = new ScratchJob(nameof(Given_a_done_job_whose_document_is_missing_When_it_is_published_Then_the_rest_of_step_6_still_happens));
        File.Delete(Path.Combine(work.JobDirectory, CliInvocation.OutputFileName));

        int thumbnails = await work.PublishAsync(
            new WritingCliRunner(2, ExitCodes.Clean, hardKilled: false));

        // No exception, and everything that DID exist still went up — including the thumbnails, which
        // come after the missing document in step 6's order.
        thumbnails.ShouldBe(2);
        work.Blobs.Uploads.Select(upload => upload.BlobPath).ShouldBe(
        [
            $"results/{JobMessages.JobId}/report.json",
            $"results/{JobMessages.JobId}/thumb-1.png",
            $"results/{JobMessages.JobId}/thumb-2.png",
        ]);

        // Named, not just counted: an operator reading this line has to know WHICH artefact was absent.
        work.Logs.Lines.ShouldContain(
            line => line.Contains("produced no out.pdf to upload", StringComparison.Ordinal)
                && line.Contains(JobMessages.JobId, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Given_a_cancelled_completion_When_step_8_is_reached_Then_the_cancellation_is_not_swallowed()
    {
        // The counterpart of the step 5 cancellation row, on the other side of the status write.
        // `CompleteAsync` swallows every failure by design — a redelivery would convert the workbook
        // again and risk a second e-mail — and cancellation is the one thing that must still cross it:
        // it means the replica is shutting down, so the runner needs it to propagate rather than go on
        // to delete the queue message as though the job had been retired.
        using var work = new ScratchJob(nameof(Given_a_cancelled_completion_When_step_8_is_reached_Then_the_cancellation_is_not_swallowed));

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            () => work.CompleteAsync(
                JobMessages.Body(email: "someone@example.invalid"),
                cancelled.Token));

        work.Emails.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_cancelled_completion_When_the_corpus_copy_is_reached_Then_the_cancellation_is_not_swallowed()
    {
        // Same rule for the §3.1 copy, isolated: no `options.email`, so step 8 returns without touching
        // the token and the only thing that can throw is the copy. A broad catch that ate this would
        // turn a rolling deployment into jobs whose messages were deleted with nothing copied.
        using var work = new ScratchJob(
            nameof(Given_a_cancelled_completion_When_the_corpus_copy_is_reached_Then_the_cancellation_is_not_swallowed),
            corpusInboxEnabled: true);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(
            () => work.CompleteAsync(
                JobMessages.Body(email: null, corpusOptIn: true),
                cancelled.Token));

        work.Corpus.Copies.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_redelivered_job_When_it_runs_a_second_time_Then_both_deliveries_produce_the_same_bytes()
    {
        // At-least-once, stated as a measurement rather than as a paragraph. FS-16 §4 can redeliver a
        // message whose step 8 already ran (the enqueue precedes step 9's DeleteAsync), so B2-13 and the
        // corpus both have to be able to treat the second delivery as the first — which only works if
        // the second is byte-identical and lands on the same path. `jobId` is the de-duplication key
        // exactly because these bytes carry no delivery-specific field.
        using WorkerScenario scenario = Create(
            nameof(Given_a_redelivered_job_When_it_runs_a_second_time_Then_both_deliveries_produce_the_same_bytes),
            corpusInboxEnabled: true);

        string body = JobMessages.Body(email: "someone@example.invalid", corpusOptIn: true);
        await scenario.RunAsync(body);
        await scenario.RunAsync(body, dequeueCount: 2);

        // Two notifications, and a consumer can only dedupe them if they are the same message.
        scenario.Emails.Sent.Count.ShouldBe(2);
        scenario.Emails.Sent[1].ShouldBe(scenario.Emails.Sent[0]);

        // The corpus is the one FS-16 store that is never wiped, so a second delivery must overwrite
        // one blob rather than accumulate a second: same path, same bytes, named by job id alone.
        scenario.Corpus.Copies.Count.ShouldBe(2);
        scenario.Corpus.Copies.Select(copy => copy.BlobPath).Distinct()
            .ShouldHaveSingleItem().ShouldBe($"xlsx/{JobMessages.JobId}");
        scenario.Corpus.Copies[1].Content.ShouldBe(scenario.Corpus.Copies[0].Content);

        // And the terminal document, which the browser poll reads: running, done, running, done.
        scenario.Blobs.Writes.Count.ShouldBe(4);
        scenario.Blobs.Writes[3].Content.ShouldBe(scenario.Blobs.Writes[1].Content);
        scenario.Queue.Deleted.Count.ShouldBe(2);
    }

    /// <summary>Creates a scenario with the real publisher wired over the in-memory ports.</summary>
    private static WorkerScenario Create(
        string name,
        IReadOnlyDictionary<string, string>? environment = null,
        bool recordInvocations = false,
        string? thumbnailPages = null,
        int? thumbnailDpi = null,
        bool corpusInboxEnabled = false,
        bool corpusCopyFailed = false)
    {
        var scenario = WorkerScenario.Create(
            name,
            environment,
            recordInvocations: recordInvocations,
            publish: true,
            thumbnailPages: thumbnailPages,
            thumbnailDpi: thumbnailDpi,
            corpusInboxEnabled: corpusInboxEnabled,
            corpusCopyFailed: corpusCopyFailed);

        scenario.PutInput(JobMessages.JobId);
        return scenario;
    }
}

/// <summary>
/// One already-converted job on disk, for driving <see cref="JobOutputs"/> without a conversion.
/// </summary>
/// <remarks>
/// The step 5 rows that need the thumbnail child to FAIL cannot go through
/// <see cref="WorkerScenario"/>: both runs read <c>PLAY_CLI_CONVERT</c>, so a stub hook that broke one
/// would break the other and the row would not say which. So the artefacts a successful convert leaves
/// behind are written here directly, and only the step 5 runner is substituted.
/// </remarks>
internal sealed class ScratchJob : IDisposable
{
    private readonly string _root;

    /// <summary>Lays out <c>{root}/{jobId}/</c> with an input, a document and a report.</summary>
    /// <param name="name">A name unique within the suite; it becomes the scratch directory's.</param>
    /// <param name="corpusInboxEnabled">
    /// <c>PLAY_CORPUS_INBOX_ENABLED</c> (B2-OPEN-1), for the rows that drive
    /// <see cref="CompleteAsync"/> and need the §3.1 copy to be reachable at all.
    /// </param>
    internal ScratchJob(string name, bool corpusInboxEnabled = false)
    {
        ArgumentNullException.ThrowIfNull(name);

        _root = ScratchPaths.WorkRoot(name);
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }

        JobDirectory = Directory.CreateDirectory(Path.Combine(_root, JobMessages.JobId)).FullName;
        File.WriteAllBytes(Path.Combine(JobDirectory, JobMessage.InputFileName), StubCli.ValidWorkbook());
        File.WriteAllBytes(Path.Combine(JobDirectory, CliInvocation.OutputFileName), "%PDF-1.7"u8.ToArray());
        File.WriteAllText(Path.Combine(JobDirectory, CliInvocation.ReportFileName), "{}");

        Settings = new WorkerSettings(
            StubCli.Path,
            StubCli.Path,
            WorkerSettings.DefaultConversionsQueue,
            _root,
            WorkerSettings.DefaultPoisonDequeues,
            TimeSpan.FromSeconds(30),
            corpusInboxEnabled: corpusInboxEnabled);
    }

    /// <summary>The job's own directory.</summary>
    internal string JobDirectory { get; }

    /// <summary>The settings the publisher runs under.</summary>
    internal WorkerSettings Settings { get; }

    /// <summary>Where step 6's artefacts went.</summary>
    internal InMemoryBlobStore Blobs { get; } = new();

    /// <summary>The FS-16 §7 queue step 8 produces onto.</summary>
    internal InMemoryEmailQueue Emails { get; } = new();

    /// <summary>The FS-16 §3.1 corpus inbox.</summary>
    internal InMemoryCorpusInbox Corpus { get; } = new();

    /// <summary>Every log line the publisher wrote.</summary>
    internal RecordingLoggerProvider Logs { get; } = new();

    /// <summary>Publishes this job through the real <see cref="JobOutputs"/>.</summary>
    /// <param name="thumbnailCli">The step 5 runner to substitute.</param>
    /// <param name="pages">
    /// The <c>pages.count</c> the convert run reported. Three unless a row is about the clamp —
    /// step 5 narrows its <c>--pages</c> selection to this (FS-10 OPEN-10), so it is the one field
    /// of <see cref="JobArtefacts"/> a row can need to move.
    /// </param>
    /// <param name="cancellationToken">Passed straight through.</param>
    /// <returns>The thumbnail count the publisher reported.</returns>
    internal async Task<int> PublishAsync(
        ICliRunner thumbnailCli,
        int pages = 3,
        CancellationToken cancellationToken = default)
    {
        using ILoggerFactory factory = Factory();

        return await Outputs(factory, thumbnailCli).PublishAsync(
                new JobArtefacts(
                    JobMessageParser.Parse(JobMessages.Body()),
                    JobDirectory,
                    Path.Combine(JobDirectory, CliInvocation.OutputFileName),
                    Path.Combine(JobDirectory, CliInvocation.ReportFileName),
                    ExitCodes.Warnings,
                    Pages: pages),
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>
    /// Runs step 8 and the FS-16 §3.1 corpus copy through the real <see cref="JobOutputs"/>.
    /// </summary>
    /// <remarks>
    /// The <c>done</c> half of <see cref="JobOutputs.CompleteAsync"/>'s world, driven without a
    /// conversion for the same reason <see cref="PublishAsync"/> is: a row about what
    /// <em>cancellation</em> does to step 8 has to be able to hand it a token that is already cancelled,
    /// which a scenario driving the whole runner cannot — the runner would never reach step 8.
    /// </remarks>
    /// <param name="body">The FS-16 §4 message, for <c>options.email</c> and <c>options.corpusOptIn</c>.</param>
    /// <param name="cancellationToken">Passed straight through.</param>
    /// <returns>A task that completes when both have been attempted.</returns>
    internal async Task CompleteAsync(string body, CancellationToken cancellationToken = default)
    {
        using ILoggerFactory factory = Factory();

        await Outputs(factory, new FixedCliRunner(ExitCodes.Clean, hardKilled: false))
            .CompleteAsync(
                new JobCompletion(
                    JobMessageParser.Parse(body),
                    JobDirectory,
                    JobOutcome.Done(ExitCodes.Warnings, pages: 3),
                    Report: null,
                    Thumbnails: 0),
                cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
            {
                Directory.Delete(_root, recursive: true);
            }
        }
        catch (IOException)
        {
            // A leftover temp directory is not worth failing a green row over.
        }
    }

    private ILoggerFactory Factory() =>
        LoggerFactory.Create(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Trace);
            builder.AddProvider(Logs);
        });

    private JobOutputs Outputs(ILoggerFactory factory, ICliRunner thumbnailCli) =>
        new(Settings, thumbnailCli, Blobs, Emails, Corpus, factory.CreateLogger<JobOutputs>());
}

/// <summary>An <see cref="ICliRunner"/> that starts no process and reports a fixed result.</summary>
internal sealed class FixedCliRunner : ICliRunner
{
    private readonly CliResult _result;

    /// <summary>Creates the runner.</summary>
    /// <param name="exitCode">What to report as the exit code.</param>
    /// <param name="hardKilled">Whether to report the FS-16 §5 step 3 backstop as having fired.</param>
    internal FixedCliRunner(int exitCode, bool hardKilled)
    {
        _result = new CliResult(exitCode, hardKilled, TimeSpan.FromMilliseconds(1), string.Empty);
    }

    /// <inheritdoc />
    public Task<CliResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(_result);
    }
}

/// <summary>
/// An <see cref="ICliRunner"/> that writes thumbnails into the invocation's own output directory and
/// then reports whatever outcome it was given.
/// </summary>
/// <remarks>
/// <para>What <see cref="FixedCliRunner"/> cannot express, and the case that matters: a step 5 child
/// that was hard-killed or exited 3 has usually already flushed part of its output. A runner that left
/// an empty directory makes "the publisher reported zero" true whether the publisher salvages those
/// files or ignores them, so it cannot tell the two implementations apart.</para>
/// <para>The directory comes out of the argument vector rather than being passed in, so the row also
/// depends on <c>-o</c> being where <see cref="CliInvocation.Thumbnails"/> puts it — a reordering that
/// slipped past <c>CliContractTests</c> would surface here as files written somewhere the publisher
/// does not look.</para>
/// </remarks>
internal sealed class WritingCliRunner : ICliRunner
{
    /// <summary>The PNG signature plus the minimum of a header, so a reader sees a real image.</summary>
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    private readonly int _pages;
    private readonly IReadOnlyList<string> _alsoWrite;
    private readonly CliResult _result;

    /// <summary>The argument vector step 5 was invoked with, or null if it never ran.</summary>
    internal IReadOnlyList<string>? Vector { get; private set; }

    /// <summary>Creates the runner.</summary>
    /// <param name="pages">How many <c>thumb-N.png</c> files to write, from page 1 upwards.</param>
    /// <param name="exitCode">What to report as the exit code.</param>
    /// <param name="hardKilled">Whether to report the hard kill as having fired.</param>
    /// <param name="alsoWrite">
    /// File names to write into the same directory that are <em>not</em> thumbnails, so a row can pin
    /// that the count the <c>done</c> document publishes is the count of thumbnails and not of files.
    /// </param>
    internal WritingCliRunner(
        int pages,
        int exitCode,
        bool hardKilled,
        IReadOnlyList<string>? alsoWrite = null)
    {
        _pages = pages;
        _alsoWrite = alsoWrite ?? [];
        _result = new CliResult(exitCode, hardKilled, TimeSpan.FromMilliseconds(1), string.Empty);
    }

    /// <inheritdoc />
    public async Task<CliResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        cancellationToken.ThrowIfCancellationRequested();

        Vector = [.. arguments];

        int output = arguments.ToList().IndexOf("-o");
        output.ShouldBeGreaterThanOrEqualTo(0, "the C3 vector carries no -o");

        string directory = arguments[output + 1];
        Directory.CreateDirectory(directory);

        for (int page = 1; page <= _pages; page++)
        {
            await File.WriteAllBytesAsync(
                    Path.Combine(directory, CliInvocation.ThumbnailName(page)),
                    Png,
                    cancellationToken)
                .ConfigureAwait(false);
        }

        foreach (string name in _alsoWrite)
        {
            await File.WriteAllBytesAsync(Path.Combine(directory, name), Png, cancellationToken)
                .ConfigureAwait(false);
        }

        return _result;
    }
}

/// <summary>An <see cref="ICliRunner"/> that fails the way a child process can fail to start.</summary>
internal sealed class ThrowingCliRunner : ICliRunner
{
    private readonly Exception _failure;

    /// <summary>Creates the runner.</summary>
    /// <param name="failure">What to throw.</param>
    internal ThrowingCliRunner(Exception failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        _failure = failure;
    }

    /// <inheritdoc />
    public Task<CliResult> RunAsync(
        string executable,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        CancellationToken cancellationToken) => throw _failure;
}
