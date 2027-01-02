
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

    // ---------------------------------------------------------------- §3.8 ---

    /// <summary>§3.8: how much of the room's width one category's name may take, and how much of its height is kept for one.</summary>
    internal const double RadarLabelShare = 0.25;

    /// <summary>§3.8: the radius, in widths of the room, on which neighbouring names are as far apart as one may be wide.</summary>
    /// <remarks>Measured between 0.2943 and 0.2978, over three to sixteen names.</remarks>
    internal const double RadarNameCircle = 0.296;

    /// <summary>§3.8: the same for how tall a name may be, in radii.</summary>
    /// <remarks>Measured between 0.66 and 0.70, over forty names that are cut.</remarks>
    internal const double RadarNameRise = 0.68;

    /// <summary>§3.8: how wide a name may be, in distances of two neighbours, where its words do not fit in one of them.</summary>
    /// <remarks>Measured between 5.32 and 5.37, over a hundred and twenty radars of 20 to 560 categories.</remarks>
    internal const double RadarNameReach = 5.34;

    /// <summary>§3.8: and how wide in widths of the room, which is less round a radar of up to six.</summary>
    internal const double RadarNameSlant = 1.4142135623730951;

    /// <summary>§3.8: what the names over and under the plot reach into the chart's inset.</summary>
    internal const double RadarLabelRisePt = 5.25;

    /// <summary>§3.8: what the radius stays under half of the room.</summary>
    internal const double RadarTrimPt = 0.1;

    /// <summary>§3.8: what a rectangle the file states with its labels keeps free round them.</summary>
    internal const double RadarOuterPadPt = 6.0;

    /// <summary>§3.8: the share of half the room, and of what the numbers reach beyond it, that the value axis's parts are fitted to.</summary>
    internal const double RadarPartsShare = 0.9;

    /// <summary>§3.8: how many names stand round a radar at most whose axis does not say which of them do.</summary>
    internal const int MostRadarNames = 100;

    /// <summary>§3.8: how far the label of the display units is from the numbers, beside their own widths, in points.</summary>
    internal const double RadarUnitsGapPt = 0.6;

    /// <summary>§3.8: what the value axis's numbers reach into the chart's inset.</summary>
    internal const double RadarPartsRisePt = 6.0;

    /// <summary>§3.8: how many corners of rings, or marks on spokes, one radar draws of a kind.</summary>
    /// <remarks>
    /// Ten rings through three thousand categories are thirty thousand. Beyond fifty thousand they are nearer to each
    /// other than a page shows, and a file of six kilobytes can ask for a thousand million.
    /// </remarks>
    internal const int MostRadarParts = 50_000;

    /// <summary>§3.8: how many corners a ring keeps however many rings there are.</summary>
    internal const int LeastRadarCorners = 24;

    /// <summary>§3.8: what the names of a second pair of axes take besides their lines.</summary>
    internal const double RadarSecondNamesPt = 0.7;

    /// <summary>§3.8: where a category's name begins, in radii from the centre.</summary>
    internal const double RadarLabelReach = 1.04;

    /// <summary>§3.8: how much farther out than its point a data label has its middle, in radii.</summary>
    internal const double RadarLabelStep = 0.2;

    /// <summary>§3.8: how far left of the first spoke the value axis's numbers end, in widths of their zero.</summary>
    internal const double RadarNumberGapDigits = 2.0;

    // ---------------------------------------------------------------- §3.9 ---

    /// <summary>§3.9: the widest gap between two up/down bars, in percent of their width; a wider one is read as none stated.</summary>
    internal const int MaxGapWidth = 500;

    // ---------------------------------------------------------------- §3.3 ---

    /// <summary>§3.3: the largest <c>c:explosion</c> Excel's own dialog sets, in percent.</summary>
    internal const int MaxExplosion = 400;

    /// <summary>§3.3: the widest arc one cubic Bézier segment may sweep, in degrees.</summary>
    internal const double PieMaxSegmentDegrees = 90.0;

    // ---------------------------------------------------------------- §3.7 ---

    /// <summary>§3.7: the widest hole a doughnut can have, in percent of its radius: the format allows no more.</summary>
    internal const int MaxHoleSize = 90;

    // ---------------------------------------------------------------- §4.8 ---

    /// <summary>§4.8: the widest a label's box is, as a part of the chart's width.</summary>
    internal const double LabelWidthCap = 0.2;

    /// <summary>§4.8: the highest a label's box is, as a part of the chart's height; what is not in it ends with an ellipsis.</summary>
    internal const double LabelHeightCap = 0.5;

    /// <summary>§4.8: the size from which a label's pairs of letters are kerned where no <c>@kern</c> says otherwise, in points.</summary>
    internal const double LabelKerningPt = 12.0;

    /// <summary>§4.8: what a label's box adds to its text at each end of a line, in points; over and under it it is a title's.</summary>
    internal const double LabelBoxPadPt = 3.0;

    /// <summary>§4.8: from a bar's end or foot, or a marker's edge, to a label's box, in points.</summary>
    internal const double LabelGapPt = 3.0;

    /// <summary>§4.8: how much higher than its line's own a label's baseline is, as a part of the size.</summary>
    internal const double LabelRiseFactor = 0.019;

    /// <summary>§4.8: the most characters of a label that are set.</summary>
    /// <remarks>A label is a fifth of its chart wide at most, and so many characters are more lines than any chart is high.</remarks>
    internal const int MaxLabelCharacters = 8192;

    /// <summary>§4.8: what a legend's sample beside a label takes besides its own room, in points.</summary>
    internal const double LabelKeyRoomPt = 6.0;

    /// <summary>§4.8: how much nearer to the box than a legend's to its text such a sample is, in points.</summary>
    internal const double LabelKeyShiftPt = 0.5;

    /// <summary>§4.8: what a pie gives up of its radius for labels round it, as a part of the shorter side of what the title and the legend leave of the chart.</summary>
    internal const double PieLabelRoom = 1.0 / 16.0;

    /// <summary>§4.8: how far inside a bar's end the pointer of a callout ends, in points; in a shorter bar at its end (measured).</summary>
    internal const double CalloutReachPt = 14.4;

    /// <summary>§4.8: the corner of a rounded box, as a part of its shorter side — the preset's own <c>adj</c>.</summary>
    internal const double RoundedBoxCorner = 0.16667;

    /// <summary>§4.8: half the angle at which the pointer of an oval callout leaves the oval, in degrees — the preset's own.</summary>
    internal const double OvalPointerDeg = 11.0;

    /// <summary>What a corner of a rounded box or of an oval takes of a text rectangle inside it: <c>1 − √½</c>.</summary>
    internal const double CornerInset = 0.29289;

    /// <summary>§4.8: how far out, as a part of the radius, a label inside a slice's end reaches along the slice's middle.</summary>
    internal const double PieInnerLabelReach = 0.963;

    /// <summary>§4.8: how far inside the circle the farthest corner of a best-fit label stays, in points.</summary>
    internal const double PieBestFitEdgePt = 4.0;

    /// <summary>§4.8: the circle the near edge of a label beside a pie is on, as a part of the radius.</summary>
    internal const double PieSideLabelReach = 1.05;

    /// <summary>§4.8: and this much more, in points.</summary>
    internal const double PieSideLabelPadPt = 0.3;

    /// <summary>§4.8: the same circle for a label over or under the pie.</summary>
    internal const double PieTopLabelReach = 1.04;

    /// <summary>§4.8: how fast such a label slides off its middle as its slice leaves the top.</summary>
    internal const double PieTopLabelSlide = 1.52;

    /// <summary>§4.8: the least distance from a slice to its label for a leader line between them, in points.</summary>
    internal const double LeaderLeastPt = 11.5;

    /// <summary>§4.8: the level end of a leader line, in points.</summary>
    internal const double LeaderKneePt = 4.5;

    // ---------------------------------------------------------- §3.1, §5.1, §5.2 ---

    /// <summary>§3.1: the number format of an axis of shares, which is not the cells'.</summary>
    internal const string PercentFormat = "0%";

    /// <summary>§3.2: the most places the lines and the areas of one stack run through, points or not.</summary>
    /// <remarks>Two hundred and fifty-five series, which is all Excel gives a chart, over some four thousand categories.</remarks>
    internal const double MaxStackVertices = 1_000_000.0;

    /// <summary>§5.1: from one axis's labels to the line of a second axis on the same side, in points.</summary>
    internal const double SecondAxisGapPt = 1.5;

    /// <summary>§5.2: the room a date axis gives a label, in label widths or line heights.</summary>
    internal const double DateLabelRoom = 1.2;

    /// <summary>§5.2: from how many days for each label that would fit level an axis writes months.</summary>
    internal const double DaysALabel = 15.0;

    /// <summary>§5.2: from how many days for each of them it writes years.</summary>
    internal const double HalfYearALabel = 182.5;

    /// <summary>
    /// §5: how much longer than what the title and the legend leave the axis is taken to be, where half of a slot is asked for
    /// to keep the outermost names inside the chart. What the axis's own numbers take does not count there.
    /// </summary>
    internal const double NamesReachPt = 11.96;

    // ------------------------------------------------------------------ §5 ---

    /// <summary>§5 steps 1 and 2: where an axis without a number, or of zeros alone, begins.</summary>
    internal const double EmptyAxisMin = 0.0;

    /// <summary>§5 steps 1 and 2: where it ends before step 4.</summary>
    internal const double EmptyAxisMax = 1.0;

    /// <summary>§5 step 2: the major unit of zeros where there is room for ten of it.</summary>
    /// <remarks>
    /// Measured: data that is all zeros gives 0 … 1 at unit 0.1 on all three families
    /// (the unpublished oracle-probe record FS-05-open-1-13 §8). It is also the unit the two
    /// documented fallbacks below step 1 fall back <em>to</em> — a span that is not a finite number
    /// (<c>OPEN-32</c>(q)) and a degenerate one — so <see cref="ChartRenderer"/> quotes it in the
    /// report detail for the first of those, and the two numbers move together.
    /// </remarks>
    internal const double EmptyAxisUnit = 0.1;

    /// <summary>§5: which part of a unit a tick, or an end, may miss zero by and still be it: 0.2 − 6 × 0.2 and five units up is −2E-16.</summary>
    internal const double ZeroTickTolerance = 1e-9;

    /// <summary>§5 step 5: the smallest unit an axis is given; below it the powers of ten run out of digits.</summary>
    internal const double LeastUnit = 1e-300;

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

    /// <summary>
    /// The smallest <c>c:size</c> <c>ST_MarkerSize</c> admits. A value outside 2–72 is not a marker
    /// size and is read as absent — FS-05 <c>OPEN-35</c>(n).
    /// </summary>
    internal const int MarkerSizeMin = 2;

    /// <summary>The largest <c>c:size</c> <c>ST_MarkerSize</c> admits.</summary>
    internal const int MarkerSizeMax = 72;

    /// <summary>§8's circle: the Bézier control-point factor <c>k</c>.</summary>
    internal const double MarkerCircleKappa = 0.5523;

    /// <summary>§8's <c>dash</c> and <c>dot</c>: the bar's height as a fraction of the size.</summary>
    /// <remarks>Measured 0.60, 0.96 and 1.44 pt at sizes 3, 5 and 7, in Excel's steps of an eighth of a point.</remarks>
    internal const double MarkerBarHeightFactor = 0.2;

    // ------------------------------------------------------------------ §9 ---

    /// <summary>§9: the length of a line/scatter legend sample, in points.</summary>
    /// <remarks>
    /// "Horizontal line 19.20 pt long at series width/colour, with the series marker centred on it" —
    /// measured on the line-family legend page, the stroke running x 396.46 → 415.66 and the marker
    /// centred at its exact midpoint (the unpublished oracle-probe record FS-05-open-1-13 §9).
    /// </remarks>
    internal const double LegendLineSampleLengthPt = 19.20;

    /// <summary>§9: the same once a line in the legend has one of the named dash patterns.</summary>
    internal const double LegendDashedSampleLengthPt = 25.20;

    // ------------------------------------------------------- §4, §5, §7 and §9 ---

    // Every number below was read off Excel's own PDF of about a hundred charts at build
    // 16.0.20625.20254 — thirty workbooks of the public corpus and this tree's CHT fixtures — whose text
    // runs from 8 to 18 pt in Calibri, Arial and Aptos Narrow. FS-05 §4.9 has the table and says which
    // charts each row was read from. "Line height" is always the font's own, ascent + descent + line gap.

    /// <summary>§4 step 1: from the chart area's edge to the plot, on a side that holds no text.</summary>
    internal const double InnerInsetPt = 11.0;

    /// <summary>§4 step 4: from the chart area's edge to an axis's outermost label, in points.</summary>
    internal const double OuterLabelPadPt = 6.5;

    /// <summary>§5: how much nearer to the chart's edge than <see cref="InnerInsetPt"/> a plot ends while an axis inside it is placed, in points.</summary>
    internal const double InnerAxisReachPt = 5.8;

    /// <summary>§4 step 4: the same distance below the labels of a horizontal axis.</summary>
    internal const double BottomLabelPadPt = 6.5;

    /// <summary>§4 step 2 and §7: the title's font size when nothing states one, in points.</summary>
    internal const double TitleSizePt = 18.0;

    /// <summary>§4 step 2: what Excel writes for a chart title that states no text and has no one series to take it from.</summary>
    internal const string UntitledChart = "Chart Title";

    /// <summary>§4 step 4: what Excel writes for an axis title that states no text.</summary>
    internal const string UntitledAxis = "Axis Title";

    /// <summary>§7: the family of a title run whose paragraph has no <c>a:defRPr</c>.</summary>
    internal const string UnstyledRunFamily = "Arial";

    /// <summary>§4 step 2: from the chart area's top edge to the title's line box, in points.</summary>
    internal const double TitleTopPadPt = 7.35;

    /// <summary>§4 step 2: from the chart area's top edge to the plot, beyond the title's line height.</summary>
    internal const double TitleBandPadPt = 20.0;

    /// <summary>§9: from the chart area's top edge to the band a side legend is centred in, beyond the title's line height.</summary>
    internal const double TitleToLegendPt = 9.0;

    /// <summary>§4 step 4: what an axis title adds to its band, beyond its line height, in points.</summary>
    internal const double AxisTitleGapPt = 9.05;

    /// <summary>§4 step 4: the same where the axis draws no labels between its title and the plot.</summary>
    internal const double BareAxisTitleGapPt = 3.0;

    /// <summary>§4 step 4: from the chart area's edge to an axis title's line box, in points.</summary>
    internal const double AxisTitleOuterPadPt = 12.6;

    /// <summary>§5: the room between two labels, in line heights, from which they are slanted rather than set upright.</summary>
    internal const double SlantedLineFactor = 1.4142135623730951;

    /// <summary>
    /// §5: how much of the height a chart has for the plot and its category labels the labels may take: a turned
    /// one is cut to it, and wrapped ones that need more are not wrapped.
    /// </summary>
    internal const double CategoryLabelShare = 0.5;

    /// <summary>In how many slots a name is set that has no room in its own, where others are missing (measured).</summary>
    internal const double LabelReachSlots = 5.0;

    /// <summary>
    /// §4 step 4: labels of half the height that a chart has under its title, and half of this, leave the least its plot
    /// is high: they slide out of a low chart rather than take its plot, in points.
    /// </summary>
    internal const double LabelShareTrimPt = 3.52;

    /// <summary>§4 step 4: the least a plot is wide or high, in points, in a chart that has no room for one.</summary>
    internal const double MinPlotPt = 0.12;

    /// <summary>§5: what the half of a chart that a label beside its bars may take loses beside the text, twice over, in points.</summary>
    internal const double SideLabelPadPt = 2.0;

    /// <summary>§4.5: how many times the chart a layout's fraction may be before it is no layout.</summary>
    internal const double LayoutReach = 100.0;

    /// <summary>§4 step 4: from the edge of what a plot stands in to the end label of an upright value axis, in points.</summary>
    internal const double EndLabelPadPt = 5.0;

    /// <summary>§5: how far above the middle of its line box a label beside its tick sits, in parts of what the line is higher than its size.</summary>
    internal const double LabelRiseShare = 0.23;

    /// <summary>§5: how far above the middle of its line box a label's middle sits, in points.</summary>
    internal const double LabelRisePt = 0.7;

    /// <summary>§5: how far a major tick mark reaches from the axis line on the side or sides it is on, in points.</summary>
    internal const double TickLengthPt = 3.15;

    /// <summary>§5: the same for a minor one.</summary>
    internal const double MinorTickLengthPt = 2.35;

    /// <summary>§5: how many minor units a major one has when the file states none.</summary>
    internal const double MinorPerMajor = 5.0;

    /// <summary>§5: how many of a label's words, and of the lines its own breaks give it, are asked whether they fit their slot.</summary>
    /// <remarks>A bound on the work, not a measurement: a label of more of them has more lines than a chart holds.</remarks>
    internal const int MaxLabelWords = 1000;

    /// <summary>§5: how many labels an axis may have for the fewest slots that hold their lines to be searched for.</summary>
    /// <remarks>A bound on the work, not a measurement.</remarks>
    internal const int MaxLabelsSearched = 5000;

    /// <summary>§5.3: the most levels of names that are drawn round the categories' own.</summary>
    /// <remarks>A bound on the work, not a measurement: a chart as high as a page has no room for more.</remarks>
    internal const int MaxOuterLevels = 32;

    /// <summary>§2: how many characters of a category's name Excel keeps.</summary>
    internal const int MaxCategoryName = 256;

    /// <summary>§5.3: how many times the width of its categories a name has under a plot once the names of its level do not fit theirs; a name at a turn of nothing and a stated step too (§5).</summary>
    internal const double WideLevelFactor = 5.0;

    /// <summary>§5: the least that each 100 of a <c>c:lblOffset</c> move an axis's labels away from it, in points: a quarter of their line otherwise.</summary>
    internal const double LeastLabelOffsetPt = 3.0;

    /// <summary>§5: the largest <c>c:lblOffset</c>.</summary>
    internal const int MaxLabelOffset = 1000;

    /// <summary>§5.3: what the row of one level of names has beyond its gap to the axis and its lines, in points.</summary>
    internal const double LevelPadPt = 0.75;

    /// <summary>§5.3: how much nearer to the chart's edge the last level's row ends than a single row of labels, in points.</summary>
    internal const double LevelEdgePt = 1.5;

    /// <summary>§5.3: the least a plot is high over names in several levels, in points: they slide out under a low chart.</summary>
    internal const double MinPlotOverLevelsPt = 6.0;

    /// <summary>§5: the most lines a category beside a <c>barDir="bar"</c> plot is wrapped to.</summary>
    /// <remarks>A bound on the work, not a measurement: Excel takes as many as the slot has room for.</remarks>
    internal const int MaxSideLabelLines = 64;

    /// <summary>§5: what ends a label that is cut.</summary>
    internal const string Ellipsis = "\u2026";

    /// <summary>§4: what a title's own box adds to its text at each end of the line, in points.</summary>
    internal const double TitleBoxPadPt = 3.05;

    /// <summary>§4: the same over the line and under it.</summary>
    internal const double TitleBoxRisePt = 1.5;

    /// <summary>§7: the font size of every chart text that states none but the title, in points.</summary>
    internal const double TextSizePt = 10.0;

    /// <summary>
    /// §7: what Excel takes for the theme of a workbook that has none — its own Office theme of 2023: these
    /// accents, Aptos Narrow, and a first line of 1 pt (measured, FS-05 §7). A workbook that was read brings it
    /// along (FS-01 §6.7.3); this is for a caller of the renderer that passes no theme.
    /// </summary>
    internal static ResolvedTheme ExcelTheme { get; } = new(
        [
            Rgba.Black,
            Rgba.White,
            Rgba.FromRgb(0x0E_2841u),
            Rgba.FromRgb(0xE8_E8E8u),
            Rgba.FromRgb(0x15_6082u),
            Rgba.FromRgb(0xE9_7132u),
            Rgba.FromRgb(0x19_6B24u),
            Rgba.FromRgb(0x0F_9ED5u),
            Rgba.FromRgb(0xA0_2B93u),
            Rgba.FromRgb(0x4E_A72Eu),
            Rgba.FromRgb(0x46_7886u),
            Rgba.FromRgb(0x96_607Du),
        ],
        "Aptos Display",
        "Aptos Narrow",
        FormatScheme.Empty with { LineStyles = [ShapeLine.Empty with { Width = 12_700 }] });

    /// <summary>§7: the width of a line that states none, when the theme's format scheme states none either.</summary>
    internal const double ThemelessLineWidthPt = 0.75;

    /// <summary>§7: the <c>a:tint</c> that takes the theme's dk1 to the default line colour, in thousandths of a percent.</summary>
    internal const int LineTint = 75_000;

    /// <summary>§7: the same for a minor gridline.</summary>
    internal const int MinorLineTint = 50_000;

    /// <summary>§7: the outline of a bar, an area, a slice or a box that states a colour and no width, in points, whatever the theme.</summary>
    internal const double OutlineWidthPt = 0.75;

    /// <summary>§8: the side of a marker whose <c>c:marker</c> states no size, in points: the schema's own default.</summary>
    internal const double MarkerSizePt = 5.0;

    /// <summary>§8: the side of one no <c>c:marker</c> states at all, beyond twice the width of its series' line, in points.</summary>
    internal const double MarkerSizeBasePt = 3.0;

    /// <summary>§9: from the edge of a side legend's own box to its samples, in points.</summary>
    internal const double LegendBoxLeftPt = 5.0;

    /// <summary>§9: how much wider than its widest entry that box is, in points.</summary>
    internal const double LegendBoxPadPt = 9.0;

    /// <summary>§9: how much further than the last entry the box of a top or bottom legend reaches, in points.</summary>
    internal const double LegendRowBoxPadPt = 4.4;

    /// <summary>§4.5: what a legend of a stated size has to share out beside its entries in one row, in points.</summary>
    internal const double OwnLegendSparePt = 3.4;

    /// <summary>§4.5: how much wider than the widest entry a column of such a legend must be, in points.</summary>
    internal const double OwnLegendCellPadPt = 5.9;

    /// <summary>§4.5: how far right of the middle of its column an entry stands, twice over, in points.</summary>
    internal const double OwnLegendShiftPt = 2.6;

    /// <summary>§4.5: what a legend of a stated width keeps free of text beside a sample and its gap, in points.</summary>
    internal const double OwnLegendTextPadPt = 4.2;

    /// <summary>§9: the widest line a legend's line sample carries, in points.</summary>
    internal const double LegendLineCapPt = 4.0;

    /// <summary>§9: the largest marker a legend's sample carries, in points.</summary>
    internal const double LegendMarkerCapPt = 6.0;

    /// <summary>§9: the same beside text of more than 10 pt, as a share of its size: 8 pt were drawn whole beside 16 (FS-05 <c>OPEN-40</c>).</summary>
    internal const double LegendMarkerCapFactor = 0.6;

    /// <summary>§4 step 1: the radius of a rounded chart area's corners, in points.</summary>
    internal const double CornerRadiusPt = 10.0;

    /// <summary>§7: how far from its accent the first and the last group of a chart with no style part may stand.</summary>
    internal const double CycleReach = 0.7;

    /// <summary>§5 step 3: how many times the data's span must fit under its larger end for the axis not to start at zero.</summary>
    internal const double ClearOfZeroFactor = 6.0;

    /// <summary>§5: from where on the General format writes an axis's label with an exponent.</summary>
    internal const double GeneralAxisLimit = 1e9;

    /// <summary>§5 step 7: the room a part of a value axis along the plot needs for each digit of the greatest value, in widths of its font's zero.</summary>
    /// <remarks>
    /// Measured at four sizes in Calibri and one in Arial — of ten divisions 37.8 sizes were too few and 38.1 enough for numbers of
    /// up to six digits — and in Aptos Narrow with up to nine.
    /// </remarks>
    internal const double ZerosADigit = 1.25;

    /// <summary>§5 step 7: the fewest digits a part of such an axis has room for.</summary>
    internal const int LeastDigitsAPart = 6;

    /// <summary>§9: a square sample's side as a fraction of the entry's font size.</summary>
    internal const double LegendSampleFactor = 0.55;

    /// <summary>§9: from a square sample to its text — this fraction of the font size, less a point.</summary>
    internal const double LegendSampleGapFactor = 0.35;

    /// <summary>§9: from a line sample to its text, in points.</summary>
    internal const double LegendLineSampleGapPt = 2.1;

    /// <summary>§9: the same from a dashed one.</summary>
    internal const double LegendDashedSampleGapPt = 2.85;

    /// <summary>§9: how much less than its samples take a side legend with lines in it keeps free for them, in points.</summary>
    internal const double LegendLineSampleTrimPt = 0.35;

    /// <summary>§9: the same with dashed ones, which keep more.</summary>
    internal const double LegendDashedSampleTrimPt = -0.4;

    /// <summary>§9: how much further apart than they are drawn the rows of a side legend are when it is asked how many fit, in points.</summary>
    /// <remarks>With <see cref="LegendRowsSparePt"/>: measured on nine legends of two and five entries in charts of 28 to 103 pt.</remarks>
    internal const double LegendFitPitchPt = 1.7;

    /// <summary>§9: what the last of those rows may lack, in points.</summary>
    internal const double LegendRowsSparePt = 1.5;

    /// <summary>§9: what one entry adds to its text's line height, in points.</summary>
    internal const double LegendEntryGapPt = 5.87;

    /// <summary>§9: from the chart area's right edge to the entries' widest text, in points.</summary>
    internal const double LegendTextEdgePt = 10.1;

    /// <summary>§9: what a side legend's reserve adds to its widest entry, in points.</summary>
    internal const double LegendColumnPadPt = 15.1;

    /// <summary>§9: the widest text a side legend holds before it wraps, as a fraction of the chart area's width.</summary>
    internal const double LegendTextCap = 0.2935;

    /// <summary>§9: the most a side legend's text column takes once an entry has wrapped, as a fraction of the chart area's width.</summary>
    internal const double LegendWrappedColumn = 0.2886;

    /// <summary>§9: from the last row of a bottom legend to the chart area's edge, in points.</summary>
    internal const double LegendRowEdgePt = 6.05;

    /// <summary>§9: how far above the plot's own top a top legend's first row begins, in points.</summary>
    internal const double LegendRowRisePt = 5.14;

    /// <summary>§9: what the chart has to have beside three times a corner legend's height for the plot to begin under it, in points.</summary>
    internal const double LegendCornerSparePt = 5.85;

    /// <summary>§9: how much lower a corner legend stands that has the plot beside it, in points.</summary>
    internal const double LegendCornerDropPt = 6.0;

    /// <summary>§9: what a top or bottom legend's reserve adds to its rows, in points.</summary>
    internal const double LegendRowPadPt = 5.98;

    /// <summary>§9: what a top or bottom legend of one row has to share out, as a share of its entries' width.</summary>
    internal const double LegendRowSpare = 0.2019;

    /// <summary>§9: the same for each entry, in points.</summary>
    internal const double LegendRowSparePerEntryPt = 3.5;

    /// <summary>§9: the same for each point of the font size, less <see cref="LegendRowSpareTrimPt"/>.</summary>
    internal const double LegendRowSparePerSize = 0.8;

    /// <summary>§9: see <see cref="LegendRowSparePerSize"/>.</summary>
    internal const double LegendRowSpareTrimPt = 4.8;

    /// <summary>§9: how much of the chart's width such a legend may take.</summary>
    internal const double LegendRowCap = 0.9;

    /// <summary>§9: how much wider than the widest entry a column of a legend of several rows is, in points.</summary>
    internal const double LegendCellPadPt = 3.15;

    /// <summary>§9: from the left edge of such a column to the sample in it, in points.</summary>
    internal const double LegendCellLeftPt = 3.5;

    /// <summary>§9: from the last of several rows to the chart area's edge, in points.</summary>
    internal const double LegendRowsEdgePt = 4.45;

    /// <summary>§9: what the reserve of a legend of several rows adds to them, in points.</summary>
    internal const double LegendRowsPadPt = 4.4;

    /// <summary>§9: how far right of the chart's middle a row's middle sits, in points.</summary>
    internal const double LegendRowShiftPt = 1.95;

    /// <summary>§9: the fraction of the inner height a top or bottom legend's rows may take.</summary>
    /// <remarks>A bound, not a measurement: Excel drew four rows on two fifths of it (FS-05 <c>OPEN-40</c>).</remarks>
    internal const double LegendReserveCap = 0.5;

    // ----------------------------------------------------------------- §10 ---

    /// <summary>§10: the vertical stack's baseline pitch as a multiple of the font size.</summary>
    internal const double VerticalStackPitchFactor = 1.1;

    // ---------------------------------------------------------------- §4.10 ---

    /// <summary>§4.10: the pixel Excel counts the field buttons of a pivot chart in, in points.</summary>
    internal const double ButtonPixelPt = 0.75;

    /// <summary>§4.10: how high a field button is, in points.</summary>
    internal const double ButtonHeightPt = 13.78;

    /// <summary>§4.10: what a row of field buttons takes of the chart, in points.</summary>
    internal const double ButtonRowPt = 19.78;

    /// <summary>§4.10: from the edge of the chart, or from the row above, to a row of field buttons, in points.</summary>
    internal const double ButtonEdgePt = 6.0;

    /// <summary>§4.10: from the chart's left edge to the buttons of the value and the row fields, in points.</summary>
    internal const double ButtonLeftPt = 8.0;

    /// <summary>§4.10: the same for those of the page fields, which stand a little further out.</summary>
    internal const double FilterButtonLeftPt = 4.0;

    /// <summary>
    /// §4.10: the size a button is measured for, whatever its text is drawn at. Excel measures it in Tahoma of 8 pt; the
    /// letters of the face that stands for its own text fonts are as wide at this size, to a pixel in a name.
    /// </summary>
    internal const double ButtonMeasuredSizePt = 8.7;

    /// <summary>§4.10: what the button of a value field is wider than its text, in pixels.</summary>
    internal const double ValueButtonPadPixels = 8.55;

    /// <summary>§4.10: the same for any other field, whose button has an arrow on the screen.</summary>
    internal const double FieldButtonPadPixels = 22.9;

    /// <summary>§4.10: what a button is wider whose field is filtered, in pixels.</summary>
    internal const double FilteredButtonPixels = 10.0;

    /// <summary>§4.10: what a field button over a side legend counts for when it is asked how many entries fit, in points.</summary>
    /// <remarks>Measured on twenty-one legends with one, two and three of them in charts of 100 to 240 pt.</remarks>
    internal const double ButtonFitPt = 31.0;

    /// <summary>
    /// §4.10: the share of the height between the rows of buttons from which on a legend in the corner, with the buttons
    /// over it, leaves the plot its own.
    /// </summary>
    /// <remarks>Measured on seventeen legends of two to five entries in charts of 170 to 480 pt: between 0.307 and 0.317.</remarks>
    internal const double ButtonCornerShare = 0.3125;

    /// <summary>§4.10: the fill of a field button, whatever the theme.</summary>
    internal static readonly Rgba ButtonFill = Rgba.White;

    /// <summary>§4.10: its edge.</summary>
    internal static readonly Rgba ButtonEdge = Rgba.FromRgb(0xD9_D9D9u);

    /// <summary>§4.10: its text.</summary>
    internal static readonly Rgba ButtonText = Rgba.Black;
}
