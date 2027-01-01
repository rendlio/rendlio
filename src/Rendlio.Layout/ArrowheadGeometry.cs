using System.Collections.Immutable;
using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// <c>ST_LineEndType</c> — which head an <c>a:headEnd</c>/<c>a:tailEnd</c> draws (ECMA-376 Part 1
/// §20.1.10.33).
/// </summary>
internal enum ArrowheadType
{
    /// <summary><c>none</c>. No head. The default when the attribute is absent.</summary>
    None,

    /// <summary><c>triangle</c>. A solid triangle, filled.</summary>
    Triangle,

    /// <summary><c>stealth</c>. A triangle with a notched back, filled.</summary>
    Stealth,

    /// <summary><c>diamond</c>. A rhombus, filled.</summary>
    Diamond,

    /// <summary><c>oval</c>. An ellipse centred on the line end, filled.</summary>
    Oval,

    /// <summary><c>arrow</c>. An open chevron — the one type that is stroked, not filled.</summary>
    Arrow,
}

/// <summary>
/// <c>ST_LineEndWidth</c> and <c>ST_LineEndLength</c> — the three sizes each dimension takes
/// (§20.1.10.34, §20.1.10.32).
/// </summary>
internal enum ArrowheadSize
{
    /// <summary><c>sm</c>.</summary>
    Small,

    /// <summary><c>med</c>. The default when the attribute is absent.</summary>
    Medium,

    /// <summary><c>lg</c>.</summary>
    Large,
}

/// <summary>
/// One arrowhead: its outline in the line-end frame, whether that outline is filled or stroked, and
/// the two lengths FS-19 §5.2 places it by.
/// </summary>
/// <param name="Segments">
/// The head in its own frame — tip at the origin, <c>+x</c> pointing the way the head points — in
/// points (FS-19 §5.3). Empty for <see cref="ArrowheadType.None"/> and for a width that is not a
/// drawn one.
/// </param>
/// <param name="Filled">
/// <see langword="true"/> when the outline is a region to fill, <see langword="false"/> when it is
/// a stroke. FS-19 §5.3: <c>arrow</c> is the one open head and therefore the one stroked one, which
/// is what makes §5 rule 2's inset a per-type question rather than a single number.
/// </param>
/// <param name="InsetPt">
/// How far back along the line the stroke stops, in points — FS-19 §5.2's "the shaft stops" column,
/// measured. <c>len − base/2</c> for <c>triangle</c> and <c>len − base</c> for <c>stealth</c>, so
/// the stroke ends inside the head's back rather than short of it; <b>zero</b> for <c>diamond</c>
/// and <c>oval</c>, which §5.2 measures the shaft running to its own end under; and zero for
/// <c>arrow</c>, which is stroked over the line end rather than in place of it.
/// </param>
/// <param name="OverhangPt">
/// How far past the line end the tip sits, in points — FS-19 §5.2's "the head reaches past the line
/// end by" column, net of <see cref="InsetPt"/>. Zero for <c>triangle</c> and <c>stealth</c>, whose
/// tip <em>is</em> the line end; <c>len/2</c> for <c>diamond</c> and <c>oval</c>, which §5.2
/// measures as centred on the end point. Kept apart from <see cref="Segments"/> rather than baked
/// into them, so that §5.3's outline table and §5.2's placement rule each stay literally what this
/// type implements: a caller translates by this much along the frame's <c>+x</c> before applying
/// <see cref="ArrowheadGeometry.TryFrameFor"/>'s transform.
/// </param>
internal sealed record Arrowhead(
    ImmutableArray<IrPathSeg> Segments,
    bool Filled,
    double InsetPt,
    double OverhangPt);

/// <summary>
/// FS-19 §5's arrowhead geometry: <c>@type</c> × <c>@w</c> × <c>@len</c> into an outline (§5.3),
/// sized and placed by §5.2's measured rule.
/// </summary>
/// <remarks>
/// <para>
/// <b>The sizes are measured, and FS-19 OPEN-11 is resolved.</b> §5.2 states
/// <c>head length = k(@len) · base(w)</c> and <c>head width = k(@w) · base(w)</c>, with
/// <c>k(sm, med, lg) = (2, 3, 5)</c> and <c>base(w) = max(w, 2 pt)</c> over the drawn line width —
/// fitted over 216 readings with residual zero on the 144 cells of the four closed heads
/// (the unpublished oracle-probe record <c>FS-19-open-rows</c> §3.4 and §4.9). The FS text is still the
/// requirement: §5.2 carries the numbers and this type implements them, stating nothing of its own.
/// </para>
/// <para>
/// <b><c>arrow</c> is the one type §5.2 gives no size rule</b>, and it is not given one here. §5.2
/// records why: an open barb has a thickness of its own, so its extents are neither
/// <c>k · base</c> nor a clean function of it, and it is the one type whose 0.5 pt readings differ
/// from its 1 pt ones, so even the clamp does not hold for it. Its outline is drawn at the closed
/// heads' multiples as the documented fallback, which is what keeps an <c>a:headEnd</c> or
/// <c>a:tailEnd</c> of that type <c>approximated</c> with <b>W4207</b> where the other four no
/// longer need to be. Nothing is reported from here — the painter records it (FS-19 §11), which is
/// why this type touches no <c>ReportBuilder</c>.
/// </para>
/// <para>
/// <b>One inset is implemented knowing it is one base short — FS-19 OPEN-35.</b> §5.2's
/// <c>stealth</c> row states <c>len − base</c>, and the readings it was fitted from give that only
/// at <c>len="sm"</c> and <c>len="med"</c>; their twelve <c>len="lg"</c> cells give
/// <c>len − 2 · base</c>. The row is what is implemented, because the FS text is the requirement
/// and a desk re-read of one table is not a re-measurement — so a <c>stealth</c> head at
/// <c>len="lg"</c> lets its stroke run one line width further into it than the export shows. OPEN-35
/// carries the re-fit, and it is a deviation on one <c>@len</c> of one of the six types.
/// </para>
/// <para>
/// <b>A width that is not a drawn one draws no head.</b> A zero, negative or non-finite
/// <c>lineWidthPt</c> yields an empty outline rather than the clamp's 2 pt head: §5.2's rule is
/// stated over <em>the drawn line width</em>, and a stroke that paints nothing has no end for a
/// head to sit on. Nothing is invented in either direction — no head is drawn, and no minimum
/// stroke is assumed on the file's behalf.
/// </para>
/// <para>
/// <b>The frame has its tip at the origin.</b> <c>+x</c> points the way the head points — outward
/// along the line at a tail end, and back along it at a head end — so the body of every head
/// occupies <c>x ≤ 0</c> and the tip is the one point every type shares. A caller places a head by
/// composing a rotation for the end tangent with a translation to the end point, which is what
/// <see cref="TryFrameFor"/> builds, and offsetting by <see cref="Arrowhead.OverhangPt"/>.
/// </para>
/// <para>
/// <b>Scaling is with the line width and nothing else.</b> §5 rule 3 scales the width itself with
/// the page scale factor "and with nothing else" — measured, with OPEN-4 and OPEN-20 both resolved
/// — so a head sized off the resolved width inherits that and no second rule is needed here. The
/// clamp rides along with it: a 3 pt stroke at <c>@scale="50"</c> is a drawn 1.5 pt stroke, and
/// <c>base</c> is 2 pt for it exactly as it is for a stated 1.5 pt one.
/// </para>
/// </remarks>
internal static class ArrowheadGeometry
{
    /// <summary>
    /// <c>base(w)</c> — the length both of a head's dimensions are multiples of, in points.
    /// </summary>
    /// <param name="lineWidthPt">The drawn stroke width, in points.</param>
    /// <returns><c>max(w, 2 pt)</c>.</returns>
    /// <remarks>
    /// FS-19 §5.2's clamp, and it is a measured half of the rule rather than a safety floor. Two
    /// stroke widths could not have found it: at 1 pt and 3 pt the ladders are {4, 6, 10} and
    /// {6, 9, 15}, which this rule and a linear <c>k · (1.5 + w/2)</c> reproduce identically. They
    /// disagree at 0.5 pt and at 6 pt, both discriminating widths were exported, and both agree
    /// with the clamp (record §4.9).
    /// </remarks>
    internal static double BasePt(double lineWidthPt) => Math.Max(lineWidthPt, 2.0);

    /// <summary>
    /// <c>k(@w)</c> — the width of a head in multiples of <see cref="BasePt"/>, per
    /// <c>ST_LineEndWidth</c> value.
    /// </summary>
    /// <remarks>
    /// FS-19 §5.2's measured <c>k(sm, med, lg) = (2, 3, 5)</c>. The step is not uniform and that is
    /// the reading rather than a smoothing: <c>lg</c> is five bases across, not four, on all
    /// thirty-six of its cells.
    /// </remarks>
    internal static double WidthMultiple(ArrowheadSize size) => size switch
    {
        ArrowheadSize.Small => 2.0,
        ArrowheadSize.Medium => 3.0,
        ArrowheadSize.Large => 5.0,
        _ => throw new ArgumentOutOfRangeException(nameof(size), size, "not an ST_LineEndWidth value"),
    };

    /// <summary>
    /// <c>k(@len)</c> — the length of a head in multiples of <see cref="BasePt"/>, per
    /// <c>ST_LineEndLength</c> value.
    /// </summary>
    /// <remarks>
    /// The same <c>k</c> the width takes, which is what §5.2's one formula with two arguments says:
    /// a <c>med</c>/<c>med</c> head is therefore as long as it is wide. The two dimensions are
    /// independent attributes and are kept independent here — a <c>w="lg" len="sm"</c> head is
    /// stubby and wide because that is what the file asked for, and §5.3 says so outright.
    /// </remarks>
    internal static double LengthMultiple(ArrowheadSize size) => WidthMultiple(size);

    /// <summary>
    /// Builds one arrowhead in the line-end frame.
    /// </summary>
    /// <param name="type"><c>@type</c>.</param>
    /// <param name="width"><c>@w</c>.</param>
    /// <param name="length"><c>@len</c>.</param>
    /// <param name="lineWidthPt">The resolved stroke width, in points (FS-19 §5: <c>emu / 12700</c>).</param>
    /// <returns>
    /// The head. An empty outline for <see cref="ArrowheadType.None"/> and for a non-positive or
    /// non-finite width, for the reason this type's remarks give.
    /// </returns>
    internal static Arrowhead Build(
        ArrowheadType type,
        ArrowheadSize width,
        ArrowheadSize length,
        double lineWidthPt)
    {
        if (type == ArrowheadType.None || !double.IsFinite(lineWidthPt) || lineWidthPt <= 0.0)
        {
            return new Arrowhead([], Filled: false, InsetPt: 0.0, OverhangPt: 0.0);
        }

        double basePt = BasePt(lineWidthPt);
        double w = WidthMultiple(width) * basePt;
        double len = LengthMultiple(length) * basePt;
        double half = w / 2.0;

        // Both insets below stay positive whatever the size pair: len is at least two bases, so
        // len − base/2 is at least 1.5 of them and len − base at least one. No clamp is needed and
        // none is applied — a clamp here would be a rule §5.2 does not state.
        return type switch
        {
            // A solid triangle: tip forward, flat back. §5.2's shaft stop leaves the stroke ending
            // half a base inside the back edge rather than short of it, so no cap shows behind the
            // head — which is what makes the stop a measurement and not a rounding.
            ArrowheadType.Triangle => new Arrowhead(
                [
                    new IrPathSeg('M', [0.0, 0.0]),
                    new IrPathSeg('L', [-len, -half]),
                    new IrPathSeg('L', [-len, half]),
                    new IrPathSeg('Z', []),
                ],
                Filled: true,
                InsetPt: len - (basePt / 2.0),
                OverhangPt: 0.0),

            // A triangle whose back is notched forward to 0.6 · len — FS-19 §5.3's outline, and the
            // one thing that distinguishes it from `triangle` at the same size. The notch is why it
            // earns a whole base of overlap where the triangle earns half of one.
            ArrowheadType.Stealth => new Arrowhead(
                [
                    new IrPathSeg('M', [0.0, 0.0]),
                    new IrPathSeg('L', [-len, -half]),
                    new IrPathSeg('L', [-0.6 * len, 0.0]),
                    new IrPathSeg('L', [-len, half]),
                    new IrPathSeg('Z', []),
                ],
                Filled: true,
                InsetPt: len - basePt,
                OverhangPt: 0.0),

            // A rhombus: tip, the two flanks at −len/2, the tail at −len. §5.2 measures the shaft
            // running to its own end and the head straddling that point, so the inset is zero and
            // the whole placement is the overhang.
            ArrowheadType.Diamond => new Arrowhead(
                [
                    new IrPathSeg('M', [0.0, 0.0]),
                    new IrPathSeg('L', [-len / 2.0, -half]),
                    new IrPathSeg('L', [-len, 0.0]),
                    new IrPathSeg('L', [-len / 2.0, half]),
                    new IrPathSeg('Z', []),
                ],
                Filled: true,
                InsetPt: 0.0,
                OverhangPt: len / 2.0),

            ArrowheadType.Oval => Oval(len, half),

            // An open chevron, stroked rather than filled: two legs meeting at the tip, with no
            // back edge to close. The one type §5 rule 2's inset does not apply to — the line runs
            // to its own end and the chevron is drawn over it — and the one type §5.2 sizes by no
            // rule, which is why it alone stays `approximated` with W4207.
            ArrowheadType.Arrow => new Arrowhead(
                [
                    new IrPathSeg('M', [-len, -half]),
                    new IrPathSeg('L', [0.0, 0.0]),
                    new IrPathSeg('L', [-len, half]),
                ],
                Filled: false,
                InsetPt: 0.0,
                OverhangPt: 0.0),

            _ => throw new ArgumentOutOfRangeException(nameof(type), type, "not an ST_LineEndType value"),
        };
    }

    /// <summary>
    /// The transform that places a head built by <see cref="Build"/> at a path's end, pointing the
    /// way the path leaves it.
    /// </summary>
    /// <param name="segments">The path the head sits on — <c>M</c>/<c>L</c>/<c>C</c>/<c>Z</c>.</param>
    /// <param name="atStart">
    /// <see langword="true"/> for an <c>a:headEnd</c> — the path's first point, with the head
    /// pointing <em>back</em> along the way the path leaves it — and <see langword="false"/> for an
    /// <c>a:tailEnd</c> at the last point, pointing on.
    /// </param>
    /// <param name="transform">The placement, or <see cref="ShapeTransform.Identity"/> on failure.</param>
    /// <returns>
    /// <see langword="false"/> when the path has no usable tangent at that end: fewer than two
    /// distinct points, or a coordinate that is not finite. FS-19 §5 rule 2 makes the tangent the
    /// head's orientation, and a path that has none has no orientation to give it.
    /// </returns>
    /// <remarks>
    /// <para>
    /// <b>The tangent of a <c>C</c> is its last control leg</b> — from the second control point to
    /// the end point — because that is the curve's own direction there: <c>P′(1) = 3·(P₃ − C₂)</c>
    /// is that leg times a positive scalar, so the leg and the derivative point the same way and no
    /// differentiation is needed. Read off the <em>control polygon</em> rather than off a flattened
    /// chord, which is the same direction only to within the flattening step and would read a
    /// vertical exit as 7° off it.
    /// </para>
    /// <para>
    /// <b>A degenerate leg falls back to the previous vertex:</b> a cubic whose second control
    /// point coincides with its end has a zero last leg, and the vertex before it is then the best
    /// statement of where the curve was going. The same fallback runs for a zero-length <c>L</c>,
    /// and it walks backwards through as many coincident vertices as it meets, across a segment
    /// boundary if it has to.
    /// </para>
    /// <para>
    /// <b>The rotation is built from the leg, not from an angle.</b> Turning the leg into degrees
    /// and back would put an arc tangent and a sine on a path that needs neither: the unit leg
    /// <c>(dx, dy)/‖·‖</c> <em>is</em> <c>(cos θ, sin θ)</c> for the angle wanted, so it goes
    /// straight into the matrix. One square root, which IEEE-754 requires to be correctly rounded,
    /// and no trigonometry at all.
    /// </para>
    /// </remarks>
    internal static bool TryFrameFor(
        ImmutableArray<IrPathSeg> segments,
        bool atStart,
        out ShapeTransform transform)
    {
        transform = ShapeTransform.Identity;

        // The control polygon of the run the head sits on. Its first leg is the path's outgoing
        // direction and its last leg the incoming one, which is what makes the tangent readable
        // without differentiating anything: for a cubic the last leg is C2 → P3, and
        // P'(1) = 3·(P3 − C2) is that leg times a positive scalar, so the two point the same way.
        if (!TryControlPolygon(segments, atStart, out ImmutableArray<(double X, double Y)> polygon))
        {
            return false;
        }

        (double X, double Y) tip = atStart ? polygon[0] : polygon[^1];

        // Walk inward from the tip until the vertices differ — the degenerate-leg fallback. A cubic
        // whose second control point coincides with its end has a zero last leg, and the vertex
        // before it is then the best statement of where the curve was going; the walk continues
        // through as many coincident vertices as it meets, and across a segment boundary.
        (double X, double Y)? behind = null;
        for (int step = 1; step < polygon.Length; step++)
        {
            (double X, double Y) candidate = atStart ? polygon[step] : polygon[^(step + 1)];
            if (candidate.X != tip.X || candidate.Y != tip.Y)
            {
                behind = candidate;
                break;
            }
        }

        if (behind is not (double bx, double by))
        {
            return false;
        }

        // The head points AWAY from the vertex behind it: outward at a tail end, and back out of
        // the path at a head end, which is the same expression because the walk started from the
        // correct end.
        double dx = tip.X - bx;
        double dy = tip.Y - by;
        double lengthSquared = (dx * dx) + (dy * dy);
        if (!double.IsFinite(lengthSquared) || lengthSquared <= 0.0)
        {
            return false;
        }

        double norm = Math.Sqrt(lengthSquared);
        double cos = dx / norm;
        double sin = dy / norm;

        if (!double.IsFinite(tip.X) || !double.IsFinite(tip.Y)
            || !double.IsFinite(cos) || !double.IsFinite(sin))
        {
            return false;
        }

        // Clockwise-positive about a top-left origin (FS-00 §6), then translated to the tip — the
        // same matrix shape ShapeTransform.Rotate builds, with the unit tangent already in hand.
        // No arc tangent and no sine: (dx, dy)/‖·‖ IS (cos θ, sin θ) for the angle wanted, and one
        // square root is the whole of the trigonometry.
        transform = new ShapeTransform(cos, sin, -sin, cos, tip.X, tip.Y);
        return true;
    }

    /// <summary>
    /// The control-polygon vertices of the run an arrowhead sits on, in path order.
    /// </summary>
    /// <param name="segments">The path.</param>
    /// <param name="atStart">
    /// <see langword="true"/> for the first <c>M</c>-delimited run, <see langword="false"/> for the
    /// last — which is where the stroke itself begins and ends. FS-19 §5's arrowheads belong to a
    /// connector's or a shape's stroke, which is one open run in every case §5 states.
    /// </param>
    /// <param name="polygon">The vertices, or empty when there is no usable run.</param>
    /// <returns><see langword="false"/> when the run has fewer than two vertices.</returns>
    /// <remarks>
    /// <c>Z</c> closes the run back to its own first vertex, so the closing edge is appended as a
    /// leg: a closed path's end tangent is that edge and not the last curve's. An arrowhead on a
    /// closed path is not a thing §5 describes, but reading it consistently is cheaper than a rule
    /// about it.
    /// </remarks>
    private static bool TryControlPolygon(
        ImmutableArray<IrPathSeg> segments,
        bool atStart,
        out ImmutableArray<(double X, double Y)> polygon)
    {
        polygon = [];

        if (segments.IsDefaultOrEmpty)
        {
            return false;
        }

        List<(double X, double Y)> current = [];
        List<(double X, double Y)>? first = null;
        List<(double X, double Y)>? last = null;

        void Close()
        {
            if (current.Count > 1)
            {
                first ??= current;
                last = current;
            }

            current = [];
        }

        foreach (IrPathSeg segment in segments)
        {
            switch (segment.Cmd)
            {
                case 'M':
                    Close();
                    current = [(segment.Args[0], segment.Args[1])];
                    break;

                case 'L':
                    current.Add((segment.Args[0], segment.Args[1]));
                    break;

                case 'C':
                    current.Add((segment.Args[0], segment.Args[1]));
                    current.Add((segment.Args[2], segment.Args[3]));
                    current.Add((segment.Args[4], segment.Args[5]));
                    break;

                case 'Z':
                    if (current.Count > 1)
                    {
                        current.Add(current[0]);
                    }

                    Close();
                    break;

                default:
                    return false;
            }
        }

        Close();

        List<(double X, double Y)>? chosen = atStart ? first : last;
        if (chosen is null)
        {
            return false;
        }

        polygon = [.. chosen];
        return true;
    }

    /// <summary>An ellipse of the head's length and width, its rightmost point at the origin.</summary>
    /// <remarks>
    /// The four-cubic circle approximation, control offset <c>κ·r</c> with
    /// <c>κ = 4/3·(√2 − 1) = 0.5522847498307933</c> — the exact value <c>k = 4/3·tan(θ/4)</c> takes
    /// at a quarter turn, which is what FS-05 §3.3's rule gives here and what
    /// <c>spec/icons/README.md</c> records the icons' circles being drawn with. Placed like the
    /// diamond: §5.2 measures the shaft running to its own end and the ellipse centred on it, so
    /// the inset is zero and the overhang is half the head's length.
    /// </remarks>
    private static Arrowhead Oval(double length, double halfWidth)
    {
        double rx = length / 2.0;
        double ry = halfWidth;
        double cx = -rx;
        double kx = Kappa * rx;
        double ky = Kappa * ry;

        return new Arrowhead(
            [
                new IrPathSeg('M', [cx + rx, 0.0]),
                new IrPathSeg('C', [cx + rx, ky, cx + kx, ry, cx, ry]),
                new IrPathSeg('C', [cx - kx, ry, cx - rx, ky, cx - rx, 0.0]),
                new IrPathSeg('C', [cx - rx, -ky, cx - kx, -ry, cx, -ry]),
                new IrPathSeg('C', [cx + kx, -ry, cx + rx, -ky, cx + rx, 0.0]),
                new IrPathSeg('Z', []),
            ],
            Filled: true,
            InsetPt: 0.0,
            OverhangPt: rx);
    }

    /// <summary>
    /// <c>4/3·tan(45°/2) = 4/3·(√2 − 1)</c>, the control offset of a quarter-turn cubic.
    /// </summary>
    /// <remarks>
    /// Spelled from <see cref="Math.Sqrt(double)"/> rather than as a decimal literal so the value is
    /// the correctly rounded one on every platform and the derivation is on the page.
    /// </remarks>
    internal static readonly double Kappa = 4.0 / 3.0 * (Math.Sqrt(2.0) - 1.0);
}
