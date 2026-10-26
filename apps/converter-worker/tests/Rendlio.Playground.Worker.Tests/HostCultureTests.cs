using System.Globalization;
using System.Text.Json;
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
        Parse(JobStatus.DoneDocument(JobMode.Convert, exitCode: 1, pages: 12, thumbnails: 3, Instant))
            .GetProperty("finishedUtc").GetString().ShouldBe("2026-08-19T09:15:00Z");
        Parse(JobStatus.FailedDocument(JobFailureReason.Timeout, Instant))
            .GetProperty("finishedUtc").GetString().ShouldBe("2026-08-19T09:15:00Z");
    }

    /// <summary>An instant spelled the way the hostile culture spells one, and no other way.</summary>
    private const string CultureShapedInstant = "08!19!2026 09!15!00";

    /// <summary>Stands in for the per-run scratch directory in a compared argument vector.</summary>
    private const string JobToken = "{job}";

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
    public async Task Given_a_host_culture_with_other_separators_When_a_job_alerts_Then_the_context_is_invariant()
    {
        // The one number this worker still FORMATS rather than hands over as a double. B2-14 moved
        // the metrics onto System.Diagnostics.Metrics, where a duration travels as a double and a
        // label value is a constant, so there is no decimal separator left in that path to get
        // wrong — the culture assertion that used to live here is now on the shared meter, in
        // Rendlio.Playground.Telemetry.Tests, where the instruments are.
        //
        // What remains is the FS-16 section 5 step 4 ops alert, whose exitCode is composed with
        // ToString. An alert reading `exit ٥` on one node and `exit 5` on another is one an operator
        // cannot grep for, and PLAY_STUB_EXIT=5 is the row that produces one.
        using var culture = new TemporaryCulture();

        using var scenario = WorkerScenario.Create(
            nameof(Given_a_host_culture_with_other_separators_When_a_job_alerts_Then_the_context_is_invariant),
            environment: StubCli.WithHooks((StubCli.ExitHook, "5")));
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body());

        RecordedAlert alert = scenario.Alerts.Alerts.ShouldHaveSingleItem();
        alert.Context[AlertContext.ExitCode].ShouldBe("5");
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

    [Fact]
    public async Task Given_a_host_culture_with_other_separators_When_the_step_5_and_step_8_outputs_are_produced_Then_they_are_invariant()
    {
        // The row above runs a whole job but not a PUBLISHING one, so neither of this work item's two
        // new formatting paths is reached by it: the FS-16 §5 step 5 argument vector (`--dpi 96`, built
        // by CliInvocation.Thumbnails) and the FS-16 §7 message body (built by EmailMessage.Compose).
        // Both are read by another process — the CLI parses the vector, B2-13 parses the message — so a
        // replica whose node had a different locale is the same class of bug as an instant rendered
        // `09!15!00`, and the same argument applies: an operator would see it on some nodes and not
        // others.
        //
        // Asserted as one run against another rather than against a literal, because the sharp question
        // is not what the bytes are but whether the CULTURE can move them. A fixture spelled out here
        // would also have to spell the stub's feature counts, which are the stub's business and not
        // this row's.
        (string hostileEmail, IReadOnlyList<string> hostileVector) = await PublishAsync(hostile: true);
        (string invariantEmail, IReadOnlyList<string> invariantVector) = await PublishAsync(hostile: false);

        hostileVector.ShouldBe(invariantVector);
        hostileEmail.ShouldBe(invariantEmail);

        // Not vacuous: the run really did produce both of the things being compared, and the vector the
        // hostile culture produced is still row C3 rather than merely equal to another broken one.
        // Path.Combine and not a literal separator: this suite's only CI lane is Linux and this box is
        // Windows, so a hard-coded `\` would be a row that is green on exactly one of them.
        hostileVector.ShouldBe(
        [
            "sheets", "convert",
            Path.Combine(JobToken, JobMessage.InputFileName),
            "-o",
            Path.Combine(JobToken, Cli.CliInvocation.ThumbnailDirectoryName),
            "--format", "png",
            "--dpi", "96",
            "--pages", "1-3",
            "--png-pattern", "thumb-{page}.png",
        ]);

        JsonDocument.Parse(hostileEmail).RootElement.GetProperty("context")
            .GetProperty("pages").GetInt32().ShouldBe(3);
    }

    /// <summary>Runs one publishing job and returns its step 8 message and its step 5 vector.</summary>
    /// <param name="hostile">Whether to install <see cref="TemporaryCulture"/> around the run.</param>
    /// <returns>
    /// The FS-16 §7 message body, and the FS-16 §5 step 5 argument vector with the job's own directory
    /// replaced by a token. The two runs need separate scratch directories — the suite's rows run in
    /// parallel and step 9 deletes what it owns — so the paths differ between them by construction and
    /// comparing them would only be comparing the scenario names. Every element that is not a path is
    /// left exactly as the worker built it, which is the half a culture could move.
    /// </returns>
    private static async Task<(string Email, IReadOnlyList<string> Vector)> PublishAsync(bool hostile)
    {
        using TemporaryCulture? culture = hostile ? new TemporaryCulture() : null;

        if (hostile)
        {
            // The fixture bites — the same demonstration the rows above make, on the thread this job
            // starts on. (Its awaits resume on thread-pool threads, which is why TemporaryCulture sets
            // DefaultThreadCurrentCulture too.)
            Instant.ToString("HH:mm:ss").ShouldBe("09!15!00");
        }

        using var scenario = WorkerScenario.Create(
            hostile ? "culture-outputs-hostile" : "culture-outputs-invariant",
            now: "2026-08-19T09:15:00Z",
            recordInvocations: true,
            publish: true);
        scenario.PutInput(JobMessages.JobId);

        await scenario.RunAsync(JobMessages.Body(email: "someone@example.invalid"));

        string jobDirectory = scenario.JobDirectory();
        IReadOnlyList<string> vector =
        [
            .. scenario.ThumbnailInvocations!.SingleVector()
                .Select(argument => argument.Replace(jobDirectory, JobToken, StringComparison.Ordinal)),
        ];

        return (scenario.Emails.Sent.ShouldHaveSingleItem(), vector);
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
