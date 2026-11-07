using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout;

/// <summary>
/// FS-04 §5.10's rendering paragraph: the box one CF icon is drawn into, and the four constants
/// that place it.
/// </summary>
/// <remarks>
/// <para><b>Measured, not provisional.</b> Every number here came off the Open 7 probe's exported
/// page (evidence <c>docs/internal/oracle-probes/FS-04-open-1-8.md</c> §8) except the 1.5 pt gap in
/// <see cref="TextGapPt"/>, which that probe could not reach and which §5.10 carries forward as
/// Open 18. They are spelled digit for digit as §5.10 spells them rather than derived from one
/// another, for the reason <see cref="LayoutConstants"/> gives about two spellings of one constant
/// — and they live here rather than there because that type is FS-03's table and these are FS-04's.
/// </para>
/// <para><b>Internal, like FS-03's own constants.</b> Open 7's resolution records a residual — the
/// clamp is 0.96 device pixels at 96 dpi and Excel snapped every row pitch to whole pixels in that
/// export, so these may yet turn out to be display-dependent. A number that may move is a number
/// that must not be on a published surface. Every consumer is a sibling inside this assembly:
/// FS-03 §12's layer 6 paints the glyph and FS-03 §8's text placement reads
/// <see cref="TextShiftPt"/>.</para>
/// <para><b>What it does not decide.</b> The cell rectangle is FS-03's (FS-00 §6, FS-03 §9) and
/// arrives as an argument; whether the glyph is drawn at all, and which one, is
/// <see cref="CfIconSelection"/>'s.</para>
/// </remarks>
internal static class CfIconBox
{
    /// <summary>
    /// FS-04 §5.10's icon side, <b>12 pt</b> — the box's width outright, and the ceiling on its
    /// height.
    /// </summary>
    /// <remarks>
    /// One constant for both because §5.10 states one number for both: "a box <b>12 pt wide</b> and
    /// <c>min(12 pt, cellHeight − 0.72 pt)</c> <b>tall</b>". The box is therefore not a square in a
    /// row too short for it — the width does not clamp, and Excel re-rasterises the glyph into the
    /// reduced height rather than shrinking it, which the probe read off the placed image's own
    /// pixel dimensions (22×22 of 24×24 tall against 22×17 of 24×17 short).
    /// </remarks>
    internal const double SidePt = 12.0;

    /// <summary>
    /// FS-04 §5.10's height clamp, <b>0.72 pt</b>: the box is <c>cellHeight − 0.72 pt</c> tall
    /// wherever that is under <see cref="SidePt"/>.
    /// </summary>
    internal const double HeightClampPt = 0.72;

    /// <summary>FS-04 §5.10's leading inset, <b>0.9 pt</b> from the cell's leading edge.</summary>
    internal const double LeadingInsetPt = 0.9;

    /// <summary>
    /// FS-04 §5.10's <c>bottom</c> inset, <b>1.08 pt</b>: the box's bottom edge sits that far above
    /// the cell's.
    /// </summary>
    /// <remarks>
    /// Constant at every row height while <see cref="HeightClampPt"/> frees only 0.72 pt, so the
    /// two do not fit in a short row and the box overhangs the cell's top edge. §5.10 measured that
    /// overhang at 0.36 pt at both 9 pt and 12 pt and states it is drawn whole; <see cref="Of"/>
    /// reproduces it from the arithmetic rather than special-casing it, and nothing here clips.
    /// </remarks>
    internal const double BottomInsetPt = 1.08;

    /// <summary>
    /// FS-04 §5.10's <c>top</c> inset, <b>2.03 pt</b>: the box's top edge sits that far below the
    /// cell's.
    /// </summary>
    internal const double TopInsetPt = 2.03;

    /// <summary>
    /// The gap FS-04 §5.10 puts between the icon box and left-aligned text, <b>1.5 pt</b>.
    /// </summary>
    /// <remarks>
    /// <b>The one number in §5.10 that is not measured.</b> Open 7's probe suppressed the value in
    /// every cell so the glyph would be the only ink in the box, so this is carried forward as
    /// FS-04 <b>Open 18</b> and is the section's documented fallback rather than a reading. It must
    /// not be tuned: §5.10's own words are "carried forward as Open 18 rather than presented as a
    /// reading", and moving it for any reason short of that probe would replace a documented
    /// provisional number with an undocumented invented one.
    /// </remarks>
    internal const double TextGapPt = 1.5;

    /// <summary>
    /// How far FS-04 §5.10 shifts <b>left-aligned</b> text right when an icon shares the cell:
    /// the box width plus <see cref="TextGapPt"/>. Centre and right alignment are unchanged.
    /// </summary>
    /// <remarks>
    /// A function of <see cref="SidePt"/> and not of the cell, because §5.10's width does not
    /// clamp — a row too short for the glyph still holds the text out by the full 13.5 pt.
    /// </remarks>
    internal const double TextShiftPt = SidePt + TextGapPt;

    /// <summary>
    /// The box FS-04 §5.10 draws one glyph into, for a cell of a given rectangle and vertical
    /// alignment.
    /// </summary>
    /// <param name="cell">The cell's rectangle in points, top-left origin (FS-00 §6, FS-03 §9).</param>
    /// <param name="vertical">
    /// The cell's <c>alignment/@vertical</c>. §5.10 places the glyph by the cell's own alignment
    /// rather than by a rule of its own, so this is the resolved style's value and not a default
    /// chosen here.
    /// </param>
    /// <returns>Where to draw the glyph, in points.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="cell"/> has a non-finite corner or a negative or non-finite side, or
    /// <paramref name="vertical"/> is not one of <see cref="VerticalAlignment"/>'s five values.
    /// </exception>
    /// <remarks>
    /// <para><b>Nothing clips.</b> §5.10: "Render it unclipped and let it overhang. The overhang is
    /// faithful rendering, not an approximation, and carries no report entry." The returned
    /// rectangle can therefore start above <paramref name="cell"/>'s top edge, by design and by
    /// measurement. The module boundary §5.10 once filed as Open 20 is settled and agrees: FS-03
    /// §8.10's per-cell clip wrapper is <b>text-only</b>, and a CF icon is an explicit exception it
    /// does not cover, so no caller in §12's layer 6 may wrap this rectangle to the cell.</para>
    /// <para><b>The overhang is arithmetic, not a branch.</b> Under <c>bottom</c> the box's top is
    /// <c>cell.Y + cell.H − 1.08 − height</c>, which for any <c>cell.H</c> below 12.72 pt lands
    /// exactly 0.36 pt above the cell — the figure §5.10 measured at 9 pt and at 12 pt — and
    /// between 12.72 and 13.08 pt overhangs by <c>13.08 − cell.H</c>, which is the other sentence
    /// of the same paragraph. One expression states both; a special case for the clamped row would
    /// be two places for them to disagree.</para>
    /// <para><b><c>justify</c> and <c>distributed</c> are <c>top</c></b>, per §5.10's sentence
    /// citing FS-03 §8.2: both are M4 there and are rendered as <c>top</c> until then, so a cell
    /// stating either has <c>top</c> as its rendered vertical alignment and the glyph sits where
    /// that cell's text does. Not an inference — the two sections say it between them.</para>
    /// </remarks>
    internal static IrRect Of(IrRect cell, VerticalAlignment vertical)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(double.IsFinite(cell.X), false);
        ArgumentOutOfRangeException.ThrowIfEqual(double.IsFinite(cell.Y), false);
        ArgumentOutOfRangeException.ThrowIfNegative(cell.W);
        ArgumentOutOfRangeException.ThrowIfNegative(cell.H);
        ArgumentOutOfRangeException.ThrowIfEqual(double.IsFinite(cell.W), false);
        ArgumentOutOfRangeException.ThrowIfEqual(double.IsFinite(cell.H), false);

        // §5.10's `min(12 pt, cellHeight − 0.72 pt)`, floored at zero. The floor is geometry and
        // not a reading of Excel: a rectangle has no negative extent, and `cellHeight < 0.72 pt` is
        // the only input that would ask for one. FS-03 excludes hidden rows from rendering, so no
        // conversion reaches it; the floor is here so that a caller who does gets an empty box
        // rather than an IrRect that CfIcon.ToFillPathOps refuses.
        double height = Math.Max(0d, Math.Min(SidePt, cell.H - HeightClampPt));

        double top = vertical switch
        {
            VerticalAlignment.Bottom => cell.Y + cell.H - BottomInsetPt - height,
            VerticalAlignment.Center => cell.Y + ((cell.H - height) / 2d),
            VerticalAlignment.Top
                or VerticalAlignment.Justify
                or VerticalAlignment.Distributed => cell.Y + TopInsetPt,
            _ => throw new ArgumentOutOfRangeException(
                nameof(vertical),
                vertical,
                "Not one of FS-01 §6.8's five ST_VerticalAlignment values."),
        };

        // The leading edge is the left one at M1. FS-04 §5.9 states the same restriction for a data
        // bar's direction in so many words — "context → LTR at M1 (RTL M5)" — and §5.10 states no
        // rule of its own, so mirroring here would be this module deciding an M5 question early.
        return new IrRect(cell.X + LeadingInsetPt, top, SidePt, height);
    }
}
