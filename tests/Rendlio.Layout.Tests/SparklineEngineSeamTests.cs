using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §9.6 through <see cref="LayoutEngine"/> itself — that a sparkline in a file reaches the
/// compat report of a real run, and not only of a call to <see cref="SparklineLayer"/>.
/// </summary>
/// <remarks>
/// <para><b>Why this is its own suite.</b> <see cref="SparklineLayerTests"/> asserts what
/// <see cref="SparklineLayer.Plan"/> produces, which is true of the layer whether or not anything
/// calls it — and for one round of RE-1151 nothing did: the module was complete, its tests
/// were green, and converting the fixture produced a report with no sparkline in it. Every
/// assertion here goes through the engine's own pass 1, so it fails if the call site is
/// removed.</para>
/// <para><b>The report and not the page.</b> FS-03 §12's layer 4 is empty, so no sparkline is
/// painted yet and nothing here looks at a page. That is the point: §9.6's occurrence is owed at
/// the moment of the decision (FS-00 §3 R2), which is made from the group and its values, so the
/// report must not wait for a paint site — and must not start depending on one when layer 4
/// lands.</para>
/// </remarks>
public sealed class SparklineEngineSeamTests
{
    [Theory]
    [InlineData(CfFixtureNames.SparklineLine, 5)]
    [InlineData(CfFixtureNames.SparklineColumn, 4)]
    [InlineData(CfFixtureNames.SparklineWinLoss, 1)]
    public void Converting_a_workbook_that_states_sparklines_reports_them(string fixture, int sparklines)
    {
        // The count is of SPARKLINES and not of groups — the same cadence SparklineLayerTests pins,
        // re-asserted here because a call site that planned only the first group of each sheet would
        // satisfy that suite and this fixture's own golden alike.
        FeatureEntry entry = Sparklines(fixture).ShouldHaveSingleItem();

        entry.Count.ShouldBe(sparklines);
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Locations.ShouldNotBeEmpty();
    }

    [Fact]
    public void A_refused_sparkline_reaches_the_report_of_a_real_run_too()
    {
        // §9.6's `unsupported` half. CF/sparkline-unsupported states two refusals between three
        // other sparklines, so this also says the engine does not stop at the first refusal — and that a
        // refusal does not take the sheet's other sparklines with it.
        IReadOnlyList<FeatureEntry> entries = Sparklines(CfFixtureNames.SparklineUnsupported);

        Count(entries, FeatureStatus.Unsupported).ShouldBe(2);
        Count(entries, FeatureStatus.Approximated).ShouldBe(3);
        entries.ShouldAllBe(entry =>
            entry.Status == FeatureStatus.Unsupported || entry.Status == FeatureStatus.Approximated);
    }

    [Fact]
    public void A_workbook_with_no_sparklines_reports_none()
    {
        // The control that keeps the three ids from being emitted by the mere presence of the call.
        Sparklines("CF/data-bar-classic").ShouldBeEmpty();
    }

    [Fact]
    public void A_sheet_outside_the_selection_contributes_no_sparkline()
    {
        // FS-10's `--sheets`, which the call site sits inside rather than before: a sheet the run
        // does not consider has no page map and no report entry either, the same answer FS-04's CF
        // evaluation already gives from the line below it.
        var narrowed = new RenderOptions(
            deterministic: true,
            referenceDateTime: LayoutEngineRun.Options.ReferenceDateTime,
            culture: LayoutEngineRun.Options.Culture,
            inputFileName: LayoutEngineRun.Options.InputFileName,
            sheets: ["Not this sheet"]);

        Sparklines(CfFixtureNames.SparklineLine, narrowed).ShouldBeEmpty();
    }

    [Fact]
    public void The_active_sheet_of_the_workbook_reaches_the_axis_of_a_group()
    {
        // FS-04 §9.4: the charts of I17 and I18 stand on an axis from zero, and show the x axis there, because
        // the sheet of their values is loaded after their own. The active one is loaded first.
        AxisLines(activeTab: 0).ShouldBe(AxisLines(activeTab: 1) + 2);

        static int AxisLines(int activeTab)
        {
            LayoutFixtureRunResult parse = LayoutFixtureRun.Read(CfFixtureNames.SparklineAxes);
            byte[] container = File.ReadAllBytes(LayoutFixtureRun.InputPath(CfFixtureNames.SparklineAxes));
            var builder = new ReportBuilder(LayoutEngineRun.Messages);
            using var text = TextStage.Create(builder);
            return new LayoutEngine(LayoutEngineRun.Inputs(parse, container, text))
                .Layout(parse.Workbook with { ActiveTab = activeTab }, LayoutEngineRun.Options, builder)
                .Ir.Pages.SelectMany(static page => page.Ops).OfType<IrLineOp>().Count();
        }
    }

    private static int Count(IReadOnlyList<FeatureEntry> entries, FeatureStatus status) =>
        entries.Where(entry => entry.Status == status).Sum(static entry => entry.Count);

    private static IReadOnlyList<FeatureEntry> Sparklines(string fixture) =>
        Sparklines(fixture, LayoutEngineRun.Options);

    private static IReadOnlyList<FeatureEntry> Sparklines(string fixture, RenderOptions options) =>
    [
        .. LayoutEngineRun.Layout(fixture, options).Report.Features
            .Where(static entry =>
                entry.Id == Features.F_CF_SparklineLine
                || entry.Id == Features.F_CF_SparklineColumn
                || entry.Id == Features.F_CF_SparklineWinloss),
    ];
}
