using System.Globalization;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-12 §1.5 and URS-DET-01, the culture half: the §10 protocol is a library primitive, so it
/// never gets to choose the ambient culture it runs under, and neither an output's name nor the
/// report explaining a refusal may move with it. A W8xxx whose measured value reads "1.048.576"
/// or a deadline that reads "0,063" on a German host is not the machine-readable report FS-09 §6
/// promises.
/// </summary>
/// <remarks>
/// <para>The repo builds with <c>InvariantGlobalization=true</c> (Directory.Build.props), so this
/// test host cannot construct <c>de-DE</c>; a clone of the invariant culture carrying a comma
/// decimal separator and a foreign negative sign is hostile in exactly the way that matters and
/// needs no ICU data. That is the same technique — and the same reasoning — as
/// <c>Rendlio.Ir.Tests.IrCultureInvarianceTests</c>. A consumer application without invariant
/// globalization gets such a culture for real.</para>
/// <para>What this can and cannot catch: <c>System.Text.Json</c> writes numbers invariantly
/// whatever the ambient culture, so the byte comparison below is a statement about the whole
/// chain rather than a trap the serializer alone could spring. The traps that do exist are the
/// W-code message arguments — the seconds of W8109 in particular, formatted by
/// <see cref="ResourceLimitException.Timeout(TimeSpan)"/> — and those are asserted directly.</para>
/// </remarks>
public sealed class OutputCultureInvarianceTests
{
    [Fact]
    public void A_successful_run_writes_the_same_names_and_the_same_bytes_under_a_hostile_culture()
    {
        Snapshot invariant = RunConversion();
        Snapshot hostile = InCommaDecimalCulture(RunConversion);

        hostile.Names.ShouldBe(invariant.Names);
        hostile.ReportBytes.ShouldBe(invariant.ReportBytes);
        hostile.BufferedBytes.ShouldBe(invariant.BufferedBytes);
        hostile.ExitCode.ShouldBe(invariant.ExitCode);
    }

    [Fact]
    public void A_resource_limit_report_names_the_measured_value_with_no_local_separators()
    {
        // §10.4's warning carries the configured value, and a group separator picked up from the
        // ambient culture would make the same refusal read two ways on two machines.
        using var directory = new OutputDirectory();
        string reportPath = directory.PathTo("report.json");

        ConversionOutcome outcome = InCommaDecimalCulture(() => OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF"));
                throw new ResourceLimitException(LimitKind.Memory, 1_048_576L);
            },
            report => OutputProtocol.WriteReportFile(reportPath, report)));

        outcome.ExitCode.ShouldBe(4);
        outcome.Report.Warnings.ShouldHaveSingleItem().Message
            .ShouldBe("Memory use exceeded the 1048576-byte cap");

        string json = directory.Read("report.json");
        json.ShouldContain("\"status\": \"resource-limit\"");
        json.ShouldContain("\"exitCode\": 4");
        json.ShouldContain("1048576");
        json.ShouldNotContain("1.048.576");
        json.ShouldNotContain("1,048,576");
    }

    [Fact]
    public void A_timeout_report_separates_the_deadlines_fraction_with_a_dot()
    {
        // The one genuinely culture-sensitive value the §10 protocol produces: W8109's seconds
        // come from a double, and ResourceLimitException.Timeout formats them. 62.5 ms is the
        // fractional deadline that tells "0.063" from "0,063" — a whole-second timeout renders
        // identically under every culture and would make this assertion vacuous. The deadline is
        // put behind us by waiting for it, not by faking a clock.
        var timeout = TimeSpan.FromMilliseconds(62.5);
        using ResourceGovernor governor =
            OutputFixtures.Governor(ResourceLimits.Defaults with { Timeout = timeout });

        ConversionOutcome outcome = InCommaDecimalCulture(() => OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            _ =>
            {
                while (governor.Elapsed < timeout)
                {
                    Thread.Sleep(1);
                }

                throw new OperationCanceledException();
            },
            static _ => { },
            governor));

        ReportWarning warning = outcome.Report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(SecurityWarnings.TimeoutExceeded);
        warning.Message.ShouldBe("Conversion exceeded the 0.063-second timeout");
        outcome.ExitCode.ShouldBe(4);
    }

    [Fact]
    public void The_backstops_timeout_report_is_invariant_under_the_timer_threads_own_culture()
    {
        // The other W8109, and the one the test above cannot reach: FS-12 §8 item 4's backstop
        // formats it on the timer's thread, not the pipeline's. CultureInfo.CurrentCulture is
        // per-thread and does not follow a Thread the runtime starts, so the culture the
        // conversion ran under is not the culture the backstop reports under — on a German host
        // both get de-DE for real, and each thread gets it independently. A report that reads
        // "0,063-second timeout" is not the machine-readable report FS-09 §6 promises, and it
        // would read that way only on the path a stuck conversion takes.
        var timeout = TimeSpan.FromMilliseconds(62.5);
        var time = new FakeTimeProvider();
        using ResourceGovernor governor =
            OutputFixtures.Governor(time, ResourceLimits.Defaults with { Timeout = timeout });
        List<CompatibilityReport> reports = [];
        List<int> exits = [];

        OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            _ =>
            {
                StuckPastTheGracePeriodInAHostileCulture(time, timeout);

                // The native call finally returns, into a token the deadline cancelled long ago.
                throw new OperationCanceledException();
            },
            reports.Add,
            governor,
            exits.Add);

        exits.ShouldBe([4]);

        // reports[0] is the backstop's — the one formatted on the hostile-culture thread, and the
        // only one that exists in production, where the termination above does not return.
        reports[0].Result.Status.ShouldBe(ReportStatus.ResourceLimit);
        reports[0].Warnings.ShouldHaveSingleItem().Message
            .ShouldBe("Conversion exceeded the 0.063-second timeout");

        // reports[1] is the pipeline's own, which only a test ever sees: it comes from the same
        // builder the backstop already wrote to, so it repeats that entry alongside its own. What
        // it is good for is the comparison — the same W8109 formatted on the pipeline's thread,
        // under the pipeline's culture. Every spelling agreeing is the claim: the two threads
        // cannot disagree about the deadline because neither reads the ambient culture.
        reports[1].Warnings.Select(static warning => warning.Message).Distinct(StringComparer.Ordinal)
            .ShouldBe([reports[0].Warnings[0].Message]);
    }

    /// <summary>
    /// Stands in for the stuck native call of FS-12 §8 item 4, with the hostile culture set on the
    /// thread the backstop will run on rather than on the pipeline's.
    /// </summary>
    /// <param name="time">The run's clock.</param>
    /// <param name="timeout">The run's deadline.</param>
    /// <remarks>
    /// A separate thread is what makes the culture a separate ambient value: the hand-driven clock
    /// runs a due timer on whoever advances it, so advancing from here would format the report on
    /// the pipeline's thread and under the pipeline's culture — the case the test above already
    /// covers.
    /// </remarks>
    private static void StuckPastTheGracePeriodInAHostileCulture(FakeTimeProvider time, TimeSpan timeout)
    {
        Exception? onTheTimerThread = null;
        var backstop = new Thread(() =>
        {
            try
            {
                InCommaDecimalCulture(() =>
                {
                    time.Advance(timeout + ConversionWatchdog.Grace);
                    return 0;
                });
            }
            catch (Exception exception)
            {
                onTheTimerThread = exception;
            }
        });

        backstop.Start();
        backstop.Join();

        // A backstop that threw would take a thread-pool thread down with it in production, where
        // there is nobody to catch it.
        onTheTimerThread.ShouldBeNull();
    }

    /// <summary>Everything one run of the protocol let a culture-sensitive path reach.</summary>
    private sealed record Snapshot(
        IReadOnlyList<string> Names,
        byte[] ReportBytes,
        byte[] BufferedBytes,
        int ExitCode);

    /// <summary>
    /// One successful conversion — two pages to files, one document to a stdout-shaped stream,
    /// and the compat report beside them.
    /// </summary>
    /// <returns>What the outside world could see of it.</returns>
    private static Snapshot RunConversion()
    {
        using var directory = new OutputDirectory();
        using var buffered = new MemoryStream();

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                scope.Write(directory.PathTo("invoice-1.png"), OutputFixtures.Document("page 1"));
                scope.Write(directory.PathTo("invoice-2.png"), OutputFixtures.Document("page 2"));
                scope.WriteBuffered(buffered, OutputFixtures.Document("%PDF-1.7 to stdout"));
                return OutputFixtures.Envelope(pageCount: 2);
            },
            report => OutputProtocol.WriteReportFile(directory.PathTo("report.json"), report));

        outcome.Failure.ShouldBeNull();
        return new Snapshot(
            directory.FileNames(),
            File.ReadAllBytes(directory.PathTo("report.json")),
            buffered.ToArray(),
            outcome.ExitCode);
    }

    /// <summary>
    /// Runs <paramref name="body"/> with a comma-decimal current culture, then restores it.
    /// <see cref="CultureInfo.CurrentCulture"/> is ambient to this execution context only, so a
    /// concurrently running test collection is unaffected.
    /// </summary>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="body">The work to run under the hostile culture.</param>
    /// <returns>The body's result.</returns>
    private static T InCommaDecimalCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NumberGroupSeparator = ".";
            culture.NumberFormat.NegativeSign = "!";
            CultureInfo.CurrentCulture = culture;

            // Self-check: if the culture ever stops being hostile these tests become no-ops.
            0.063.ToString(CultureInfo.CurrentCulture).ShouldBe("0,063");

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
