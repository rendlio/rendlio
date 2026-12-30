using Rendlio.Ir;

namespace Rendlio.Layout;

/// <summary>
/// Where one page's content block lands on its page (FS-03 §6.5), for the emission path that draws
/// §12's layers 2–7 into it.
/// </summary>
/// <remarks>
/// <para>
/// §6.5: "content block = titles + body slice at final scale; <c>horizontalCentered</c> → translate
/// the block so its width is centered inside <c>[left, pageW−right]</c>; <c>verticalCentered</c>
/// likewise. Otherwise the block is anchored top-left at <c>(left, top)</c>." The block's size is the
/// slice's sheet-space extent — the repeated titles where the slice repeats them, plus its body —
/// multiplied by <c>s/100</c>, which §5.3's closing paragraph makes the one place scale is applied.
/// </para>
/// <para>
/// Kept beside the <see cref="PageSlice"/> rather than on it, because the slice is deliberately
/// geometry-free (its own remarks) and this is the geometry a later child recomputes from it and
/// from the same grid. Headers and footers are not placed here: §6.5 says they are never affected by
/// centering, and §11 owns them.
/// </para>
/// </remarks>
/// <param name="Slice">The page's slice of the sheet.</param>
/// <param name="ScaleFactor">§5.3's <c>s/100</c>, by which every sheet-space coordinate on this page is multiplied.</param>
/// <param name="BlockWidthPt">The content block's width on the page, in points, after scaling.</param>
/// <param name="BlockHeightPt">The content block's height on the page, in points, after scaling.</param>
/// <param name="OriginXPt">The page x of the block's top-left corner, in points.</param>
/// <param name="OriginYPt">The page y of the block's top-left corner, in points.</param>
internal sealed record PagePlacement(
    PageSlice Slice,
    double ScaleFactor,
    double BlockWidthPt,
    double BlockHeightPt,
    double OriginXPt,
    double OriginYPt)
{
    /// <summary>
    /// The same page for its drawings: Excel sets the cells <see cref="LayoutConstants.BlockInsetPt"/> in
    /// from the margin and anchors a picture or a shape to the margin itself.
    /// </summary>
    internal PagePlacement ForDrawings => this with
    {
        OriginXPt = OriginXPt - LayoutConstants.BlockInsetPt,
        OriginYPt = OriginYPt - LayoutConstants.BlockInsetPt,
    };
}

/// <summary>
/// FS-03 §5.4's printable body and §6.5's centering, as arithmetic over a
/// <see cref="ResolvedPageSetup"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>The printable body is floored at zero — FS-03 OPEN-28.</b> §5.4 states the body rect as
/// <c>x ∈ [left, pageW − right]</c> and says nothing about margins that leave no width or height,
/// which <c>xsd:double</c> admits and no reader rejects. A negative extent is not a rectangle FS-08 §7
/// accepts (<c>NegativeLength</c>) and a negative budget would make every column oversize twice over,
/// so the extent is floored at zero here: a page with no printable body clips everything, every
/// column and row of it is §6.3 step 4's own strip, and W3003/W3004 say so once per column and row.
/// No report entry of its own, on OPEN-17's disposition — the table has no code for it. The row's
/// discovery task is in FS-03's Open-decisions table.
/// </para>
/// <para>
/// <b>A block wider or taller than the body is anchored, not centered — FS-03 OPEN-27.</b> §6.5's
/// translation for a block that does not fit would be negative, moving the block's left edge off the
/// body and discarding the start of the very column §6.3 step 4 clipped at the page edge; §6.6 says
/// that column is "clipped at the page edge", which is the anchored reading. So the offset is floored
/// at zero. Reachable only through an oversize strip or band (every other strip fits its budget), and
/// recorded as a row because §6.5 does not say which of the two readings it means.
/// </para>
/// </remarks>
internal static class PageGeometry
{
    /// <summary>§5.4's printable width, <c>pageW − left − right</c>, floored at zero (OPEN-28).</summary>
    /// <param name="setup">The resolved page setup.</param>
    /// <returns>The printable width in points.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="setup"/> is <see langword="null"/>.</exception>
    internal static double PrintableWidthPt(ResolvedPageSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        return Math.Max(0.0, setup.PaperWPt - setup.Margins.Left - setup.Margins.Right);
    }

    /// <summary>§5.4's printable height, <c>pageH − top − bottom</c>, floored at zero (OPEN-28).</summary>
    /// <param name="setup">The resolved page setup.</param>
    /// <returns>The printable height in points.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="setup"/> is <see langword="null"/>.</exception>
    internal static double PrintableHeightPt(ResolvedPageSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        return Math.Max(0.0, setup.PaperHPt - setup.Margins.Top - setup.Margins.Bottom);
    }

    /// <summary>What §6.3 may fill of the printable width: Excel keeps a fixed strip of it free.</summary>
    /// <param name="setup">The resolved page setup.</param>
    /// <returns>The width in points, floored at zero.</returns>
    internal static double BudgetWidthPt(ResolvedPageSetup setup) =>
        Math.Max(0.0, PrintableWidthPt(setup) - LayoutConstants.PageReservePt);

    /// <summary>What §6.3 may fill of the printable height, on the same terms.</summary>
    /// <param name="setup">The resolved page setup.</param>
    /// <returns>The height in points, floored at zero.</returns>
    internal static double BudgetHeightPt(ResolvedPageSetup setup) =>
        Math.Max(0.0, PrintableHeightPt(setup) - LayoutConstants.PageReservePt);

    /// <summary>
    /// §5.4's printable body rect — §12's clip for layers 2–7 — top-left origin, in points.
    /// </summary>
    /// <param name="setup">The resolved page setup.</param>
    /// <returns>The rect.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="setup"/> is <see langword="null"/>.</exception>
    internal static IrRect BodyRect(ResolvedPageSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        return new IrRect(
            setup.Margins.Left,
            setup.Margins.Top,
            PrintableWidthPt(setup),
            PrintableHeightPt(setup));
    }

    /// <summary>§6.5 for one page: the block's size at final scale and where it is anchored.</summary>
    /// <param name="slice">The page's slice.</param>
    /// <param name="setup">The resolved page setup.</param>
    /// <param name="blockWidthSheetPt">
    /// The block's width in sheet space: the repeated title columns' extent where
    /// <see cref="PageSlice.TitleCols"/> is set, plus the strip's.
    /// </param>
    /// <param name="blockHeightSheetPt">The block's height in sheet space, on the same terms.</param>
    /// <returns>The placement.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slice"/> or <paramref name="setup"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A block extent is negative or not finite.</exception>
    internal static PagePlacement Place(
        PageSlice slice,
        ResolvedPageSetup setup,
        double blockWidthSheetPt,
        double blockHeightSheetPt)
    {
        ArgumentNullException.ThrowIfNull(slice);
        ArgumentNullException.ThrowIfNull(setup);
        Length(blockWidthSheetPt, nameof(blockWidthSheetPt));
        Length(blockHeightSheetPt, nameof(blockHeightSheetPt));

        double factor = setup.ScalePercent / 100.0;
        double width = blockWidthSheetPt * factor;
        double height = blockHeightSheetPt * factor;

        // Centered inside [left, pageW − right]: the translation is half of what the body has to
        // spare, and never negative (OPEN-27).
        const double extra = LayoutConstants.CentredBlockExtraPt;
        double dx = setup.HCenter ? Math.Max(0.0, (PrintableWidthPt(setup) - width - extra) / 2.0) : 0.0;
        double dy = setup.VCenter ? Math.Max(0.0, (PrintableHeightPt(setup) - height - extra) / 2.0) : 0.0;

        return new PagePlacement(
            slice,
            factor,
            width,
            height,
            setup.Margins.Left + dx + LayoutConstants.BlockInsetPt,
            setup.Margins.Top + dy + LayoutConstants.BlockInsetPt);
    }

    private static void Length(double value, string name)
    {
        if (!double.IsFinite(value) || value < 0.0)
        {
            throw new ArgumentOutOfRangeException(name, value, "A block extent must be a finite, non-negative number of points.");
        }
    }
}
