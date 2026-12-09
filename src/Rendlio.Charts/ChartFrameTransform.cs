using Rendlio.Ir;

namespace Rendlio.Charts;

/// <summary>
/// Sheet points → page points for one page of one sheet, as <see cref="ChartPlan.Paint"/> takes it.
/// </summary>
/// <remarks>
/// <para>
/// <b>The same three numbers <c>Rendlio.Layout.FrameTransform</c> carries, and a separate type on
/// purpose.</b> FS-00 §4 puts <c>Rendlio.Layout</c> and <c>Rendlio.Charts</c> at the same stage, so
/// neither may reference the other and this module cannot name that one. The host composes across
/// the gap: <c>Rendlio.Engine.ChartFramePainter</c> implements
/// <c>Rendlio.Layout.IChartFramePlan</c> and converts the layout's transform into this one at the
/// seam, which is the single line where the two spellings meet and the only place either assembly
/// learns the other exists.
/// </para>
/// <para>
/// <b>The arithmetic is <c>PageContent.Place</c>'s, verbatim.</b> A position takes an origin and a
/// scale; a <em>length</em> — a stroke width, a font size, a glyph advance — takes the scale alone.
/// Applying an origin to a length is the defect this pairing exists to make hard to write, which is
/// why <see cref="Scaled"/> is a member and not a multiplication at each call site.
/// </para>
/// </remarks>
/// <param name="OriginXPt">The page x, in points, that sheet-space x = 0 maps to.</param>
/// <param name="OriginYPt">The page y, in points, that sheet-space y = 0 maps to.</param>
/// <param name="Scale">FS-03 §5.3's <c>s/100</c> for the page. Always positive and finite.</param>
public readonly record struct ChartFrameTransform(double OriginXPt, double OriginYPt, double Scale)
{
    /// <summary>One sheet-space x as a page x.</summary>
    /// <param name="xPt">A sheet-space x, in points.</param>
    /// <returns>The page x, in points.</returns>
    public double MapX(double xPt) => OriginXPt + (xPt * Scale);

    /// <summary>One sheet-space y as a page y.</summary>
    /// <param name="yPt">A sheet-space y, in points.</param>
    /// <returns>The page y, in points.</returns>
    public double MapY(double yPt) => OriginYPt + (yPt * Scale);

    /// <summary>One sheet-space <em>length</em> at the page's scale. No origin: a length has no position.</summary>
    /// <param name="lengthPt">A sheet-space length, in points.</param>
    /// <returns>The page length, in points.</returns>
    public double Scaled(double lengthPt) => lengthPt * Scale;

    /// <summary>One sheet-space rectangle as a page rectangle: both corners mapped.</summary>
    /// <param name="rect">A rectangle in sheet space, top-left origin.</param>
    /// <returns>The rectangle in page space, top-left origin.</returns>
    public IrRect Map(IrRect rect) => new(
        MapX(rect.X),
        MapY(rect.Y),
        Scaled(rect.W),
        Scaled(rect.H));
}
