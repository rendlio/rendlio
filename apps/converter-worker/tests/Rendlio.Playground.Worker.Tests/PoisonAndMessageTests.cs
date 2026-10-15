using System.Text.Json;
using Rendlio.Playground.Worker.Diagnostics;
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
        scenario.Metrics.Counts.ShouldHaveSingleItem()
            .Dimension(WorkerMetrics.StatusDimension).ShouldBe(JobStatus.Done);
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
        counted.Name.ShouldBe(WorkerMetrics.ConversionsTotal);
        counted.Dimension(WorkerMetrics.StatusDimension).ShouldBe(WorkerMetrics.PoisonStatus);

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

        scenario.Metrics.Counts.ShouldHaveSingleItem()
            .Dimension(WorkerMetrics.StatusDimension).ShouldBe(JobStatus.Failed);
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
            .Dimension(WorkerMetrics.StatusDimension).ShouldBe(JobStatus.Failed);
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
}
