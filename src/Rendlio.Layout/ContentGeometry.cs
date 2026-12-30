using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout;

/// <summary>
/// The three edge rules FS-03 §8.2's table reduces to once <c>general</c> has been classified and
/// <c>justify</c>/<c>distributed</c> have taken their M4 fallback: measure from the left inner edge,
/// centre in the inner box, or measure from the right inner edge.
/// </summary>
/// <remarks>
/// <c>fill</c> and <c>centerContinuous</c> are not edges and are not here: the first draws copies and
/// the second widens the box, so each has its own arm in <see cref="CellContentLayout"/>.
/// </remarks>
internal enum ContentEdge
{
    /// <summary>Left inner edge plus indent (§8.2 <c>left</c>; <c>general</c> over text).</summary>
    Left,

    /// <summary>Centred in the inner box, indent ignored (§8.2 <c>center</c>; <c>general</c> over booleans and errors).</summary>
    Center,

    /// <summary>Right inner edge minus indent (§8.2 <c>right</c>; <c>general</c> over numbers, dates and times).</summary>
    Right,
}

/// <summary>
/// FS-03 §8.1–§8.4 as arithmetic over the numbers the cell pass has already measured: the inner
/// box, the indent, the horizontal start of a text block, the whole-copy count of a <c>fill</c>,
/// the vertical position of a single-line block and its baseline, and §8.10's "provably fits".
/// </summary>
/// <remarks>
/// <para>
/// <b>Cell-local sheet space throughout.</b> Every input and output is in points at scale 1,
/// measured from the cell rect's top-left corner: <c>x</c> grows right and <c>y</c> grows down
/// (FS-00 §6), and the page's origin, §6.5's centering translation and §5.3's scale are applied by
/// the page walk afterwards, in one place. Stating the rules cell-locally is what lets a test pin
/// each of them with four numbers.
/// </para>
/// <para>
/// <b>Every constant is <see cref="LayoutConstants"/>'.</b> The insets and the indent clamp are
/// FS-stated; the indent multiplier is the one OPEN-2's rig run measured, and nothing here
/// re-spells it.
/// <see cref="LayoutConstants.Eps"/> sits where §8.2 puts it — inside the <c>fill</c> floor and on
/// the tolerant side of every fit comparison — so a block whose right edge lands one representation
/// step past the inner box is not clipped for it.
/// </para>
/// <para>
/// Pure: functions of their arguments, no state, no culture, no clock (FS-03 §1, FS-00 §3 R4).
/// </para>
/// </remarks>
internal static class ContentGeometry
{
    /// <summary>§8.1's <c>wIn = w − 3</c>: the cell width less the horizontal inset on each side.</summary>
    /// <param name="widthPt">The cell rect's width, in points.</param>
    /// <returns>The inner width. Negative when the cell is narrower than its two insets — admitted, and the callers answer it.</returns>
    internal static double InnerWidth(double widthPt) => widthPt - (2.0 * LayoutConstants.HorizontalTextInsetPt);

    /// <summary>§8.1's <c>hIn = h − 1.5</c>: the cell height less the vertical inset top and bottom.</summary>
    /// <param name="heightPt">The cell rect's height, in points.</param>
    /// <returns>The inner height, on the same terms as <see cref="InnerWidth"/>.</returns>
    internal static double InnerHeight(double heightPt) => heightPt - (2.0 * LayoutConstants.VerticalTextInsetPt);

    /// <summary>
    /// §8.4's indent: the stored count as Excel keeps it, in a byte, times the measured unit
    /// (<see cref="LayoutConstants.IndentSpaceAdvances"/> space advances — OPEN-2, resolved).
    /// </summary>
    /// <param name="indentUnits">The <c>alignment/@indent</c> the cell states.</param>
    /// <param name="spaceAdvance">
    /// The advance of U+0020 in the workbook's <b>Normal</b> font at the Normal font's size, in
    /// points or in printer pixels — <em>not</em> the cell's. Which font this is measured on is what OPEN-2's rig run
    /// changed; the caller resolves it, because this seam has no style table.
    /// </param>
    /// <returns>The indent, in the unit of the advance; zero for a zero count.</returns>
    /// <remarks>
    /// Whether the indent applies at all is the caller's: §8.4 admits it for <c>left</c>,
    /// <c>right</c> and <c>distributed</c> only, and that is an alignment question rather than a
    /// measurement. One function for the page and for the range (<see cref="TextReach"/>), so that a cell is not
    /// drawn past the columns that were counted for it.
    /// </remarks>
    internal static double Indent(int indentUnits, double spaceAdvance) =>
        Math.Max(0, indentUnits) % LayoutConstants.IndentModulus * LayoutConstants.IndentSpaceAdvances * spaceAdvance;

    /// <summary>§8.2's three edge rules: where a text block of a given width starts.</summary>
    /// <param name="edge">Which edge the alignment measures from.</param>
    /// <param name="innerLeft">The inner box's left edge — <see cref="LayoutConstants.HorizontalTextInsetPt"/> for a cell.</param>
    /// <param name="innerWidth">The inner box's width — <see cref="InnerWidth"/> for a cell, the union's for a centerContinuous run.</param>
    /// <param name="textWidthPt">The block's advance width, in points.</param>
    /// <param name="indentPt">§8.4's indent, already zero where the alignment ignores it.</param>
    /// <returns>The <c>x</c> the block's pen starts at.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="edge"/> is not one of the three.</exception>
    internal static double HorizontalStart(
        ContentEdge edge,
        double innerLeft,
        double innerWidth,
        double textWidthPt,
        double indentPt) => edge switch
        {
            ContentEdge.Left => innerLeft + indentPt,
            ContentEdge.Center => innerLeft + ((innerWidth - textWidthPt) / 2.0),
            ContentEdge.Right => innerLeft + innerWidth - indentPt - textWidthPt,
            _ => throw new ArgumentOutOfRangeException(nameof(edge), edge, "FS-03 §8.2 has three edge rules."),
        };

    /// <summary>
    /// §8.2's <c>fill</c> row: <c>k = Floor((wIn + EPS)/textW)</c> whole copies, never a partial one —
    /// the provisional whole-copies rule OPEN-8 verifies.
    /// </summary>
    /// <param name="innerWidth">The inner box's width.</param>
    /// <param name="textWidthPt">One copy's advance width.</param>
    /// <returns>How many copies to draw; zero when none fits, and zero for a copy of no width.</returns>
    /// <remarks>
    /// <para>
    /// The zero-width arm is not §8.2's — the row divides by <c>textW</c> and states nothing for a
    /// string every glyph of which has no advance — but the only alternatives are a division by
    /// zero and an unbounded count, and drawing nothing is what an infinitely repeated zero-width
    /// string looks like. Reachable only from a string of zero-advance glyphs (a lone combining
    /// mark, a default-ignorable); no report entry, because no W3xxx row describes it and nothing
    /// visible was approximated.
    /// </para>
    /// <para>
    /// A count past <see cref="int.MaxValue"/> is not a page of text either; it is refused rather
    /// than wrapped, on the terms FS-02's <c>SegmentFillResolver.Count</c> refuses its own.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The count would not fit an <see cref="int"/>.</exception>
    internal static int FillCopies(double innerWidth, double textWidthPt)
    {
        if (!(textWidthPt > 0.0))
        {
            return 0;
        }

        double copies = Math.Floor((innerWidth + LayoutConstants.Eps) / textWidthPt);
        if (copies <= 0.0)
        {
            return 0;
        }

        if (copies > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(
                nameof(innerWidth),
                innerWidth,
                FormattableString.Invariant(
                    $"FS-03 §8.2's fill rule asks for {copies} copies of a {textWidthPt} pt string, which is not a cell's worth of text."));
        }

        return (int)copies;
    }

    /// <summary>§8.3's three placements of a content block of one line inside the inner box.</summary>
    /// <param name="vertical">The effective vertical alignment — <c>top</c>, <c>center</c> or <c>bottom</c>.</param>
    /// <param name="innerTop">The inner box's top edge — <see cref="LayoutConstants.VerticalTextInsetPt"/> for a cell.</param>
    /// <param name="innerHeight">The inner box's height — <see cref="InnerHeight"/>.</param>
    /// <param name="blockHeightPt">The block's height: <c>lines × lineHeightPt</c>, one line here.</param>
    /// <returns>The <c>y</c> of the block's top edge.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="vertical"/> is <c>justify</c> or <c>distributed</c>, which the caller maps to
    /// <c>top</c> (§8.3's M4 fallback) before asking, or a value FS-01 §6.8 does not define.
    /// </exception>
    internal static double BlockTop(
        VerticalAlignment vertical,
        double innerTop,
        double innerHeight,
        double blockHeightPt) => vertical switch
        {
            VerticalAlignment.Top => innerTop,
            VerticalAlignment.Center => innerTop + ((innerHeight - blockHeightPt) / 2.0),
            VerticalAlignment.Bottom => innerTop + innerHeight - blockHeightPt,
            _ => throw new ArgumentOutOfRangeException(
                nameof(vertical),
                vertical,
                "FS-03 §8.3 places top, center and bottom; justify and distributed take the top fallback before reaching here."),
        };

    /// <summary>§8.3: "First line's baseline = block top + ascent" — FS-06 §5's ascent at the cell's size.</summary>
    /// <param name="blockTop">The block's top edge.</param>
    /// <param name="metrics">The cell font's metrics (FS-06 §5).</param>
    /// <param name="sizePt">The cell font's size, in points.</param>
    /// <returns>The baseline the first line's pen sits on (FS-00 §6: <c>yBaselinePt</c> is the baseline).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="metrics"/> is <see langword="null"/>.</exception>
    internal static double Baseline(double blockTop, FontMetrics metrics, double sizePt)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        return blockTop + (metrics.Ascent * sizePt);
    }

    /// <summary>
    /// §8.10's "content provably fits": the block's advance box lies inside the allowed rect, to
    /// <see cref="LayoutConstants.Eps"/> on every side.
    /// </summary>
    /// <param name="left">The block's left edge.</param>
    /// <param name="right">The block's right edge — left plus its advance width.</param>
    /// <param name="top">The block's top edge.</param>
    /// <param name="bottom">The block's bottom edge — top plus its line height.</param>
    /// <param name="allowed">The allowed paint rect (§8.8 step 3 / §8.10), cell-local.</param>
    /// <returns>Whether the clip wrapper may be skipped.</returns>
    /// <remarks>
    /// "Fits" is defined on advances and line height — the pure computation §8.10 says it is — and
    /// not on ink: a glyph's side bearing or a swash may still cross the box by a fraction of a
    /// point, which §8.10 accepts in exchange for the op-count economy of skipping the wrapper.
    /// </remarks>
    internal static bool Fits(double left, double right, double top, double bottom, IrRect allowed) =>
        left >= allowed.X - LayoutConstants.Eps
        && right <= allowed.X + allowed.W + LayoutConstants.Eps
        && top >= allowed.Y - LayoutConstants.Eps
        && bottom <= allowed.Y + allowed.H + LayoutConstants.Eps;

    /// <summary>
    /// One op of a shaped segment moved to where the segment was placed: the addition
    /// <see cref="ShapedLine"/>'s own remarks name, applied to FS-06 §8's rules as well as to its
    /// glyphs.
    /// </summary>
    /// <param name="op">A <c>text</c> or <c>fillRect</c> op in the segment's own coordinates.</param>
    /// <param name="dxPt">Where the segment's pen starts.</param>
    /// <param name="dyPt">The segment's baseline, or a stack's top edge.</param>
    /// <returns>The op in the caller's coordinates.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="op"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The op is neither a <c>text</c> nor a <c>fillRect</c> — the two kinds FS-06 §6 and §8 produce
    /// between them.
    /// </exception>
    /// <remarks>
    /// <para>
    /// <b>One expression for both kinds and for every caller</b>, which is what stops a rule and the
    /// run it crosses being moved by two arithmetics. A <c>text</c> op's position is its pen and its
    /// baseline; a <c>fillRect</c>'s is its rect's corner, and its width and height do not move —
    /// so the two are the same translation written differently, and writing it twice is how a rule
    /// ends up a line-height away from its glyphs when only one of the two is later scaled.
    /// </para>
    /// <para>
    /// It is not §5.3's scale and not §6.5's page origin: those are the page walk's, applied once in
    /// <see cref="PageContent"/> after this stage has finished in cell-local sheet space.
    /// </para>
    /// </remarks>
    internal static IrOp Translate(IrOp op, double dxPt, double dyPt)
    {
        ArgumentNullException.ThrowIfNull(op);

        return op switch
        {
            IrTextOp text => text with { XPt = text.XPt + dxPt, YBaselinePt = text.YBaselinePt + dyPt },
            IrFillRectOp rect => rect with
            {
                Rect = new IrRect(rect.Rect.X + dxPt, rect.Rect.Y + dyPt, rect.Rect.W, rect.Rect.H),
            },
            _ => throw new InvalidOperationException(
                $"FS-06 handed back a {op.Op} op for a segment; only text and fillRect are expected."),
        };
    }
}
