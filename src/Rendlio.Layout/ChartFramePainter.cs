using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// Sheet points → page points for one page of one sheet: FS-03 §5.3's "at emission every
/// coordinate, font size and glyph advance is multiplied by <c>s/100</c>", applied to §12's layer 7.
/// </summary>
/// <remarks>
/// <para>
/// <b>The formula, exactly.</b> A painter lays a frame out in <em>sheet</em> space — the same space
/// §14 states the anchor rectangle in — and this maps that layout onto one page:
/// </para>
/// <code>
/// x' = OriginXPt + (x × Scale)
/// y' = OriginYPt + (y × Scale)
/// </code>
/// <para>
/// where <c>OriginXPt</c> is the page x that sheet x = 0 lands on. It is composed by
/// <see cref="DrawingLayer"/> from the three things §6.5 already decided for the page, and the
/// composition is the reason a three-member transform can carry a mapping stated over four
/// quantities:
/// </para>
/// <code>
/// OriginXPt = placement.OriginXPt + (Scale × titleExtentX) − (Scale × sliceOriginX)
/// </code>
/// <para>
/// — the block's own origin, plus §6.1's repeated title band where the page repeats one (the body
/// slice is drawn after it), less the sheet-space offset of the page's first body column. Folding
/// the slice origin into the origin rather than carrying it as a fourth member is what makes this
/// the same arithmetic <c>PageContent.Place</c> applies to a cell's ops — there
/// <c>originX = page.OriginXPt + (scale × columnX)</c> and an op's own coordinates are added on
/// scaled — and one encoding of the projection is the whole reason this type exists. Substituting
/// the composition above gives back the form §14's fourth bullet states,
/// <c>x' = placementOrigin + titleExtent×Scale + (x − sliceOriginX) × Scale</c>.
/// </para>
/// <para>
/// <b>Lengths scale and do not translate.</b> A stroke width, a font size, a glyph advance and a
/// dash pitch are multiplied by <see cref="Scale"/> alone (<see cref="Scaled"/>); only positions
/// take an origin. Applying the origin to a length is the defect this pairing exists to make hard
/// to write.
/// </para>
/// <para>
/// <b>Not an IR transform.</b> FS-08's op set carries no matrix and none is proposed here (FS-08
/// §2's change control): the painter emits ops whose coordinates are already page points, exactly
/// as every other layer does.
/// </para>
/// </remarks>
/// <param name="OriginXPt">The page x, in points, that sheet-space x = 0 maps to.</param>
/// <param name="OriginYPt">The page y, in points, that sheet-space y = 0 maps to.</param>
/// <param name="Scale">
/// FS-03 §5.3's <c>s/100</c> for the page — <c>PagePlacement.ScaleFactor</c>, the one number §5.3's
/// closing paragraph makes the single place scale is applied. Always positive and finite.
/// </param>
public readonly record struct FrameTransform(double OriginXPt, double OriginYPt, double Scale)
{
    /// <summary>One sheet-space x as a page x.</summary>
    /// <param name="xPt">A sheet-space x, in points.</param>
    /// <returns>The page x, in points.</returns>
    public double MapX(double xPt) => OriginXPt + (xPt * Scale);

    /// <summary>One sheet-space y as a page y.</summary>
    /// <param name="yPt">A sheet-space y, in points.</param>
    /// <returns>The page y, in points.</returns>
    public double MapY(double yPt) => OriginYPt + (yPt * Scale);

    /// <summary>
    /// One sheet-space <em>length</em> at the page's scale — a width, a stroke, a font size, an
    /// advance. No origin is applied: a length has no position.
    /// </summary>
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

/// <summary>
/// What FS-03 §14 hands a painter about one anchored frame, before any page is in sight.
/// </summary>
/// <remarks>
/// <para>
/// <b><see cref="SheetRect"/> is the whole of the geometry, and it is in sheet points.</b> §14's
/// three bullets resolved the anchor against this module's §2/§3 metrics; a painter lays its content
/// out inside that rectangle and the page transform is applied at emission (FS-03 §5.3, and
/// <see cref="FrameTransform"/> for the formula). A painter that laid out in page points would have
/// to be re-run per page, and a frame straddling a break would then be laid out twice at two scales.
/// </para>
/// <para>
/// <b>The heights behind it are the paginated grid's, not §3.1's bases</b> — FS-03 ~~OPEN-51~~,
/// which this seam is half of. §4.2(e)'s anchor → <em>cell</em> mapping keeps the base heights,
/// because it runs before §4 has chosen a range for §3.2 to have measured; this anchor → <em>page</em>
/// mapping takes the grown ones, which is what §14's own "including auto-grown rows" describes.
/// </para>
/// <para>
/// <b><see cref="Location"/> is FS-09 §2's, composed once here</b> so that every occurrence a
/// painter writes for this frame names the same place — the sheet, the anchor's top-left cell in A1
/// where the anchor states one, and <c>xdr:cNvPr/@name</c>. It is the same composition
/// <c>Rendlio.Ooxml.DrawingFrames</c> makes for §14's report pass, so a chart the report flags and a
/// chart a painter approximates are located alike.
/// </para>
/// </remarks>
/// <param name="Sheet">The sheet the frame is anchored on.</param>
/// <param name="Frame">The frame, as FS-01's drawing reader put it on the model.</param>
/// <param name="SheetRect">§14's <c>frameRect</c> in sheet points, top-left origin.</param>
/// <param name="Location">FS-09 §2's location for the frame.</param>
public sealed record ChartFramePlanRequest(
    Sheet Sheet,
    DrawingFrame Frame,
    IrRect SheetRect,
    ReportLocation Location)
{
    /// <summary>
    /// The picture of an image part, by its name, what is cut off it, and how opaque it is drawn; or
    /// <see langword="null"/> on a run that has none to give.
    /// </summary>
    public Func<string, PictureCrop?, int?, FramePicture?>? Pictures { get; init; }
}

/// <summary>
/// One chart frame that will be drawn, laid out once in sheet space and emitted once per page that
/// holds part of it.
/// </summary>
/// <remarks>
/// <b>Plan once, paint per page.</b> A frame straddling a page break is painted on every page it
/// touches, so <see cref="Paint"/> is called once per such page with that page's own transform and
/// its own clip. Everything that does not depend on the page — the series, the axes, the text, and
/// every report occurrence the decision to draw them owes (FS-00 §3 R2) — belongs to the plan, which
/// is made whether or not any page turns out to hold the frame.
/// </remarks>
public interface IChartFramePlan
{
    /// <summary>
    /// This frame's ops for one page, in paint order, with every coordinate already in page points.
    /// </summary>
    /// <param name="transform">Sheet points → this page's points (FS-03 §5.3).</param>
    /// <param name="clip">
    /// The page rectangle the ops are clipped to — the block of the region this page opens onto the
    /// sheet, intersected with §5.4's printable body, and never the frame's own rectangle (FS-19
    /// §10.1: a rotated shape's ink leaves its box, so a <c>frameRect</c> clip would cut its
    /// corners). It is therefore the same rectangle for every frame of a region, and the frame's own
    /// rectangle decides only which pages reach it. <see cref="DrawingLayer"/> emits the
    /// <c>save</c>/<c>clipRect</c>/<c>restore</c> around the result, so an implementation does not
    /// emit them itself; the rectangle is passed because a painter may use it to skip work that
    /// falls entirely outside.
    /// </param>
    /// <returns>
    /// The ops, or an empty list when this page draws nothing of the frame. An empty result emits
    /// nothing at all — not an empty <c>save</c>/<c>restore</c> pair.
    /// </returns>
    public IReadOnlyList<IrOp> Paint(FrameTransform transform, IrRect clip);
}

/// <summary>
/// FS-03 §12 layer 7's seam for a chart frame: the one thing <c>Rendlio.Layout</c> asks of the
/// module that knows how to draw a chart (FS-05).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why an interface and not a reference.</b> FS-00 §4 puts <c>Rendlio.Charts</c> above this
/// module, so this module cannot name it; the host composes the painter onto
/// <see cref="LayoutInputs.ChartPainter"/> exactly as it composes the font resolver and the shaper.
/// A run that composes none paints no chart, and §12's detection sentence for charts stands
/// unchanged; a conversion composes one (RE-1244), and a host that lays a sheet out without
/// reaching for FS-05 — every LAY golden — is the case that sentence is still written for.
/// </para>
/// <para>
/// <b>Charts only, deliberately.</b> Pictures (RE-1248) and shapes, connectors and groups (RE-1162)
/// paint through <see cref="DrawingLayer"/>'s switch too, each through an arm of its own — and
/// neither needs a seam, because FS-03 §14.1 and FS-19 are this module's own and their painters
/// live here. Naming this one for charts is what keeps an arm's contract legible: the picture arm
/// is handed an admitted payload and a chart painter is handed a chart part, and one interface over
/// both would be an interface over neither.
/// </para>
/// </remarks>
public interface IChartFramePainter
{
    /// <summary>
    /// Plans one chart frame: what it will draw, and every report entry that decision owes.
    /// </summary>
    /// <param name="request">The frame, its sheet-space rectangle and its report location.</param>
    /// <returns>
    /// The plan, or <see langword="null"/> when the painter draws nothing for this frame. A null
    /// plan means exactly that: nothing is painted, no <c>save</c>/<c>restore</c> is emitted, and
    /// whatever the report already says about the frame stands.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <remarks>
    /// Called <b>once</b> per (selected sheet, chart frame), whether or not any page holds the
    /// frame — a chart in a file is a chart in the report even when pagination puts it off every
    /// page (FS-00 §3 R2). An implementation may therefore write its occurrences here and must not
    /// write them from <see cref="IChartFramePlan.Paint"/>, which runs once per page and would
    /// count a straddling frame twice.
    /// </remarks>
    public IChartFramePlan? Plan(ChartFramePlanRequest request);
}
