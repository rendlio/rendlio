using Rendlio.Ir;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §9's legend metrics, each asserted as the number the section states rather than as whatever
/// the goldens happen to hold.
/// </summary>
/// <remarks>
/// <para>
/// <b>Written because a golden cannot catch this class of drift.</b> §9's numbers were read off
/// Excel's own PDF of about a hundred charts at build 16.0.20625.20254 (FS-05 §4.9). A constant that stops matching the
/// section moves every committed golden at once, and a re-baseline then records the new numbers as
/// though they were intended. These rows are the expectations the section states, so the pair
/// disagrees out loud instead.
/// </para>
/// <para>
/// Read off whole conversions rather than off the renderer, for the reason
/// <see cref="ChartRenderFixtureTests"/> gives: §9's arithmetic is a reserve, and a reserve is only
/// itself once §4's other bands have been taken out of the same rect.
/// </para>
/// </remarks>
public sealed class Fs05Section9MeasuredLegendTests
{
    /// <summary>§9's swatch: a filled square of 0.55 × the 10 pt text, no outline.</summary>
    private const double SamplePt = 5.5;

    /// <summary>§9's sample → text gap: 0.35 × the text size, less a point.</summary>
    private const double GapPt = 2.5;

    /// <summary>§9's row pitch: the bundled face's 12.207 pt line at 10 pt, and 5.87.</summary>
    private const double RowPitchPt = 18.077;

    /// <summary>
    /// §9's entry → entry gap in a <c>t</c>/<c>b</c> row: a share of the entries' width, 3.5 pt an entry and
    /// 0.8 of the text size less 4.8 pt, shared out between the entries and the two ends.
    /// </summary>
    private static double EntryGapPt(int entries, double widthPt) => ((0.2019 * widthPt) + (3.5 * entries) + 8.0 - 4.8) / (entries + 1);

    /// <summary>§9's widest text → chart-area edge, at the right.</summary>
    private const double RightEdgePt = 10.1;

    /// <summary>§9's last row → chart-area edge, at the bottom.</summary>
    private const double BottomEdgePt = 6.05;

    /// <summary>What a comparison taken off a painted page is worth to the last place.</summary>
    /// <remarks>
    /// Two roundings sit between §9's arithmetic and these ops, and neither is slack. The frame
    /// transform is one: a sheet-space sum computed here and the same sum computed before
    /// <c>ChartPlan.Paint</c> applied it are not bit-identical, because <c>t(a + 7.09)</c> and
    /// <c>t(a) + 7.09</c> differ in the last place. The <b>shaped advances</b> are the larger one:
    /// <c>IrGlyph.AdvPt</c> carries four decimal places, so a width recovered by summing <i>n</i> of
    /// them is worth <c>n × 5e-5</c> against the unrounded width §9's reserve was computed from —
    /// <c>Plan</c>'s four glyphs reach exactly 1e-4 of it. A thousandth of a point covers both, and
    /// is still 0.05% of the smallest number §9 states.
    /// </remarks>
    private const double Tolerance = 1e-3;

    /// <summary>
    /// §9's <c>r</c> arm: one swatch per series down a single column, at the measured pitch, with
    /// the text the measured gap to its right.
    /// </summary>
    [Fact]
    public void The_r_arm_steps_one_row_pitch_per_entry_and_gaps_its_text_by_the_measured_amount()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.ColumnClusteredBasic);

        List<IrRect> samples =
        [
            .. run.Ops.OfType<IrFillRectOp>()
                .Select(static op => op.Rect)
                .Where(static rect => Math.Abs(rect.W - SamplePt) < 1e-9 && Math.Abs(rect.H - SamplePt) < 1e-9)
                .OrderBy(static rect => rect.Y),
        ];

        samples.Count.ShouldBe(3, "§9 gives one entry per series and the fixture has three");

        for (int at = 1; at < samples.Count; at++)
        {
            (samples[at].Y - samples[at - 1].Y).ShouldBe(
                RowPitchPt,
                Tolerance,
                "§9's row pitch at 10 pt text");
        }

        // One column, so every entry's text shares the x its swatches set — and the three of them,
        // read top-down, are the series in document order, which is §9's first sentence.
        samples.Select(static rect => rect.X).Distinct().Count().ShouldBe(1);

        List<IrTextOp> texts =
        [
            .. run.Ops.OfType<IrTextOp>()
                .Where(op => Math.Abs(op.XPt - (samples[0].X + SamplePt + GapPt)) < Tolerance)
                .OrderBy(static op => op.YBaselinePt),
        ];

        texts.Count.ShouldBe(
            3,
            "§9 puts every entry's text one sample plus one gap right of its swatch");
        texts.Select(static op => op.Unicode).ShouldBe(ChartFixtureExpectations.ColumnSeriesNames);
    }

    /// <summary>
    /// §9's <c>b</c> arm: entries fill a row left to right, one entry gap apart, at one y.
    /// </summary>
    [Fact]
    public void The_b_arm_strides_one_entry_plus_the_measured_gap()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.BarClusteredNegative);

        List<IrRect> samples =
        [
            .. run.Ops.OfType<IrFillRectOp>()
                .Select(static op => op.Rect)
                .Where(static rect => Math.Abs(rect.W - SamplePt) < 1e-9 && Math.Abs(rect.H - SamplePt) < 1e-9)
                .OrderBy(static rect => rect.X),
        ];

        samples.Count.ShouldBe(2);
        samples[1].Y.ShouldBe(samples[0].Y, Tolerance, "one row, so one y");

        // The stride is the first entry's own width plus §9's gap, and the entry's width is its
        // swatch, its gap and its text — measured off the glyphs the shaper actually advanced by,
        // so nothing here re-derives a font metric.
        double first = SamplePt + GapPt + Text(samples[0]);
        double second = SamplePt + GapPt + Text(samples[1]);

        (samples[1].X - samples[0].X).ShouldBe(
            first + EntryGapPt(2, first + second),
            Tolerance,
            "§9's row stride is one entry plus one entry gap");

        double Text(IrRect sample) => run.Ops.OfType<IrTextOp>()
            .Where(op => Math.Abs(op.XPt - (sample.X + SamplePt + GapPt)) < Tolerance)
            .ToList()
            .ShouldHaveSingleItem("the entry's text")
            .Glyphs.Sum(static glyph => glyph.AdvPt);
    }

    /// <summary>
    /// §9's two edges: the right-hand column's widest text ends 10.1 pt inside the chart area, and the
    /// bottom row's own band ends 6.05 pt above its lower edge.
    /// </summary>
    /// <remarks>
    /// The rows of the table that are a <em>placement</em> rather than a metric, and the ones a
    /// re-baseline hides most easily: §4 step 3 states how wide the reserve is and says nothing about
    /// where in it the entries go.
    /// </remarks>
    [Fact]
    public void The_legend_box_stands_the_measured_distance_off_the_chart_area_edge()
    {
        ChartConversion column = ChartConversionRun.Convert(ChartRenderFixtures.ColumnClusteredBasic);

        // §4 step 1's border is the chart area's own rectangle, its corners rounded.
        IrStrokePathOp frame = column.Ops.OfType<IrStrokePathOp>()
            .Where(static op => op.Rgba == ChartFixtureExpectations.FrameBorder.Value)
            .ToList()
            .ShouldHaveSingleItem("the chart area's border");

        IrRect samples = column.Ops.OfType<IrFillRectOp>()
            .Select(static op => op.Rect)
            .Where(static rect => Math.Abs(rect.W - SamplePt) < 1e-9 && Math.Abs(rect.H - SamplePt) < 1e-9)
            .OrderBy(static rect => rect.Y)
            .First();

        // The box's right edge is its widest entry's, and an entry ends where its glyphs stop
        // advancing — so this is read off the drawn text rather than off any width the plan held.
        double content = column.Ops.OfType<IrTextOp>()
            .Where(op => Math.Abs(op.XPt - (samples.X + SamplePt + GapPt)) < Tolerance)
            .Max(static op => op.XPt + op.Glyphs.Sum(static glyph => glyph.AdvPt));

        (frame.Path.SelectMany(static seg => seg.Args.Where(static (_, at) => at % 2 == 0)).Max() - content).ShouldBe(
            RightEdgePt,
            Tolerance,
            "§9: the r legend's text ends 10.1 pt off the chart area's right-hand edge");

        // The `b` arm's outer edge is the bottom one. The entries are one line each and sit on one
        // row, so the box's bottom is the row's: half a pitch below the sample's centre.
        ChartConversion bar = ChartConversionRun.Convert(ChartRenderFixtures.BarClusteredNegative);

        IrStrokePathOp barFrame = bar.Ops.OfType<IrStrokePathOp>()
            .Where(static op => op.Rgba == ChartFixtureExpectations.FrameBorder.Value)
            .ToList()
            .ShouldHaveSingleItem("the chart area's border");

        IrRect first = bar.Ops.OfType<IrFillRectOp>()
            .Select(static op => op.Rect)
            .Where(static rect => Math.Abs(rect.W - SamplePt) < 1e-9 && Math.Abs(rect.H - SamplePt) < 1e-9)
            .OrderBy(static rect => rect.X)
            .First();

        (barFrame.Path.SelectMany(static seg => seg.Args.Where(static (_, at) => at % 2 == 1)).Max() - (first.Y + (SamplePt / 2.0) + (RowPitchPt / 2.0))).ShouldBe(
            BottomEdgePt,
            Tolerance,
            "§9: the b legend's row ends 6.05 pt off the chart area's bottom edge");
    }

    /// <summary>
    /// §9 draws the legend box with no fill and no border, so nothing behind the entries is painted.
    /// </summary>
    /// <remarks>
    /// An absence, and a checkable one: the only rectangles in a legend's band are the swatches, so
    /// a box fill would show up as a fill wider than one. Asserted because "no fill/border by
    /// default" is the sort of sentence a renderer grows a default for by accident.
    /// </remarks>
    [Fact]
    public void The_legend_box_has_no_fill_and_no_border()
    {
        ChartConversion run = ChartConversionRun.Convert(ChartRenderFixtures.ColumnClusteredBasic);

        List<IrRect> samples =
        [
            .. run.Ops.OfType<IrFillRectOp>()
                .Select(static op => op.Rect)
                .Where(static rect => Math.Abs(rect.W - SamplePt) < 1e-9 && Math.Abs(rect.H - SamplePt) < 1e-9)
                .OrderBy(static rect => rect.Y),
        ];

        samples.Count.ShouldBe(3);
        double left = samples[0].X;
        double top = samples[0].Y;
        double bottom = samples[^1].Y + SamplePt;

        run.Ops.OfType<IrFillRectOp>()
            .Where(op => op.Rect.X >= left - GapPt
                && op.Rect.Y >= top - RowPitchPt
                && op.Rect.Y + op.Rect.H <= bottom + RowPitchPt)
            .ShouldAllBe(op => Math.Abs(op.Rect.W - SamplePt) < 1e-9);
    }
}
