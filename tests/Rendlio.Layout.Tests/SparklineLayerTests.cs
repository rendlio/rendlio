using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §9.6 — what a sheet's sparklines contribute to the compat report, and which of them are
/// drawn — asserted against <c>spec/fixtures/CF/sparkline-unsupported</c> and its three siblings.
/// </summary>
public sealed class SparklineLayerTests
{
    [Fact]
    public void Every_drawn_sparkline_is_reported_approximated_and_never_rendered()
    {
        // §9.6: "Status is approximated for every sparkline this module draws … It is not rendered,
        // because 'faithful per the FS rule' would claim a calibration no run has performed."
        // Asserting the ABSENCE of `rendered` is the half that matters: the day Open 38 is settled
        // this row is what has to be revisited, and a test that only checked for `approximated`
        // would let a premature promotion through.
        foreach (string fixture in Drawable)
        {
            IReadOnlyList<FeatureEntry> entries = Report(fixture);
            entries.ShouldNotBeEmpty(fixture);
            entries.ShouldAllBe(entry => entry.Status == FeatureStatus.Approximated);
        }
    }

    [Fact]
    public void The_occurrence_count_is_the_number_of_sparklines_and_not_of_groups()
    {
        // §9.6's cadence. CF/sparkline-line has four GROUPS and five SPARKLINES — the last group
        // holds two — so a layer that counted groups would be short by exactly one, which is the
        // kind of off-by-one a single-sparkline fixture cannot catch.
        FeatureEntry entry = Report(CfFixtureNames.SparklineLine).ShouldHaveSingleItem();
        entry.Id.ShouldBe(Features.F_CF_SparklineLine);
        entry.Count.ShouldBe(5);

        // And the locations are the host cells, one each, so a reader can find them.
        entry.Locations.Select(static location => location.Ref).ShouldBe(["H1", "H2", "H3", "H4", "H5"]);
        entry.Locations.ShouldAllBe(location => location.Sheet == "Line");
    }

    [Fact]
    public void A_groups_type_decides_which_of_the_three_features_the_occurrence_lands_under()
    {
        // §9.6's table. Three ids, and the point of having three rather than one is that a report
        // reader can tell which KIND of sparkline a file leans on.
        Report(CfFixtureNames.SparklineLine).ShouldHaveSingleItem().Id.ShouldBe(Features.F_CF_SparklineLine);
        Report(CfFixtureNames.SparklineColumn).ShouldHaveSingleItem().Id.ShouldBe(Features.F_CF_SparklineColumn);
        Report(CfFixtureNames.SparklineWinLoss).ShouldHaveSingleItem().Id.ShouldBe(Features.F_CF_SparklineWinloss);
    }

    [Fact]
    public void The_refusals_are_unsupported_and_the_sparkline_beside_them_is_still_drawn()
    {
        // §9.6's two unsupported causes over CF/sparkline-unsupported's five groups, and the control
        // that makes the refusals per-sparkline rather than per-sheet.
        IReadOnlyList<FeatureEntry> entries = Report(CfFixtureNames.SparklineUnsupported);

        FeatureEntry drawn = entries.Single(static entry =>
            entry.Id == Features.F_CF_SparklineLine && entry.Status == FeatureStatus.Approximated);
        drawn.Count.ShouldBe(1);
        drawn.Locations.ShouldHaveSingleItem().Ref.ShouldBe("H1");

        // H2 (a defined name), H3 (a sheet the workbook does not hold) and H4 (@rightToLeft) are all
        // line groups; H5 is the column group that states three unread options at once.
        FeatureEntry refusedLines = entries.Single(static entry =>
            entry.Id == Features.F_CF_SparklineLine && entry.Status == FeatureStatus.Unsupported);
        refusedLines.Count.ShouldBe(3);
        refusedLines.Locations.Select(static location => location.Ref).ShouldBe(["H2", "H3", "H4"]);

        FeatureEntry refusedColumn = entries.Single(static entry =>
            entry.Id == Features.F_CF_SparklineColumn && entry.Status == FeatureStatus.Unsupported);
        refusedColumn.Count.ShouldBe(1);
        refusedColumn.Locations.ShouldHaveSingleItem().Ref.ShouldBe("H5");
    }

    [Fact]
    public void Only_the_drawable_sparklines_come_back_from_the_plan()
    {
        // The other half of the same decision: a refused sparkline is reported and NOT handed to the
        // paint site. SparklineCell's own remarks turn on this — a paint site holding one never
        // re-decides whether to draw it.
        IReadOnlyList<SparklineCell> plan = Plan(CfFixtureNames.SparklineUnsupported);
        plan.ShouldHaveSingleItem().Host.ToA1().ShouldBe("H1");
    }

    [Fact]
    public void An_unread_option_is_reported_before_the_range_is_even_resolved()
    {
        // The order §9.6's implementation states, asserted where it is visible. A group that states
        // an unread option is refused whatever its xm:f resolves to, so a group with BOTH faults
        // must report the option and not the range — reporting the range would name a cause the
        // reader could fix without changing the outcome.
        //
        // On its own sheet, deliberately. FS-09 keeps the FIRST non-null detail per (feature,
        // status) aggregate, so on CF/sparkline-unsupported — where three line sparklines are
        // refused for two different causes — the aggregate's detail is whichever the walk reached
        // first, and no assertion over it could tell the two orders apart.
        Sheet sheet = SheetWith(
            CfSheet.OfNumbers(("A1", 1d)),
            Line(new Sparkline(new CellRef(1, 8), null, null, "SparkRange")) with
            {
                StatesUnreadOptions = true,
            });

        var builder = new ReportBuilder(CfRun.Messages);
        SparklineLayer.Plan(sheet, [sheet], builder).ShouldBeEmpty();

        FeatureEntry refused = Sparklines(CfRun.Seal(builder)).ShouldHaveSingleItem();
        refused.Status.ShouldBe(FeatureStatus.Unsupported);
        refused.Detail.ShouldBe(SparklineLayer.UnreadOptionsDetail);
    }

    [Fact]
    public void No_W25xx_warning_is_raised_for_a_sparkline()
    {
        // §9.6: "No W25xx code is raised by this section." Every code in FS-04's table is a
        // statement about a conditional-formatting RULE, and a sparkline is not one — the three
        // feature rows carry the whole of what the report owes a reader here.
        foreach (string fixture in All)
        {
            CfRunResult run = CfRun.Of(fixture);
            SparklineLayer.Plan(run.Sheet, [run.Sheet], run.Builder);
            CfRun.Seal(run.Builder).Warnings.ShouldBeEmpty(fixture);
        }
    }

    [Fact]
    public void A_sparkline_whose_every_value_is_empty_is_still_reported_and_draws_nothing()
    {
        // §9.3's last sentence, which is a reporting rule and not a geometry one: the reader learns
        // the file states a sparkline and the page shows none. Built here rather than committed —
        // a whole workbook whose only purpose is an empty range would be bytes for one sentence.
        Sheet sheet = SheetWith(
            CfSheet.OfNumbers(("Z1", 1d)),
            new SparklineGroup(
                SparklineType.Line,
                SparklineGroup.DefaultLineWeightPt,
                SparklineEmptyCells.Gap,
                ShowMarkers: false,
                ShowHigh: false,
                ShowLow: false,
                ShowFirst: false,
                ShowLast: false,
                ShowNegative: false,
                DisplayXAxis: false,
                StatesUnreadOptions: false,
                SparklineColors.None,
                [new Sparkline(new CellRef(1, 8), null, Range(1, 1, 1, 6), "A1:F1")]));

        var builder = new ReportBuilder(CfRun.Messages);
        SparklineCell cell = SparklineLayer.Plan(sheet, [sheet], builder).ShouldHaveSingleItem();

        FeatureEntry entry = Sparklines(CfRun.Seal(builder)).ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Count.ShouldBe(1);

        SparklinePlot.Build(cell.Group, cell.Values, new IrRect(0d, 0d, 100d, 50d)).ShouldBeEmpty();
    }

    [Fact]
    public void An_unqualified_reference_reads_the_sparklines_own_sheet()
    {
        // §9.1: "`A1:F1` with no qualifier, meaning the sparkline's own sheet." Asserted through the
        // values that come back rather than through the parse, which SparklineFormulaTests owns.
        Sheet sheet = SheetWith(
            CfSheet.OfNumbers(("A1", 10d), ("B1", 20d), ("C1", 30d)),
            Line(new Sparkline(new CellRef(1, 8), null, Range(1, 1, 1, 3), "A1:C1")));

        SparklineLayer.Plan(sheet, [sheet], new ReportBuilder(CfRun.Messages))
            .ShouldHaveSingleItem()
            .Values
            .ShouldBe([10d, 20d, 30d]);
    }

    [Fact]
    public void Only_a_number_contributes_a_point_and_every_other_value_class_is_empty()
    {
        // §9.3's classification, which is deliberately not a coercion: a boolean read as 1 or a
        // numeric string read as its digits would be this module inventing one the section does not
        // state. The nulls here are what @displayEmptyCellsAs then decides the meaning of.
        Sheet source = CfSheet.Of(
            ("A1", new CellValue.Number(7d)),
            ("B1", new CellValue.Text(RichText.Plain("12"))),
            ("C1", new CellValue.Boolean(true)),
            ("D1", new CellValue.Error(CellError.Div0)),
            ("F1", new CellValue.Number(-2d)));

        Sheet sheet = SheetWith(source, Line(new Sparkline(new CellRef(1, 8), null, Range(1, 1, 1, 6), "A1:F1")));

        SparklineLayer.Plan(sheet, [sheet], new ReportBuilder(CfRun.Messages))
            .ShouldHaveSingleItem()
            .Values
            .ShouldBe([7d, null, null, null, null, -2d]);
    }

    [Fact]
    public void A_qualified_reference_to_a_sheet_the_workbook_does_not_hold_is_unsupported()
    {
        // §9.3's own refusal, told apart from an empty range: `Absent!A1:F1` names cells that cannot
        // exist, where `A1:F1` over six blank cells names cells that do. Reading the first as the
        // second would draw an empty sparkline for a reference nothing in the file supports.
        Sheet sheet = SheetWith(
            CfSheet.OfNumbers(("A1", 1d)),
            Line(new Sparkline(new CellRef(1, 8), "Absent", Range(1, 1, 1, 6), "Absent!A1:F1")));

        var builder = new ReportBuilder(CfRun.Messages);
        SparklineLayer.Plan(sheet, [sheet], builder).ShouldBeEmpty();

        FeatureEntry entry = Sparklines(CfRun.Seal(builder)).ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Unsupported);
        entry.Detail.ShouldBe(SparklineLayer.UnresolvedRangeDetail);

        // And a sheet by that name in the workbook makes the same sparkline drawable, which is what
        // proves the refusal is the lookup's and not the parse's.
        Sheet named = CfSheet.OfNumbers(("A1", 5d)) with { Name = "Absent" };
        SparklineLayer.Plan(sheet, [sheet, named], new ReportBuilder(CfRun.Messages))
            .ShouldHaveSingleItem()
            .Values
            .ShouldBe([5d, null, null, null, null, null]);
    }

    [Fact]
    public void A_block_of_cells_is_no_sparklines_range()
    {
        // Excel does not open a workbook that states one, and takes a whole column.
        Sheet sheet = SheetWith(
            CfSheet.OfNumbers(("A1", 1d)),
            Line(new Sparkline(new CellRef(1, 8), null, Range(1, 1, 3, 4), "A1:D3")));
        var builder = new ReportBuilder(CfRun.Messages);

        SparklineLayer.Plan(sheet, [sheet], builder).ShouldBeEmpty();
        Sparklines(CfRun.Seal(builder)).ShouldHaveSingleItem().Detail.ShouldBe(SparklineLayer.BlockRangeDetail);
    }

    [Fact]
    public void The_sparklines_of_a_sheet_read_no_more_cells_than_a_column_has()
    {
        // Three ranges of 500,000 cells: the first two are read and the third is not, and a row still fits.
        Sheet sheet = SheetWith(
            CfSheet.OfNumbers(("A1", 1d)),
            Line(
                new Sparkline(new CellRef(1, 8), null, Range(1, 1, 500_000, 1), "A1:A500000"),
                new Sparkline(new CellRef(2, 8), null, Range(1, 2, 500_000, 2), "B1:B500000"),
                new Sparkline(new CellRef(3, 8), null, Range(1, 3, 500_000, 3), "C1:C500000"),
                new Sparkline(new CellRef(4, 8), null, Range(1, 1, 1, 20), "A1:T1")));
        var builder = new ReportBuilder(CfRun.Messages);

        IReadOnlyList<SparklineCell> drawn = SparklineLayer.Plan(sheet, [sheet], builder);

        drawn.Select(static cell => cell.Host.Row1).ShouldBe([1, 2, 4]);
        drawn.Sum(static cell => cell.Values.Count).ShouldBe(1_000_020);
        FeatureEntry refused = Sparklines(CfRun.Seal(builder)).Single(static entry => entry.Status == FeatureStatus.Unsupported);
        refused.Detail.ShouldBe(SparklineLayer.TooManyCellsDetail);
        refused.Count.ShouldBe(1);
    }

    [Fact]
    public void Classify_reports_exactly_what_Plan_reports_and_hands_nothing_back()
    {
        // The one member of this front a project outside Rendlio.Layout can reach — FS-09 §5's
        // diagnose pipeline calls it per sheet — so what it is worth asserting about it is the
        // property FS-09 §4's ladder rests on: it is Plan with the plan dropped, and not a second,
        // narrower reading of §9.6. A member that filtered, deduplicated or re-graded on the way
        // past would leave the two verbs disagreeing about one file exactly as the absent call did,
        // and would do it while every assertion above this one still passed, since every one of
        // them drives Plan.
        //
        // Measured over all four committed fixtures rather than one, because the two statuses and
        // the three ids are what a re-grading could move and no single fixture carries them all.
        foreach (string fixture in All)
        {
            CfRunResult planned = CfRun.Of(fixture);
            SparklineLayer.Plan(planned.Sheet, [planned.Sheet], planned.Builder);
            IReadOnlyList<FeatureEntry> expected = Sparklines(planned.Resealed());

            CfRunResult classified = CfRun.Of(fixture);
            SparklineLayer.Classify(classified.Sheet, [classified.Sheet], classified.Builder);
            IReadOnlyList<FeatureEntry> actual = Sparklines(classified.Resealed());

            expected.ShouldNotBeEmpty(fixture);
            actual.Count.ShouldBe(expected.Count, fixture);

            for (int index = 0; index < expected.Count; index++)
            {
                actual[index].Id.ShouldBe(expected[index].Id, fixture);
                actual[index].Status.ShouldBe(expected[index].Status, fixture);
                actual[index].Count.ShouldBe(expected[index].Count, fixture);
                actual[index].Detail.ShouldBe(expected[index].Detail, fixture);
                actual[index].Locations.Select(Where).ShouldBe(expected[index].Locations.Select(Where), fixture);
            }
        }

        static string Where(ReportLocation location) => location.Sheet + "!" + location.Ref;
    }

    [Fact]
    public void Classify_refuses_null_arguments()
    {
        // Through Plan's own guards rather than a second set: the member adds no argument of its
        // own, so a copy of the checks here would be a second thing to keep in step.
        Sheet sheet = CfSheet.OfNumbers(("A1", 1d));

        Should.Throw<ArgumentNullException>(
            () => SparklineLayer.Classify(null!, [sheet], new ReportBuilder(CfRun.Messages)));
        Should.Throw<ArgumentNullException>(
            () => SparklineLayer.Classify(sheet, null!, new ReportBuilder(CfRun.Messages)));
        Should.Throw<ArgumentNullException>(
            () => SparklineLayer.Classify(sheet, [sheet], null!));
    }

    [Fact]
    public void Reporting_a_type_outside_the_three_is_an_argument_error()
    {
        // The default arm of §9.6's dispatch. It is unreachable through the reader — SparklineType
        // has three values and the parse maps an unknown @type to `line` with W2010 — so this pins
        // that a fourth value added later fails loudly rather than reporting under `line`.
        Should.Throw<ArgumentOutOfRangeException>(static () => SparklineLayer.Report(
            new ReportBuilder(CfRun.Messages),
            (SparklineType)42,
            FeatureStatus.Approximated,
            ReportLocation.ForCell("S", "A1"),
            "detail"));
    }

    private static IReadOnlyList<string> Drawable =>
        [CfFixtureNames.SparklineLine, CfFixtureNames.SparklineColumn, CfFixtureNames.SparklineWinLoss];

    private static IReadOnlyList<string> All => [.. Drawable, CfFixtureNames.SparklineUnsupported];

    private static SparklineGroup Line(params Sparkline[] sparklines) => new(
        SparklineType.Line,
        SparklineGroup.DefaultLineWeightPt,
        SparklineEmptyCells.Gap,
        ShowMarkers: false,
        ShowHigh: false,
        ShowLow: false,
        ShowFirst: false,
        ShowLast: false,
        ShowNegative: false,
        DisplayXAxis: false,
        StatesUnreadOptions: false,
        SparklineColors.None,
        sparklines);

    private static Sheet SheetWith(Sheet source, params SparklineGroup[] groups) =>
        source with { SparklineGroups = groups };

    private static CellRange Range(int fromRow, int fromColumn, int toRow, int toColumn) =>
        new(new CellRef(fromRow, fromColumn), new CellRef(toRow, toColumn));

    private static IReadOnlyList<SparklineCell> Plan(string fixture)
    {
        CfRunResult run = CfRun.Of(fixture);
        return SparklineLayer.Plan(run.Sheet, [run.Sheet], run.Builder);
    }

    private static IReadOnlyList<FeatureEntry> Report(string fixture)
    {
        CfRunResult run = CfRun.Of(fixture);
        SparklineLayer.Plan(run.Sheet, [run.Sheet], run.Builder);
        return Sparklines(run.Resealed());
    }

    /// <summary>The report's §9.6 entries, by the three ids §9.6's table names.</summary>
    /// <remarks>
    /// The ids are matched one by one rather than by a shared prefix, and the prefix is not written
    /// down anywhere in this file: <c>gen-features validate</c> scans source — comments included —
    /// for anything shaped like a feature id, and REG001 refuses a truncated one because no such id
    /// is registered. Naming the three constants also keeps the filter honest: it cannot silently
    /// start matching a fourth.
    /// </remarks>
    private static IReadOnlyList<FeatureEntry> Sparklines(CompatibilityReport report) =>
    [
        .. report.Features.Where(static entry =>
            entry.Id == Features.F_CF_SparklineLine
            || entry.Id == Features.F_CF_SparklineColumn
            || entry.Id == Features.F_CF_SparklineWinloss),
    ];
}
