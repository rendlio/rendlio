using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §9.4's zero-span axis — what a sparkline whose points are all equal draws — against the
/// six cells the probe measured for it
/// (the unpublished oracle-probe record FS-04-sparklines §4.4).
/// </summary>
/// <remarks>
/// <para><b>Why this is not in <see cref="SparklineFixtureTests"/>.</b> No committed workbook holds
/// a flat row — <c>CF/sparkline-*</c>'s rows all vary — so these build the group in code. The plot
/// box and the tolerance are that suite's, so a number here is checkable against one there.</para>
/// <para><b>Every expectation is a measurement, not an arithmetic identity.</b> The rule §9.4 used
/// to state, <c>hi = lo + 1</c>, satisfies "no division by zero" just as well and is wrong on three
/// of these six: it puts a constant positive column at the 1.08 pt floor where Excel draws the full
/// height, and a constant positive line at the plot's bottom and a constant zero line at its bottom
/// where Excel draws them at the top and at the middle. So each case below names what the old rule
/// predicted, and a regression to it fails at least three of these.</para>
/// </remarks>
public sealed class SparklineFlatDataTests
{
    private static readonly IrRect Box = new(0d, 0d, 100d, 50d);

    private const double PlotY = SparklineBox.TopInsetPt;
    private const double PlotH = 50d - SparklineBox.TopInsetPt - SparklineBox.BottomInsetPt;
    private const double Tolerance = 0.005;

    [Theory]
    [InlineData(30d)]
    [InlineData(-30d)]
    [InlineData(0.5d)]
    [InlineData(-1234.5d)]
    public void A_constant_column_is_full_height_on_either_sign(double value)
    {
        // Probe §4.4 rows 4 and 5 of `geom-sign`: Excel emitted ONE raster for the constant −30 row
        // and the constant +30 row and placed it twice, six bars of the full 166 px plot height in
        // both. §9.4's axis `[min(c,0), max(c,0)]` gives that on either sign; `hi = lo + 1` gives
        // the full height on the negative arm and the least height on the positive one.
        IReadOnlyList<IrFillRectOp> marks = Marks(SparklineType.Column, value);

        marks.Count.ShouldBe(6);
        marks.ShouldAllBe(mark => Math.Abs(mark.Rect.H - PlotH) < Tolerance);
        marks.ShouldAllBe(mark => Math.Abs(mark.Rect.Y - PlotY) < Tolerance);
    }

    [Fact]
    public void A_constant_zero_column_draws_nothing()
    {
        // Probe §4.4 row 3 of `geom-flat`: the one raster in the whole probe with no ink in it.
        // Two of §9.4's rules have to agree for this — the zero rule drops each mark, and the
        // symmetric axis the all-zero case resolves to would give each a zero height anyway.
        Ops(SparklineType.Column, 0d).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(30d, 0d)]
    [InlineData(0.5d, 0d)]
    [InlineData(-30d, PlotH)]
    [InlineData(-1234.5d, PlotH)]
    [InlineData(0d, PlotH / 2d)]
    public void A_constant_line_sits_at_the_edge_its_sign_names(double value, double below)
    {
        // Probe §4.4, `geom-flat` rows 1, 2 and 4: a constant positive draws a line across the plot
        // area's TOP, a constant negative across its BOTTOM, and a constant zero across its MIDDLE.
        // `hi = lo + 1` puts all three at the bottom, so it gets two of the three wrong — and the
        // zero case is the one that shows the axis is symmetric rather than merely widened to zero.
        IReadOnlyList<IrPathSeg> path = Ops(SparklineType.Line, value)
            .OfType<IrStrokePathOp>()
            .ShouldHaveSingleItem()
            .Path;

        path.Count.ShouldBe(6);
        path.Select(static segment => segment.Cmd).ShouldBe(['M', 'L', 'L', 'L', 'L', 'L']);
        path.ShouldAllBe(segment => Math.Abs(segment.Args[1] - (PlotY + below)) < Tolerance);
    }

    [Fact]
    public void A_constant_win_loss_reads_the_sign_and_not_the_axis()
    {
        // Probe §4.4 row 3 of `geom-sign`: six equal negatives drew six lower-half blocks. §9.4's
        // `stacked` never resolves `lo`/`hi` at all, so the zero-span rule cannot reach it — this is
        // the control that says so, and it fails the moment `stacked` starts consulting the axis.
        double middle = PlotY + (PlotH / 2d);
        IReadOnlyList<IrFillRectOp> marks = Marks(SparklineType.Stacked, -2d);

        marks.Count.ShouldBe(6);
        marks.ShouldAllBe(mark => Math.Abs(mark.Rect.H - (PlotH / 2d)) < Tolerance);
        marks.ShouldAllBe(mark => Math.Abs(mark.Rect.Y - middle) < Tolerance);
    }

    [Fact]
    public void Every_point_of_a_constant_line_is_both_the_high_and_the_low()
    {
        // §9.5's marks are taken from the DATA's extremes and not from §9.4's axis, which the
        // zero-span rule moves to an end no point holds. All six points are equal, so all six are
        // the maximum and all six the minimum, and the ladder's Low rung wins over High (Open 40's
        // tie reading). An implementation that compared against the axis would mark none of them.
        SparklineGroup group = Group(SparklineType.Line) with
        {
            ShowHigh = true,
            ShowLow = true,
            Colors = new SparklineColors(
                Series: null,
                Negative: null,
                Axis: null,
                Markers: null,
                First: null,
                Last: null,
                High: Rgba.FromRgb(0x11, 0x22, 0x33),
                Low: Rgba.FromRgb(0x44, 0x55, 0x66)),
        };

        IReadOnlyList<IrFillPathOp> markers =
            [.. SparklinePlot.Build(group, Values(42d), Box).OfType<IrFillPathOp>()];

        markers.Count.ShouldBe(6);
        markers.ShouldAllBe(marker => marker.Rgba == Rgba.FromRgb(0x44, 0x55, 0x66).Value);
    }

    private static IReadOnlyList<double?> Values(double value) => [value, value, value, value, value, value];

    /// <summary>A group of <paramref name="type"/> with every mark off — only §9.4's geometry left.</summary>
    private static SparklineGroup Group(SparklineType type) => new(
        type,
        SparklineGroup.DefaultLineWeightPt,
        SparklineEmptyCells.Zero,
        ShowMarkers: false,
        ShowHigh: false,
        ShowLow: false,
        ShowFirst: false,
        ShowLast: false,
        ShowNegative: false,
        DisplayXAxis: false,
        StatesUnreadOptions: false,
        SparklineColors.None with { Series = Rgba.FromRgb(0x37, 0x60, 0x92) },
        [new Sparkline(new CellRef(1, 8), null, new CellRange(new CellRef(1, 1), new CellRef(1, 6)), "A1:F1")]);

    private static IReadOnlyList<IrOp> Ops(SparklineType type, double value) =>
        SparklinePlot.Build(Group(type), Values(value), Box);

    private static IReadOnlyList<IrFillRectOp> Marks(SparklineType type, double value) =>
        [.. Ops(type, value).OfType<IrFillRectOp>()];
}
