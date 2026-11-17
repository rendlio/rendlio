using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/fit-to-width</c> — FS-03 §5.3 steps 2–7 over one committed workbook: the
/// scale the search settles on, the manual breaks it drops (W3005), and the target 10 % cannot
/// reach (W3014).
/// </summary>
public sealed class FitToWidthFixtureTests
{
    private const string Fixture = PaginationFixtures.FitToWidth;

    [Fact]
    public void The_search_settles_on_the_largest_integer_scale_that_fits_the_width_target()
    {
        // The fixture table's row: "fitToWidth=1,fitToHeight=0 → 1 strip; scale = largest passing
        // integer". Six 108.75 pt columns are 652.5 pt; 75 % inflates the 494.4755905511811 pt body
        // to 659.3 pt and 76 % only to 650.63, so 75 is the answer and 76 is where it stops being.
        SheetPages sheet = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Reached");

        sheet.Setup!.ScalePercent.ShouldBe(PaginationFixtures.ReachedScalePercent);
        sheet.Setup.FitToWidth.ShouldBe(1);
        sheet.Setup.FitToHeight.ShouldBe(0);

        AreaPages area = sheet.Areas.ShouldHaveSingleItem();
        area.ColStrips.ShouldBe([new PageBand(1, 6)]);
        area.Columns.Extent(new PageBand(1, 6)).ShouldBe(652.5, tolerance: 1e-9);

        // Not vacuous, and not off by one: the count is 1 at 75 and 2 at 76, which is what "largest"
        // means here.
        area.Columns.Count(PaginationFixtures.PrintableWidthPt, 75).ShouldBe(1);
        area.Columns.Count(PaginationFixtures.PrintableWidthPt, 76).ShouldBe(2);
    }

    [Fact]
    public void The_unconstrained_height_axis_takes_as_many_bands_as_it_needs()
    {
        // Step 2: "0 means that axis is unconstrained." fitToHeight=0, so step 6 contributes 100 to
        // the min and the sheet is two pages tall at the width's scale — 733.8897637795276 / 0.75 is
        // 978.52 pt, which holds 65 default rows (975) and not 66 (990).
        AreaPages area = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Reached").Areas[0];

        area.RowBands.ShouldBe([new PageBand(1, 65), new PageBand(66, 100)]);
    }

    [Fact]
    public void The_manual_breaks_in_the_file_are_ignored_and_reported_once()
    {
        // Step 3: "Manual page breaks are ignored in fit mode (W3005 info if any existed)." The file
        // states both a row break after row 50 and a column break after column C; honoured they would
        // give three bands and two strips instead of the two and one above.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        ReportWarning ignored = run.Warning(LayoutWarnings.ManualBreaksIgnoredInFitMode);
        ignored.Message.ShouldBe("Manual page breaks ignored (fit-to-page active)");
        ignored.Severity.ShouldBe(WarningSeverity.Info);
        ignored.Location.ShouldBe(ReportLocation.ForSheet("Reached"));

        // Once for the sheet, not once per break and not once per area — and only for the sheet that
        // states one: the second sheet has no breaks to drop.
        run.WarningsOf(LayoutWarnings.ManualBreaksIgnoredInFitMode).Count.ShouldBe(1);
        run.Mentions(Features.F_LAY_Breaks).ShouldBeFalse();

        AreaPages area = LayoutEngineRun.Paginate(run.Parse, "Reached").Areas[0];
        area.RowBands.ShouldNotContain(new PageBand(1, 50));
        area.ColStrips.Count.ShouldBe(1);
    }

    [Fact]
    public void A_target_the_ten_percent_floor_cannot_reach_warns_and_proceeds_at_ten()
    {
        // Step 7: "If at final s either axis still exceeds its limit … emit W3014 and proceed at
        // s = 10." 46 columns are 5002.5 pt against 4944.76 at the floor, and 490 rows are 7350
        // against 7338.9 — each short by exactly one entry, so the sheet comes out 2 × 2.
        SheetPages sheet = LayoutEngineRun.Paginate(LayoutFixtureRun.Read(Fixture), "Unreachable");

        sheet.Setup!.ScalePercent.ShouldBe(10);

        AreaPages area = sheet.Areas.ShouldHaveSingleItem();
        area.ColStrips.ShouldBe([new PageBand(1, 45), new PageBand(46, 46)]);
        area.RowBands.ShouldBe([new PageBand(1, 489), new PageBand(490, 490)]);
    }

    [Fact]
    public void The_unreachable_sheet_reports_the_target_it_missed_and_the_pages_it_emitted()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        ReportWarning unreachable = run.Warning(LayoutWarnings.FitTargetUnreachable);
        unreachable.Message.ShouldBe("Fit-to-page target 1x1 unreachable at 10%; emitting 2x2 pages");
        unreachable.Severity.ShouldBe(WarningSeverity.Warn);
        unreachable.Location.ShouldBe(ReportLocation.ForSheet("Unreachable"));

        // The two counts are the ones the document actually has, so the message and the page map
        // cannot drift apart.
        run.Result.PageMaps.ShouldBe(
        [
            new SheetPageMap(0, "Reached", Printed: true, PageCount: 2),
            new SheetPageMap(1, "Unreachable", Printed: true, PageCount: 4),
        ]);
    }

    [Fact]
    public void The_two_sheets_grade_the_fit_feature_the_two_ways_section_5_3_can_end()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Feature(Features.F_LAY_Fit, FeatureStatus.Rendered).Locations
            .ShouldBe([ReportLocation.ForSheet("Reached")]);

        FeatureEntry missed = run.Feature(Features.F_LAY_Fit, FeatureStatus.Approximated);
        missed.Locations.ShouldBe([ReportLocation.ForSheet("Unreachable")]);
        missed.Detail.ShouldBe(SheetPaginator.FitUnreachableDetail);

        // §5.3 step 1's id belongs to the other branch: neither sheet reads @scale, so neither
        // records F-LAY-scale, and no W3002 is raised for a scale the search chose.
        run.Mentions(Features.F_LAY_Scale).ShouldBeFalse();
        run.WarningsOf(LayoutWarnings.ScaleClamped).ShouldBeEmpty();
    }

    [Fact]
    public void Every_page_carries_the_scale_the_search_settled_on()
    {
        // §5.3's closing paragraph: pagination runs in unscaled sheet space and every coordinate is
        // multiplied by s/100 at emission. PagePlacement.ScaleFactor is that number, and it is the
        // search's answer on both sheets — the seam a content sibling inherits.
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(Fixture);

        LayoutEngineRun.Paginate(parse, "Reached").Pages
            .ShouldAllBe(static page => page.ScaleFactor == 0.75);
        LayoutEngineRun.Paginate(parse, "Unreachable").Pages
            .ShouldAllBe(static page => page.ScaleFactor == 0.1);

        // The block is the strip's sheet-space extent times that factor: 652.5 × 0.75 = 489.375 pt,
        // which is inside the 494.48 pt body — the point of fitting to width.
        PagePlacement first = LayoutEngineRun.Paginate(parse, "Reached").Pages.First();
        first.BlockWidthPt.ShouldBe(489.375, tolerance: 1e-9);
        (first.BlockWidthPt <= PaginationFixtures.PrintableWidthPt).ShouldBeTrue();
    }

    [Fact]
    public void The_fixture_raises_exactly_the_two_warnings_its_two_sheets_owe()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(Fixture);

        run.Parse.ParseReport.Warnings.ShouldBeEmpty();

        // Severity-descending, which is ReportBuilder's order and not the order §5.3 raised them in:
        // the warn from sheet 2 sorts above the info from sheet 1. Less FS-06 §3's metric
        // substitution, which every LAY fixture's Calibri raises once now that §8 resolves fonts.
        run.WarningsBeyondMetricSubstitution.Select(static warning => warning.Code)
            .ShouldBe([LayoutWarnings.FitTargetUnreachable, LayoutWarnings.ManualBreaksIgnoredInFitMode]);
        run.Result.Ir.Pages.Count.ShouldBe(6);
    }

    [Fact]
    public void Two_deterministic_runs_of_the_fixture_produce_the_same_IR_and_the_same_report()
    {
        // FS-00 §3 R4 over the search: it is the one thing in §5 that iterates, and an answer that
        // depended on anything but (model, options) would show as a different scale — which is a
        // different page count, a different block width and a different byte in every page. Run
        // under LayoutEngineRun.Options, whose Deterministic flag is the one FS-08 §3 records.
        LayoutEngineRun.Options.Deterministic.ShouldBeTrue();

        LayoutEngineRunResult first = LayoutEngineRun.Layout(Fixture);
        LayoutEngineRunResult second = LayoutEngineRun.Layout(Fixture);

        second.Canonical.ShouldBe(first.Canonical);
        CompatibilityReportSerializer.ToJson(second.Report).ShouldBe(CompatibilityReportSerializer.ToJson(first.Report));

        // Not vacuous: the bytes really are the fit search's, and the committed golden agrees.
        first.Canonical.ShouldBe(File.ReadAllBytes(LayoutEngineRun.GoldenPath(Fixture)));
    }
}
