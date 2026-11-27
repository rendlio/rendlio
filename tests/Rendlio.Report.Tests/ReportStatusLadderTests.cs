namespace Rendlio.Report.Tests;

/// <summary>FS-09 §4 and FS-00 §8 — the status ladder and the exit codes it maps to.</summary>
public sealed class ReportStatusLadderTests
{
    [Theory]
    // A terminal condition outranks everything the content says, worst first.
    [InlineData(TerminalCondition.InternalError, true, true, true, ReportStatus.Error)]
    [InlineData(TerminalCondition.ResourceLimit, true, true, true, ReportStatus.ResourceLimit)]
    [InlineData(TerminalCondition.InvalidInput, true, true, true, ReportStatus.InvalidInput)]
    // Then content: unsupported beats warnings, warnings beat approximated-only, else success.
    [InlineData(TerminalCondition.None, true, true, true, ReportStatus.UnsupportedContent)]
    [InlineData(TerminalCondition.None, true, false, false, ReportStatus.UnsupportedContent)]
    [InlineData(TerminalCondition.None, false, true, false, ReportStatus.Warnings)]
    [InlineData(TerminalCondition.None, false, false, true, ReportStatus.Warnings)]
    [InlineData(TerminalCondition.None, false, false, false, ReportStatus.Success)]
    public void The_ladder_resolves_in_the_documented_order(
        TerminalCondition terminal,
        bool hasUnsupported,
        bool hasApproximated,
        bool hasWarnings,
        ReportStatus expected) =>
        ReportStatusLadder.Resolve(terminal, hasUnsupported, hasApproximated, hasWarnings).ShouldBe(expected);

    [Theory]
    [InlineData(ReportStatus.Success, 0)]
    [InlineData(ReportStatus.Warnings, 1)]
    [InlineData(ReportStatus.UnsupportedContent, 2)]
    [InlineData(ReportStatus.InvalidInput, 3)]
    [InlineData(ReportStatus.ResourceLimit, 4)]
    [InlineData(ReportStatus.Error, 5)]
    public void Every_status_maps_to_its_exit_code(ReportStatus status, int expected) =>
        status.ToExitCode().ShouldBe(expected);

    [Fact]
    public void Every_declared_status_has_an_exit_code() =>
        Enum.GetValues<ReportStatus>().Select(static s => s.ToExitCode()).ShouldBe([0, 1, 2, 3, 4, 5], ignoreOrder: true);

    [Fact]
    public void An_undeclared_terminal_condition_is_rejected_rather_than_silently_passed() =>
        Should.Throw<ArgumentOutOfRangeException>(() =>
            ReportStatusLadder.Resolve((TerminalCondition)99, false, false, false));

    [Fact]
    public void An_undeclared_status_has_no_exit_code() =>
        Should.Throw<ArgumentOutOfRangeException>(() => ((ReportStatus)99).ToExitCode());

    [Fact]
    public void A_built_report_carries_the_status_and_its_exit_code()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForSheet("S"));

        ConversionResult result = builder.Build(ReportFactory.Envelope()).Result;

        result.Status.ShouldBe(ReportStatus.UnsupportedContent);
        result.ExitCode.ShouldBe(2);
    }

    [Fact]
    public void An_approximation_alone_is_exit_one()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_CF_TimePeriod, FeatureStatus.Approximated, ReportLocation.ForSheet("S"), "documented");

        builder.Build(ReportFactory.Envelope()).Result.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void A_skipped_feature_alone_is_not_a_deviation()
    {
        // FS-09 §3: skipped is "outside conversion semantics", not a fidelity gap.
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_PARSE_Macros, FeatureStatus.Skipped, ReportLocation.ForSheet("S"));

        ConversionResult result = builder.Build(ReportFactory.Envelope()).Result;

        result.Status.ShouldBe(ReportStatus.Success);
        result.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData(WarningSeverity.Error)]
    [InlineData(WarningSeverity.Warn)]
    public void A_blocking_severity_of_warning_alone_is_exit_one(WarningSeverity severity)
    {
        // §4's second disjunct is "any warn/error warning". Two rows rather than one because the
        // floor sits between `info` and `warn`, so `warn` is the side of it that has to be shown
        // still gating — a floor set one step too high would take `warn` with it and this row is
        // what refuses that.
        ReportBuilder builder = ReportFactory.Builder();
        builder.Warn("W1011", severity, []);

        ConversionResult result = builder.Build(ReportFactory.Envelope()).Result;

        result.Status.ShouldBe(ReportStatus.Warnings);
        result.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void An_info_warning_alone_is_exit_zero()
    {
        // §4's severity floor, and the row this class used to assert the other way. `info` is
        // defined in §2 as "no fidelity impact", so a report carrying nothing else is a report of
        // a faithful conversion and the verdict says so. Read against the two rows above: the
        // floor lets `info` through and stops at `warn`.
        ReportBuilder builder = ReportFactory.Builder();
        builder.Warn("W1011", WarningSeverity.Info, []);

        CompatibilityReport report = builder.Build(ReportFactory.Envelope());

        // The entry is still in the array — the floor changes the verdict, not the record.
        report.Warnings.ShouldHaveSingleItem().Severity.ShouldBe(WarningSeverity.Info);
        report.Result.Status.ShouldBe(ReportStatus.Success);
        report.Result.ExitCode.ShouldBe(0);
    }

    [Fact]
    public void An_info_warning_beside_a_blocking_one_does_not_lower_the_verdict()
    {
        // The floor is a floor and not a vote: one `warn` among any number of `info` entries is
        // still exit 1. Stated because the natural wrong implementation — resolving from the
        // *first* warning, or from a majority — passes both rows above and fails here.
        ReportBuilder builder = ReportFactory.Builder();
        builder.Warn("W3001", WarningSeverity.Info, ["Sheet1"]);
        builder.Warn("W1011", WarningSeverity.Warn, []);
        builder.Warn("W3001", WarningSeverity.Info, ["Sheet2"]);

        CompatibilityReport report = builder.Build(ReportFactory.Envelope());

        report.Warnings.Count.ShouldBe(3);
        report.Result.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void Severity_reaches_the_verdict_only_through_the_floor()
    {
        // The structural half of the rows above. The ladder is handed one bool and cannot see the
        // report's severities at all: `hasBlockingWarnings` is computed by ReportBuilder from
        // `severity >= Warn` and the ladder just believes it. So the floor is in exactly one
        // place, and moving it is an edit to one expression rather than to a ladder that would
        // have to be re-read.
        ReportStatusLadder.Resolve(TerminalCondition.None, false, false, true)
            .ShouldBe(ReportStatus.Warnings);
        ReportStatusLadder.Resolve(TerminalCondition.None, false, false, false)
            .ShouldBe(ReportStatus.Success);
    }

    [Fact]
    public void A_rendered_feature_hidden_by_the_convert_filter_does_not_change_the_verdict()
    {
        ReportBuilder builder = ReportFactory.Builder();
        builder.Add(Features.F_CHT_Stacked, FeatureStatus.Unsupported, ReportLocation.ForSheet("S"));
        builder.Add(Features.F_CF_Blanks, FeatureStatus.Rendered, ReportLocation.ForSheet("S"));

        CompatibilityReport report = builder.Build(ReportFactory.Envelope());

        report.Features.ShouldHaveSingleItem().Status.ShouldBe(FeatureStatus.Unsupported);
        report.Result.Status.ShouldBe(ReportStatus.UnsupportedContent);
    }
}
