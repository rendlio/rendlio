using System.Text.Json;
using Rendlio.Playground.Worker.Cli;
using Rendlio.Playground.Worker.Jobs;
using Rendlio.Playground.Worker.Outputs;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// The FS-16 §7 <c>emails</c> message: the four fields the FS quotes, and the <c>context</c> this work
/// item defines.
/// </summary>
/// <remarks>
/// Spelled as literal expectations rather than rebuilt from the writer, because this shape is a
/// contract another service reads (B2-13) and a test that derived it from the code under test would
/// agree with any change to it.
/// </remarks>
public sealed class EmailMessageTests
{
    private const string Email = "someone@example.invalid";

    [Fact]
    public void Given_a_completed_job_When_the_message_is_composed_Then_it_is_the_FS16_section_7_shape()
    {
        string body = EmailMessage.Compose(
            Completion(new CompatReport(
                "unsupported-content",
                ExitCode: 2,
                Pages: 12,
                WarningCodes: ["W9001", "W3021", "W3022"],
                Features: Features(rendered: 41, approximated: 2, unsupported: 1))),
            Email);

        // Byte-exact, and the ids spelled out rather than interpolated: property ORDER is not
        // semantically meaningful to a JSON reader, but it is what makes this document reproducible, and
        // FS-00 §3 R4 makes determinism a product feature rather than a nicety. An expectation built
        // from the same constants the writer reads would agree with a writer that read the wrong one.
        body.ShouldBe(
            """
            {"jobId":"9f3c2d84-5f47-4d7e-9a1e-1f2b3c4d5e6f","email":"someone@example.invalid","template":"playground-report","context":{"pages":12,"resultStatus":"unsupported-content","warningCount":3,"featureSummary":{"rendered":41,"approximated":2,"unsupported":1,"skipped":0}}}
            """);
    }

    [Fact]
    public void Given_a_completed_job_with_no_report_When_the_message_is_composed_Then_the_shape_does_not_change()
    {
        // A `done` job whose report was unreadable is possible (the reader degrades rather than throws),
        // and a template cannot be written against a document whose keys come and go. So `resultStatus`
        // is JSON null rather than absent and the counts are zeroes rather than missing.
        JsonElement context = JsonDocument
            .Parse(EmailMessage.Compose(Completion(report: null), Email))
            .RootElement.GetProperty("context");

        context.EnumerateObject().Select(property => property.Name)
            .ShouldBe(["pages", "resultStatus", "warningCount", "featureSummary"]);
        context.GetProperty("resultStatus").ValueKind.ShouldBe(JsonValueKind.Null);
        context.GetProperty("warningCount").GetInt32().ShouldBe(0);
        context.GetProperty("featureSummary").EnumerateObject()
            .Select(property => property.Value.GetInt32())
            .ShouldBe([0, 0, 0, 0]);
    }

    [Fact]
    public void Given_a_report_whose_status_is_absent_When_the_message_is_composed_Then_resultStatus_is_null()
    {
        // The same degradation one level down: a report that parsed but named no result.status.
        JsonDocument
            .Parse(EmailMessage.Compose(
                Completion(new CompatReport(null, null, Pages: 0, WarningCodes: [], Features: [])),
                Email))
            .RootElement.GetProperty("context").GetProperty("resultStatus").ValueKind
            .ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public void Given_a_report_full_of_content_When_the_message_is_composed_Then_none_of_it_is_carried()
    {
        // ENG-12 and the FS-16 §7 wording this work item chose to implement: "counts per status only,
        // never content". The report's own reader keeps a warning's message and a feature's detail and
        // locations out of CompatReport entirely; the feature `id` it DOES keep, because FS-16 §9 makes
        // it half a metric label pair — so the id is the one thing this boundary has to stop, and
        // EmailMessage.Compose stops it by reducing to FeatureCounts before it writes.
        string body = EmailMessage.Compose(
            Completion(new CompatReport(
                "warnings",
                ExitCode: 1,
                Pages: 4,
                WarningCodes: ["W3021"],
                Features: [new FeatureAggregate("F-CHT-bar", "rendered")])),
            Email);

        // Not the feature's id, not the warning's code (its message would name a cell), not the blob
        // path, not the local file name. The counts and the job id are the whole of what leaves.
        body.ShouldNotContain("F-CHT-bar", Case.Insensitive);
        body.ShouldNotContain("W3021", Case.Insensitive);
        body.ShouldNotContain("uploads/", Case.Insensitive);
        body.ShouldNotContain(JobMessage.InputFileName, Case.Insensitive);
        body.ShouldNotContain(CliInvocation.OutputFileName, Case.Insensitive);
    }

    [Fact]
    public void Given_the_same_job_twice_When_the_message_is_composed_Then_the_bytes_are_identical()
    {
        // Nothing here reads a clock, a culture or a dictionary order — featureSummary's four keys are
        // written in the schema's enum order rather than enumerated from a map — so equal inputs must
        // give equal bytes.
        var report = new CompatReport("warnings", 1, 3, ["W9001"], Features(rendered: 2, approximated: 1));

        EmailMessage.Compose(Completion(report), Email)
            .ShouldBe(EmailMessage.Compose(Completion(report), Email));
    }

    [Fact]
    public void Given_the_template_When_it_is_read_Then_it_is_the_one_FS16_names()
    {
        EmailMessage.Template.ShouldBe("playground-report");
    }

    /// <summary>
    /// <c>features[]</c> entries that reduce to the given per-status counts.
    /// </summary>
    /// <remarks>
    /// Built rather than spelled out because the interesting number here is the total: the message
    /// carries <see cref="FeatureCounts"/>, so what these rows have to supply is a count per status and
    /// an id per row for the boundary to drop. The ids are distinct and registry-shaped so a writer
    /// that leaked one would leak something recognisable.
    /// </remarks>
    private static IReadOnlyList<FeatureAggregate> Features(
        int rendered = 0,
        int approximated = 0,
        int unsupported = 0,
        int skipped = 0) =>
    [
        .. Entries("rendered", rendered),
        .. Entries("approximated", approximated),
        .. Entries("unsupported", unsupported),
        .. Entries("skipped", skipped),
    ];

    private static IEnumerable<FeatureAggregate> Entries(string status, int count) =>
        Enumerable.Range(1, count).Select(n => new FeatureAggregate($"F-TEST-{status}-{n}", status));

    private static JobCompletion Completion(CompatReport? report)
    {
        JobMessage message = JobMessageParser.Parse(JobMessages.Body(email: Email));

        return new JobCompletion(
            message,
            $"/tmp/{message.JobId}",
            JobOutcome.Done(ExitCodes.Warnings, report?.Pages ?? 0),
            report,
            Thumbnails: 3);
    }
}
