using Rendlio.Model;

namespace Rendlio.Charts;

/// <summary>
/// Every number FS-05 §3.1 to §3.5, §4, §5, §7, §8, §9 and §10 state as a default, in one place.
/// </summary>
/// <remarks>
/// <para>
/// <b>One class, deliberately.</b> FS-05's Open decisions 1, 3, 4, 6 and 7 each carried a discovery
/// task whose outcome was "this constant is not the number Excel uses" — the <c>c:overlap</c>
/// default, the tint/shade factors, the pie radius fraction, the axis padding and the legend
/// metrics. All five have since been put to the FS-13 §2 rig and struck, and four of them moved
/// numbers that live here; rows 5, 15 and 17–26 are still open and can move more. When one of those
/// lands, the amendment has to be one line here plus a golden re-baseline, and not a search through
/// the renderer for a literal. So no geometry file below writes a number FS-05 states; it names the
/// member here, and the member's own documentation quotes the section that states it.
/// </para>
/// <para>
/// <b>These are the requirement as written today.</b> CONTRIBUTING.md's hard rule is that the FS text is
/// the requirement and Excel's behaviour is never inferred: where §5's ladder says "ten" and §4
/// says "6 pt", those are the values, whatever a later measurement turns out to show. Where the
/// section says a number is <em>measured</em>, the member below says so and names the record — the
/// difference matters to whoever reads this next, because an assumed number is one a discovery task
/// can still take away, and a measured one is not.
/// </para>
/// </remarks>
internal static class ChartDefaults
{
    // ---------------------------------------------------------------- §3.1 ---

    /// <summary>§3.1: <c>gapWidth</c> when the element is absent, as a percentage.</summary>
    /// <remarks>
    /// Measured on the rig at build 16.0.20326 beside <see cref="Overlap"/>: §3.1 states both
    /// defaults, and FS-05 <b>Open 1</b>, which asked after them, is struck with 150 and 0 confirmed.
    /// </remarks>
    internal const int GapWidth = 150;

    /// <summary>§3.1: <c>overlap</c> when the element is absent, as a percentage.</summary>
    /// <remarks>
    /// 0 per ECMA, which is what §3.1 states — and "Excel writes −27 explicitly for new charts" is
    /// the observation FS-05 <b>Open 1</b> existed to settle. It is settled: stripping the element
    /// on the rig at build 16.0.20326 resolves it to 0, so the section's number and Excel's own
    /// reader agree.
    /// </remarks>
    internal const int Overlap = 0;

    // ---------------------------------------------------------------- §3.3 ---

    /// <summary>
    /// §3.3: how far a pie's auto radius stands inside half the plot's shorter side, in points —
    /// <c>r = min(W, H)/2 − 11 pt</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>An absolute inset, and measured.</b> FS-05 <b>Open 4</b> carried "0.40 × min(W, H)" as an
    /// assumption and the rig refuted it: over four drawn chart-area frames from 188 to 402 pt — one
    /// of them taller than it is wide, which is what separates <c>min(W, H)</c> from <c>H</c> — the
    /// fraction drifts from 0.4416 to 0.4726, while <c>min/2 − 11</c> fits all four to better than
    /// 0.01 pt (the unpublished oracle-probe record FS-05-open-1-13 §7).
    /// </para>
    /// <para>
    /// <b>Which rectangle W and H are is a reading, and FS-05 <c>OPEN-38</c>(a) carries it.</b> §3's
    /// preamble defines them as the plot rectangle's, and that is what the renderer takes; the four
    /// pies the fit was measured on had no title and no legend, and were read against the chart
    /// area, which §4 step 1's unmeasured 6 pt inset puts 6 pt outside the plot rectangle on every
    /// side. The two readings therefore differ by that inset in exactly the case the fit was taken
    /// on.
    /// </para>
    /// </remarks>
    internal const double PieRadiusInsetPt = 11.0;

    /// <summary>§3.3: the widest arc one cubic Bézier segment may sweep, in degrees.</summary>
    internal const double PieMaxSegmentDegrees = 90.0;

    // ------------------------------------------------------------------ §4 ---

    /// <summary>§4 step 1: the chart area's border width, in points.</summary>
    internal const double FrameBorderWidthPt = 0.75;

    /// <summary>§4 step 1: the chart area's border colour — sRGB(217, 217, 217).</summary>
    internal static Rgba FrameBorder { get; } = Rgba.FromRgb(217, 217, 217);

    /// <summary>§4 step 1: the inset from the chart area to the inner rect, on all sides, in points.</summary>
    internal const double InnerInsetPt = 6.0;

    /// <summary>§4 step 2 and §7: the title's font size, in points.</summary>
    internal const double TitleSizePt = 14.0;

    /// <summary>§4 step 2: what the title band adds to the wrapped text height, in points.</summary>
    internal const double TitleBandPadPt = 6.0;

    /// <summary>
    /// §4 step 4: the multiple of the font size FS-05 calls a font line height.
    /// </summary>
    /// <remarks>
    /// Stated parenthetically where §4 step 4 reserves the category band — "font line height = 1.2 ×
    /// size" — and read here as FS-05's <em>definition</em> of the quantity rather than as a number
    /// local to that band, because §4 step 2's "wrappedTextHeight" and §4 step 4's axis-title "one
    /// line height" both need one and the section defines it once. §9's legend is the one place
    /// FS-05 states a different multiple, and it states it explicitly
    /// (<see cref="LegendLineHeightFactor"/>).
    /// </remarks>
    internal const double LineHeightFactor = 1.2;

    /// <summary>§4 step 3 / step 4: the fraction of the inner rect a legend reserve may not exceed.</summary>
    internal const double LegendReserveCap = 0.30;

    /// <summary>§4 step 3: what a left/right legend reserve adds to the widest entry, in points.</summary>
    internal const double LegendWidthPadPt = 8.0;

    /// <summary>§4 step 3: what a top/bottom legend reserve adds to the rows' height, in points.</summary>
    internal const double LegendHeightPadPt = 4.0;

    /// <summary>§4 step 4 and §5: the gap between an axis label and its tick, in points.</summary>
    internal const double AxisLabelGapPt = 2.0;

    /// <summary>§5: the length of an outward major tick mark, in points.</summary>
    /// <remarks>
    /// The one length in §5's tick sentence that is <b>not</b> measured: the rig read the
    /// absent-element default, which is <c>cross</c>, and never authored an explicit tick mark to
    /// draw (record §16 (9)). It is still the section's number and so still the requirement, and
    /// §4 step 4's two axis bands reserve it whichever token the file states.
    /// </remarks>
    internal const double TickLengthPt = 2.25;

    /// <summary>
    /// §5: the total length of a <c>cross</c> major tick mark, across the axis line, in points.
    /// </summary>
    /// <remarks>
    /// Measured on the rig at build 16.0.20326 by stripping <c>c:majorTickMark</c> and reading back
    /// <c>xlTickMarkCross</c> (record §12), so this is the length every axis whose file omits the
    /// element draws — <c>cross</c> is that element's default, not <c>out</c>. §5 states the length
    /// of the rule and not how it straddles the line; half each side is <c>OPEN-32</c>(d)'s reading.
    /// </remarks>
    internal const double CrossTickLengthPt = 5.63;

    /// <summary>§4 step 4: what an axis title adds beside its one line height, in points.</summary>
    internal const double AxisTitleGapPt = 2.0;

    // ------------------------------------------------------------------ §5 ---

    /// <summary>§5 step 1: <c>axisMin</c> when no series has plotted numeric data.</summary>
    internal const double EmptyAxisMin = 0.0;

    /// <summary>§5 step 1: <c>axisMax</c> for the same case.</summary>
    internal const double EmptyAxisMax = 1.0;

    /// <summary>§5 step 1: the major unit for the same case.</summary>
    /// <remarks>
    /// Measured: data that is all zeros gives 0 … 1 at unit 0.1 on all three families
    /// (the unpublished oracle-probe record FS-05-open-1-13 §8). It is also the unit the two
    /// documented fallbacks below step 1 fall back <em>to</em> — a span that is not a finite number
    /// (<c>OPEN-32</c>(q)) and a degenerate one — so <see cref="ChartRenderer"/> quotes it in the
    /// report detail for the first of those, and the two numbers move together.
    /// </remarks>
    internal const double EmptyAxisUnit = 0.1;

    /// <summary>§5 step 4: the padding fraction of the data span.</summary>
    /// <remarks>
    /// FS-05 <b>Open 6</b> asked whether the 0.05 was Excel's and is struck: it is, confirmed on the
    /// high end of every row of the rig's fifteen-case matrix. The step <em>order</em> was measured
    /// with it — the fraction multiplies the span step 3 leaves, not the raw data's — which is why
    /// <see cref="ValueScaleFactory"/> pads after the include-zero step and not before it.
    /// </remarks>
    internal const double PadFraction = 0.05;

    /// <summary>§5 step 5: the division count <c>rough = span/DivisionTarget</c> aims at.</summary>
    /// <remarks>
    /// <b>Ten, and measured to be ten.</b> §5 step 5 states it twice — in the formula and in the
    /// sentence after it — because the divisor is the one number in the ladder a reader is most
    /// likely to carry over from somewhere else: steps 1–7 with ten reproduce Excel's minimum,
    /// maximum and unit together on 42 of the rig's 45 readings, and the same replay with five
    /// reproduces 21, landing one ladder rung high wherever it differs (same record, §8).
    /// </remarks>
    internal const int DivisionTarget = 10;

    /// <summary>§5 step 7: the most divisions the ladder leaves an axis before stepping up.</summary>
    /// <remarks>
    /// <b>There is no companion minimum, and that is something §5 states rather than something
    /// omitted here.</b> Step 5 leaves <c>u</c> below 2.5 × rough, so <c>span/u &gt; 4</c> and hence
    /// <c>d ≥ 5</c> before any snap widens it: the measured 5–10 band falls out of step 5, and the
    /// <c>while d &lt; 5</c> clause this section used to carry fired on none of the fifteen cases
    /// when the rig's driver replayed it (same record, §8).
    /// </remarks>
    internal const int MaxDivisions = 10;

    /// <summary>
    /// The most category slots §2's <c>n</c> may reach — the format's own column height.
    /// </summary>
    /// <remarks>
    /// <b>A bound on a count the file DECLARES, not on one it pays for.</b> §2 states none, and
    /// FS-05 <b>Open 15</b> records that FS-12 §5 caps nothing in a chart; a <c>c:ptCount</c> of two
    /// hundred million is two kilobytes of markup. 1,048,576 is the number of rows a worksheet
    /// column has, which is the most cells a <c>c:numRef</c> range can address, so no cache a
    /// producer wrote can reach it — the same shape of justification
    /// <c>RENDLIO_MAX_STYLES</c> takes from "the format's own cap". A clamp is reported rather than
    /// swallowed (FS-05 <c>OPEN-32</c>(n)), and Open 15's discovery task is where a real FS-12
    /// registry row for chart cache points would land.
    /// </remarks>
    internal const int MaxCategorySlots = 1_048_576;

    /// <summary>§5: a major gridline's width, in points.</summary>
    internal const double GridlineWidthPt = 0.75;

    /// <summary>§5 / §7: a major gridline's colour — sRGB(217, 217, 217).</summary>
    internal static Rgba Gridline { get; } = Rgba.FromRgb(217, 217, 217);

    /// <summary>§7: an axis line's width, in points.</summary>
    internal const double AxisLineWidthPt = 0.75;

    /// <summary>§7: an axis line's colour — sRGB(217, 217, 217).</summary>
    internal static Rgba AxisLine { get; } = Rgba.FromRgb(217, 217, 217);

    /// <summary>
    /// §5's category-label skipping: what <c>maxLabelWidth</c> adds to the widest label, in points.
    /// </summary>
    internal const double CategoryLabelPadPt = 4.0;

    // ------------------------------------------------------------------ §7 ---

    /// <summary>§7: the length of the accent cycle before the tint/shade variants begin.</summary>
    internal const int AccentCount = 6;

    /// <summary>§7: how many luminance bands the cycle has — base, darker, lighter, in that order.</summary>
    internal const int VariantCount = 3;

    /// <summary>§7: <c>r = 1</c>'s <c>a:lumMod</c>, in thousandths of a percent — <c>L' = 0.60 × L</c>.</summary>
    /// <remarks>
    /// Stated as the DrawingML percentage rather than as 0.60 because §7's table gives the markup
    /// Excel writes beside the transform, and because that is the unit
    /// <see cref="Rendlio.Model.DrawingMlColorTransforms.LuminanceModulation"/> takes — the one
    /// implementation of FS-01 §6.7.2's luminance step in this engine, which is the step §7 turns
    /// out to be a use of.
    /// </remarks>
    internal const int DarkerLuminanceModulation = 60_000;

    /// <summary>§7: <c>r = 2</c>'s <c>a:lumMod</c>, in thousandths of a percent — the 0.80 of <c>L' = 0.80 × L + 0.20</c>.</summary>
    internal const int LighterLuminanceModulation = 80_000;

    /// <summary>§7: <c>r = 2</c>'s <c>a:lumOff</c>, in thousandths of a percent — the <c>+ 0.20</c>.</summary>
    internal const int LighterLuminanceOffset = 20_000;

    /// <summary>§7: every chart text that is not the title, in points.</summary>
    /// <remarks>
    /// Measured on the rig at build 16.0.20326 on three paths that agree — the drawn spans, Excel's
    /// own <c>TickLabels.Font.Size</c>/<c>LegendEntry.Font.Size</c>, and the <c>sz="900"</c> its
    /// writer emits (record §12). The reach of this one number is the whole layout and not just the
    /// glyphs: §4 step 4 computes both axis bands from it, so every rectangle in every chart moves
    /// with it. The run was taken with the workbook's Normal font at 11 pt and did not vary it, so
    /// whether the 9 pt tracks the Normal font is not established (record §16).
    /// </remarks>
    internal const double TextSizePt = 9.0;

    /// <summary>§7: every chart text's colour — sRGB(89, 89, 89).</summary>
    internal static Rgba Text { get; } = Rgba.FromRgb(89, 89, 89);

    /// <summary>§7: a series line's width, in points.</summary>
    /// <remarks>
    /// §3.2 states the same number for the line family's polyline ("StrokePath, width 2.25 pt") and
    /// §9 draws the line sample "at series width". Measured on the rig at build 16.0.20326 as 2.25 pt
    /// on eighteen polylines (record §12) — and FS-05 <b>Open 28</b> records a second route that drew
    /// 3.00 pt, which is why the number is still the section's and not re-pinned here.
    /// </remarks>
    internal const double SeriesLineWidthPt = 2.25;

    // ------------------------------------------------------------------ §3.2 ---

    /// <summary>
    /// How far beyond the plot, as a multiple of its height, a line vertex may sit before it is
    /// pulled in — FS-05 <c>OPEN-35</c>(i).
    /// </summary>
    /// <remarks>
    /// §3.2 joins the points with straight segments and §4 step 7 clips them to the plot; neither
    /// clamps a value onto the scale the way §3.1 step 4 clamps a bar's. So a cached value far
    /// outside an explicit <c>c:min</c>/<c>c:max</c>, or one on §5's empty-scale fallback, maps to a
    /// coordinate millions of points off the page — and at ±1e308 to one that is not a number at all.
    /// A million plot heights is where the vertex is held: a segment from inside the plot to it
    /// crosses the plot's edge within <c>W / 10⁶</c> of where the unclamped segment would, which is
    /// below the IR's 1e-4 pt resolution for any frame narrower than a hundred points and a hair above
    /// it for wider ones — and the occurrence is reported when the clamp bites.
    /// </remarks>
    internal const double LineVertexReach = 1_000_000.0;

    // ------------------------------------------------------------------ §3.4 ---

    /// <summary>
    /// How far beyond the plot, as a multiple of its height, an area polygon's vertex may sit before
    /// it is held there — FS-05 <c>OPEN-37</c>(d).
    /// </summary>
    /// <remarks>
    /// §3.4 places a vertex at <c>(x_i, y(v_i))</c> and §4 step 7 clips the polygon to the plot;
    /// neither clamps the value onto the scale the way §3.1 step 4 clamps a bar's. So a cached value
    /// far outside an explicit <c>c:min</c>/<c>c:max</c>, or on the empty scale <c>OPEN-32</c>(q)
    /// falls back to, maps to a coordinate millions of points off the page — and at ±1e308 to one
    /// that is not a number at all. A million plot heights is where the vertex is held: an edge from
    /// inside the plot to it crosses the plot's border within <c>S / 10⁶</c> of where the unheld
    /// edge would, which is below the IR's 1e-4 pt resolution for any slot narrower than a hundred
    /// points — and the occurrence is reported when the hold bites.
    /// </remarks>
    internal const double AreaVertexReach = 1_000_000.0;

    // ------------------------------------------------------------------ §3.5 ---

    /// <summary>
    /// How far beyond the plot, as a multiple of its extent, a scatter vertex may sit before it is
    /// held there — FS-05 <c>OPEN-39</c>(j), the bound <see cref="LineVertexReach"/> gives a line's.
    /// </summary>
    internal const double ScatterVertexReach = 1_000_000.0;

    // ------------------------------------------------------------------ §8 ---

    /// <summary>§8: a marker's side/diameter when <c>c:size</c> is absent, in points.</summary>
    /// <remarks>
    /// Measured on the rig at build 16.0.20326: <c>&lt;c:size val="5"/&gt;</c>, Excel's own
    /// <c>MarkerSize</c> of 5, and a drawn extent of 5.04 pt — one 0.12 pt quantum from it
    /// (the unpublished oracle-probe record FS-05-open-1-13 §5, §12).
    /// </remarks>
    internal const double MarkerSizePt = 5.0;

    /// <summary>
    /// The smallest <c>c:size</c> <c>ST_MarkerSize</c> admits. A value outside 2–72 is not a marker
    /// size and is read as absent — FS-05 <c>OPEN-35</c>(n).
    /// </summary>
    internal const int MarkerSizeMin = 2;

    /// <summary>The largest <c>c:size</c> <c>ST_MarkerSize</c> admits.</summary>
    internal const int MarkerSizeMax = 72;

    /// <summary>§8: the pen a stroked marker shape is drawn with, in points.</summary>
    /// <remarks>Measured: every marker figure on the rig's pages carries a 0.75 pt pen (record §12).</remarks>
    internal const double MarkerPenWidthPt = 0.75;

    /// <summary>§8's circle: the Bézier control-point factor <c>k</c>.</summary>
    internal const double MarkerCircleKappa = 0.5523;

    /// <summary>§8's <c>dash</c>: the line's length as a fraction of the size.</summary>
    internal const double MarkerDashLengthFactor = 0.75;

    /// <summary>§8's <c>dot</c>: the bar's length as a fraction of the size.</summary>
    /// <remarks>Measured 2.52 pt at size 5 — "half the marker size long" (record §5).</remarks>
    internal const double MarkerDotLengthFactor = 0.5;

    /// <summary>§8's <c>dot</c>: the bar's height as a fraction of the size.</summary>
    /// <remarks>Measured 0.96 pt at size 5 (record §5).</remarks>
    internal const double MarkerDotHeightFactor = 0.19;

    // ------------------------------------------------------------------ §9 ---

    /// <summary>§9: the side of a bar/area/pie legend sample square, in points.</summary>
    /// <remarks>
    /// Every §9 metric on this page is measured on the rig at build 16.0.20326 over eight legend
    /// pages — r, l, t, b, tr, overlay, long names and a line-family page — on two agreeing paths,
    /// the drawn geometry and Excel's own <c>Legend</c>/<c>LegendEntry</c> rectangles
    /// (the unpublished oracle-probe record FS-05-open-1-13 §9). FS-05 <b>Open 7</b>, which asked
    /// for exactly that calibration, is struck by it.
    /// </remarks>
    internal const double LegendSampleSizePt = 4.94;

    /// <summary>§9: the length of a line/scatter legend sample, in points.</summary>
    /// <remarks>
    /// "Horizontal line 19.20 pt long at series width/colour, with the series marker centred on it" —
    /// measured on the line-family legend page, the stroke running x 396.46 → 415.66 and the marker
    /// centred at its exact midpoint (the unpublished oracle-probe record FS-05-open-1-13 §9).
    /// </remarks>
    internal const double LegendLineSampleLengthPt = 19.20;

    /// <summary>§9: the gap between a legend sample and its text, in points.</summary>
    /// <remarks>2.11–2.18 observed across the five positions; §9 states the 2.15.</remarks>
    internal const double LegendSampleGapPt = 2.15;

    /// <summary>§9: an entry line's pitch as a multiple of the font size.</summary>
    /// <remarks>
    /// <b>§9 states an absolute and this is a ratio, which is a reading — <c>OPEN-32</c>(r).</b> The
    /// row pitch was measured as <c>Legend.Height</c> for one row: <b>16.875 pt at 9 pt text</b>, and
    /// the qualifier is the section's own. 16.875 / 9 is exactly 1.875, so at
    /// <see cref="TextSizePt"/> — the size every chart this milestone draws uses, and the size the
    /// rig ran at — the two readings are the same number to the last bit. They differ only for a
    /// legend whose <c>c:txPr</c> states another size, which §9 says nothing about at all; scaling
    /// is the arm that keeps a 14 pt legend's lines from overlapping, where the absolute would not.
    /// </remarks>
    internal const double LegendLineHeightFactor = 1.875;

    /// <summary>§9: the gap from the legend box to the chart-area edge it sits against, in points.</summary>
    /// <remarks>
    /// <para>
    /// The last row of §9's table, and the one number in it that is a <em>placement</em> rather than
    /// a metric: it says where inside §4 step 3's reserve the box sits, which step 3 does not. With
    /// step 1's 6 pt inset (<see cref="InnerInsetPt"/>) it puts the box's outer edge <c>10 − 6</c> pt
    /// inside the inner rect, and what is left of step 3's own pad falls between the plot and the
    /// legend: half of <see cref="LegendWidthPadPt"/> at <c>r</c>/<c>l</c>, none of
    /// <see cref="LegendHeightPadPt"/> at <c>t</c>/<c>b</c>. Neither section states that split —
    /// <c>OPEN-32</c>(r) carries it.
    /// </para>
    /// <para>
    /// Measured on the right-hand pages alone: 10.03 pt at <c>lr</c>, and 10.07 pt at <c>llong</c>
    /// where the 0.30 cap binds and the distance does not move (record §9). §9 states it with no
    /// position beside it, so it is applied at every position.
    /// </para>
    /// </remarks>
    internal const double LegendEdgeGapPt = 10.0;

    /// <summary>§9: the gap between entries in a top/bottom legend's row, in points.</summary>
    /// <remarks>A stride of 21.984 pt over an entry of 19.116 pt, which §9 states as 2.87.</remarks>
    internal const double LegendRowGapPt = 2.87;

    // ----------------------------------------------------------------- §10 ---

    /// <summary>§10: the vertical stack's baseline pitch as a multiple of the font size.</summary>
    internal const double VerticalStackPitchFactor = 1.1;
}
