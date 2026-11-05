using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// What one cell's conditional formatting draws, in FS-04 §7's paint order and in <b>page</b>
/// coordinates — the three groups FS-03 §12 slots into layers 3, 4 and 6.
/// </summary>
/// <remarks>
/// <para><b>Three groups rather than one list, because §12 interleaves a fourth.</b> §7's order
/// inside the cell is "background fill (base or CF-claimed) → data bar (strips/fill, border, axis
/// line) → icon FillPaths → TextRun ops (unless suppressed by showValue=0)", and FS-03 §12 puts the
/// grid borders <em>between</em> the bar and the icon, at layer 5, drawn by its own border pass over
/// the composed border facets (§9.1). A single flat list would either misplace those strokes or
/// oblige this type to emit them, and §9.3's dedup is what makes them not per-cell at all.
/// <see cref="InPaintOrder"/> is the flat reading for the one-cell case §7 states.</para>
/// <para><b>Text is not here, and its absence is the point.</b> §7's fourth item is the cell's own
/// <c>TextRun</c> ops, which FS-03 §8 lays out and FS-06 shapes; conditional formatting decides only
/// <em>whether</em> they are drawn (<see cref="SuppressTextOps"/>) and what number format produced
/// them (<see cref="CfCellFormat.NumberFormatCode"/> through <see cref="CfDisplayFormat"/>).
/// Emitting a text op here would put glyph shaping in this module.</para>
/// </remarks>
/// <param name="Background">
/// §12 layer 3 and §7's first item: the cell's background as §6 step 3 composed it — the base fill
/// where no rule claimed one, the claimed colour where one did, and <see langword="null"/> where the
/// composed fill paints nothing. One op for both cases, because §7 says "base or CF-claimed": a
/// consumer that emitted the base fill itself and then this would paint the cell twice.
/// </param>
/// <param name="DataBar">
/// §12 layer 4 and §7's second item, in §5.9's own order: the fill strips, then the outline
/// rectangle, then the axis line. Empty when no <c>dataBar</c> rule won the cell.
/// </param>
/// <param name="Icon">
/// §12 layer 6 and §7's third item: the glyph's fill paths, one per layer of the asset. Empty when no
/// <c>iconSet</c> rule won the cell.
/// </param>
/// <param name="SuppressTextOps">
/// §5.9's and §5.10's <c>showValue=0</c>, read off whichever bar and icon actually won the cell —
/// <see cref="CfResolvedFacets.SuppressTextOps"/>, carried here so the paint site has one record to
/// consult.
/// </param>
internal sealed record CfCellLayers(
    IrFillRectOp? Background,
    IReadOnlyList<IrOp> DataBar,
    IReadOnlyList<IrFillPathOp> Icon,
    bool SuppressTextOps)
{
    /// <summary>The cell with no conditional formatting on it and nothing suppressed.</summary>
    internal static CfCellLayers None { get; } = new(null, [], [], SuppressTextOps: false);

    /// <summary>
    /// The three groups concatenated in FS-04 §7's stated order — background, then bar, then icon.
    /// </summary>
    /// <remarks>
    /// §7's order for one cell, with FS-03 §12's layer 5 borders and layer 6 text left to their own
    /// passes (see the remarks on this type). It is a projection and holds no op the three members do
    /// not, so a test may pin either and they cannot disagree.
    /// </remarks>
    internal IReadOnlyList<IrOp> InPaintOrder =>
    [
        .. Background is null ? (IReadOnlyList<IrOp>)[] : [Background],
        .. DataBar,
        .. Icon,
    ];
}

/// <summary>
/// FS-04 §7's paint order inside one cell: the siblings' cell-local geometry translated into the page
/// coordinates FS-03 gives the cell.
/// </summary>
/// <remarks>
/// <para><b>This is the translation, and it is the whole of what was missing.</b> §5.8's colour is a
/// value, §5.9's <see cref="CfDataBarGeometry"/> is measured from the cell interior's top-left, and
/// §5.10's <see cref="CfIconPlan.FillOps"/> already takes a rectangle — three different frames,
/// because each section states its own geometry against what it owns (FS-00 §6). §7 is where they
/// meet the page, and doing it once here is what stops three call sites each choosing an origin.</para>
/// <para><b>Two rectangles, because §5.9 and §5.10 measure against different ones.</b> The data bar
/// is stated in <c>usable</c> — the cell <em>interior</em>, inside the grid borders (FS-03 §8.1) —
/// while §5.10's icon box is measured from the cell's own leading edge and its resolved
/// <c>@vertical</c>, and §5.10's measurement (Open 7) read it off the cell box. Passing one rectangle
/// for both would move one of the two by the border inset.</para>
/// <para><b>Pure, and no clock, culture or randomness</b> (FS-00 §3 R3/R4): every op is a function of
/// the two rectangles, the composed format and the resolved facets.</para>
/// <para><b>Internal, on the line this module already draws.</b> What a rule decided is published —
/// <see cref="CfResolvedFacets"/>, <see cref="CfDataBarPlan"/>, <see cref="CfIconPlan"/> — while the
/// geometry and the ops derived from it are not: <see cref="CfDataBar"/>, <see cref="CfIconBox"/> and
/// <see cref="CfIconAsset"/> are all internal for the same reason. The consumer is FS-03's cell pass,
/// which is this assembly (FS-00 §4 puts CF evaluation and paint both in LAYOUT), so publishing the
/// op shapes would commit the package to a geometry no consumer outside it can see.</para>
/// </remarks>
internal static class CfCellPaint
{
    /// <summary>
    /// The ops one cell's conditional formatting draws, in §7's order and in page coordinates.
    /// </summary>
    /// <param name="cell">
    /// The cell's rectangle in points, top-left origin (FS-00 §6) — the box §5.10 places the icon
    /// glyph in, and the box a merged region's paint is taken over (FS-03 §8.9).
    /// </param>
    /// <param name="interior">
    /// The cell's <b>interior</b> rectangle in points — FS-03 §8.1's inner box, inside the grid
    /// borders. §5.9's <c>usable</c> is its width and the 0.75 pt band inset is measured from its top
    /// and bottom edges.
    /// </param>
    /// <param name="composed">
    /// The cell's format after §6 step 3 — from <see cref="CfComposition.Compose"/>. Its
    /// <see cref="CfCellFormat.Fill"/> is what the background op paints, whether a rule claimed it or
    /// the base supplied it.
    /// </param>
    /// <param name="resolved">What the sheet's rules decided for the cell (§6 steps 1–2, §3 step 5).</param>
    /// <param name="vertical">
    /// The cell's resolved <c>alignment/@vertical</c> (FS-01 §6.8), which §5.10 places the icon box
    /// by — measured, not assumed: Open 7 found the glyph follows the cell's own alignment rather
    /// than being vertically centred.
    /// </param>
    /// <returns>The three groups, in §7's order.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="composed"/> or <paramref name="resolved"/> is null.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// Either rectangle has a non-finite corner or a negative or non-finite side, or
    /// <paramref name="vertical"/> is not one of FS-01 §6.8's five values.
    /// </exception>
    internal static CfCellLayers Build(
        IrRect cell,
        IrRect interior,
        CfCellFormat composed,
        CfResolvedFacets resolved,
        VerticalAlignment vertical)
    {
        ArgumentNullException.ThrowIfNull(composed);
        ArgumentNullException.ThrowIfNull(resolved);

        // Guarded here as well as inside CfIconBox, because the bar arm below reaches
        // CfDataBar.Build, which checks the two sides it is given and cannot see the origin — a
        // non-finite interior.X would otherwise leave every band edge NaN with nothing having
        // complained.
        Finite(cell, nameof(cell));
        Finite(interior, nameof(interior));

        return new CfCellLayers(
            Background(cell, composed),
            resolved.DataBar is CfDataBarPlan bar ? BarOps(interior, bar) : [],
            resolved.Icon is CfIconPlan icon ? icon.FillOps(cell, vertical) : [],
            resolved.SuppressTextOps);
    }

    /// <summary>
    /// §7's first item: the cell's background, "base or CF-claimed" — one op, because §6 step 3 has
    /// already decided which of the two the colour is.
    /// </summary>
    /// <remarks>
    /// The <em>cell</em> rectangle and not the interior: FS-03 §12 layer 3 fills a cell, and a fill
    /// inset by the border width would leave a hairline of paper along every edge of every filled
    /// cell. A composed fill of <see langword="null"/> paints nothing — which is a value and not an
    /// absence, since a <c>patternType="none"</c> claimed by a rule clears a base fill
    /// (<see cref="CfCellFormat.Fill"/>).
    /// </remarks>
    private static IrFillRectOp? Background(IrRect cell, CfCellFormat composed) =>
        composed.Fill is Rgba fill ? new IrFillRectOp(cell, fill.Value) : null;

    /// <summary>
    /// §7's second item in §5.9's own order: the fill strips, then the outline rectangle, then the
    /// axis line.
    /// </summary>
    /// <remarks>
    /// <para><b>The order is normative and the three are not interchangeable.</b> §7 spells it
    /// "strips/fill, then border, then axis line": the outline is drawn over the strips so a band edge
    /// cannot show through it, and the axis over both because a bar spanning zero starts at the axis
    /// and would otherwise bury it.</para>
    /// <para><b>Every x arrives mirrored.</b> <see cref="CfDataBar.Build"/> applies §5.9's
    /// <c>rightToLeft</c> map to the bar, its bands, its outline and its axis before this sees any of
    /// them, so nothing here reads <see cref="DataBarSpec.Direction"/> — a second read would mirror
    /// twice.</para>
    /// <para><b>Nothing is clipped and nothing is dropped.</b> §5.9 states the band inset flatly and
    /// states no minimum height or width; its <c>automatic</c> bullet records Excel omitting a
    /// sub-point rectangle and says in the same breath that "nothing below licenses dropping a bar for
    /// being narrow", and §5.10's measured answer for the same collision is to draw unclipped
    /// (FS-04 Open 20).</para>
    /// </remarks>
    private static List<IrOp> BarOps(IrRect interior, CfDataBarPlan plan)
    {
        CfDataBarGeometry geometry = CfDataBar.Build(plan, interior.W, interior.H);

        double top = interior.Y + geometry.Top;
        double bottom = interior.Y + geometry.Bottom;
        var ops = new List<IrOp>(geometry.Bands.Count + 2);

        // §5.9's strips, in the section's own order — strip 0 at the axis/leading end — which is the
        // order Bands holds them in and which a mirrored bar therefore lays out right-to-left.
        for (int at = 0; at < geometry.Bands.Count; at++)
        {
            CfBarBand band = geometry.Bands[at];
            ops.Add(new IrFillRectOp(
                Rect(interior.X + band.Left, top, band.Right - band.Left, bottom - top),
                band.Fill.Value));
        }

        // §5.9: "StrokePath rectangle on the bar outline, 0.75 pt". The rectangle is the bar's own
        // [Start, End] × [Top, Bottom] and not a band's — a bar drawn as sixteen strips has one
        // outline, which is why this reads the geometry's ends rather than the first and last band.
        if (geometry.Outline is Rgba outline)
        {
            ops.Add(new IrStrokePathOp(
                Rectangle(interior.X + geometry.Start, top, interior.X + geometry.End, bottom),
                outline.Value,
                CfDataBar.BorderWidthPt));
        }

        // §5.9: "a vertical axis Line is drawn at x = p(0) (colour = AxisColor, null → sRGB(0,0,0),
        // width 0.75 pt, dash [1.5,1.5])". The line spans the band, not the cell: it is the bar's
        // zero and the bar is what the band's two edges bound.
        if (geometry.Axis is CfBarAxis axis)
        {
            double x = interior.X + axis.X;
            ops.Add(new IrLineOp(
                x,
                top,
                x,
                bottom,
                axis.Color.Value,
                CfDataBar.AxisWidthPt,
                CfDataBar.AxisDashPt));
        }

        return ops;
    }

    /// <summary>A closed rectangle as the FS-08 §3.1 path subset spells one — <c>M L L L Z</c>.</summary>
    /// <remarks>
    /// Four <c>L</c> segments and not three: the <c>Z</c> closes the subpath, and an emitter is
    /// entitled to draw the closing segment with the join the path states rather than the cap. Written
    /// out because IR 1.0 has no rectangle path primitive (FS-08 §3.1 allows M, L, C and Z), and
    /// <see cref="IrFillRectOp"/> — which does — is a fill and cannot carry a stroke width.
    /// </remarks>
    private static IrPathSeg[] Rectangle(double left, double top, double right, double bottom) =>
    [
        new('M', [left, top]),
        new('L', [right, top]),
        new('L', [right, bottom]),
        new('L', [left, bottom]),
        new('L', [left, top]),
        new('Z', []),
    ];

    /// <summary>
    /// A rectangle from two corners, with the sides ordered so a rectangle is never negative-sided.
    /// </summary>
    /// <remarks>
    /// §5.9 clamps nothing: a row shorter than 1.5 pt puts <see cref="CfDataBarGeometry.Bottom"/>
    /// above <see cref="CfDataBarGeometry.Top"/> and inverts the band, and a mirrored bar's band may
    /// arrive with its edges the other way round. <see cref="IrRect"/> carries a width and a height
    /// rather than two corners, and <see cref="IrValidator"/> refuses a negative side — so the
    /// ordering happens here, where the corners still are corners, rather than becoming an invalid op
    /// the IR would reject for a geometry §5.9 states.
    /// </remarks>
    private static IrRect Rect(double x, double y, double w, double h) => new(
        w < 0 ? x + w : x,
        h < 0 ? y + h : y,
        Math.Abs(w),
        Math.Abs(h));

    /// <summary>The finiteness <see cref="IrValidator"/> requires of every rectangle it sees.</summary>
    private static void Finite(IrRect rect, string name)
    {
        if (!double.IsFinite(rect.X)
            || !double.IsFinite(rect.Y)
            || !double.IsFinite(rect.W)
            || !double.IsFinite(rect.H)
            || rect.W < 0
            || rect.H < 0)
        {
            throw new ArgumentOutOfRangeException(
                name,
                rect,
                "A cell rectangle has finite corners and non-negative sides (FS-00 §6, FS-08 §3).");
        }
    }
}
