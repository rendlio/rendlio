using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Charts;

/// <summary>
/// Every string a chart draws, shaped through the conversion's own <see cref="TextShaper"/>: FS-05
/// §7's text defaults, §4 step 2's wrapping, §9's truncation and §10's upright stack.
/// </summary>
/// <remarks>
/// <para>
/// <b>One shaper, and it is the sheet's.</b> See <see cref="ChartRenderContext"/>'s remarks for why
/// that is an invariant and not a convenience: <c>IrTextOp.FontId</c> indexes the conversion's one
/// <c>DocumentIr.Fonts</c> table, and FS-06 §11.1's subset union is accumulated on the shaper the
/// host later hands to the subsetter.
/// </para>
/// <para>
/// <b>Shaped at sheet size, scaled at emission.</b> Every size here is the chart's own, in points,
/// exactly as FS-05 states them; <see cref="ChartPlan.Paint"/> multiplies by the page's scale. That
/// is FS-03 §5.3's closing paragraph — scale is applied at emission, to every coordinate, font size
/// and glyph advance alike — and it is what lets one plan serve two pages at two scales.
/// </para>
/// </remarks>
internal sealed class ChartText
{
    private readonly ChartRenderContext _context;
    private readonly ReportLocation _location;
    private readonly Dictionary<FontKey, FontMetrics> _metrics = [];

    /// <summary>Creates the helper for one chart.</summary>
    /// <param name="context">The conversion's text pipeline and theme.</param>
    /// <param name="location">FS-09 §2's location for this chart — every shaping is reported there.</param>
    internal ChartText(ChartRenderContext context, ReportLocation location)
    {
        _context = context;
        _location = location;
    }

    /// <summary>
    /// The family §7 gives every chart text: the theme's minor latin typeface.
    /// </summary>
    /// <remarks>
    /// <b>A workbook with no theme is FS-05 <c>OPEN-26</c>.</b> §7 names the theme's face and states
    /// no fallback for a package that declares none. Implemented as the reading FS-01 OPEN-24 and
    /// <c>Rendlio.Layout.NormalFont.FallbackFamily</c> already take for the same shape — there is
    /// nothing to substitute, so FS-06 §1's own last-resort family is what the request carries, and
    /// the resolver's ladder answers it the way it answers any family the machine does not have.
    /// </remarks>
    internal string Family =>
        _context.Theme?.MinorLatinTypeface is { } typeface && !string.IsNullOrWhiteSpace(typeface)
            ? typeface
            : FontResolver.LastResortFamily;

    /// <summary>One text's font, with <c>c:txPr</c>'s overrides applied over §7's defaults.</summary>
    /// <param name="props">The <c>c:txPr</c>/run properties the file states, or <see langword="null"/>.</param>
    /// <returns>The key to shape with.</returns>
    internal FontKey Key(TextProps? props) => new(
        props?.Family is { } family && !string.IsNullOrWhiteSpace(family) ? family : Family,
        props?.Bold ?? false,
        props?.Italic ?? false);

    /// <summary>One text's size, with <c>c:txPr</c>'s override applied over §7's default.</summary>
    /// <param name="props">The properties the file states, or <see langword="null"/>.</param>
    /// <param name="defaultSizePt">§7's default for this text — 14 pt for a title, 10 pt otherwise.</param>
    /// <returns>The size, in points.</returns>
    internal static double Size(TextProps? props, double defaultSizePt) =>
        props?.SizePt is { } size && double.IsFinite(size) && size > 0.0 ? size : defaultSizePt;

    /// <summary>One text's colour, with <c>c:txPr</c>'s override applied over §7's default.</summary>
    /// <param name="props">The properties the file states, or <see langword="null"/>.</param>
    /// <returns>The colour.</returns>
    internal static Rgba Color(TextProps? props) => props?.Color ?? ChartDefaults.Text;

    /// <summary>FS-06 §5's metrics for one request, read once per key per chart.</summary>
    /// <param name="key">The font request.</param>
    /// <returns>The metrics of the face FS-06 §1 resolved it to.</returns>
    internal FontMetrics Metrics(FontKey key)
    {
        if (_metrics.TryGetValue(key, out FontMetrics? cached))
        {
            return cached;
        }

        FontMetrics metrics = FontMeasurement.ReadMetrics(_context.Fonts.Resolve(key, _location));
        _metrics.Add(key, metrics);
        return metrics;
    }

    /// <summary>
    /// Where a baseline goes so the text is optically centred on <paramref name="centreYPt"/>.
    /// </summary>
    /// <param name="key">The font request.</param>
    /// <param name="sizePt">The size, in points.</param>
    /// <param name="centreYPt">The y the text is to be centred on.</param>
    /// <returns>The baseline y, in points.</returns>
    /// <remarks>
    /// <b>FS-05 states no vertical rule for a label and this is <c>OPEN-26</c>'s second arm.</b> §5
    /// places a value-axis label "right-aligned 2 pt left of tick" and says where its <em>right
    /// edge</em> goes and nothing about its baseline; §9 gives a legend entry a line height and not
    /// where in it the baseline sits. Implemented as optical centring on FS-06 §5's own metrics —
    /// <c>baseline = centre + (ascent − descent) × size / 2</c> — which is the metric every other
    /// text-placing stage in this engine positions by, rather than a new constant invented here.
    /// </remarks>
    internal double CentredBaseline(FontKey key, double sizePt, double centreYPt)
    {
        FontMetrics metrics = Metrics(key);
        return centreYPt + ((metrics.Ascent - metrics.Descent) * sizePt / 2.0);
    }

    /// <summary>The advance width of one string at one size, in points.</summary>
    /// <param name="text">The string.</param>
    /// <param name="key">The font request.</param>
    /// <param name="sizePt">The size, in points.</param>
    /// <returns>The advance, in points; zero for the empty string.</returns>
    /// <remarks>
    /// Through <see cref="TextShaper.Measure"/> rather than <see cref="TextShaper.Shape"/>: §4's
    /// reserves and §9's caps need the width of text that may never be drawn — a legend entry past
    /// the clip, a label the skipping formula drops — and measuring does not put its gids in FS-06
    /// §11.1's subset union.
    /// </remarks>
    internal double Measure(string text, FontKey key, double sizePt) =>
        text.Length == 0
            ? 0.0
            : _context.Shaper.Measure(
                [new StyledRun(text, key, sizePt, ChartDefaults.Text.Value)],
                _location).AdvancePt;

    /// <summary>One string drawn with its first glyph's origin at <paramref name="xPt"/>.</summary>
    /// <param name="text">The string.</param>
    /// <param name="key">The font request.</param>
    /// <param name="sizePt">The size, in points.</param>
    /// <param name="color">The colour.</param>
    /// <param name="xPt">Where the run starts, in sheet points.</param>
    /// <param name="baselinePt">The baseline, in sheet points.</param>
    /// <returns>The ops, already at that origin; empty for the empty string.</returns>
    internal IReadOnlyList<IrOp> Draw(
        string text,
        FontKey key,
        double sizePt,
        Rgba color,
        double xPt,
        double baselinePt)
    {
        if (text.Length == 0)
        {
            return [];
        }

        ShapedLine line = _context.Shaper.Shape(
            [new StyledRun(text, key, sizePt, color.Value)],
            _location);

        var ops = new List<IrOp>(line.Ops.Count);
        foreach (IrTextOp op in line.Ops)
        {
            ops.Add(op with { XPt = op.XPt + xPt, YBaselinePt = op.YBaselinePt + baselinePt });
        }

        return ops;
    }

    /// <summary>
    /// §4 step 2's "wrap to inner width", over FS-06 §12's break opportunities.
    /// </summary>
    /// <param name="text">The title's text.</param>
    /// <param name="key">The font request.</param>
    /// <param name="sizePt">The size, in points.</param>
    /// <param name="widthPt">The width to wrap to, in points.</param>
    /// <returns>The lines, in order; never empty for a non-empty input.</returns>
    /// <remarks>
    /// <b>FS-03 §8.5's fill, cited rather than re-derived.</b> That section already states what
    /// wrapping means in this engine — units come from <see cref="LineBreaker"/> (FS-06 §12's UAX
    /// #14 opportunities), a line takes units while it fits, a unit that fits on no line takes a
    /// line of its own rather than being broken mid-word, and a mandatory break ends a line
    /// wherever it falls. A second reading of "wrap" written here would be a second rule.
    /// </remarks>
    internal IReadOnlyList<string> Wrap(string text, FontKey key, double sizePt, double widthPt)
    {
        if (text.Length == 0)
        {
            return [];
        }

        IReadOnlyList<LineBreakUnit> units = LineBreaker.Segment(text);
        List<string> lines = [];
        int lineStart = -1;
        int lineEnd = -1;

        foreach (LineBreakUnit unit in units)
        {
            if (lineStart < 0)
            {
                (lineStart, lineEnd) = (unit.Start, unit.Start + unit.Length);
            }
            else
            {
                int candidateEnd = unit.Start + unit.Length;

                // Measured on the candidate line with its trailing spaces trimmed, which is what
                // §8.5 fits: a break opportunity carries the space in front of it, and a line
                // rejected for the width of a space it would not have drawn wraps one unit early.
                if (Measure(Trimmed(text, lineStart, candidateEnd), key, sizePt) <= widthPt)
                {
                    lineEnd = candidateEnd;
                }
                else
                {
                    lines.Add(Trimmed(text, lineStart, lineEnd));
                    (lineStart, lineEnd) = (unit.Start, candidateEnd);
                }
            }

            if (unit.Mandatory)
            {
                lines.Add(Trimmed(text, lineStart, lineEnd));
                (lineStart, lineEnd) = (-1, -1);
            }
        }

        if (lineStart >= 0)
        {
            lines.Add(Trimmed(text, lineStart, lineEnd));
        }

        return lines;
    }

    /// <summary>
    /// §9's "entry text wider than 0.30 × inner.width → ellipsis-truncated".
    /// </summary>
    /// <param name="text">The entry's text.</param>
    /// <param name="key">The font request.</param>
    /// <param name="sizePt">The size, in points.</param>
    /// <param name="widthPt">The cap, in points.</param>
    /// <returns>The text as it will be drawn, and whether it was cut.</returns>
    /// <remarks>
    /// Cut at a <em>break opportunity</em> rather than at a code unit, by walking
    /// <see cref="LineBreaker"/>'s units down from the whole string: a cut between a surrogate pair
    /// or before a combining mark would produce a string no shaping can draw as the text says, and a
    /// cut mid-word is not what a reader expects an ellipsis to have eaten either. §9 states the cap
    /// and not the unit, which is the reading recorded in FS-05 <c>OPEN-26</c>.
    /// </remarks>
    internal (string Text, bool Truncated) Truncate(string text, FontKey key, double sizePt, double widthPt)
    {
        if (text.Length == 0 || Measure(text, key, sizePt) <= widthPt)
        {
            return (text, false);
        }

        IReadOnlyList<LineBreakUnit> units = LineBreaker.Segment(text);
        for (int count = units.Count - 1; count > 0; count--)
        {
            string candidate = Trimmed(text, 0, units[count - 1].Start + units[count - 1].Length)
                + ChartDefaults.LegendEllipsis;
            if (Measure(candidate, key, sizePt) <= widthPt)
            {
                return (candidate, true);
            }
        }

        // Not one break opportunity fits, which is what a single long word IS — it has exactly one
        // unit, so the loop above never ran. Cutting at a break opportunity alone would leave the
        // mark by itself and throw away every character of a name that had one; walking back by code
        // point keeps the prefix that fits. FS-05 OPEN-26(i) carries the unit §9 does not state.
        for (int end = LastCodePointBoundary(text, text.Length); end > 0; end = LastCodePointBoundary(text, end))
        {
            string candidate = text[..end] + ChartDefaults.LegendEllipsis;
            if (Measure(candidate, key, sizePt) <= widthPt)
            {
                return (candidate, true);
            }
        }

        // Not even one code point plus the mark fits, which is a cap narrower than one glyph. The
        // mark alone is what §9's "ellipsis-truncated" leaves, and it is still the honest sentence:
        // something was there and is not drawn.
        return (ChartDefaults.LegendEllipsis, true);
    }

    /// <summary>
    /// The largest index below <paramref name="end"/> that does not split a UTF-16 surrogate pair.
    /// </summary>
    /// <param name="text">The string being cut.</param>
    /// <param name="end">The exclusive end to step back from.</param>
    /// <returns>The new exclusive end, or 0 when there is nothing left to keep.</returns>
    /// <remarks>
    /// Code points rather than grapheme clusters: a cut here can separate a combining mark from the
    /// base it sits on, which is a visual artefact in a legend entry that had no break opportunity
    /// in it at all — and is a great deal better than dropping the name. The cheaper unit is also
    /// the one with no Unicode table behind it, so it cannot move between platforms, which is what
    /// the byte-identical golden acceptance asks of everything in this front.
    /// </remarks>
    private static int LastCodePointBoundary(string text, int end)
    {
        if (end <= 0)
        {
            return 0;
        }

        int next = end - 1;
        return next > 0 && char.IsLowSurrogate(text[next]) && char.IsHighSurrogate(text[next - 1])
            ? next - 1
            : next;
    }

    /// <summary>
    /// §10's upright glyph stack: one <c>TextRun</c> per grapheme cluster, sharing an x, at a
    /// baseline pitch of 1.1 × the font size.
    /// </summary>
    /// <param name="text">The axis title's text.</param>
    /// <param name="key">The font request.</param>
    /// <param name="sizePt">The size, in points.</param>
    /// <param name="color">The colour.</param>
    /// <param name="axisXPt">The vertical line each cluster is centred on, in sheet points.</param>
    /// <param name="topPt">The stack's top edge, in sheet points.</param>
    /// <returns>The ops and the stack's height, in points.</returns>
    /// <remarks>
    /// <para>
    /// <b>Shaped by <see cref="TextShaper.ShapeVertical"/> and re-pitched here.</b> FS-06 §9's stack
    /// is the same construction — one buffer per cluster, each centred on the axis — and its pitch
    /// is the resolved face's line height, where FS-05 §10 states <c>1.1 × size</c>. The two differ,
    /// so the clusters are shaped once through the conversion's shaper (which is also what records
    /// their gids in FS-06 §11.1's subset union) and each cluster's ops are then moved from §9's
    /// pitch to §10's. Segmenting the text here instead would need a second grapheme segmenter in a
    /// second assembly, and two readings of a cluster boundary is exactly one too many.
    /// </para>
    /// <para>
    /// The stack's height is the last cluster's baseline less the first, plus one pitch — the extent
    /// §4 step 4 reserves a band for.
    /// </para>
    /// </remarks>
    internal (IReadOnlyList<IrOp> Ops, double HeightPt) DrawVertical(
        string text,
        FontKey key,
        double sizePt,
        Rgba color,
        double axisXPt,
        double topPt)
    {
        if (text.Length == 0)
        {
            return ([], 0.0);
        }

        ShapedVerticalText stack = _context.Shaper.ShapeVertical(
            text,
            key,
            sizePt,
            color.Value,
            new VerticalStackOrigin(topPt, axisXPt),
            _location);

        double pitch = ChartDefaults.VerticalStackPitchFactor * sizePt;
        var ops = new List<IrOp>(stack.Ops.Count);

        for (int index = 0; index < stack.Clusters.Count; index++)
        {
            StackedCluster cluster = stack.Clusters[index];

            // §9's k-th baseline is first + k × §9's pitch; §10 wants first + k × §10's. The
            // difference is the shift, and it is zero for the first cluster whatever the pitches are.
            double shift = index * (pitch - stack.PitchPt);
            for (int op = cluster.FirstOp; op < cluster.FirstOp + cluster.OpCount; op++)
            {
                IrTextOp glyphRun = stack.Ops[op];
                ops.Add(glyphRun with { YBaselinePt = glyphRun.YBaselinePt + shift });
            }
        }

        return (ops, stack.Clusters.Count * pitch);
    }

    /// <summary>The substring <c>[start, end)</c> with its trailing white space removed.</summary>
    private static string Trimmed(string text, int start, int end) =>
        text[start..end].TrimEnd();
}
