using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Rendlio.Playground.Worker.Diagnostics;
using Rendlio.Playground.Worker.Jobs;
using Rendlio.Playground.Worker.Tests.Fakes;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// Everything this worker formats or parses, under a host culture that would render it differently.
/// </summary>
/// <remarks>
/// <para><b>Why the usual shape of this test is not available.</b> The repo sets
/// <c>InvariantGlobalization</c> (root <c>Directory.Build.props</c>, "Globalization"), which for an
/// executable — and a test assembly is one — makes <c>PredefinedCulturesOnly</c> true, so
/// <c>new CultureInfo("de-DE")</c> throws rather than producing a German culture. A culture row written
/// the usual way would not compile a fixture, and one written around that would be asserting nothing.
/// </para>
/// <para><b>What is used instead.</b> A clone of the invariant culture with its separators mutated. It
/// needs no ICU data, so it survives <c>InvariantGlobalization</c>, and it is sharper than a real
/// culture: <c>:</c> in a custom date format string and <c>.</c> in a number are resolved through
/// <c>DateTimeFormatInfo.TimeSeparator</c> and <c>NumberFormatInfo.NumberDecimalSeparator</c>, so a
/// call site that lost its explicit <see cref="CultureInfo.InvariantCulture"/> argument produces
/// visibly different text. Every row below first asserts that the fixture really does bite, so a
/// mechanism that stopped working fails loudly rather than passing vacuously.</para>
/// <para>Why it matters here and not only in the engine: <c>startedUtc</c> and <c>finishedUtc</c> are
/// read by a browser poll (FS-16 §3.2) and by the API's status endpoint (B2-09), and <c>enqueuedUtc</c>
/// arrives from a producer that is a different process. An instant rendered <c>09!15!00</c> because a
/// replica's node had a different locale is a job that never appears to finish.</para>
/// </remarks>
public sealed class HostCultureTests
{
    private static readonly DateTimeOffset Instant = new(2026, 8, 19, 9, 15, 0, TimeSpan.Zero);

    [Fact]
    public void Given_a_host_culture_with_other_separators_When_a_status_document_is_stamped_Then_the_instant_is_unchanged()
    {
        using var culture = new TemporaryCulture();

        // The fixture bites: an unqualified render of the same instant is not the same text.
        Instant.ToString("HH:mm:ss").ShouldBe("09!15!00");

        Parse(JobStatus.RunningDocument(Instant)).GetProperty("startedUtc").GetString()
            .ShouldBe("2026-08-19T09:15:00Z");
        Parse(JobStatus.DoneDocument(exitCode: 1, pages: 12, thumbnails: 3, Instant))
            .GetProperty("finishedUtc").GetString().ShouldBe("2026-08-19T09:15:00Z");
        Parse(JobStatus.FailedDocument(JobFailureReason.Timeout, Instant))
            .GetProperty("finishedUtc").GetString().ShouldBe("2026-08-19T09:15:00Z");
    }

    /// <summary>An instant spelled the way the hostile culture spells one, and no other way.</summary>
    private const string CultureShapedInstant = "08!19!2026 09!15!00";

    [Fact]
    public void Given_a_host_culture_with_other_separators_When_enqueuedUtc_is_read_Then_the_FS16_instant_still_parses()
    {
        // The parse side. `enqueuedUtc` comes from another process, so the producer's spelling is fixed
        // and it is the consumer's culture that could move underneath it.
        //
        // Note what this row does NOT claim. An unqualified DateTimeOffset.TryParse of the FS-16 instant
        // succeeds under any culture — the round-trip shape has its own recognition path, so a version
        // of this test that only re-parsed `2026-08-19T09:15:00Z` would be green against a parser with
        // no culture argument at all. The sharp half is the other direction, below.
        using var culture = new TemporaryCulture();

        JobMessageParser.Parse(JobMessages.Body()).EnqueuedUtc.ShouldBe(Instant);
    }

    [Fact]
    public void Given_an_enqueuedUtc_the_host_culture_would_accept_When_it_is_read_Then_it_is_refused()
    {
        // Where the explicit InvariantCulture in the parser actually earns its keep. FS-16 §4 pins one
        // spelling of `enqueuedUtc`, and a consumer that read the HOST's culture would accept a producer
        // writing a different one — on the nodes whose locale happened to match, and nowhere else. That
        // is the worst shape a bug can take: correct in the environment it was tested in.
        using var culture = new TemporaryCulture();

        // The fixture bites: this string is an instant to the current culture and to nothing else.
        DateTimeOffset.TryParse(CultureShapedInstant, out DateTimeOffset asHostReadsIt).ShouldBeTrue(
            "the fixture no longer bites: the hostile culture should accept its own spelling");
        asHostReadsIt.ShouldBe(new DateTimeOffset(2026, 8, 19, 9, 15, 0, asHostReadsIt.Offset));

        JobMessageException failure = Should.Throw<JobMessageException>(
            () => JobMessageParser.Parse(JobMessages.Body(enqueuedUtc: CultureShapedInstant)));

        failure.JobId.ShouldBe(JobMessages.JobId);
    }

    [Fact]
    public void Given_a_host_culture_with_another_decimal_separator_When_a_measurement_is_logged_Then_it_is_invariant()
    {
        // LoggingMetrics is the IMetrics in force until B2-14, so this is shipped code and not a stand-in.
        // A duration written `1234,5` on one node and `1234.5` on another is a metric no query can sum.
        using var culture = new TemporaryCulture();

        (1234.5).ToString("R").ShouldBe("1234,5");

        using var logs = new RecordingLoggerProvider();
        using ILoggerFactory factory = LoggerFactory.Create(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Trace);
            builder.AddProvider(logs);
        });

        new LoggingMetrics(factory.CreateLogger<LoggingMetrics>())
            .Measure(WorkerMetrics.JobDurationMilliseconds, 1234.5);

        string line = logs.Lines.ShouldHaveSingleItem();
        line.ShouldContain("1234.5");
        line.ShouldNotContain("1234,5");
    }

    [Fact]
    public async Task Given_a_host_culture_with_other_separators_When_a_whole_job_runs_Then_its_documents_are_invariant()
    {
        // The formatters proven above, reached the way production reaches them. DefaultThreadCurrentCulture
        // is set alongside CurrentCulture so the culture is still in force on whichever thread-pool thread
        // an await resumes on — otherwise this row would be green for a reason that has nothing to do with
        // the code under test.
        using var culture = new TemporaryCulture();

        using var scenario = WorkerScenario.Create(
            nameof(Given_a_host_culture_with_other_separators_When_a_whole_job_runs_Then_its_documents_are_invariant),
            now: "2026-08-19T09:15:00Z");
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        JsonElement status = scenario.Status();
        status.GetProperty("status").GetString().ShouldBe(JobStatus.Done);
        status.GetProperty("finishedUtc").GetString().ShouldBe("2026-08-19T09:15:00Z");

        foreach ((_, string content) in scenario.Blobs.Writes)
        {
            content.ShouldNotContain("!");
        }
    }

    private static JsonElement Parse(byte[] document) =>
        JsonDocument.Parse(document).RootElement.Clone();
}

/// <summary>
/// Installs a culture whose separators differ from the invariant one, and restores what was there.
/// </summary>
/// <remarks>
/// A mutated clone rather than a named culture: see <see cref="HostCultureTests"/> for why a named one
/// is not constructible in this assembly. Both <see cref="CultureInfo.CurrentCulture"/> and
/// <see cref="CultureInfo.DefaultThreadCurrentCulture"/> are set — the first covers this thread, the
/// second covers the thread-pool threads an <c>await</c> resumes on, which is where a job's formatting
/// actually happens.
/// </remarks>
internal sealed class TemporaryCulture : IDisposable
{
    private readonly CultureInfo _previousCurrent;
    private readonly CultureInfo? _previousDefault;

    /// <summary>Installs the culture.</summary>
    internal TemporaryCulture()
    {
        _previousCurrent = CultureInfo.CurrentCulture;
        _previousDefault = CultureInfo.DefaultThreadCurrentCulture;

        var hostile = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        hostile.DateTimeFormat.TimeSeparator = "!";
        hostile.DateTimeFormat.DateSeparator = "!";
        hostile.NumberFormat.NumberDecimalSeparator = ",";

        CultureInfo.CurrentCulture = hostile;
        CultureInfo.DefaultThreadCurrentCulture = hostile;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        CultureInfo.CurrentCulture = _previousCurrent;
        CultureInfo.DefaultThreadCurrentCulture = _previousDefault;
    }
}
