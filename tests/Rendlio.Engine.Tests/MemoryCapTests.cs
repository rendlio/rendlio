using System.Globalization;
using System.Text.Json.Nodes;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <c>F-SEC-memory-cap</c> end to end: FS-12 §7's soft cap measured at a real checkpoint of a
/// real governor, unwinding through the §10 protocol to W8110, <c>result.status =
/// "resource-limit"</c>, exit 4 and nothing on disk. The sibling files each own one link —
/// <c>Rendlio.Ooxml.Tests.ResourceGovernorTests</c> the sampling and the forced collection,
/// <c>Rendlio.Ooxml.Tests.MaxMemoryFlagTests</c> how <c>--max-memory</c> becomes
/// <see cref="ResourceLimits.MaxMemoryBytes"/>, <see cref="OutputProtocolTests"/> the protocol
/// under a hand-thrown exception. This file is the chain: nothing here constructs a
/// <see cref="ResourceLimitException"/>, the governor decides.
/// </summary>
/// <remarks>
/// <para>Every cap below is resolved through <see cref="ResourceLimits.WithMaxMemoryFlag(string?)"/>
/// rather than written into the record, so the flag an operator types is the number the run is
/// measured against and not merely a number that resolves correctly in a unit test.</para>
/// <para>The tripping cap is <see cref="TrippingMegabytes"/> — one megabyte. FS-12 §7 samples
/// <c>Environment.WorkingSet</c>, and no process that can host a .NET test runner has a working
/// set that small, so the trip is a fact about the rule rather than about the machine. The
/// alternative — a cap tuned just above the current working set — would make every assertion here
/// depend on how much the runner happened to have allocated.</para>
/// </remarks>
public sealed class MemoryCapTests
{
    /// <summary>The FS-12 §Fixtures row these runs stand in for.</summary>
    private const string Fixture = "SEC/memory-cap";

    /// <summary>
    /// The cap <see cref="Fixture"/> declares, and low enough to trip anywhere. Held against that
    /// fixture's <c>gen.json</c> by <see cref="The_cap_the_fixture_declares_is_the_cap_this_file_trips"/>
    /// rather than merely described as its value here.
    /// </summary>
    private const string TrippingMegabytes = "1";

    /// <summary>A cap no test host can reach, so a run under it must finish untouched.</summary>
    private const string RoomyMegabytes = "8192";

    [Fact]
    public void The_cap_trips_at_a_stage_checkpoint_and_the_run_reports_W8110()
    {
        // The whole of §7 → §10 in one pass, from the flag inwards: --max-memory 1 resolves to a
        // cap, the governor samples the working set at the Layout stage's entry checkpoint
        // (FS-12 §6 item 1, RunStage), the sample is over the cap, and the protocol turns the
        // throw into a report rather than into a crash or a half-written document.
        using var directory = new OutputDirectory();
        using ResourceGovernor governor = Capped(TrippingMegabytes);
        bool bodyRan = false;

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            _ => governor.RunStage(PipelineStage.Layout, () =>
            {
                bodyRan = true;
                return OutputFixtures.Envelope(pageCount: 1);
            }),
            report => OutputProtocol.WriteReportFile(directory.PathTo("report.json"), report),
            governor);

        // The entry checkpoint, not the exit one: the stage never got to run.
        bodyRan.ShouldBeFalse();

        ResourceLimitException failure = outcome.Failure.ShouldBeOfType<ResourceLimitException>();
        failure.Kind.ShouldBe(LimitKind.Memory);

        outcome.Status.ShouldBe(ReportStatus.ResourceLimit);
        outcome.ExitCode.ShouldBe(4);
        outcome.Outputs.ShouldBeEmpty();

        ReportWarning warning = outcome.Report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(SecurityWarnings.MemoryCapExceeded);
        warning.Severity.ShouldBe(WarningSeverity.Error);

        // §10.4: the warning names the configured value, which is the flag's megabytes converted
        // once. An operator reading the report can go straight back to the flag they passed.
        warning.Message.ShouldBe($"Memory use exceeded the {ResourceLimits.BytesPerMegabyte}-byte cap");

        // §10.3: the report is the only thing the run left behind.
        directory.FileNames().ShouldBe(["report.json"]);
        string json = directory.Read("report.json");
        json.ShouldContain("\"status\": \"resource-limit\"");
        json.ShouldContain("\"exitCode\": 4");
        json.ShouldContain($"\"code\": \"{SecurityWarnings.MemoryCapExceeded}\"");
    }

    [Theory]
    [InlineData("2")]
    [InlineData("3")]
    public void The_cap_the_report_names_is_whichever_one_the_flag_set(string megabytes)
    {
        // §10.4 says W8110 carries the *configured* value, and the test above cannot tell that
        // from a constant: at the fixture's cap of one megabyte the configured value and
        // BytesPerMegabyte are the same number, so a governor reporting the conversion factor —
        // or the 0.9 × threshold it compared against, or the megabytes it was given unconverted —
        // would read correctly there. A second cap is what separates them: the number in the
        // message has to move when the flag moves. Both values stay far under the working set of
        // any process that can host a test runner, so both trip for the same reason 1 MB does.
        using var directory = new OutputDirectory();
        using ResourceGovernor governor = Capped(megabytes);

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            _ => governor.RunStage(
                PipelineStage.Layout,
                static () => OutputFixtures.Envelope(pageCount: 1)),
            report => OutputProtocol.WriteReportFile(directory.PathTo("report.json"), report),
            governor);

        long configured =
            long.Parse(megabytes, CultureInfo.InvariantCulture) * ResourceLimits.BytesPerMegabyte;

        outcome.Failure.ShouldBeOfType<ResourceLimitException>().Kind.ShouldBe(LimitKind.Memory);
        outcome.ExitCode.ShouldBe(4);

        ReportWarning warning = outcome.Report.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(SecurityWarnings.MemoryCapExceeded);
        warning.Message.ShouldBe($"Memory use exceeded the {configured}-byte cap");
        directory.Read("report.json")
            .ShouldContain(configured.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void A_document_already_flushed_is_still_deleted_when_the_cap_trips()
    {
        // The per-page checkpoint of §6 item 4, which PartialOutputScope.Write takes after each
        // completed document. This is the case §10 exists for and the one an implementation gets
        // wrong: the PDF was written and flushed, the run is over anyway, and the temp file has to
        // go. A stage-boundary trip alone would never exercise it, because nothing is on disk yet.
        using var directory = new OutputDirectory();
        using ResourceGovernor governor = Capped(TrippingMegabytes);
        IReadOnlyList<string> whenRefused = [];

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope =>
            {
                // Caught only to look at the directory at the instant the checkpoint refused the
                // run — after Write flushed and closed the temp file, before the scope's Dispose
                // deletes it. Reading it after Run returned would show an empty directory whether
                // or not anything had ever been written, which would leave "already flushed" as a
                // premise rather than an observation (review round 1). Rethrown unchanged, so the
                // protocol classifies the same exception it would have seen.
                try
                {
                    scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF-1.7"));
                }
                catch (ResourceLimitException)
                {
                    whenRefused = directory.FileNames();
                    throw;
                }

                return OutputFixtures.Envelope(pageCount: 1);
            },
            static _ => { },
            governor);

        // The document existed, complete, under §10.1's fixed temp name when the limit was hit.
        whenRefused.ShouldBe(["invoice.pdf" + PartialOutputScope.PartialSuffix]);

        outcome.Failure.ShouldBeOfType<ResourceLimitException>().Kind.ShouldBe(LimitKind.Memory);
        outcome.ExitCode.ShouldBe(4);
        outcome.Outputs.ShouldBeEmpty();
        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void A_native_buffer_the_cap_cannot_absorb_ends_the_run_the_same_way()
    {
        // §7 item 4's pre-check, seen from the outside: an image decode that registers its
        // expected buffer before allocating it fails as a memory limit like any other, so the
        // report reads the same whether the cap was passed or was about to be.
        using var directory = new OutputDirectory();
        using ResourceGovernor governor = Capped(TrippingMegabytes);

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            _ =>
            {
                governor.AddTrackedNativeBytes(12_000L * 12_000L * 4L);
                return OutputFixtures.Envelope(pageCount: 1);
            },
            static _ => { },
            governor);

        outcome.Failure.ShouldBeOfType<ResourceLimitException>().Kind.ShouldBe(LimitKind.Memory);
        outcome.Status.ShouldBe(ReportStatus.ResourceLimit);
        outcome.ExitCode.ShouldBe(4);
        outcome.Report.Warnings.ShouldHaveSingleItem().Code.ShouldBe(SecurityWarnings.MemoryCapExceeded);
        governor.TrackedNativeBytes.ShouldBe(0);
        directory.FileNames().ShouldBeEmpty();
    }

    [Fact]
    public void A_cap_the_run_stays_under_lets_the_conversion_finish()
    {
        // Without this the tests above would pass just as well against a governor that refused
        // every run with a cap set. A soft cap that fires when it was not reached is not a cap,
        // it is an outage.
        using var directory = new OutputDirectory();
        using ResourceGovernor governor = Capped(RoomyMegabytes);

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope => governor.RunStage(PipelineStage.Render, () =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF-1.7"));
                return OutputFixtures.Envelope(pageCount: 1);
            }),
            report => OutputProtocol.WriteReportFile(directory.PathTo("report.json"), report),
            governor);

        outcome.Failure.ShouldBeNull();
        outcome.Status.ShouldBe(ReportStatus.Success);
        outcome.ExitCode.ShouldBe(0);
        outcome.Report.Warnings.ShouldBeEmpty();
        directory.FileNames().ShouldBe(["invoice.pdf", "report.json"]);
    }

    [Fact]
    public void An_unset_cap_is_not_a_cap_of_zero()
    {
        // FS-12 §5's Default column for this row is an absence, and ResourceLimits.Value reports
        // an unset cap as 0 (LimitsSurfaceTests pins that). A governor that read the 0 as the cap
        // would refuse every default-configured run in the product.
        using var directory = new OutputDirectory();
        using ResourceGovernor governor = OutputFixtures.Governor(
            ResourceLimits.Defaults.WithMaxMemoryFlag(null));

        governor.Limits.MaxMemoryBytes.ShouldBeNull();
        governor.Limits.Value(LimitKind.Memory).ShouldBe(0L);

        ConversionOutcome outcome = OutputProtocol.Run(
            OutputFixtures.Builder(),
            OutputFixtures.Envelope(),
            scope => governor.RunStage(PipelineStage.Render, () =>
            {
                scope.Write(directory.PathTo("invoice.pdf"), OutputFixtures.Document("%PDF-1.7"));
                return OutputFixtures.Envelope(pageCount: 1);
            }),
            static _ => { },
            governor);

        outcome.Failure.ShouldBeNull();
        outcome.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void The_cap_the_fixture_declares_is_the_cap_this_file_trips()
    {
        // The binding between spec/fixtures/SEC/memory-cap and the runs above, and it is only a
        // binding if it reads the file: an assertion against BytesPerMegabyte would restate the
        // MB→byte conversion two other tests already cover, and would stay green while the
        // fixture's gen.json was retuned to a cap nothing here trips at. Review round 1 caught
        // exactly that — the fixture's grid half is pinned by literals in MemoryCapFixtureTests
        // and its cap half, the only half this file depends on, was pinned by nothing.
        JsonNode options = JsonNode.Parse(
            File.ReadAllText(Path.Combine(RepoPaths.Fixture(Fixture), "gen.json")))!["options"]!;

        // Both fields, in both units: the flag's own argument against the flag's own key, and the
        // bytes the run is measured against against the variable's key. Either one alone would
        // let the two halves of gen.json drift apart from this side.
        TrippingMegabytes.ShouldBe(
            options["maxMemoryMegabytes"]!.GetValue<long>().ToString(CultureInfo.InvariantCulture));
        ResourceLimits.Defaults.WithMaxMemoryFlag(TrippingMegabytes)
            .MaxMemoryBytes
            .ShouldBe(options["maxMemoryBytes"]!.GetValue<long>());
    }

    /// <summary>A governor whose cap arrived the way an operator sets one: through the flag.</summary>
    /// <param name="megabytes">The <c>--max-memory</c> argument.</param>
    /// <returns>The governor. The caller disposes it.</returns>
    private static ResourceGovernor Capped(string megabytes) =>
        OutputFixtures.Governor(ResourceLimits.Defaults.WithMaxMemoryFlag(megabytes));
}
