using Rendlio.Ir;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §9's legend metrics, each asserted as the number the section states rather than as whatever
/// the goldens happen to hold.
/// </summary>
/// <remarks>
/// <para>
/// <b>Written because a golden cannot catch this class of drift.</b> §9's table was measured on the
/// oracle rig at build 16.0.20326 over eight legend pages, on two agreeing paths — the drawn
/// geometry and Excel's own <c>Legend</c>/<c>LegendEntry</c> rectangles
/// (<c>docs/internal/oracle-probes/FS-05-open-1-13.md</c> §9). A constant that stops matching the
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
    /// <summary>§9's swatch: a 4.94 pt filled square, no outline.</summary>
    private const double SamplePt = 4.94;

    /// <summary>§9's sample → text gap: 2.15 pt (2.11–2.18 observed across the five positions).</summary>
    private const double GapPt = 2.15;

    /// <summary>§9's row pitch: <c>Legend.Height</c> for one row, 16.875 pt at the 9 pt text §7 gives it.</summary>
    private const double RowPitchPt = 16.875;

    /// <summary>§9's entry → entry gap in a <c>t</c>/<c>b</c> row: a 21.984 pt stride over a 19.116 pt entry.</summary>
    private const double EntryGapPt = 2.87;

    /// <summary>§9's legend box → chart-area edge: 10 pt.</summary>
    private const double EdgeGapPt = 10.0;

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
                "§9's row pitch at 9 pt text");
        }

        // 16.875 / 9 is exactly 1.875, which is the ratio the renderer holds — OPEN-27(r). At §7's
        // own size the ratio and the absolute are the same number, and this is the row that says so.
        RowPitchPt.ShouldBe(1.875 * ChartFixtureExpectations.TextSizePt, 1e-12);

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
        double text = run.Ops.OfType<IrTextOp>()
            .Where(op => Math.Abs(op.XPt - (samples[0].X + SamplePt + GapPt)) < Tolerance)
            .ToList()
            .ShouldHaveSingleItem("the first entry's text")
            .Glyphs.Sum(static glyph => glyph.AdvPt);

        (samples[1].X - samples[0].X).ShouldBe(
            SamplePt + GapPt + text + EntryGapPt,
            Tolerance,
            "§9's row stride is one entry plus one entry gap");
    }

    /// <summary>
    /// §9's last row: the legend box stands 10 pt off the chart-area edge it sits against — the
    /// right-hand one at <c>r</c>, the bottom one at <c>b</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The one row of that table which is a <em>placement</em> rather than a metric, and the one a
    /// re-baseline hides most easily. §4 step 3 states how wide the reserve is and says nothing
    /// about where in it the box goes, so this is the row that decides that — and a renderer which
    /// packs the entries flush against the reserve's outer side draws 14 pt here (6 pt inset plus
    /// the whole of step 3's 8 pt pad) while passing every other row in this file.
    /// </para>
    /// <para>
    /// Measured on the rig's right-hand pages: 10.03 pt at <c>lr</c>, and 10.07 pt at <c>llong</c>
    /// where the 0.30 cap binds and the distance does not move. §9 states it with no position beside
    /// it, so both arms are asserted here — <c>OPEN-27</c>(r) carries that reading, and the split of
    /// step 3's pad it implies.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_legend_box_stands_the_measured_distance_off_the_chart_area_edge()
    {
        ChartConversion column = ChartConversionRun.Convert(ChartRenderFixtures.ColumnClusteredBasic);

        // §4 step 1's border is the chart area's own rectangle: M, three L, Z, and the only stroked
        // path a chart draws (gridlines are line ops).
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

        (frame.Path[1].Args[0] - content).ShouldBe(
            EdgeGapPt,
            Tolerance,
            "§9: the r legend's box stands 10 pt off the chart area's right-hand edge");

        // The `b` arm's outer edge is the bottom one. The entries are one line each and sit on one
        // row, so the box's bottom is the row's: half a pitch below the sample's centre, which is
        // where §9's swatch sits (OPEN-27(r)).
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

        (barFrame.Path[2].Args[1] - (first.Y + (SamplePt / 2.0) + (RowPitchPt / 2.0))).ShouldBe(
            EdgeGapPt,
            Tolerance,
            "§9: the b legend's box stands 10 pt off the chart area's bottom edge");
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
