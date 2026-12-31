using Rendlio.Model;

namespace Rendlio.Text;

/// <summary>
/// FS-06 §7's three factors, and the size and baseline one <c>vertAlign</c> run is drawn at.
/// </summary>
/// <remarks>
/// <para>
/// Measured on 2026-12-30 in Excel's own PDFs, at 11 and at 24 pt, for a run and for a cell that states it (the
/// unpublished oracle-probe record <c>FS-03-cell-text</c>): 0.66 of the size, half of it up, a fifth of it down.
/// </para>
/// <para>
/// Internal, and in one place only: the row that makes room for such a run (FS-03 §3.2) reads them too.
/// </para>
/// <para>
/// <b>Nothing here re-shapes.</b> <see cref="ShapingFont"/> sets HarfBuzz's scale to the face's own
/// em square, so what shaping returns is design units and is the same whatever size the run asked
/// for — the reduced size enters at FS-06 §6.6's <c>advPt = hb_advance / upem × sizePt</c> and at the
/// emitted <c>IrTextOp.SizePt</c>, which is what "glyphs shaped at the reduced size" comes to when
/// the shaper is handed an unscaled font. It is not an approximation and owes FS-09 no entry: no
/// size-dependent decision is skipped, because the pipeline makes none. FS-06 §6.5's feature set is
/// closed and carries no <c>sups</c>/<c>subs</c>, so a super/subscript run draws the same glyph the
/// same text would draw on the baseline; §7 states scale and shift and no substitution.
/// </para>
/// </remarks>
internal static class VertAlignGeometry
{
    /// <summary>
    /// FS-06 §7's scale — <c>effective size = 2/3 × sizePt</c>: the size a super/subscript run's
    /// glyphs are shaped at, and the size its <c>IrTextOp.SizePt</c> carries.
    /// </summary>
    /// <remarks>
    /// Excel sets such glyphs in whole pixels: 7.32 pt of 11, 15.96 of 24.
    /// </remarks>
    internal const double ScaleFactor = 2.0 / 3.0;

    /// <summary>
    /// FS-06 §7's superscript shift — <c>yBaselinePt −= 0.5 × sizePt</c>, a fraction of the
    /// <b>original</b> run size.
    /// </summary>
    internal const double SuperscriptShiftFactor = 0.5;

    /// <summary>
    /// FS-06 §7's subscript shift — <c>yBaselinePt += 0.2 × sizePt</c>, a fraction of the
    /// <b>original</b> run size.
    /// </summary>
    internal const double SubscriptShiftFactor = 0.2;

    /// <summary>The same for a run that may state its own shift (<see cref="StyledRun.Raise"/>).</summary>
    /// <param name="run">The run.</param>
    /// <returns>The run's effective size and its baseline, in the segment's own coordinates.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Its <c>vertAlign</c> is not one of the three.</exception>
    internal static RunPlacement PlacementOf(StyledRun run)
    {
        RunPlacement placement = PlacementOf(run.VertAlign, run.SizePt);
        return run.Raise is { } raise ? placement with { YBaselinePt = -raise * run.SizePt } : placement;
    }

    /// <summary>
    /// FS-06 §7 for one styled run: the size its glyphs are drawn at, and the baseline they sit on.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The two multiplications are deliberately of <paramref name="sizePt"/> and not of each other:
    /// FS-06 §7 says the shifts are "computed from the <b>original</b> run size", so a shift taken
    /// off the effective size would come out at <see cref="ScaleFactor"/> of the FS's number — 3.67
    /// pt instead of 5.5 pt at 11 pt — and would still look like a superscript on the page, which
    /// is why the fixture pins the absolute value rather than only the sign.
    /// </para>
    /// <para>
    /// The superscript shift is negated and the subscript's is not, because the IR's y grows
    /// <b>downwards</b> (FS-00 §6) and a superscript sits above the baseline. The negation is applied
    /// to the product rather than folded into the constant so that the constant reads as FS-06 §7's
    /// own magnitude.
    /// </para>
    /// </remarks>
    /// <param name="vertAlign">What the run's <c>vertAlign</c> says (FS-01 §5, §6.4).</param>
    /// <param name="sizePt">The size the run asked for — the original, before any reduction.</param>
    /// <returns>The run's effective size and its baseline, in the segment's own coordinates.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="vertAlign"/> is not one of the three <c>ST_VerticalAlignRun</c> values.
    /// </exception>
    internal static RunPlacement PlacementOf(VertAlignKind vertAlign, double sizePt) => vertAlign switch
    {
        VertAlignKind.Superscript => new RunPlacement(ScaleFactor * sizePt, -(SuperscriptShiftFactor * sizePt)),
        VertAlignKind.Subscript => new RunPlacement(ScaleFactor * sizePt, SubscriptShiftFactor * sizePt),

        // The run asked for its own size on the segment's own baseline, which is what FS-06 §6 emits
        // for every run that says nothing about vertical alignment.
        VertAlignKind.Baseline => new RunPlacement(sizePt, 0.0),
        _ => throw new ArgumentOutOfRangeException(
            nameof(vertAlign),
            vertAlign,
            "A styled run's vertAlign must be one of the three ST_VerticalAlignRun values (FS-01 §5)."),
    };
}
