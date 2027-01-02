using System.Buffers;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Charts;

/// <summary>
/// Every string a chart draws, shaped through the conversion's own <see cref="TextShaper"/>: FS-05
/// §7's text defaults, §4 step 2's and §9's wrapping, and §10's turned text.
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
    private readonly Dictionary<FontKey, ChartLineMetrics> _labelLines = [];

    /// <summary>Creates the helper for one chart.</summary>
    /// <param name="context">The conversion's text pipeline and theme.</param>
    /// <param name="location">FS-09 §2's location for this chart — every shaping is reported there.</param>
    /// <param name="color">The colour of text that states none (§7).</param>
    internal ChartText(ChartRenderContext context, ReportLocation location, Rgba color)
    {
        _context = context;
        _location = location;
        DefaultColor = color;
    }

    /// <summary>
    /// The family §7 gives every chart text: the theme's minor latin typeface.
    /// </summary>
    /// <remarks>
    /// A workbook always has a theme (FS-01 §6.7.3), but a theme can state no face, and a caller can hand none
    /// over. There is nothing to substitute then, so FS-06 §1's own last-resort family is what the request
    /// carries, as <c>Rendlio.Layout.NormalFont.FallbackFamily</c> does.
    /// </remarks>
    internal string Family =>
        _context.Theme?.MinorLatinTypeface is { } typeface && !string.IsNullOrWhiteSpace(typeface)
            ? typeface
            : FontResolver.LastResortFamily;

    /// <summary>The colour of every chart text that states none: the theme's dk1, or its lt1 on a black chart (§7).</summary>
    internal Rgba DefaultColor { get; }

    /// <summary>The font one <c>c:txPr</c> or run asks for, over §7's default.</summary>
    /// <param name="props">The properties, or <see langword="null"/> when nothing states any.</param>
    /// <param name="bold">Whether the text is bold when the properties do not say — a title's default.</param>
    /// <returns>The key.</returns>
    internal FontKey Key(TextProps? props, bool bold = false) => new(
        FamilyOf(props?.Family) ?? Family,
        props?.Bold ?? bold,
        props?.Italic ?? false);

    /// <summary>
    /// The family a stated <c>a:latin/@typeface</c> names: the theme's for <c>+mn-lt</c> and
    /// <c>+mj-lt</c>, the name itself for any other, <see langword="null"/> for none.
    /// </summary>
    /// <remarks>
    /// The two references are ECMA-376's theme fonts (FS-01 §6.4), read as FS-19 §7.3 reads them for a
    /// shape's text. Excel writes <c>+mn-lt</c> on every text of a styled chart, so without this an
    /// ordinary chart asked the resolver for a family of that literal name.
    /// </remarks>
    internal string? FamilyOf(string? stated) => stated switch
    {
        null => null,
        _ when string.IsNullOrWhiteSpace(stated) => null,
        "+mj-lt" => _context.Theme?.MajorLatinTypeface is { } major && !string.IsNullOrWhiteSpace(major) ? major : Family,
        _ when stated.StartsWith("+mn-", StringComparison.Ordinal) || stated.StartsWith("+mj-", StringComparison.Ordinal) => Family,
        _ => stated,
    };

    /// <summary>One line's height at one size: the font's ascent, descent and line gap.</summary>
    internal double LineHeight(FontKey key, double sizePt)
    {
        FontMetrics metrics = Metrics(key);
        return (metrics.Ascent + metrics.Descent + metrics.LineGap) * sizePt;
    }

    /// <summary>
    /// The line an axis's label stands on, which is not <see cref="LineHeight"/>'s: that one is 1 em without its gap in
    /// Calibri, and this one 1.22 (measured, FS-05 §4.9).
    /// </summary>
    internal ChartLineMetrics LabelLine(FontKey key)
    {
        if (!_labelLines.TryGetValue(key, out ChartLineMetrics? line))
        {
            line = FontMeasurement.ReadChartLineMetrics(_context.Fonts.Resolve(key, _location));
            _labelLines.Add(key, line);
        }

        return line;
    }

    /// <summary>The baseline of a line whose line box starts at <paramref name="topPt"/>.</summary>
    internal double BaselineFromTop(FontKey key, double sizePt, double topPt)
    {
        FontMetrics metrics = Metrics(key);
        return topPt + ((metrics.Ascent + metrics.LineGap) * sizePt);
    }

    /// <summary>One text's size, with <c>c:txPr</c>'s override applied over §7's default.</summary>
    /// <param name="props">The properties the file states, or <see langword="null"/>.</param>
    /// <param name="defaultSizePt">§7's default for this text — 18 pt for a title, 10 pt otherwise.</param>
    /// <returns>The size, in points.</returns>
    internal static double Size(TextProps? props, double defaultSizePt) =>
        props?.SizePt is { } size && double.IsFinite(size) && size > 0.0 ? size : defaultSizePt;

    /// <summary>
    /// Whether a title's pairs of letters are kerned (§7): from the size its <c>@kern</c> states on, or
    /// <see langword="null"/>, which leaves it to the signs of FS-06 §6 step 5.
    /// </summary>
    /// <param name="kerningPt">What <c>@kern</c> states, in points, or <see langword="null"/>.</param>
    /// <param name="sizePt">The size the title is drawn at.</param>
    internal static bool? Kerned(double? kerningPt, double sizePt) =>
        kerningPt is > 0.0 and var least && least <= sizePt ? true : null;

    /// <summary>One text's colour, with <c>c:txPr</c>'s override applied over §7's default.</summary>
    /// <param name="props">The properties the file states, or <see langword="null"/>.</param>
    /// <returns>The colour.</returns>
    internal Rgba Color(TextProps? props) => props?.Color ?? DefaultColor;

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
    /// <b>FS-05 states no vertical rule for a label and this is <c>OPEN-32</c>'s second arm.</b> §5
    /// places a value-axis label "right-aligned 2 pt left of tick" and says where its <em>right
    /// edge</em> goes and nothing about its baseline; §9 gives a legend entry a line height and not
    /// where in it the baseline sits. Implemented as optical centring on FS-06 §5's own metrics —
    /// <c>baseline = centre + (ascent − descent) × size / 2</c> — which is the metric every other
    /// text-placing stage in this engine positions by, rather than a new constant invented here.
    /// </remarks>
    internal double CentredBaseline(FontKey key, double sizePt, double centreYPt)
    {
        FontMetrics metrics = Metrics(key);
        return centreYPt
            + ((metrics.Ascent + metrics.LineGap - metrics.Descent) * sizePt / 2.0)
            - ChartDefaults.LabelRisePt;
    }

    /// <summary>The advance width of one string at one size, in points.</summary>
    /// <param name="text">The string.</param>
    /// <param name="key">The font request.</param>
    /// <param name="sizePt">The size, in points.</param>
    /// <param name="kerned">What <see cref="Kerned"/> says of a title. Every other text is never kerned (§7).</param>
    /// <returns>The advance, in points; zero for the empty string.</returns>
    /// <remarks>
    /// Through <see cref="TextShaper.Measure"/> rather than <see cref="TextShaper.Shape"/>: §4's
    /// reserves and §9's caps need the width of text that may never be drawn — a legend entry past
    /// the clip, a label the skipping formula drops — and measuring does not put its gids in FS-06
    /// §11.1's subset union.
    /// </remarks>
    internal double Measure(string text, FontKey key, double sizePt, bool? kerned = false) =>
        text.Length == 0
            ? 0.0
            : _context.Shaper.Measure(
                [new StyledRun(text, key, sizePt, DefaultColor.Value) { Kerned = kerned }],
                _location).AdvancePt;

    /// <summary>
    /// The advance width of one string where it is no more than <paramref name="limitPt"/>, and some width past
    /// the limit where it is.
    /// </summary>
    /// <param name="text">The string.</param>
    /// <param name="key">The font request.</param>
    /// <param name="sizePt">The size, in points.</param>
    /// <param name="limitPt">What it is compared with, in points.</param>
    /// <returns>The advance, in points.</returns>
    /// <remarks>
    /// A cell holds 32,767 characters and a chart shows a few dozen of them. So a long string is asked by its
    /// beginning first, and by twice as much of it each time that still fits.
    /// </remarks>
    internal double MeasureUpTo(string text, FontKey key, double sizePt, double limitPt)
    {
        for (int length = ShortText; length < text.Length; length *= 2)
        {
            double begun = Measure(text[..length], key, sizePt);
            if (begun > limitPt)
            {
                return begun;
            }
        }

        return Measure(text, key, sizePt);
    }

    /// <summary>How many characters <see cref="MeasureUpTo"/> measures at once.</summary>
    private const int ShortText = 128;

    /// <summary>The signs that end a line wherever they stand: UAX&#160;#14's BK, CR, LF and NL.</summary>
    private static readonly SearchValues<char> LineEnds = SearchValues.Create("\n\v\f\r\u0085\u2028\u2029");

    /// <summary>One string drawn with its first glyph's origin at <paramref name="xPt"/>.</summary>
    /// <param name="text">The string.</param>
    /// <param name="key">The font request.</param>
    /// <param name="sizePt">The size, in points.</param>
    /// <param name="color">The colour.</param>
    /// <param name="xPt">Where the run starts, in sheet points.</param>
    /// <param name="baselinePt">The baseline, in sheet points.</param>
    /// <param name="kerned">As <see cref="Measure"/> takes it.</param>
    /// <returns>The ops, already at that origin; empty for the empty string.</returns>
    internal IReadOnlyList<IrOp> Draw(
        string text,
        FontKey key,
        double sizePt,
        Rgba color,
        double xPt,
        double baselinePt,
        bool? kerned = false)
    {
        if (text.Length == 0)
        {
            return [];
        }

        ShapedLine line = _context.Shaper.Shape(
            [new StyledRun(text, key, sizePt, color.Value) { Kerned = kerned }],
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
    /// <param name="most">How many lines the caller has use for; the text past them is left.</param>
    /// <param name="broken">
    /// How many letters of a word that is longer than a line stand on the first of its lines; what is left of it at last
    /// shares a line with the words behind it. Without it such a word has a line of its own, and runs over it.
    /// </param>
    /// <returns>The lines, in order; never empty for a non-empty input.</returns>
    /// <remarks>
    /// <b>FS-03 §8.5's fill, cited rather than re-derived.</b> That section already states what
    /// wrapping means in this engine — units come from <see cref="LineBreaker"/> (FS-06 §12's UAX
    /// #14 opportunities), a line takes units while it fits, a unit that fits on no line takes a
    /// line of its own rather than being broken mid-word, and a mandatory break ends a line
    /// wherever it falls. A second reading of "wrap" written here would be a second rule.
    /// </remarks>
    internal IReadOnlyList<string> Wrap(string text, FontKey key, double sizePt, double widthPt, int most = int.MaxValue, Func<string, int>? broken = null)
    {
        if (text.Length == 0)
        {
            return [];
        }

        List<string> lines = [];
        int lineStart = -1;
        int lineEnd = -1;
        bool whole = false;

        foreach (LineBreakUnit unit in LineBreaker.Units(text, _context.Shaper.Checkpoint))
        {
            if (lines.Count >= most)
            {
                return lines;
            }

            if (lineStart < 0)
            {
                // What stands before the next line break is one line where it fits whole: asked once, and not word by word.
                int length = text.AsSpan(unit.Start).IndexOfAny(LineEnds);
                whole = !unit.Mandatory && MeasureUpTo(Trimmed(text, unit.Start, length < 0 ? text.Length : unit.Start + length), key, sizePt, widthPt) <= widthPt;
                Begin(unit.Start, unit.Start + unit.Length);
            }
            else
            {
                int candidateEnd = unit.Start + unit.Length;

                // Measured on the candidate line with its trailing spaces trimmed, which is what
                // §8.5 fits: a break opportunity carries the space in front of it, and a line
                // rejected for the width of a space it would not have drawn wraps one unit early.
                if (whole || MeasureUpTo(Trimmed(text, lineStart, candidateEnd), key, sizePt, widthPt) <= widthPt)
                {
                    lineEnd = candidateEnd;
                }
                else
                {
                    lines.Add(Trimmed(text, lineStart, lineEnd));
                    Begin(unit.Start, candidateEnd);
                }
            }

            if (unit.Mandatory && lineStart >= 0)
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

        // A line begins with that unit, or with what is left of it once the lines that it fills by itself are there.
        void Begin(int start, int end)
        {
            (lineStart, lineEnd) = (start, end);
            while (broken is not null && lineStart >= 0 && lines.Count < most && Trimmed(text, lineStart, end) is { Length: > 0 } rest && MeasureUpTo(rest, key, sizePt, widthPt) > widthPt)
            {
                int taken = broken(rest);
                lines.Add(rest[..taken]);
                lineStart = taken < rest.Length ? lineStart + taken : -1;
            }
        }
    }

    /// <summary>
    /// One line of text turned about a point of its own, as filled outlines: the IR has no rotation, and
    /// this is the route FS-03 §8.6 takes for a turned cell.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="key">The font.</param>
    /// <param name="sizePt">Its size, in points.</param>
    /// <param name="color">Its colour.</param>
    /// <param name="degrees">The turn, clockwise.</param>
    /// <param name="pivot">The point the line turns about: x along the line from its start, y down from its baseline.</param>
    /// <param name="anchor">Where that point goes.</param>
    /// <param name="kerned">As <see cref="Measure"/> takes it.</param>
    /// <returns>
    /// The ops, or <see langword="null"/> when a face the shaper resolved has no outlines to turn.
    /// </returns>
    internal IReadOnlyList<IrOp>? DrawTurned(
        string text,
        FontKey key,
        double sizePt,
        Rgba color,
        double degrees,
        (double X, double Y) pivot,
        (double X, double Y) anchor,
        bool? kerned = false)
    {
        double cos = ChartMath.Cos(degrees);
        double sin = ChartMath.Sin(degrees);
        var turned = new List<IrOp>();
        foreach (IrTextOp op in Draw(text, key, sizePt, color, 0.0, 0.0, kerned).OfType<IrTextOp>())
        {
            ResolvedFont face = _context.Fonts.GetFace(op.FontId);
            if (face.FontBytes is not { Length: > 0 } || !GlyphOutlineSource.TryOpen(face, out GlyphOutlineSource? outlines))
            {
                return null;
            }

            var path = new List<IrPathSeg>();
            GlyphOrigin[] origins = GlyphPlacement.Resolve(op);
            for (int at = 0; at < origins.Length; at++)
            {
                foreach (IrPathSeg segment in outlines.Outline(op.Glyphs[at].Gid, op.SizePt))
                {
                    double[] args = new double[segment.Args.Length];
                    for (int arg = 0; arg + 1 < args.Length; arg += 2)
                    {
                        double x = segment.Args[arg] + origins[at].XPt - pivot.X;
                        double y = segment.Args[arg + 1] + origins[at].YPt - pivot.Y;
                        args[arg] = anchor.X + (x * cos) - (y * sin);
                        args[arg + 1] = anchor.Y + (x * sin) + (y * cos);
                    }

                    path.Add(new IrPathSeg(segment.Cmd, args));
                }
            }

            // Nonzero: a font's contours are wound for it.
            if (path.Count > 0)
            {
                turned.Add(new IrFillPathOp(path, op.Rgba, IrFillRule.Nonzero));
            }
        }

        return turned;
    }

    /// <summary>How far a line's top sits above its baseline, in points.</summary>
    internal double Rise(FontKey key, double sizePt)
    {
        FontMetrics metrics = Metrics(key);
        return (metrics.Ascent + metrics.LineGap) * sizePt;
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

    /// <summary>
    /// §4 step 2's wrap for a title of several styled runs: the same fill as <see cref="Wrap"/>, each
    /// candidate line measured run by run.
    /// </summary>
    /// <param name="segments">The title's runs, in order, each with its resolved style.</param>
    /// <param name="widthPt">The width to wrap to, in points.</param>
    /// <returns>
    /// Each line as a <c>[Start, End)</c> range over the runs' concatenated text, trailing white space
    /// excluded; never empty for a non-empty input.
    /// </returns>
    /// <remarks>
    /// One segment wraps exactly as <see cref="Wrap"/> wraps its text: the candidate a line is
    /// measured on is the same substring at the same key and size, and a run's advance does not
    /// depend on its colour. That is what keeps every single-run title on the page where it was.
    /// </remarks>
    internal IReadOnlyList<(int Start, int End)> WrapSegments(IReadOnlyList<TextSegment> segments, double widthPt)
    {
        string text = string.Concat(segments.Select(static segment => segment.Text));
        if (text.Length == 0)
        {
            return [];
        }

        List<(int Start, int End)> lines = [];
        int lineStart = -1;
        int lineEnd = -1;

        foreach (LineBreakUnit unit in LineBreaker.Units(text, _context.Shaper.Checkpoint))
        {
            if (lineStart < 0)
            {
                (lineStart, lineEnd) = (unit.Start, unit.Start + unit.Length);
            }
            else
            {
                int candidateEnd = unit.Start + unit.Length;
                if (MeasureRuns(Slice(segments, lineStart, TrimmedEnd(text, lineStart, candidateEnd))) <= widthPt)
                {
                    lineEnd = candidateEnd;
                }
                else
                {
                    lines.Add((lineStart, TrimmedEnd(text, lineStart, lineEnd)));
                    (lineStart, lineEnd) = (unit.Start, candidateEnd);
                }
            }

            if (unit.Mandatory)
            {
                lines.Add((lineStart, TrimmedEnd(text, lineStart, lineEnd)));
                (lineStart, lineEnd) = (-1, -1);
            }
        }

        if (lineStart >= 0)
        {
            lines.Add((lineStart, TrimmedEnd(text, lineStart, lineEnd)));
        }

        return lines;
    }

    /// <summary>
    /// The styled runs <c>[start, end)</c> of the segments' concatenated text covers, in order, with
    /// any run the range leaves empty dropped.
    /// </summary>
    /// <param name="segments">The segments.</param>
    /// <param name="start">The range's start, in the concatenated text.</param>
    /// <param name="end">The range's end, exclusive.</param>
    /// <returns>The runs.</returns>
    internal static IReadOnlyList<StyledRun> Slice(IReadOnlyList<TextSegment> segments, int start, int end)
    {
        List<StyledRun> runs = [];
        int offset = 0;
        foreach (TextSegment segment in segments)
        {
            int from = Math.Max(start, offset);
            int to = Math.Min(end, offset + segment.Text.Length);
            if (to > from)
            {
                runs.Add(new StyledRun(
                    segment.Text[(from - offset)..(to - offset)],
                    segment.Font,
                    segment.SizePt,
                    segment.Color.Value)
                {
                    Kerned = segment.Kerned,
                });
            }

            offset += segment.Text.Length;
        }

        return runs;
    }

    /// <summary>The advance of several styled runs set on one line, in points.</summary>
    /// <param name="runs">The runs, in order.</param>
    /// <returns>The advance; zero for no runs.</returns>
    internal double MeasureRuns(IReadOnlyList<StyledRun> runs) =>
        runs.Count == 0 ? 0.0 : _context.Shaper.Measure(runs, _location).AdvancePt;

    /// <summary>Several styled runs drawn as one line, the first glyph's origin at <paramref name="xPt"/>.</summary>
    /// <param name="runs">The runs, in order.</param>
    /// <param name="xPt">Where the line starts, in sheet points.</param>
    /// <param name="baselinePt">The line's one baseline, in sheet points.</param>
    /// <returns>The ops, already at that origin; empty for no runs.</returns>
    internal IReadOnlyList<IrOp> DrawRuns(IReadOnlyList<StyledRun> runs, double xPt, double baselinePt)
    {
        if (runs.Count == 0)
        {
            return [];
        }

        ShapedLine line = _context.Shaper.Shape(runs, _location);
        var ops = new List<IrOp>(line.Ops.Count);
        foreach (IrTextOp op in line.Ops)
        {
            ops.Add(op with { XPt = op.XPt + xPt, YBaselinePt = op.YBaselinePt + baselinePt });
        }

        return ops;
    }

    /// <summary>The substring <c>[start, end)</c> with its trailing white space removed.</summary>
    private static string Trimmed(string text, int start, int end) =>
        text[start..end].TrimEnd();

    /// <summary><paramref name="end"/> moved back over trailing white space, never past <paramref name="start"/>.</summary>
    private static int TrimmedEnd(string text, int start, int end)
    {
        while (end > start && char.IsWhiteSpace(text[end - 1]))
        {
            end--;
        }

        return end;
    }
}

/// <summary>
/// One styled stretch of a chart text: a <c>c:rich</c> run, with FS-05 §7's defaults and the run's
/// own <c>a:rPr</c> already applied.
/// </summary>
/// <param name="Text">The run's characters.</param>
/// <param name="Font">The face it is shaped in.</param>
/// <param name="SizePt">Its size, in points.</param>
/// <param name="Color">Its colour.</param>
/// <param name="Kerned">What <see cref="ChartText.Kerned"/> says of it.</param>
internal readonly record struct TextSegment(string Text, FontKey Font, double SizePt, Rgba Color, bool? Kerned);
