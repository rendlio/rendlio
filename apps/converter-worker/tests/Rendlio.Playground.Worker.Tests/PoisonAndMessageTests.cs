using System.Text.Json;
using Rendlio.Playground.Telemetry;
using Rendlio.Playground.Worker.Jobs;
using Rendlio.Playground.Worker.Tests.Fakes;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The FS-16 §4 poison path and the message schema it defends.
/// </summary>
/// <remarks>
/// Quoted: "<c>dequeueCount &gt; 3</c> → poison: worker writes status.json
/// <c>failed/internal_error</c>, deletes the message, increments
/// <c>rendlio_play_conversions_total{status="poison"}</c>."
/// </remarks>
public sealed class PoisonAndMessageTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Given_a_dequeue_count_at_or_below_the_threshold_When_it_arrives_Then_the_job_runs(int dequeueCount)
    {
        // The strict comparison, from the other side: 3 is not "> 3", so the third attempt is a real
        // attempt. A worker that used >= would silently give every job one try fewer than FS-16 says.
        using var scenario = WorkerScenario.Create(
            $"{nameof(Given_a_dequeue_count_at_or_below_the_threshold_When_it_arrives_Then_the_job_runs)}-{dequeueCount}");
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body(), dequeueCount);

        scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Done);
        scenario.Metrics.On(PlaygroundMetricNames.ConversionsTotal).ShouldHaveSingleItem()
            .Dimension(PlaygroundMetricLabels.Status).ShouldBe(ConversionStatuses.Done);
    }

    [Fact]
    public async Task Given_a_dequeue_count_past_the_threshold_When_it_arrives_Then_it_is_poisoned()
    {
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_dequeue_count_past_the_threshold_When_it_arrives_Then_it_is_poisoned));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body(), dequeueCount: 4);

        // 1 — the status document.
        JsonElement status = scenario.Status();
        status.GetProperty("status").GetString().ShouldBe(JobStatus.Failed);
        status.GetProperty(JobStatus.FailureProperty).GetString().ShouldBe(JobFailureReason.InternalError.Wire);

        // 2 — the message is gone.
        scenario.Queue.Deleted.ShouldHaveSingleItem();

        // 3 — the counter, spelled as FS-16 §4 spells it.
        RecordedMetric counted = scenario.Metrics.Counts.ShouldHaveSingleItem();
        counted.Name.ShouldBe(PlaygroundMetricNames.ConversionsTotal);
        counted.Dimension(PlaygroundMetricLabels.Status).ShouldBe(ConversionStatuses.Poison);

        // And the CLI was never run: a message on its fourth delivery is retired, not attempted again.
        scenario.Blobs.Downloads.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_configured_threshold_When_a_message_passes_it_Then_that_threshold_governs()
    {
        // FS-16 OPEN-5 has not settled between 3 and 5, so the number is a setting; the FS text says 3
        // and 3 is the default. This row is what makes the answer a configuration change.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_configured_threshold_When_a_message_passes_it_Then_that_threshold_governs),
            poisonDequeues: 5);
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body(), dequeueCount: 4);

        scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Done);
    }

    [Fact]
    public async Task Given_an_unknown_mode_When_it_is_parsed_Then_the_job_fails_with_a_status_and_the_message_goes()
    {
        // The acceptance criterion, verbatim: "unknown `mode` → poison-style failure with status
        // written". Terminal rather than redelivered — the fifth read of the same word says the same
        // thing — and counted as `failed` rather than `poison`, because FS-16 §4 defines poison as the
        // dequeueCount threshold and folding a producer bug into that counter would make the poison
        // rate mean two things at once.
        using var scenario = WorkerScenario.Create(
            nameof(Given_an_unknown_mode_When_it_is_parsed_Then_the_job_fails_with_a_status_and_the_message_goes));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body(mode: "thumbnail"));

        JsonElement status = scenario.Status();
        status.GetProperty("status").GetString().ShouldBe(JobStatus.Failed);
        status.GetProperty(JobStatus.FailureProperty).GetString().ShouldBe(JobFailureReason.InternalError.Wire);

        scenario.Queue.Deleted.ShouldHaveSingleItem();
        scenario.Blobs.Downloads.ShouldBeEmpty();

        // `internal_error` and not the document's bare `failed`: FS-16 §9's status values are the
        // reasons, and a producer bug is the same reason the document already records.
        scenario.Metrics.Counts.ShouldHaveSingleItem()
            .Dimension(PlaygroundMetricLabels.Status).ShouldBe(ConversionStatuses.InternalError);
    }

    [Fact]
    public async Task Given_a_schema_version_this_worker_does_not_implement_When_it_arrives_Then_it_is_refused()
    {
        // A queue is a rolling deployment boundary: during a swap an old replica sees new messages.
        // Refusing is a visible wrong answer; best-effort parsing is an invisible one.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_schema_version_this_worker_does_not_implement_When_it_arrives_Then_it_is_refused));

        await scenario.RunAsync(JobMessages.Body(schemaVersion: 2));

        scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Failed);
        scenario.Queue.Deleted.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Given_a_body_that_is_not_JSON_When_it_arrives_Then_it_is_retired_without_a_status()
    {
        // No job id means no results/{jobId}/ prefix to write under, so the failure is the log's and the
        // counter's only. The message still goes: it will not become JSON on the fourth delivery.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_body_that_is_not_JSON_When_it_arrives_Then_it_is_retired_without_a_status));

        await scenario.RunAsync("{ this is not json");

        scenario.Blobs.Writes.ShouldBeEmpty();
        scenario.Queue.Deleted.ShouldHaveSingleItem();
        scenario.Metrics.Counts.ShouldHaveSingleItem()
            .Dimension(PlaygroundMetricLabels.Status).ShouldBe(ConversionStatuses.InternalError);
    }

    [Theory]
    [InlineData("traversal", "../../etc/passwd")]
    [InlineData("prefix", "results")]
    [InlineData("truncated", "9f3c2d84-5f47-4d7e-9a1e")]
    [InlineData("braced", "{9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f}")]
    [InlineData("separator", "9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f/../other")]
    public async Task Given_a_job_id_that_is_not_a_GUID_When_it_arrives_Then_nothing_is_written_anywhere(
        string label,
        string jobId)
    {
        // The message body is untrusted input, and jobId becomes BOTH a filesystem path segment
        // ({workRoot}/{jobId}) and a blob prefix (results/{jobId}/status.json). Round-tripping through
        // Guid is what makes both safe: a value that is not 8-4-4-4-12 hex never reaches either.
        using var scenario = WorkerScenario.Create(
            $"{nameof(Given_a_job_id_that_is_not_a_GUID_When_it_arrives_Then_nothing_is_written_anywhere)}-{label}");

        await scenario.RunAsync(JobMessages.Body(jobId: jobId));

        scenario.Blobs.Writes.ShouldBeEmpty();
        scenario.Blobs.Downloads.ShouldBeEmpty();
        scenario.Queue.Deleted.ShouldHaveSingleItem();
        Directory.GetFileSystemEntries(scenario.WorkRoot).ShouldBeEmpty();
    }

    [Fact]
    public void Given_a_message_with_unknown_properties_When_it_is_parsed_Then_it_is_refused()
    {
        // The wire shape is a contract. An extra property means the producer is speaking a schema this
        // worker does not know, which is the same situation as a bumped schemaVersion.
        const string Body = """
            {
              "schemaVersion": 1,
              "jobId": "9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f",
              "mode": "convert",
              "inputBlob": "uploads/x/in.xlsx",
              "options": { "pdfa": false, "email": null, "marketingOptIn": false, "corpusOptIn": false },
              "enqueuedUtc": "2026-08-19T09:15:00Z",
              "priority": "high"
            }
            """;

        Should.Throw<JobMessageException>(() => JobMessageParser.Parse(Body));
    }

    [Fact]
    public void Given_the_FS16_example_message_When_it_is_parsed_Then_every_field_arrives()
    {
        // The §4 example, field for field, so a change to the wire shape fails here rather than in
        // production.
        JobMessage message = JobMessageParser.Parse(JobMessages.Body(pdfa: true, email: "a@b.example"));

        message.JobId.ShouldBe(JobMessages.JobId);
        message.Mode.ShouldBe(JobMode.Convert);
        message.InputBlob.ShouldBe(JobMessages.InputBlob(JobMessages.JobId));
        message.Options.Pdfa.ShouldBeTrue();
        message.Options.Email.ShouldBe("a@b.example");
        message.Options.MarketingOptIn.ShouldBeFalse();
        message.Options.CorpusOptIn.ShouldBeFalse();
        message.EnqueuedUtc.ShouldBe(DateTimeOffset.Parse(
            JobMessages.EnqueuedUtc,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind));
    }

    [Fact]
    public void Given_an_upper_case_job_id_When_it_is_parsed_Then_it_is_canonicalised()
    {
        // The id is re-serialised from the parsed bytes rather than passed through, so two producers
        // spelling the same GUID differently cannot write two different results/ prefixes for one job.
        JobMessage message = JobMessageParser.Parse(
            JobMessages.Body(jobId: JobMessages.JobId.ToUpperInvariant()));

        message.JobId.ShouldBe(JobMessages.JobId);
    }

    [Fact]
    public void Given_a_failure_message_When_it_is_composed_Then_it_never_quotes_the_body()
    {
        // The failure text reaches the log, and a body carries an email address (options.email) and a
        // blob path. Nothing that could hold either is echoed — the jobId and the mode word are, and
        // both are identifiers rather than content.
        const string Secret = "someone@example.invalid";

        JobMessageException failure = Should.Throw<JobMessageException>(
            () => JobMessageParser.Parse(JobMessages.Body(mode: "sideways", email: Secret)));

        failure.Message.ShouldNotContain(Secret, Case.Insensitive);
        failure.Message.ShouldNotContain("uploads/", Case.Insensitive);
        failure.JobId.ShouldBe(JobMessages.JobId);
    }

    [Fact]
    public void Given_a_message_with_no_options_object_When_it_is_parsed_Then_every_option_is_off()
    {
        // FS-16 §4's example carries `options`, but the parser has a branch for a message without one
        // and JobOptions.None exists for it. Nothing else in the suite reaches either — every fixture
        // body writes the object — so an `options` the producer omitted is an untested shape in a type
        // whose whole job is refusing shapes it does not know.
        const string Body = """
            {
              "schemaVersion": 1,
              "jobId": "9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f",
              "mode": "convert",
              "inputBlob": "uploads/9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f/in.xlsx",
              "enqueuedUtc": "2026-08-19T09:15:00Z"
            }
            """;

        JobMessage message = JobMessageParser.Parse(Body);

        message.Options.ShouldBe(JobOptions.None);
        message.Options.Pdfa.ShouldBeFalse();
        message.Options.Email.ShouldBeNull();
        message.Options.MarketingOptIn.ShouldBeFalse();
        message.Options.CorpusOptIn.ShouldBeFalse();
    }

    [Fact]
    public async Task Given_a_message_with_a_null_options_object_When_it_runs_Then_it_converts_without_pdfa()
    {
        // The same branch reached the way a job reaches it. `pdfa: false` is the part that matters: the
        // absent object must not be read as "the submitter asked for PDF/A", and it must not be read as
        // an error either.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_message_with_a_null_options_object_When_it_runs_Then_it_converts_without_pdfa));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync("""
            {
              "schemaVersion": 1,
              "jobId": "9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f",
              "mode": "convert",
              "inputBlob": "uploads/9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f/in.xlsx",
              "options": null,
              "enqueuedUtc": "2026-08-19T09:15:00Z"
            }
            """);

        scenario.Status().GetProperty("status").GetString().ShouldBe(JobStatus.Done);
    }

    [Fact]
    public void Given_the_JSON_literal_null_When_it_is_parsed_Then_it_is_refused_rather_than_dereferenced()
    {
        // A body of `null` deserialises to a null Wire rather than throwing, so this is the one malformed
        // shape that reaches the parser as a success. Refusing it by hand is what keeps it from becoming
        // a NullReferenceException three lines later.
        JobMessageException failure = Should.Throw<JobMessageException>(() => JobMessageParser.Parse("null"));

        failure.JobId.ShouldBeNull();
    }

    [Theory]
    [InlineData("enqueuedUtc", "yesterday")]
    [InlineData("inputBlob", "")]
    [InlineData("mode", "")]
    public async Task Given_a_required_field_that_is_unusable_When_it_arrives_Then_the_job_fails_with_a_status(
        string field,
        string value)
    {
        // The three §4 fields whose validation had no row. Each is reported WITH the job id, which is
        // what makes the failure visible to the submitter rather than only to the log — a producer bug
        // must not leave a browser polling a job that never answers.
        using var scenario = WorkerScenario.Create(
            $"{nameof(Given_a_required_field_that_is_unusable_When_it_arrives_Then_the_job_fails_with_a_status)}-{field}");

        await scenario.RunAsync(JobMessages.Body(
            mode: field == "mode" ? value : "convert",
            inputBlob: field == "inputBlob" ? value : null,
            enqueuedUtc: field == "enqueuedUtc" ? value : JobMessages.EnqueuedUtc));

        JsonElement status = scenario.Status();
        status.GetProperty("status").GetString().ShouldBe(JobStatus.Failed);
        status.GetProperty(JobStatus.FailureProperty).GetString().ShouldBe(JobFailureReason.InternalError.Wire);

        // Terminal: the fifth read of the same body says what the first said.
        scenario.Queue.Deleted.ShouldHaveSingleItem();
        scenario.Blobs.Downloads.ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_bumped_schema_version_whose_job_id_is_unusable_When_it_arrives_Then_nothing_is_written()
    {
        // The sub-branch inside the schemaVersion refusal: the id is re-validated there because a newer
        // producer may have changed the field, and `results/{jobId}/` is a blob prefix. Without a usable
        // id there is nowhere to write — and in particular nowhere derived from untrusted text.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_bumped_schema_version_whose_job_id_is_unusable_When_it_arrives_Then_nothing_is_written));

        await scenario.RunAsync(JobMessages.Body(jobId: "../../etc", schemaVersion: 2));

        scenario.Blobs.Writes.ShouldBeEmpty();
        scenario.Queue.Deleted.ShouldHaveSingleItem();
        Directory.GetFileSystemEntries(scenario.WorkRoot).ShouldBeEmpty();
    }

    [Fact]
    public async Task Given_a_poisoned_diagnose_message_When_it_is_counted_Then_only_its_status_is_a_label()
    {
        // This row used to assert the opposite — that the poison counter carried `mode` alongside
        // `status` — and W-OPEN-3 said why: a poison rate that cannot be attributed to convert or
        // diagnose is harder to read, and the two fail for different reasons. FS-16 §9 answered that
        // open question the other way, fixing this counter's label set at `status` alone, so the row
        // now guards the answer instead of the guess. What is NOT lost is the attribution: the mode
        // is in the poison log line, which is where an operator reading a spike goes next.
        using var scenario = WorkerScenario.Create(
            nameof(Given_a_poisoned_diagnose_message_When_it_is_counted_Then_only_its_status_is_a_label));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body(mode: "diagnose"), dequeueCount: 4);

        RecordedMetric counted = scenario.Metrics.Counts.ShouldHaveSingleItem();
        counted.Dimension(PlaygroundMetricLabels.Status).ShouldBe(ConversionStatuses.Poison);
        counted.Dimensions.Keys.ShouldBe([PlaygroundMetricLabels.Status]);

        scenario.Logs.Lines.ShouldContain(line => line.Contains("diagnose", StringComparison.Ordinal));
    }
}
