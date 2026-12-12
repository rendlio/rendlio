using System.Collections.ObjectModel;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §9.2's stroke geometry — the three widths, the fourteen dash arrays and
/// <c>double</c>'s pair of offsets, in one place.
/// </summary>
/// <remarks>
/// <para>
/// <b>Every value here is provisional under FS-03 OPEN-10, and none of them may be tuned.</b> §9.2
/// heads itself "provisional dash arrays — OPEN-10" and the row's discovery task is a measurement:
/// "zoomed Excel print-to-PDF sampling per style; replace §9.2's provisional arrays". No automated
/// run can drive that, and nudging an array to make a rendered page look better would replace a
/// documented provisional number with an undocumented invented one — CONTRIBUTING.md's first hard rule.
/// So the whole of §9.2 lives in this one type, and the rig's answer lands as a data edit to
/// <see cref="Widths"/> and <see cref="Dashes"/> with FS-03's own prose beside it.
/// </para>
/// <para>
/// <b>Not in <see cref="LayoutConstants"/>, on purpose.</b> That class is FS-03's scalar constants,
/// one per member with a census over them; §9.2 is a <em>table</em> — fourteen rows of (width, dash
/// array) — and folding it in would put eighteen more members into a class whose whole point is
/// that each member is classified and counted. The 1 px width here also has to stay separable from
/// <see cref="LayoutConstants.GridlineWidthPt"/>, which is the same number today under a
/// <em>different</em> open row (§7's OPEN-5): one measurement must be able to move a gridline
/// without moving every hair border.
/// </para>
/// <para>
/// <b>The widths follow §9.1's weight class, and <c>double</c> is where the two part company.</b>
/// §9.2: "Widths: 1 px = 0.75 pt, 2 px = 1.5 pt, 3 px = 2.25 pt. <c>double</c> = two 0.75 pt lines
/// with a 0.75 pt gap, centered on the edge (offsets ±0.75 pt)". So <c>double</c>'s weight
/// <em>class</em> is 3 px (§9.1's table says "3 px total (1-1-1)") while each of the two strokes it
/// draws is 1 px — which is why <see cref="WidthPt"/> is a table of its own rather than
/// <c>0.75 × BorderPrecedence.WeightPx</c>.
/// </para>
/// <para>
/// <b><c>slantDashDot</c>'s slant is not reproduced, and that is a recorded approximation.</b>
/// §9.2: "<c>slantDashDot</c> uses the <c>dashDot</c> array (the slant hatching is a raster-era
/// artefact; approximation recorded per occurrence as <c>approximated</c>)". The FS states the
/// approximation, so it is FS-09's honest-flag path — a <c>F-LAY-borders</c> occurrence at
/// <see cref="Rendlio.Report.FeatureStatus.Approximated"/> per cell that draws one — and not a
/// warning: §9 defines no W3xxx row and inventing a code would be an FS change.
/// <see cref="ReproducesItsStyleFaithfully"/> is the one predicate that says which styles owe it.
/// </para>
/// <para>Points everywhere, per FS-00 §6; no value here is derived from a px→pt conversion at run
/// time, because §9.2 spells each one in points and the document is the requirement.</para>
/// </remarks>
internal static class BorderStroke
{
    /// <summary>§9.2's 1 px width, <b>0.75 pt</b> — every rank-1 style, and each line of <c>double</c>.</summary>
    internal const double OnePixelPt = 0.75;

    /// <summary>§9.2's 2 px width, <b>1.5 pt</b> — <c>medium</c>, the three medium dashes and <c>slantDashDot</c>.</summary>
    internal const double TwoPixelsPt = 1.5;

    /// <summary>§9.2's 3 px width, <b>2.25 pt</b> — <c>thick</c>.</summary>
    internal const double ThreePixelsPt = 2.25;

    /// <summary>
    /// §9.2's offset of each of <c>double</c>'s two lines from the edge it is centered on,
    /// <b>0.75 pt</b>.
    /// </summary>
    /// <remarks>
    /// Two <see cref="OnePixelPt"/> lines at ∓ and ± this offset span
    /// <c>0.75 + 0.75 + 0.75 = 2.25 pt</c> with a 0.75 pt gap between them, which is §9.1's "3 px
    /// total (1-1-1)" for the same style. The two sentences agreeing is not a coincidence to be
    /// tidied away — it is the check that the pair of numbers is right.
    /// </remarks>
    internal const double DoubleOffsetPt = 0.75;

    /// <summary>The offsets of a style that draws one line: on the edge.</summary>
    /// <remarks>
    /// Wrapped read-only because these instances are <em>shared</em>: one array per style reaches
    /// every <see cref="Rendlio.Ir.IrLineOp.Dash"/> that style produces, and
    /// <see cref="Rendlio.Ir.IrLineOp"/> is public surface — a consumer that cast the list back to
    /// <c>double[]</c> and wrote to it would rewrite every border of that style in the document.
    /// </remarks>
    private static readonly ReadOnlyCollection<double> OnTheEdge = Array.AsReadOnly<double>([0.0]);

    /// <summary>The offsets of <c>double</c>: one line each side of the edge.</summary>
    private static readonly ReadOnlyCollection<double> EitherSide =
        Array.AsReadOnly<double>([-DoubleOffsetPt, DoubleOffsetPt]);

    /// <summary>§9.2's <c>dashed</c> array, which <c>mediumDashed</c> also uses at 1.5 pt.</summary>
    private static readonly ReadOnlyCollection<double> Dashed = Array.AsReadOnly<double>([2.25, 0.75]);

    /// <summary>§9.2's <c>dotted</c> array.</summary>
    private static readonly ReadOnlyCollection<double> Dotted = Array.AsReadOnly<double>([0.75, 0.75]);

    /// <summary>§9.2's <c>hair</c> array.</summary>
    private static readonly ReadOnlyCollection<double> Hair = Array.AsReadOnly<double>([0.75, 1.5]);

    /// <summary>§9.2's <c>dashDot</c> array, which <c>mediumDashDot</c> and <c>slantDashDot</c> also use.</summary>
    private static readonly ReadOnlyCollection<double> DashDot =
        Array.AsReadOnly<double>([2.25, 0.75, 0.75, 0.75]);

    /// <summary>§9.2's <c>dashDotDot</c> array, which <c>mediumDashDotDot</c> also uses.</summary>
    private static readonly ReadOnlyCollection<double> DashDotDot =
        Array.AsReadOnly<double>([2.25, 0.75, 0.75, 0.75, 0.75, 0.75]);

    /// <summary>
    /// The stroke width of each style, in points, indexed by <see cref="BorderStyle"/> —
    /// §9.2's three widths spread over §9.1's weight classes, with <c>double</c>'s per-line width.
    /// </summary>
    /// <remarks>
    /// <c>none</c> holds 0: it never draws (§9.1 rank 0), and a width is the one thing a caller
    /// could read off it by mistake, so the slot says what drawing nothing is worth rather than
    /// carrying a plausible number.
    /// </remarks>
    private static readonly double[] Widths = Table(
        none: 0.0,
        hair: OnePixelPt,
        thin: OnePixelPt,
        medium: TwoPixelsPt,
        thick: ThreePixelsPt,
        @double: OnePixelPt,
        dotted: OnePixelPt,
        dashed: OnePixelPt,
        dashDot: OnePixelPt,
        dashDotDot: OnePixelPt,
        mediumDashed: TwoPixelsPt,
        mediumDashDot: TwoPixelsPt,
        mediumDashDotDot: TwoPixelsPt,
        slantDashDot: TwoPixelsPt);

    /// <summary>
    /// The dash array of each style, in points, indexed by <see cref="BorderStyle"/>;
    /// <see langword="null"/> for a solid stroke, which is what FS-08 §3.1's absent <c>dash</c>
    /// means.
    /// </summary>
    private static readonly ReadOnlyCollection<double>?[] Dashes = Table<ReadOnlyCollection<double>?>(
        none: null,
        hair: Hair,
        thin: null,
        medium: null,
        thick: null,
        @double: null,
        dotted: Dotted,
        dashed: Dashed,
        dashDot: DashDot,
        dashDotDot: DashDotDot,
        mediumDashed: Dashed,
        mediumDashDot: DashDot,
        mediumDashDotDot: DashDotDot,
        slantDashDot: DashDot);

    /// <summary>The width one line of a style is stroked at, in points.</summary>
    /// <param name="style">The style.</param>
    /// <returns>0.75, 1.5 or 2.25 pt; 0 for <c>none</c>, which never draws.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is not one of FS-01 §6.6's fourteen.</exception>
    internal static double WidthPt(BorderStyle style) => Widths[Slot(style)];

    /// <summary>The on/off dash lengths of a style, in points.</summary>
    /// <param name="style">The style.</param>
    /// <returns>
    /// The array, or <see langword="null"/> for a solid stroke — the form FS-08 §3.1 gives
    /// <see cref="Rendlio.Ir.IrLineOp.Dash"/> for "solid", and FS-08 §7 rejects an empty array in
    /// its place.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is not one of FS-01 §6.6's fourteen.</exception>
    internal static IReadOnlyList<double>? Dash(BorderStyle style) => Dashes[Slot(style)];

    /// <summary>
    /// Where a style's lines sit relative to the edge, in points — signed, positive being +x for a
    /// vertical edge and +y for a horizontal one.
    /// </summary>
    /// <param name="style">The style.</param>
    /// <returns>
    /// One offset of 0 for every style but <c>double</c>, which gets <c>−0.75</c> and <c>+0.75</c>
    /// (§9.2). The count is therefore how many <c>line</c> ops one coalesced segment emits.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is not one of FS-01 §6.6's fourteen.</exception>
    internal static IReadOnlyList<double> Offsets(BorderStyle style) =>
        Slot(style) == (int)BorderStyle.Double ? EitherSide : OnTheEdge;

    /// <summary>
    /// Whether a style's own appearance is reproduced, or whether drawing it is a documented
    /// deviation §9.2 states.
    /// </summary>
    /// <param name="style">The style.</param>
    /// <returns>
    /// <see langword="false"/> for <c>slantDashDot</c> alone — §9.2 draws it with the
    /// <c>dashDot</c> array and does not reproduce the slant hatching — and
    /// <see langword="true"/> for the other thirteen.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="style"/> is not one of FS-01 §6.6's fourteen.</exception>
    /// <remarks>
    /// A predicate over the style rather than a flag on the table's rows, because it is a fact
    /// about one style that §9.2 states in prose; a column would invite a second style being marked
    /// approximate without the section saying so.
    /// </remarks>
    internal static bool ReproducesItsStyleFaithfully(BorderStyle style) =>
        Slot(style) != (int)BorderStyle.SlantDashDot;

    private static int Slot(BorderStyle style)
    {
        int slot = (int)style;
        if (slot < 0 || slot > BorderPrecedence.HighestRank)
        {
            throw new ArgumentOutOfRangeException(
                nameof(style),
                style,
                "FS-01 §6.6 declares fourteen ST_BorderStyle values and this is not one of them.");
        }

        return slot;
    }

    /// <summary>
    /// One table indexed by <see cref="BorderStyle"/>, written out style by style so that a row
    /// cannot land on the wrong slot.
    /// </summary>
    /// <remarks>
    /// Named arguments rather than a positional array literal: the enum's declaration order
    /// (FS-01 §6.6's token order) is not §9.1's rank order and not §9.2's grouping either, so a
    /// bare list of fourteen values would be fourteen chances to write the third one into the
    /// fourth slot with nothing to catch it.
    /// </remarks>
    private static T[] Table<T>(
        T none,
        T hair,
        T thin,
        T medium,
        T thick,
        T @double,
        T dotted,
        T dashed,
        T dashDot,
        T dashDotDot,
        T mediumDashed,
        T mediumDashDot,
        T mediumDashDotDot,
        T slantDashDot)
    {
        var table = new T[BorderPrecedence.HighestRank + 1];
        table[(int)BorderStyle.None] = none;
        table[(int)BorderStyle.Hair] = hair;
        table[(int)BorderStyle.Thin] = thin;
        table[(int)BorderStyle.Medium] = medium;
        table[(int)BorderStyle.Thick] = thick;
        table[(int)BorderStyle.Double] = @double;
        table[(int)BorderStyle.Dotted] = dotted;
        table[(int)BorderStyle.Dashed] = dashed;
        table[(int)BorderStyle.DashDot] = dashDot;
        table[(int)BorderStyle.DashDotDot] = dashDotDot;
        table[(int)BorderStyle.MediumDashed] = mediumDashed;
        table[(int)BorderStyle.MediumDashDot] = mediumDashDot;
        table[(int)BorderStyle.MediumDashDotDot] = mediumDashDotDot;
        table[(int)BorderStyle.SlantDashDot] = slantDashDot;
        return table;
    }
}
