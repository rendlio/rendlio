using System.Globalization;
using System.Net;
using Azure;
using Docker.DotNet;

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
/// layers below Testcontainers that no builder exposes.
/// and the bounds below are pinned as numbers, and the reports as five different things to go and look at — a fixture that fails is
/// cheap, and a fixture that fails while naming the wrong cause is not.</para>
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

    [Fact]
    public void Given_the_start_budget_When_it_is_read_Then_it_is_a_count_of_attempts_and_not_a_clock()
    {
        // This row exists because the first version of it asserted a clock, and a clock was the defect.
        // A two-minute budget under three concurrent solution-wide runs was spent ENTIRELY by attempt
        // one — measured: "no Docker daemon answered in 1 attempt(s) over 120s" — so the retry never
        // happened. A count cannot be exhausted by the thing it is counting.
        AzuriteFixture.StartAttempts.ShouldBe(6);

        // The ceiling is a backstop and must never be able to pre-empt the count. It cannot be
        // asserted structurally from out here, so what is pinned is the margin that makes it moot:
        // six attempts against a daemon that is merely absent cost six ten-second connects.
        AzuriteFixture.StartCeiling.ShouldBe(TimeSpan.FromMinutes(10));
        AzuriteFixture.StartCeiling.ShouldBeGreaterThan(
            TimeSpan.FromSeconds(10) * AzuriteFixture.StartAttempts);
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
        AzuriteFixture.NoDaemon(Cause, attempts: AzuriteFixture.StartAttempts).Message.ShouldContain(RemedyLandmark);
    }

    [Fact]
    public void Given_a_deadline_or_a_refusal_When_it_is_reported_Then_the_report_does_not_send_the_reader_to_start_one()
    {
        // And the two where there IS one. The thirty-second version of TooSlow carried the remedy above
        // and that is the whole defect: an emulator was reachable, a daemon was up with six containers
        // on it, and the message asked the reader to go and start one.
        AzuriteFixture.TooSlow(Cause).Message.ShouldNotContain(RemedyLandmark);
        AzuriteFixture.Refused(Cause, attempts: 1).Message.ShouldNotContain(RemedyLandmark);
        AzuriteFixture.Vanished(Cause, attempts: AzuriteFixture.StartAttempts).Message.ShouldNotContain(RemedyLandmark);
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
        string message = AzuriteFixture.NoDaemon(Cause, attempts: 6).Message;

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
        string message = AzuriteFixture.Vanished(Cause, attempts: AzuriteFixture.StartAttempts).Message;

        message.ShouldContain("all 6 of 6 attempt");
        message.ShouldContain("FRESH");

        // The one thing the reader must not conclude, because the daemon was there every time.
        message.ShouldContain("A Docker daemon was reachable");

        // And the escape hatch that does not need a daemon at all.
        message.ShouldContain(AzuriteFixture.ConnectionVariable);
    }

    /// <summary>
    /// The failure every report is built from here — the measured one, verbatim.
    /// <c>NamedPipeClientStream.ConnectAsync</c> gives no other detail than this.
    /// </summary>
    private static TimeoutException Cause => new("The operation has timed out.");

    /// <summary>Every report the fixture can raise, so a row can make one claim about all of them.</summary>
    /// <returns>Each report with the member name that produced it.</returns>
    private static IEnumerable<(string Name, InvalidOperationException Report)> Reports()
    {
        yield return (nameof(AzuriteFixture.NoEmulator), AzuriteFixture.NoEmulator(Cause));
        yield return (nameof(AzuriteFixture.TooSlow), AzuriteFixture.TooSlow(Cause));
        yield return (nameof(AzuriteFixture.NoDaemon), AzuriteFixture.NoDaemon(Cause, attempts: AzuriteFixture.StartAttempts));
        yield return (nameof(AzuriteFixture.Vanished), AzuriteFixture.Vanished(Cause, attempts: AzuriteFixture.StartAttempts));
        yield return (nameof(AzuriteFixture.Refused), AzuriteFixture.Refused(Cause, attempts: 1));
    }

    private static string FirstLine(string message) =>
        message.Split('\n', 2, StringSplitOptions.None)[0];
}
