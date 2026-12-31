using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §11's pie row — F1 to F7 — and the shared S-rows a pie can be held to, over
/// <c>CHT/pie-firstsliceang</c>'s three charts, read off a whole conversion.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every expectation is the README's arithmetic</b>, transcribed into
/// <see cref="ChartFixtureExpectations"/>; nothing here reads a number back from the engine and calls
/// it right. The golden pins every coordinate; these rows say which of §3.3's sentences produced it.
/// </para>
/// <para>
/// <b>Tolerances are §11's own</b>: positions ± 0.5 pt, angles ± 0.1°, colours exact. The golden is
/// the byte-exact half (<see cref="ChartRenderFixtureTests"/>).
/// </para>
/// </remarks>
public sealed class ChartPieFixtureTests
{
    private const double PositionTolerance = 0.5;
    private const double AngleTolerance = 0.1;

    /// <summary>The sheets, in workbook order — one chart and one page each.</summary>
    private const int Angles = 0;
    private const int Signs = 1;
    private const int Whole = 2;

    /// <summary>§11 pie F1: each slice sweeps <c>|v|/sum × 360°</c>, and the sweeps sum to 360°.</summary>
    [Fact]
    public void F1_every_sweep_is_its_share_of_the_turn_and_the_sweeps_make_a_full_turn()
    {
        ChartConversion run = Run();

        IReadOnlyList<Wedge> angles = Wedges(run, Angles);
        angles.Select(static wedge => wedge.Sweep).ShouldBe([144.0, 72.0, 90.0, 54.0], AngleTolerance);
        angles.Sum(static wedge => wedge.Sweep).ShouldBe(360.0, AngleTolerance);

        IReadOnlyList<Wedge> signs = Wedges(run, Signs);
        signs.Select(static wedge => wedge.Sweep).ShouldBe([108.0, 72.0, 180.0], AngleTolerance);
        signs.Sum(static wedge => wedge.Sweep).ShouldBe(360.0, AngleTolerance);
    }

    /// <summary>
    /// §11 pie F2: the first slice starts at <c>c:firstSliceAng</c>, clockwise from 12 o'clock — and
    /// at 0 when the element is absent.
    /// </summary>
    [Fact]
    public void F2_the_first_slice_starts_at_firstSliceAng_and_at_twelve_oclock_without_it()
    {
        ChartConversion run = Run();

        Wedges(run, Angles)[0].From.ShouldBe(90.0, AngleTolerance, "c:firstSliceAng val=\"90\" is 3 o'clock");
        Wedges(run, Signs)[0].From.ShouldBe(0.0, AngleTolerance, "no c:firstSliceAng: §3.3's default 0");
        Wedges(run, Whole)[0].From.ShouldBe(0.0, AngleTolerance, "c:firstSliceAng val=\"0\"");
    }

    /// <summary>§11 pie F3: slices are drawn clockwise in point order, each starting where the last ended.</summary>
    [Fact]
    public void F3_slices_run_clockwise_in_point_order_and_share_their_edges()
    {
        IReadOnlyList<Wedge> wedges = Wedges(Run(), Angles);

        for (int at = 0; at < wedges.Count; at++)
        {
            wedges[at].From.ShouldBe(ChartFixtureExpectations.PieAngleBoundaries[at], AngleTolerance);
            wedges[at].To.ShouldBe(ChartFixtureExpectations.PieAngleBoundaries[at + 1], AngleTolerance);
            wedges[at].Segments.ShouldBe(ChartFixtureExpectations.PieAngleSegments[at], $"slice {at}");

            // The slice that is moved out takes its edges with it.
            if (at > 0 && at != ChartFixtureExpectations.PieAngleExploded && at - 1 != ChartFixtureExpectations.PieAngleExploded)
            {
                // The running boundary is shared to the last bit, not merely to a tolerance.
                wedges[at].Start.ShouldBe(wedges[at - 1].End, $"slice {at} starts where slice {at - 1} ends");
            }
        }

        // And the last ends where the first began: 450° is 90°.
        wedges[^1].End.ShouldBe(wedges[0].Start);
    }

    /// <summary>
    /// §11 pie F4: §7's per-point cycle, with the two <c>c:dPt</c> fills in place of the cycle at
    /// their points — and the same colours on the legend's samples, in point order.
    /// </summary>
    [Fact]
    public void F4_slices_take_the_per_point_cycle_unless_their_dPt_says_otherwise()
    {
        ChartConversion run = Run();

        Wedges(run, Angles).Select(static wedge => wedge.Rgba)
            .ShouldBe(ChartFixtureExpectations.PieAngleColours.Select(static colour => colour.Value));

        // §9: one entry per CATEGORY for a pie, in point order, swatch = point colour — a right-hand
        // column, so top to bottom.
        Samples(run, Angles)
            .OrderBy(static sample => sample.Rect.Y)
            .Select(static sample => sample.Rgba)
            .ShouldBe(ChartFixtureExpectations.PieAngleColours.Select(static colour => colour.Value));

        foreach (string category in ChartFixtureExpectations.PieAngleCategories)
        {
            // Twice: the sheet's own grid names the category too, and the legend's is the other.
            run.Page(Angles).OfType<IrTextOp>()
                .Count(op => string.Equals(op.Unicode, category, StringComparison.Ordinal))
                .ShouldBe(2, category);
        }
    }

    /// <summary>§11 pie F5: a second series is skipped whole, and W4006 counts it.</summary>
    [Fact]
    public void F5_the_extra_series_is_skipped_and_W4006_says_how_many()
    {
        ChartConversion run = Run();

        ReportWarning warning = run.All(ChartWarnings.PieExtraSeriesSkipped).ShouldHaveSingleItem();
        warning.Message.ShouldBe("Pie chart has 1 extra series; only the first rendered");
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Location?.Sheet.ShouldBe("Signs");

        // Three slices, all of the first series — the second's five tens would have been five.
        Wedges(run, Signs).Count.ShouldBe(3);
    }

    /// <summary>
    /// §11 pie F6: a negative value plots at its magnitude and raises nothing; a zero and a
    /// non-numeric point draw no slice, keep their colour slots and raise W4008 each.
    /// </summary>
    [Fact]
    public void F6_a_negative_plots_at_its_magnitude_and_a_zero_and_an_error_keep_their_slots()
    {
        ChartConversion run = Run();

        IReadOnlyList<ReportWarning> skipped = run.All(ChartWarnings.PieValueSkipped);
        skipped.Select(static warning => warning.Message).ShouldBe(
        [
            "Pie value at idx 2 zero or non-numeric; slice skipped",
            "Pie value at idx 3 zero or non-numeric; slice skipped",
        ]);

        // Beta's −20 is the second slice, at 72° — |−20| of 100. Had it been skipped the sum would be
        // 80 and Alpha alone would sweep 135°.
        IReadOnlyList<Wedge> wedges = Wedges(run, Signs);
        wedges[1].Sweep.ShouldBe(72.0, AngleTolerance);

        // The slot is consumed: Epsilon is point 4 and takes accent 5, not the accent 3 a cycle over
        // the drawn slices would have given it.
        wedges.Select(static wedge => wedge.Rgba)
            .ShouldBe(ChartFixtureExpectations.PieSignSliceColours.Select(static colour => colour.Value));

        // And the legend still lists all five categories, the two with no slice in their own slots'
        // colours — a bottom legend, so left to right.
        Samples(run, Signs)
            .OrderBy(static sample => sample.Rect.X)
            .Select(static sample => sample.Rgba)
            .ShouldBe(ChartFixtureExpectations.Accents.Take(5).Select(static colour => colour.Value));
    }

    /// <summary>
    /// §11 pie F7: the centre is the plot rectangle's and the radius is <c>min(W, H)/2</c>.
    /// </summary>
    [Fact]
    public void F7_the_radius_and_the_centre_are_section_3_3s()
    {
        ChartConversion run = Run();

        // Chart C has no title and no legend: the plot is the inner rect, and every number is the
        // frame's.
        Wedge whole = Wedges(run, Whole).ShouldHaveSingleItem();
        whole.CentreX.ShouldBe(ChartFixtureExpectations.PieWholeCentre.X, PositionTolerance);
        whole.CentreY.ShouldBe(ChartFixtureExpectations.PieWholeCentre.Y, PositionTolerance);
        whole.Radius.ShouldBe(ChartFixtureExpectations.PieWholeRadius, PositionTolerance);

        // Chart B's bottom legend takes one row's reserve off the bottom.
        Wedge sign = Wedges(run, Signs)[0];
        sign.CentreX.ShouldBe(ChartFixtureExpectations.PieSignCentre.X, PositionTolerance);
        sign.CentreY.ShouldBe(ChartFixtureExpectations.PieSignCentre.Y, PositionTolerance);
        sign.Radius.ShouldBe(ChartFixtureExpectations.PieSignRadius, PositionTolerance);

        // Chart A's title band takes its top and its right legend its width. The plot is still wider
        // than it is tall, so the radius is the height's; the centre's x is the legend's business, and
        // is read off the plot's own clip rectangle rather than off a measured string.
        Wedge angle = Wedges(run, Angles)[0];
        angle.Radius.ShouldBe(ChartFixtureExpectations.PieAngleRadius, PositionTolerance);
        angle.CentreY.ShouldBe(
            ChartFixtureExpectations.PieAnglePlotTop + (ChartFixtureExpectations.PieAnglePlotHeight / 2.0),
            PositionTolerance);

        IrRect plot = run.Page(Angles).OfType<IrClipRectOp>()
            .Select(static op => op.Rect)
            .Where(static rect => Math.Abs(rect.Y - ChartFixtureExpectations.PieAnglePlotTop) < 0.001)
            .ToList()
            .ShouldHaveSingleItem("§4 step 7's clip to the plot rectangle");
        plot.H.ShouldBe(ChartFixtureExpectations.PieAnglePlotHeight, 0.001);
        angle.CentreX.ShouldBe(plot.X + (plot.W / 2.0), PositionTolerance);
    }

    /// <summary>
    /// The full-circle path the README states: a 360° slice is four quarter-turns that start and end
    /// on the same point, after §3.3's radius from the centre.
    /// </summary>
    [Fact]
    public void A_pie_of_one_value_is_four_quarter_turns_closing_on_its_start()
    {
        IrFillPathOp path = WedgeOps(Run(), Whole).ShouldHaveSingleItem();

        path.Path.Select(static segment => segment.Cmd).ShouldBe(['M', 'L', 'C', 'C', 'C', 'C', 'Z']);
        path.Path[1].Args.ShouldBe(path.Path[5].Args[4..6], "the fourth segment ends on the arc start");
        path.Rgba.ShouldBe(ChartFixtureExpectations.Accents[0].Value);
    }

    /// <summary>
    /// §3.3's explosion, chart A's per-point <c>c:explosion</c>: that slice alone moves out along its middle, a
    /// quarter of the radius — or as far as the chart's edge lets it — and the others stay round one centre.
    /// </summary>
    [Fact]
    public void The_exploded_point_moves_out_alone()
    {
        ChartConversion run = Run();

        IReadOnlyList<Wedge> wedges = Wedges(run, Angles);
        int exploded = ChartFixtureExpectations.PieAngleExploded;
        for (int at = 0; at < wedges.Count; at++)
        {
            wedges[at].Radius.ShouldBe(wedges[0].Radius, 1e-3);
            if (at != exploded && at != 0)
            {
                wedges[at].CentreX.ShouldBe(wedges[0].CentreX, 1e-9);
                wedges[at].CentreY.ShouldBe(wedges[0].CentreY, 1e-9);
            }
        }

        double middle = (ChartFixtureExpectations.PieAngleBoundaries[exploded] + (wedges[exploded].Sweep / 2.0)) * Math.PI / 180.0;
        double moved = Math.Sqrt(Math.Pow(wedges[exploded].CentreX - wedges[0].CentreX, 2) + Math.Pow(wedges[exploded].CentreY - wedges[0].CentreY, 2));
        moved.ShouldBe(ChartFixtureExpectations.PieAngleExplosion, PositionTolerance);
        (wedges[exploded].CentreX - wedges[0].CentreX).ShouldBe(moved * Math.Sin(middle), 0.01);
        (wedges[exploded].CentreY - wedges[0].CentreY).ShouldBe(-moved * Math.Cos(middle), 0.01);
    }

    /// <summary>
    /// The report the README states: the pie and everything it draws is <c>rendered</c>, which a
    /// convert report leaves out; what is left is the three warnings.
    /// </summary>
    [Fact]
    public void The_convert_report_carries_the_three_pie_warnings_and_nothing_else_of_the_charts()
    {
        ChartConversion run = Run();

        run.Report.Features.ShouldNotContain(static entry => entry.Id.StartsWith("F-CHT-", StringComparison.Ordinal));
        run.Report.Warnings
            .Where(static warning => warning.Code.StartsWith("W40", StringComparison.Ordinal))
            .Select(static warning => warning.Code)
            .Order(StringComparer.Ordinal)
            .ShouldBe(
            [
                ChartWarnings.PieExtraSeriesSkipped,
                ChartWarnings.PieValueSkipped,
                ChartWarnings.PieValueSkipped,
            ]);

        // No W4021: all three parts are drawn, so §12's sentence is written for none of them.
        run.All(ChartWarnings.ChartNotRendered).ShouldBeEmpty();
        run.Report.Result.ExitCode.ShouldBe(
            1,
            "nothing is unsupported, and W4006 and W4008 are warn-level — FS-09 §4's `warnings` rung");
    }

    /// <summary>§11 S2 on a pie: the title is drawn at 18 pt.</summary>
    [Fact]
    public void S2_the_pie_title_is_drawn_at_section_7s_size()
    {
        IrTextOp title = Run().Page(Angles).OfType<IrTextOp>()
            .Where(static op => string.Equals(op.Unicode, ChartFixtureExpectations.PieAngleTitle, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

        title.SizePt.ShouldBe(ChartFixtureExpectations.TitleSizePt);
        title.Rgba.ShouldBe(ChartFixtureExpectations.TextColor.Value);
    }

    private static ChartConversion Run() => ChartConversionRun.Convert(ChartRenderFixtures.PieFirstSliceAng);

    /// <summary>
    /// The pie's wedges on one page: §3.3's path — one move to the centre, one line to the arc,
    /// cubics, a close — which no other fill on the page has.
    /// </summary>
    private static List<IrFillPathOp> WedgeOps(ChartConversion run, int page) =>
    [
        .. run.Page(page).OfType<IrFillPathOp>().Where(static op =>
            op.Path.Count >= 4
            && op.Path[0].Cmd == 'M'
            && op.Path[1].Cmd == 'L'
            && op.Path[^1].Cmd == 'Z'
            && op.Path.Skip(2).Take(op.Path.Count - 3).All(static segment => segment.Cmd == 'C')),
    ];

    private static IReadOnlyList<Wedge> Wedges(ChartConversion run, int page) =>
        [.. WedgeOps(run, page).Select(Wedge.Of)];

    /// <summary>§9's legend samples on one page.</summary>
    private static List<IrFillRectOp> Samples(ChartConversion run, int page) =>
    [
        .. run.Page(page).OfType<IrFillRectOp>().Where(static op =>
            Math.Abs(op.Rect.W - ChartFixtureExpectations.LegendSamplePt) < 0.001
            && Math.Abs(op.Rect.H - ChartFixtureExpectations.LegendSamplePt) < 0.001),
    ];

    /// <summary>One wedge, read back into §3.3's terms.</summary>
    private sealed record Wedge(
        double CentreX,
        double CentreY,
        double Radius,
        double From,
        double To,
        double Sweep,
        int Segments,
        double[] Start,
        double[] End,
        uint Rgba)
    {
        internal static Wedge Of(IrFillPathOp op)
        {
            double[] centre = op.Path[0].Args;
            double[] start = op.Path[1].Args;
            double[] end = op.Path[^2].Args[4..6];

            double from = Angle(centre, start);
            double to = Angle(centre, end);

            // A sweep is measured along the arc, so a slice that crosses 12 o'clock — or is the whole
            // turn — is not read as a negative or a zero.
            double sweep = 0.0;
            double at = from;
            for (int segment = 2; segment < op.Path.Count - 1; segment++)
            {
                double next = Angle(centre, op.Path[segment].Args[4..6]);
                double step = next - at;
                sweep += step <= 0.0 ? step + 360.0 : step;
                at = next;
            }

            return new Wedge(
                centre[0],
                centre[1],
                Distance(centre, start),
                from,
                to,
                sweep,
                op.Path.Count - 3,
                start,
                end,
                op.Rgba);
        }

        /// <summary>Clockwise from 12 o'clock, in degrees, in a y-down frame — FS-00 §6.</summary>
        private static double Angle(double[] centre, double[] point)
        {
            double degrees = Math.Atan2(point[0] - centre[0], centre[1] - point[1]) * 180.0 / Math.PI;
            return degrees < -1e-9 ? degrees + 360.0 : Math.Max(0.0, degrees);
        }

        private static double Distance(double[] a, double[] b) =>
            Math.Sqrt(((b[0] - a[0]) * (b[0] - a[0])) + ((b[1] - a[1]) * (b[1] - a[1])));
    }
}
