using System.Globalization;
using System.Net;
using Azure;
using Azure.Core;
using Docker.DotNet;
using DotNet.Testcontainers.Builders;
using Rendlio.Testing;

namespace Rendlio.Playground.Worker.Tests;

/// <summary>
/// <see cref="AzuriteFixture"/>'s two start bounds and its five failure reports, held to the decisions
/// their remarks argue.
/// </summary>
/// <remarks>
/// <para><b>These rows need no emulator and no daemon</b>, which is the point of them: everything they
/// check is what the fixture says when it cannot GET one, and a guard that only ran where storage
/// already worked would never run on the leg that needs it. They carry no
/// <c>[Trait(<see cref="AzuriteRows.Name"/>, …)]</c> and join no collection, so
/// <c>tools/linux-gate</c> runs them too.</para>
/// <para><b>What went wrong, and what these pin.</b> Under three concurrent solution-wide runs on
/// Windows this assembly came back with thirty failures in two runs of four, in both arms of
/// <see cref="AzuriteFixture.InitializeAsync"/>, and every one of them read as "no emulator" while an
/// emulator was reachable and a Docker daemon was up with six containers on it. Two causes, neither
/// visible from the message: a thirty-second probe deadline, and a ten-second named-pipe connect two
/// layers below Testcontainers that no builder exposes. So the bounds are pinned below as numbers, the
/// order the two start bounds are read in is pinned as a decision, and the reports are pinned as five
/// different things to go and look at — a fixture that fails is cheap, and a fixture that fails while
/// naming the wrong cause is not.</para>
/// </remarks>
public sealed class AzuriteFixtureReportTests
{
    /// <summary>A line out of the start-an-emulator remedy, which only two of the five carry.</summary>
    private const string RemedyLandmark = "azurite --silent --location ./.azurite";

    /// <summary>The sentence every report makes, because "why is this not skipped" is always asked.</summary>
    private const string NeverSkippedLandmark = "These tests are NOT skipped when storage is missing";

    [Fact]
    public void Given_the_probe_deadline_When_it_is_read_Then_it_is_the_five_minutes_its_remarks_argue()
    {
        // A bare pin, on purpose. Thirty seconds was reachable on a contended box and the number that
        // replaced it is only defensible with the argument in AzuriteFixture.ProbeDeadline's remarks —
        // so an edit that shortens it has to go and disagree with that argument first.
        AzuriteFixture.ProbeDeadline.ShouldBe(TimeSpan.FromMinutes(5));
    }

    /// <summary>
    /// Why the probe is a bare deadline where its sibling bound is a retry count.
    /// </summary>
    /// <remarks>
    /// <para>RE-576 asked it as a question, because one crossed probe fails every row in the collection
    /// at once — thirty of them — which makes "ask again" the obvious lever. The answer is that the probe
    /// already asks again one layer down, and that answer lives in what
    /// <see cref="AzuriteFixture.BlobOptions"/> and <see cref="AzuriteFixture.QueueOptions"/> leave
    /// ALONE. An argument resting on an absent line needs a row that can see the line is still absent:
    /// set <c>Retry.MaxRetries = 0</c> on either factory — which other suites under <c>apps/</c> do
    /// deliberately, for reasons of their own — and <see cref="AzuriteFixture.ProbeDeadline"/>'s
    /// paragraph stops being true while it stays exactly where it is. A <c>NetworkTimeout</c> cut on
    /// either factory does the same thing more quietly, which is why the budget below is taken per
    /// client and not once: the probe makes two GETs, and the deadline is only the clock that ends it
    /// while it is the shorter one for BOTH of them.</para>
    /// <para>Hermetic, like every other row in this file: these are plain options objects and reading
    /// their defaults contacts nothing, so this runs on the leg with no emulator and no daemon.</para>
    /// </remarks>
    [Fact]
    public void Given_the_probe_When_it_is_not_retried_Then_the_transport_beneath_it_already_was()
    {
        // The probe's OWN options — the factories ProbeAsync builds its two clients from — and not a
        // reconstruction of them, which would stay green through the one edit that breaks the claim.
        RetryOptions blobs = AzuriteFixture.BlobOptions().Retry;
        RetryOptions queues = AzuriteFixture.QueueOptions(base64: true).Retry;

        blobs.MaxRetries.ShouldBeGreaterThan(
            0,
            "ProbeDeadline argues the probe needs no retry of its own BECAUSE the transport repeats the"
            + " request inside the deadline — a client that never repeats one makes that argument false");
        queues.MaxRetries.ShouldBeGreaterThan(0, "the probe GETs queues as well as blobs");

        // And the half that makes THIS fixture's number the one that decides. Each of those tries runs
        // under the SDK's own per-try clock, so a single GET that is accepted and never answered costs
        // at least (MaxRetries + 1) x NetworkTimeout before Azure.Core gives up — and the probe makes
        // two such GETs under one token. Asserted as the relationship rather than as either number,
        // because the claim is which clock ends the probe, not what the SDK's defaults happen to be.
        //
        // Both of them, and not for symmetry's sake: these are two different options objects, and the
        // deadline only decides the probe if it is under BOTH budgets. A NetworkTimeout shortened on the
        // queue factory alone leaves the blob arithmetic untouched, so a blob-only assertion stays green
        // while the SECOND of the probe's two GETs is being ended by Azure.Core's clock instead — the
        // very substitution the message below is about, happening on the half nobody was looking at.
        ShouldOutlastTheProbeDeadline(blobs, "blob");
        ShouldOutlastTheProbeDeadline(queues, "queue");
    }

    /// <summary>
    /// Holds <see cref="AzuriteFixture.ProbeDeadline"/> under one probe client's own transport budget.
    /// </summary>
    /// <remarks>
    /// Taken per client rather than once, because the probe's two GETs are built from two different
    /// factories and the deadline is only the deciding clock while it is under both of their budgets.
    /// </remarks>
    /// <param name="retry">The retry options of one of the probe's two clients.</param>
    /// <param name="which">Which of the two, so a failure names the factory to go and read.</param>
    private static void ShouldOutlastTheProbeDeadline(RetryOptions retry, string which)
    {
        TimeSpan transport = (retry.MaxRetries + 1) * retry.NetworkTimeout;

        AzuriteFixture.ProbeDeadline.ShouldBeLessThan(
            transport,
            "the transport under ONE probe " + which + " GET can spend "
            + transport.TotalSeconds.ToString(CultureInfo.InvariantCulture)
            + "s of its own before it gives up, so a ProbeDeadline past that hands the outcome to"
            + " Azure.Core's clock: the probe would end in a RequestFailedException reported as"
            + " NoEmulator — 'no Azurite answered' — against an emulator that was reachable the whole"
            + " time, which is the exact defect TooSlow was split out to stop making");
    }

    [Fact]
    public void Given_the_start_budget_When_it_is_read_Then_it_is_a_count_of_attempts_and_not_a_clock()
    {
        // This row exists because the first version of it asserted a clock, and a clock was the defect.
        // A two-minute budget under three concurrent solution-wide runs was spent ENTIRELY by attempt
        // one — measured: "no Docker daemon answered in 1 attempt(s) over 120s" — so the retry never
        // happened. A count cannot be exhausted by the thing it is counting.
        AzuriteFixture.StartAttempts.ShouldBe(6);

        // The backstop, pinned as the number its own remarks argue and NOT as a margin over the count.
        // An earlier version of this row asserted 600s > 10s * 6 and called that "the margin that makes
        // the ordering moot" — which the measurement in the line above disproves: an attempt that cost
        // more than 120 seconds makes six of them overrun ten minutes, so the backstop CAN stop this
        // loop short of six. What protects the count is the order the two are read in, and that is
        // pinned on its own below rather than implied by arithmetic that does not hold.
        AzuriteFixture.StartCeiling.ShouldBe(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void Given_an_attempt_has_failed_When_both_bounds_are_up_Then_the_count_is_the_one_that_reports()
    {
        // The ordering, which used to live inside a private loop where nothing could see it. Reversing
        // those two lines reintroduces Round 2's "answered in 1 attempt(s)" — a run stopped by a clock
        // and reported as a spent count — and before this row every guard in the file stayed green
        // while it did.
        AzuriteFixture.AfterFailedAttempt(AzuriteFixture.StartAttempts, ceilingReached: true)
            .ShouldBe(StartStep.CountSpent);
        AzuriteFixture.AfterFailedAttempt(AzuriteFixture.StartAttempts, ceilingReached: false)
            .ShouldBe(StartStep.CountSpent);

        // And the case the count does not cover, which is a real one on this box: attempts still owed
        // and the backstop out. It stops, and it says which bound stopped it.
        AzuriteFixture.AfterFailedAttempt(attempts: 1, ceilingReached: true)
            .ShouldBe(StartStep.CeilingReached);
        AzuriteFixture.AfterFailedAttempt(AzuriteFixture.StartAttempts - 1, ceilingReached: true)
            .ShouldBe(StartStep.CeilingReached);

        // The ordinary path, which is every attempt but the last.
        AzuriteFixture.AfterFailedAttempt(attempts: 1, ceilingReached: false).ShouldBe(StartStep.Retry);
        AzuriteFixture.AfterFailedAttempt(AzuriteFixture.StartAttempts - 1, ceilingReached: false)
            .ShouldBe(StartStep.Retry);
    }

    [Fact]
    public void Given_the_two_start_bounds_When_they_are_added_up_Then_they_fit_the_CI_job_that_runs_them()
    {
        // apps-ci.yml's `playground` job is the one place CI meets this loop: the workflow sets
        // AZURITE_CONNECTION nowhere, so its Azurite service container serves the other lanes and this
        // fixture starts its own through a real daemon. That job's budget also carries the restore, the
        // build, the format gate, the stub-CLI publish and the whole of apps/apps.sln — and a job killed
        // by its own timeout uploads no test results at all, which is strictly less legible than the red
        // it would be replacing. Read from the workflow rather than copied into a comment here, because
        // a copy is the thing that goes stale.
        TimeSpan budget = JobTimeout("playground");
        TimeSpan worst = AzuriteFixture.StartCeiling + AzuriteFixture.ProbeDeadline;

        worst.ShouldBeLessThan(
            budget,
            $"AzuriteFixture can now spend {worst.TotalMinutes} minutes inside InitializeAsync, and the "
            + $"apps-ci.yml 'playground' job that runs it is timeout-minutes: {budget.TotalMinutes} — "
            + "which also has to cover the restore, the build, the format gate, the stub-CLI publish "
            + "and every other row in apps/apps.sln. Raising either bound means raising that budget in "
            + "the same commit; a job killed by its own timeout uploads no results at all.");
    }

    [Fact]
    public void Given_a_transport_that_was_starved_When_the_start_fails_Then_another_attempt_is_worth_making()
    {
        // TimeoutException is the measured one: NamedPipeClientStream.ConnectAsync throws exactly this,
        // with exactly this message, when NPipeTransportOptions.ConnectTimeout's ten seconds run out.
        AzuriteFixture.IsWorthAnotherAttempt(new TimeoutException("The operation has timed out."))
            .ShouldBeTrue();

        // The same starvation on the transports the other operating systems use.
        AzuriteFixture.IsWorthAnotherAttempt(new TaskCanceledException()).ShouldBeTrue();
        AzuriteFixture.IsWorthAnotherAttempt(new OperationCanceledException()).ShouldBeTrue();
        AzuriteFixture.IsWorthAnotherAttempt(new IOException("connection reset")).ShouldBeTrue();

        // And the same fact one layer up. AzuriteBuilder.Build() pings the daemon, so it raises this
        // where StartAsync would have raised the TimeoutException above — measured on a box whose
        // Docker Desktop stopped mid-run: thirty rows failed with Testcontainers' own "Docker is either
        // not running or misconfigured" and none of this fixture's five reports, because Build() was
        // outside the retry loop's try. It is inside it now, and this is the row that keeps it there.
        AzuriteFixture.IsWorthAnotherAttempt(
            new DockerUnavailableException(
                "Failed to connect to Docker endpoint at 'npipe://./pipe/docker_engine'."))
            .ShouldBeTrue();
    }

    [Fact]
    public void Given_a_container_that_was_removed_When_the_start_fails_Then_a_fresh_one_is_worth_building()
    {
        // The second retryable family, and the daemon ANSWERED for it — so this is not covered by the
        // transport row above and would be lost if the predicate matched DockerApiException wholesale.
        // Measured under three concurrent solution-wide runs: the wait strategy reads the container's
        // logs, and the container is not there any more.
        AzuriteFixture.IsWorthAnotherAttempt(
            new DockerContainerNotFoundException(HttpStatusCode.NotFound, "No such container"))
            .ShouldBeTrue();
    }

    [Fact]
    public void Given_a_daemon_that_answered_When_the_start_fails_Then_no_further_attempt_is_made()
    {
        // The whole value of the split. A daemon that replies "no" replies as fast the tenth time, so
        // retrying it spends attempts to print the same sentence later.
        AzuriteFixture.IsWorthAnotherAttempt(new InvalidOperationException("no such image")).ShouldBeFalse();
        AzuriteFixture.IsWorthAnotherAttempt(new ArgumentException("bad configuration")).ShouldBeFalse();
        AzuriteFixture.IsWorthAnotherAttempt(new RequestFailedException(400, "InvalidHeaderValue"))
            .ShouldBeFalse();

        // And the sibling of the one family that IS retried: a daemon that answered "no such image"
        // answers it again, so the budget must not be spent asking.
        AzuriteFixture.IsWorthAnotherAttempt(
            new DockerImageNotFoundException(HttpStatusCode.NotFound, "No such image"))
            .ShouldBeFalse();
    }

    [Fact]
    public void Given_any_report_When_it_is_read_Then_the_inner_failure_is_on_its_first_line_and_attached()
    {
        // RE-540 asked for exactly this: "the inner exception must reach the
        // reader: today it is one line below a seven-line remedy for a different problem."
        foreach ((string name, InvalidOperationException report) in Reports())
        {
            TimeoutException inner = report.InnerException.ShouldBeOfType<TimeoutException>();
            inner.Message.ShouldBe(Cause.Message, name);

            string first = FirstLine(report.Message);
            first.ShouldContain(nameof(TimeoutException), Case.Sensitive, name);
            first.ShouldContain(Cause.Message, Case.Sensitive, name);
            report.Message.ShouldContain(NeverSkippedLandmark, Case.Sensitive, name);
        }
    }

    [Fact]
    public void Given_the_five_reports_When_they_are_compared_Then_no_two_of_them_open_the_same_way()
    {
        // Five causes, five first lines. One shared message is what cost the triage this fixes.
        string[] openings = [.. Reports().Select(report => FirstLine(report.Report.Message))];

        openings.Length.ShouldBe(5);
        openings.Distinct(StringComparer.Ordinal).Count().ShouldBe(5);
    }

    [Fact]
    public void Given_a_missing_emulator_or_daemon_When_it_is_reported_Then_the_report_says_how_to_supply_one()
    {
        // The two reports where there is nothing to talk to. Asserted per report, not over the file:
        // the landmark occurs in both, so a whole-suite search is satisfied by either one.
        AzuriteFixture.NoEmulator(Cause).Message.ShouldContain(RemedyLandmark);
        Spent(AzuriteFixture.NoDaemon).Message.ShouldContain(RemedyLandmark);
    }

    [Fact]
    public void Given_a_deadline_or_a_refusal_When_it_is_reported_Then_the_report_does_not_send_the_reader_to_start_one()
    {
        // And the two where there IS one. The thirty-second version of TooSlow carried the remedy above
        // and that is the whole defect: an emulator was reachable, a daemon was up with six containers
        // on it, and the message asked the reader to go and start one.
        AzuriteFixture.TooSlow(Cause).Message.ShouldNotContain(RemedyLandmark);
        AzuriteFixture.Refused(Cause, attempts: 1).Message.ShouldNotContain(RemedyLandmark);
        Spent(AzuriteFixture.Vanished).Message.ShouldNotContain(RemedyLandmark);
    }

    [Fact]
    public void Given_the_probe_deadline_expired_When_it_is_reported_Then_the_report_rules_out_what_it_is_not()
    {
        string message = AzuriteFixture.TooSlow(Cause).Message;

        // The number comes off the constant, so prose and decision cannot drift apart.
        message.ShouldContain(AzuriteFixture.ProbeDeadline.TotalSeconds.ToString(CultureInfo.InvariantCulture));
        message.ShouldContain("DEADLINE");
        message.ShouldContain("not a missing Docker daemon");
    }

    [Fact]
    public void Given_the_attempts_are_spent_When_it_is_reported_Then_the_report_names_them_and_the_pipe()
    {
        string message = Spent(AzuriteFixture.NoDaemon).Message;

        // Both numbers come off the code, so a report that says "1 attempt(s)" when six were promised
        // is legible as the defect it was rather than as load.
        message.ShouldContain("in 6 of " + AzuriteFixture.StartAttempts.ToString(CultureInfo.InvariantCulture));

        // The reader has to be told to CHECK for a daemon rather than assume there is none, because on
        // this box there was one and the connect to it lost a scheduling race.
        message.ShouldContain("named-pipe connect");
    }

    [Fact]
    public void Given_every_container_was_removed_When_it_is_reported_Then_the_report_says_who_did_not_do_it()
    {
        string message = Spent(AzuriteFixture.Vanished).Message;

        message.ShouldContain("all 6 of 6 attempt");
        message.ShouldContain("FRESH");

        // The one thing the reader must not conclude, because the daemon was there every time.
        message.ShouldContain("A Docker daemon was reachable");

        // And the escape hatch that does not need a daemon at all.
        message.ShouldContain(AzuriteFixture.ConnectionVariable);
    }

    [Fact]
    public void Given_the_backstop_ended_the_run_When_it_is_reported_Then_it_does_not_read_as_a_spent_count()
    {
        // "3 of 6" is the shape of the defect Round 2 found — a wall-clock budget one attempt could
        // spend, reporting "1 attempt(s)" — so a report that stops short has to say WHY it stopped
        // short, or the next reader re-triages a bug that is already fixed.
        foreach (InvalidOperationException report in new[]
        {
            CutShort(AzuriteFixture.NoDaemon),
            CutShort(AzuriteFixture.Vanished),
        })
        {
            FirstLine(report.Message).ShouldContain(Attempts(TruncatedAt));
            report.Message.ShouldContain(nameof(AzuriteFixture.StartCeiling));
            report.Message.ShouldContain("NOT a budget one attempt exhausted");
        }

        // And the word the count earns and the backstop does not: three of six is not all of them.
        FirstLine(CutShort(AzuriteFixture.Vanished).Message)
            .ShouldContain("on " + Attempts(TruncatedAt));
        FirstLine(Spent(AzuriteFixture.Vanished).Message)
            .ShouldContain("on all " + Attempts(AzuriteFixture.StartAttempts));

        // A spent count is the ordinary ending and says nothing about a backstop at all.
        Spent(AzuriteFixture.NoDaemon).Message.ShouldNotContain(nameof(AzuriteFixture.StartCeiling));
    }

    [Fact]
    public async Task Given_a_connection_that_never_parses_When_the_fixture_probes_Then_it_is_still_reported()
    {
        // The one row here that runs the fixture rather than its reports, and it still needs no emulator
        // and no daemon: a connection string this malformed fails inside BlobServiceClient's constructor
        // before any request is made. It used to escape ProbeAsync as a raw FormatException — the catch
        // named RequestFailedException and AggregateException — so a developer who mistyped
        // AZURITE_CONNECTION got a parser's message that never mentioned the variable.
        //
        // Setting a process-wide variable is safe here and is not novel: the assembly is serial by
        // AssemblyInfo, and two rows in this suite already do it to prove the worker's child environment
        // is built rather than inherited. Restored in the finally either way, because the collection
        // fixture reads this same variable.
        string? original = Environment.GetEnvironmentVariable(AzuriteFixture.ConnectionVariable);

        try
        {
            Environment.SetEnvironmentVariable(AzuriteFixture.ConnectionVariable, "not-a-connection");

            // Not disposed: nothing was created, and DisposeAsync would build a client from the same
            // unparseable string.
            AzuriteFixture fixture = new();
            InvalidOperationException report =
                await Should.ThrowAsync<InvalidOperationException>(fixture.InitializeAsync);

            FirstLine(report.Message).ShouldContain(nameof(FormatException));
            report.Message.ShouldContain(AzuriteFixture.ConnectionVariable);
            report.Message.ShouldContain(NeverSkippedLandmark);
        }
        finally
        {
            Environment.SetEnvironmentVariable(AzuriteFixture.ConnectionVariable, original);
        }
    }

    [Fact]
    public async Task Given_a_probe_that_loses_its_transport_When_it_is_reported_Then_the_engine_is_named_at_most_once()
    {
        // ROUND 1 [Medium]: the probe used a WATCHED client, so on a box with no engine the same
        // 60-word paragraph landed in one message twice — once inside the failure NoEmulator quotes
        // onto its first line, and once appended three lines below — and cost a second engine probe
        // to produce the copy. For a change whose whole deliverable is what a red says, that was the
        // deliverable regressing.
        //
        // A ceiling, not an equality, and deliberately: what the paragraph SAYS depends on this box's
        // engine, which is not a test input. Where the engine answers this row is vacuous — one copy
        // of nothing is still nothing. Where it does not, which is every run inside tools/linux-gate,
        // the count is exactly what separates the fix from the defect. That leg is mandatory for a
        // diff touching apps/**, so this is checked on the platform that can see it.
        //
        // And it was checked BOTH ways rather than left to that leg: with DOCKER_HOST pointed at a
        // dead endpoint, so the engine reads as silent on this box too, the row is green as written
        // and red the moment ProbeAsync's clients go back through Watched(). It is not a row that
        // only ever asserts about nothing.
        ContainerEngine.Report(ContainerEngine.WindowsEndpoint, answeredOnce: true)
            .ShouldContain(EngineLandmark);
        ContainerEngine.Report(ContainerEngine.WindowsEndpoint, answeredOnce: false)
            .ShouldContain(EngineLandmark);

        string? original = Environment.GetEnvironmentVariable(AzuriteFixture.ConnectionVariable);

        try
        {
            // Same reasoning as the row above about setting a process-wide variable: this assembly is
            // serial by AssemblyInfo, and it is restored in the finally either way.
            Environment.SetEnvironmentVariable(AzuriteFixture.ConnectionVariable, ConnectionTo(RefusedPort));

            // Not disposed: nothing was created, and DisposeAsync would talk to the same dead port.
            AzuriteFixture fixture = new();
            InvalidOperationException report =
                await Should.ThrowAsync<InvalidOperationException>(fixture.InitializeAsync);

            // The NoEmulator branch, named rather than assumed: TooSlow is also an
            // InvalidOperationException and would satisfy everything below while proving nothing,
            // since a deadline is not a lost transport and never reaches the policy at all.
            FirstLine(report.Message).ShouldStartWith("no Azurite answered on this connection");

            Occurrences(report.Message, EngineLandmark).ShouldBeLessThanOrEqualTo(
                1,
                "the report appends the engine paragraph itself, so the probe must not hand it one"
                + " that already carries a copy:\n" + report.Message);

            // The other half, and the one that catches it on the way in rather than by counting: the
            // failure the probe collected has to be the SDK's own, not ContainerEnginePolicy's. xUnit
            // prints the inner exception under the outer one, so a paragraph here is read twice even
            // when the outer message holds only one.
            report.InnerException.ShouldNotBeNull().Message.ShouldNotContain(EngineLandmark);
        }
        finally
        {
            Environment.SetEnvironmentVariable(AzuriteFixture.ConnectionVariable, original);
        }
    }

    /// <summary>
    /// The failure every report is built from here — the measured one, verbatim.
    /// <c>NamedPipeClientStream.ConnectAsync</c> gives no other detail than this.
    /// </summary>
    private static TimeoutException Cause => new("The operation has timed out.");

    /// <summary>The phrase both engine wordings open with, whichever of the two a box produces.</summary>
    private const string EngineLandmark = "THE CONTAINER ENGINE";

    /// <summary>A loopback port nothing serves, standing in for an emulator's port after it goes.</summary>
    /// <remarks>
    /// <para>A fixed low port, not an ephemeral one a listener just released, and that is measured
    /// rather than tidy: a port released a moment ago is not reliably answered with an RST on this
    /// box's class. Windows filtered the SYN instead, and one attempt then cost the OS connect
    /// timeout — 20.7 s for a single no-retry call, timed. A listener that accepted and hung up on
    /// every caller was worse still, at 4 m 30 s. Port 1 refuses.</para>
    /// <para>What is left is the blob probe's four attempts and the SDK's exponential backoff
    /// between them (the queue probe never runs, since the blob one throws first): about 6 s of
    /// backoff everywhere, plus whatever a refused connect costs the box. That is under a
    /// millisecond on a plain machine and about 7 s each here, which is why this row is ~34 s on
    /// this box and a few seconds in <c>apps-ci</c>. It is the box, not the row.</para>
    /// </remarks>
    private const int RefusedPort = 1;

    /// <summary>
    /// A well-formed emulator connection naming a loopback port, so a probe against it fails in the
    /// transport rather than in a constructor.
    /// </summary>
    /// <remarks>
    /// Both services on the one port, since neither is going to answer. The key is a base64 string
    /// that decodes to nothing in particular: it has to PARSE, and it is never checked, because the
    /// connection is gone before there is anything to check it. Azurite's own published development
    /// key would work and is deliberately not used — this row does not need one.
    /// </remarks>
    /// <param name="port">The port to name, which nothing is serving.</param>
    /// <returns>The connection string.</returns>
    private static string ConnectionTo(int port)
    {
        string endpoint = "http://127.0.0.1:"
            + port.ToString(CultureInfo.InvariantCulture)
            + "/devstoreaccount1";

        return "DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey=bm90LWEta2V5;"
            + "BlobEndpoint=" + endpoint + ";QueueEndpoint=" + endpoint + ";";
    }

    /// <summary>How many times one phrase occurs in a message.</summary>
    /// <param name="message">The message to count in.</param>
    /// <param name="phrase">The phrase to count.</param>
    /// <returns>The count.</returns>
    private static int Occurrences(string message, string phrase)
    {
        int found = 0;
        for (int at = message.IndexOf(phrase, StringComparison.Ordinal);
            at >= 0;
            at = message.IndexOf(phrase, at + phrase.Length, StringComparison.Ordinal))
        {
            found++;
        }

        return found;
    }

    /// <summary>Where the backstop is made to stop a run: three attempts in, three still owed.</summary>
    private const int TruncatedAt = 3;

    /// <summary>A report from a run that made every attempt it promised.</summary>
    /// <param name="report">The fixture member that builds it.</param>
    /// <returns>The report, built from <see cref="Cause"/>.</returns>
    private static InvalidOperationException Spent(
        Func<Exception, int, StartStep, InvalidOperationException> report) =>
        report(Cause, AzuriteFixture.StartAttempts, StartStep.CountSpent);

    /// <summary>A report from a run the backstop stopped with attempts still owed.</summary>
    /// <param name="report">The fixture member that builds it.</param>
    /// <returns>The report, built from <see cref="Cause"/>.</returns>
    private static InvalidOperationException CutShort(
        Func<Exception, int, StartStep, InvalidOperationException> report) =>
        report(Cause, TruncatedAt, StartStep.CeilingReached);

    /// <summary>Every report the fixture can raise, so a row can make one claim about all of them.</summary>
    /// <returns>Each report with the member name that produced it.</returns>
    private static IEnumerable<(string Name, InvalidOperationException Report)> Reports()
    {
        yield return (nameof(AzuriteFixture.NoEmulator), AzuriteFixture.NoEmulator(Cause));
        yield return (nameof(AzuriteFixture.TooSlow), AzuriteFixture.TooSlow(Cause));
        yield return (nameof(AzuriteFixture.NoDaemon), Spent(AzuriteFixture.NoDaemon));
        yield return (nameof(AzuriteFixture.Vanished), Spent(AzuriteFixture.Vanished));
        yield return (nameof(AzuriteFixture.Refused), AzuriteFixture.Refused(Cause, attempts: 1));
    }

    private static string FirstLine(string message) =>
        message.Split('\n', 2, StringSplitOptions.None)[0];

    /// <summary>The phrase the two spent-reports count with.</summary>
    /// <remarks>
    /// Spelled out here rather than shared with the fixture, whose own is private: a guard that built
    /// the string from the expression the report uses would pass whatever that expression became.
    /// </remarks>
    /// <param name="attempts">How many were made.</param>
    /// <returns>The phrase.</returns>
    private static string Attempts(int attempts) =>
        attempts.ToString(CultureInfo.InvariantCulture) + " of "
        + AzuriteFixture.StartAttempts.ToString(CultureInfo.InvariantCulture) + " attempt(s)";

    /// <summary>
    /// <c>.github/workflows/apps-ci.yml</c>, walked up from this assembly's output rather than taken
    /// from a compile-time path, so the row works from any working directory. Same walk
    /// <see cref="WorkerImageTests"/> makes for the image contract, and the same reason.
    /// </summary>
    private static string Workflow
    {
        get
        {
            // bin/<Configuration>/<TFM>/ is pinned repo-wide by Directory.Build.props (FS-00 §5), so
            // the layout above this assembly is known: apps/<lane>/tests/<project>/bin/<c>/<tfm>.
            DirectoryInfo directory = new(AppContext.BaseDirectory);
            for (int up = 0; up < 7 && directory.Parent is not null; up++)
            {
                directory = directory.Parent;
            }

            string workflow = Path.Combine(directory.FullName, ".github", "workflows", "apps-ci.yml");
            File.Exists(workflow).ShouldBeTrue(
                $"Expected the repo root seven directories above '{AppContext.BaseDirectory}', and "
                + $"apps-ci.yml under it; looked at '{workflow}'.");

            return workflow;
        }
    }

    /// <summary>The <c>timeout-minutes</c> one job in <c>apps-ci.yml</c> gives itself.</summary>
    /// <param name="job">The job's key, at YAML job indentation.</param>
    /// <returns>That job's budget.</returns>
    private static TimeSpan JobTimeout(string job)
    {
        string[] lines = File.ReadAllLines(Workflow);

        int header = Array.FindIndex(lines, line => line == "  " + job + ":");
        header.ShouldNotBe(-1, $"apps-ci.yml has no '{job}:' job at job indentation.");

        // Sliced to the next job at the same indentation, so another job's budget further down the
        // file cannot be read as this one's.
        int next = Array.FindIndex(lines, header + 1, IsJobHeader);
        string[] body = lines[header..(next < 0 ? lines.Length : next)];

        string[] budgets =
            [.. body.Where(line => line.Trim().StartsWith("timeout-minutes:", StringComparison.Ordinal))];
        budgets.Length.ShouldBe(1, $"apps-ci.yml's '{job}' job should declare one timeout-minutes.");

        return TimeSpan.FromMinutes(
            int.Parse(budgets[0].Split(':')[1].Trim(), CultureInfo.InvariantCulture));
    }

    /// <summary>Whether a line opens a job: two spaces of indentation, a key, and not a comment.</summary>
    /// <param name="line">A line of the workflow.</param>
    /// <returns>Whether it is a job header.</returns>
    private static bool IsJobHeader(string line) =>
        line.Length > 3
        && line.StartsWith("  ", StringComparison.Ordinal)
        && line[2] is not (' ' or '#')
        && line.EndsWith(':');
}
