using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §14.1 and FS-01 §2.1 for one anchored <c>xdr:pic</c>: whether layer 7 draws it, what it
/// draws, and the one <c>F-IMG-picture</c> occurrence that decision owes.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is drawn: the admitted payload, whole, into §14's rectangle.</b> A picture whose bytes
/// FS-01 §2.1's images module admitted to <see cref="WorkbookModel.Media"/> is drawn as one
/// <c>image</c> op over its <c>frameRect</c> — FS-08 §3.1's op draws "scaled into rect", which is
/// <c>a:stretch</c>'s default meaning and what §14.1 measured every ordinary picture to be — or, when
/// it is cropped, over the larger rectangle its crop implies under a clip to <c>frameRect</c>.
/// <see cref="DrawingLayer"/> owns the rest of the placement: it maps the rectangle onto every page
/// whose slice it reaches and wraps each page's op in that page's own clip, so a picture straddling
/// a break is drawn whole on each page with the same sheet-relative rectangle and cut differently —
/// §14.1's "a frame is drawn whole under a per-page clip", measured.
/// </para>
/// <para>
/// <b>What is not drawn, and the grade each owes.</b> §14.1: <c>cNvPr/@hidden</c> and
/// <c>clientData/@fPrintsWithSheet="0"</c> "are not painted at all" and earn <c>skipped</c> — faithful
/// absences, not approximations. A picture with no usable bytes — dangling, linked, no
/// <c>a:blip</c>, or a part the images module did not admit — is <c>unsupported</c>, in the words
/// FS-01 §2.1 owes each of the four. So is a picture whose anchor states no rectangle: FS-03 §14
/// "defines nothing" for one, the picture is in the file and is not on the page, and this module
/// mints no warning code to carry that loss — the reason FS-19 §11's <c>skipped</c> for the same
/// anchor on a shape, which W4211 carries, is not borrowed. A rectangle with no area covers no part
/// of any page and is <c>skipped</c>, which is FS-19 §11's grade for the same rectangle.
/// </para>
/// <para>
/// <b>A crop is drawn, not approximated (RE-1298).</b> §14.1: <c>a:srcRect</c> crops the source and
/// <c>frameRect</c> is the window that remains, so the whole raster is drawn over the rectangle the
/// section's inverse recovers and clipped to <c>frameRect</c> — <c>clipRect</c> + <c>image</c>, the
/// one construct of the sub-section FS-08 §3.1's op set expresses. The inverse is measured exact for
/// an inset and for an outset, where the window is larger than the raster and the margin is paper.
/// A crop that leaves less than one pixel of its source visible on either axis is not drawn at all,
/// because Excel paints such a picture on no page — a faithful absence, <c>skipped</c>, the grade
/// §14.1 gives <c>@hidden</c>. What Excel's export adds — snapping an inset window's edges to whole
/// source pixels, under a third of a point on every crop the template census found — is FS-03
/// <b>OPEN-60</b>'s.
/// </para>
/// <para>
/// <b>What is drawn by the documented fallback.</b> §14.1: "any construct it cannot reproduce ships
/// the documented fallback and is reported at the moment of decision … the untransformed picture
/// in its anchor rectangle, plus one <c>F-IMG-picture</c> occurrence at <c>approximated</c>". Every
/// construct but the crop takes that fallback: a turn (<c>a:xfrm/@rot</c>), the two mirrors
/// (<c>@flipH</c>, <c>@flipV</c>), a tile (<c>a:tile</c>), and everything
/// <see cref="PictureConstructs"/> names — a blip's recolour and transparency effects, a stated
/// <c>a:fillRect</c>, Office's artistic effects, and the outline, fill, geometry and effect blocks
/// of the picture's own <c>xdr:spPr</c>. A crop beside one of them is still drawn: the fallback is
/// the picture without the constructs it names, and the crop is not one of them. The occurrence's
/// <c>detail</c> is one fixed sentence for that whole rule (FS-09 §6), and <b>W3023</b> (info)
/// names, per picture, every construct it carries — so a turned-and-outlined picture is two losses
/// on one line rather than one loss in the count. Rotation and mirror need an IR transform (FS-08
/// §3.2 has none; IR-RFC-002 is the proposal). The recolour transfer functions §14.1 measured need
/// a stage that rewrites a payload's samples, and none exists: this module hands the back-ends the
/// admitted bytes verbatim and decodes nothing.
/// </para>
/// <para>
/// <b>Once per (sheet, frame), whatever pages hold it.</b> Every entry is written when the plan is
/// made (FS-00 §3 R2) and the plan writes none: <see cref="PictureFramePlan.Paint"/> runs once per
/// page and a straddling picture would otherwise count twice. A diagnose asks the same question
/// without a page through <see cref="Grade"/>, which writes what <see cref="Plan"/> writes.
/// </para>
/// <para>
/// <b>Every <c>F-IMG-picture</c> occurrence is this type's.</b> FS-19 §11: "a frame kind layer 7
/// draws is reported by the layer at the moment of drawing; the pre-render emitter reports only the
/// kinds it does not yet draw". <c>Rendlio.Ooxml.DrawingFrames</c> stopped reporting
/// <c>xdr:pic</c> in the change that made pictures draw (RE-1248), byteless and hidden ones
/// included, so each picture earns exactly one sentence and it is this one.
/// </para>
/// <para>
/// <b>An SVG picture's one sentence is <c>F-IMG-svg</c>, not this id</b> (RE-1254). A picture whose
/// blip carries an <c>asvg:svgBlip</c> is planned, graded and skipped through
/// <see cref="SvgPictureArm"/>, which FS-01 §2.1.1 makes the owner of every such picture whichever of
/// its two payloads ends up drawn — so the picture is still reported exactly once, under the id its
/// subsection names.
/// </para>
/// <para>
/// Pure over (frame, rectangle, media): no clock, no culture, no randomness (FS-00 §3 R4) — the one
/// number formatted into a message is formatted in the invariant culture.
/// </para>
/// </remarks>
internal static class PictureFramePainter
{
    /// <summary>A whole turn in <c>@rot</c>'s 60000ths of a degree: the identity, as a rotation.</summary>
    private const int FullTurn = 21_600_000;

    /// <summary><c>@rot</c>'s units per degree.</summary>
    private const double UnitsPerDegree = 60_000.0;

    /// <summary>
    /// How a turn is written into W3023: degrees, to six places — enough that no turn
    /// <see cref="Unapplied"/> lists rounds to "0°", since <c>@rot</c>'s smallest step is 1/60000°.
    /// </summary>
    private const string DegreesFormat = "0.######";

    /// <summary><c>a:srcRect</c>'s units in a whole: thousandths of a percent, so 100000.</summary>
    private const long WholeCrop = 100_000;

    private const string RenderedDetail =
        "§14.1: the picture is drawn into its anchor rectangle on every page that rectangle reaches, "
        + "each time whole and clipped to that page's own part of the sheet; a cropped one is its "
        + "whole source over the rectangle its a:srcRect implies, clipped to the anchor rectangle.";

    private const string FallbackDetail =
        "§14.1: the picture carries a construct layer 7 does not reproduce yet — a turn or a mirror "
        + "(a:xfrm/@rot, @flipH, @flipV), a tile or a stated a:fillRect, an a:blip effect such as a "
        + "recolour or a transparency, or an outline, fill, geometry or effect in its xdr:spPr — so "
        + "the documented fallback is drawn instead: the untransformed picture stretched to its "
        + "anchor rectangle, through its a:srcRect window when it states one. W3023 names which "
        + "constructs each picture carries.";

    private const string NoWindowDetail =
        "§14.1: the picture's a:srcRect leaves less than one pixel of its source visible on at least "
        + "one axis — opposite sides that sum to 100 % or more, or a window narrower than a pixel — "
        + "and Excel paints such a picture on no page. Nothing is drawn: a faithful absence, so this "
        + "is skipped rather than approximated.";

    private const string HiddenDetail =
        "§14.1: the picture carries xdr:cNvPr/@hidden, which Excel does not paint on any page, and "
        + "FS-03 OPEN-50 gives it no cell coverage. Nothing is drawn: a faithful absence, so this is "
        + "skipped rather than unsupported.";

    private const string UnprintedDetail =
        "§14.1: the picture carries xdr:clientData/@fPrintsWithSheet=\"0\", so the standard says it "
        + "does not print (ECMA-376 Part 1 §20.5.2.3) and Excel paints it on no page. Nothing is "
        + "drawn: a faithful absence, so this is skipped rather than approximated.";

    private const string NoRectangleDetail =
        "§14: the picture's anchor does not state the elements its kind is defined by — a "
        + "oneCellAnchor with no xdr:ext, a twoCellAnchor missing a corner, an absoluteAnchor without "
        + "both — so the section gives it no rectangle and nothing is drawn.";

    private const string NoAreaDetail =
        "§14: the picture's rectangle has no area on one axis — a collapsed row or column, or an "
        + "extent of zero — so it covers no part of any page and nothing is drawn (FS-03 OPEN-49).";

    private const string NotAdmittedDetail =
        "An anchored picture is present and nothing is drawn in its anchor rectangle: its bytes are "
        + "not a payload layer 7 draws (FS-01 §2.1, FS-03 §14.1) — a metafile, an SVG part, a BMP, "
        + "GIF or TIFF whose decoder refused it, or an image whose header does not read or whose "
        + "declared bounds FS-12 §11.2's guard refused. FS-01 §2.1's own row on the media part, or "
        + "the guard's entry, says which.";

    private const string DanglingDetail =
        "An anchored picture is present and the package does not hold the bytes it references: "
        + "a:blip/@r:embed resolves to no image part (FS-01 §2.1). Nothing is drawn in its anchor "
        + "rectangle, and unlike a picture whose payload this milestone does not draw, that is the "
        + "final reading rather than a milestone gap — no release can draw bytes the file does not "
        + "carry. W4106 is the warning, located at this same frame.";

    private const string LinkedDetail =
        "An anchored picture is present and links to an image outside the package: a:blip states "
        + "@r:link and no @r:embed, so the package holds no image part for it (FS-01 §2.1). Nothing "
        + "is drawn in its anchor rectangle. Rendlio Sheets reads no file the input does not carry, "
        + "so this is the final reading rather than a milestone gap.";

    private const string NoBlipDetail =
        "An anchored picture is present and its xdr:blipFill states no a:blip, so the package names "
        + "no bytes for it (FS-01 §2.1) and nothing is drawn in its anchor rectangle. That is the "
        + "final reading rather than a milestone gap.";

    /// <summary>Whether this arm draws frames of one kind: an <c>xdr:pic</c>, and nothing else.</summary>
    /// <param name="kind">The frame's kind.</param>
    /// <returns><see langword="true"/> for <see cref="DrawingFrameKind.Picture"/>.</returns>
    /// <remarks>
    /// Per kind, like <see cref="ShapeFramePainter.Draws"/>, so it can be asked before a sheet's
    /// metrics exist. A picture with no usable bytes is still this arm's: it is reported here, as
    /// <c>unsupported</c>, and draws nothing — which is what makes the pre-render emitter's silence
    /// over every picture a decision rather than a gap.
    /// </remarks>
    internal static bool Draws(DrawingFrameKind kind) => kind == DrawingFrameKind.Picture;

    /// <summary>
    /// Plans one picture whose rectangle has an area, recording the occurrence the decision owes.
    /// </summary>
    /// <param name="frame">The frame — a picture, not hidden; <see cref="DrawingLayer"/> settles both.</param>
    /// <param name="rect">FS-03 §14's <c>frameRect</c> in sheet points, with a positive area.</param>
    /// <param name="where">FS-09 §2's location for the frame (<c>DrawingFrames.Locate</c>).</param>
    /// <param name="images">The document's image table, which also holds the admitted media.</param>
    /// <param name="svgs">The sheet's SVG translations, for an SVG picture (FS-01 §2.1.1).</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>
    /// The plan — a <see cref="PictureFramePlan"/> for a raster, an <see cref="SvgPicturePlan"/> for
    /// an SVG drawn as vector — or <see langword="null"/> when nothing is drawn: a picture that does
    /// not print, one with no usable bytes, or one whose crop leaves no pixel of it visible. A null
    /// plan emits no op and no <c>save</c>/<c>restore</c> pair; the occurrence is written either way.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any reference argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// <b>An SVG picture is <see cref="SvgPictureArm"/>'s</b> — a picture whose blip carries an
    /// <c>asvg:svgBlip</c>, whatever becomes of it — and is planned there, at this rectangle's size:
    /// its paths when the translator carries the SVG, its own PNG blip when it does not, nothing when
    /// it has neither. Every other picture is this arm's alone.
    /// </remarks>
    internal static IChartFramePlan? Plan(
        DrawingFrame frame,
        IrRect rect,
        ReportLocation where,
        ImageTable images,
        SvgPictureTranslations svgs,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(where);
        ArgumentNullException.ThrowIfNull(images);
        ArgumentNullException.ThrowIfNull(svgs);
        ArgumentNullException.ThrowIfNull(report);

        if (SvgPictureArm.Owns(frame))
        {
            SvgPictureChoice choice = SvgPictureArm.Decide(
                frame, rect.W, rect.H, extentKnown: true, where, images.Media, svgs, report);
            return choice switch
            {
                { Vector: { } translation } => new SvgPicturePlan(translation, rect),
                { Raster: { } fallback } => new PictureFramePlan(fallback, rect, images, uncropped: null),
                _ => null,
            };
        }

        if (Decide(frame, where, images.Media, report) is not { } image)
        {
            return null;
        }

        // Decide has already refused a crop that leaves no window, so a crop still here is drawn.
        return Cropped(frame.Crop) is { } crop
            ? new PictureFramePlan(image, rect, images, Uncropped(rect, crop))
            : new PictureFramePlan(image, rect, images, uncropped: null);
    }

    /// <summary>
    /// §14.1's inverse for a crop: the rectangle the <em>whole</em> source raster occupies when its
    /// <c>a:srcRect</c> leaves <paramref name="frame"/> as the visible window.
    /// </summary>
    /// <param name="frame">§14's <c>frameRect</c> — the cropped, visible rectangle.</param>
    /// <param name="crop">
    /// The crop, leaving a window on both axes (<see cref="LeavesAPixel"/>); any side may be
    /// negative.
    /// </param>
    /// <returns>The rectangle the uncropped raster is drawn over, in the frame's own space.</returns>
    /// <remarks>
    /// <para>
    /// <b>The section's formula, term for term:</b> <c>fullW = ext.cx / (1 − l − r)</c> and
    /// <c>fullX = ext.off.x − l · fullW</c>, with <c>frameRect</c> for <c>a:off</c>/<c>a:ext</c> —
    /// §14 places a picture by its anchor, and §14.1 states that rectangle to be the cropped one.
    /// Measured exact at both signs: the inset recovers the untouched control's own rectangle to the
    /// EMU, and an outset or an all-negative crop puts the raster where Excel's export draws it,
    /// whole and inside a frame larger than itself.
    /// </para>
    /// <para>
    /// <b>The visible fraction is formed in integers</b>, <c>100000 − l − r</c> in 64 bits, so no
    /// sum of four 32-bit attributes overflows and a fraction that is exactly representable — every
    /// quarter, half and eighth — reaches the division exactly.
    /// </para>
    /// </remarks>
    internal static IrRect Uncropped(IrRect frame, PictureCrop crop)
    {
        double width = frame.W * WholeCrop / (WholeCrop - crop.Left - crop.Right);
        double height = frame.H * WholeCrop / (WholeCrop - crop.Top - crop.Bottom);
        return new IrRect(
            frame.X - (width * crop.Left / WholeCrop),
            frame.Y - (height * crop.Top / WholeCrop),
            width,
            height);
    }

    /// <summary>
    /// Whether a crop leaves at least one pixel of its source visible on both axes — the condition
    /// under which Excel's export draws the picture at all.
    /// </summary>
    /// <param name="crop">The crop.</param>
    /// <param name="image">The payload, whose header bounds are the source's pixel extent.</param>
    /// <returns>
    /// <see langword="true"/> when <c>(1 − l − r) × width ≥ 1</c> and <c>(1 − t − b) × height ≥ 1</c>
    /// — exactly, in integers: <c>(100000 − l − r) × width ≥ 100000</c>.
    /// </returns>
    /// <remarks>
    /// <b>Measured, with the boundary bracketed rather than assumed</b> (FS-03 §14.1): opposite sides
    /// summing to 100 % and to 120 % paint nothing; on a 256-pixel source a window of 0.9907 pixels
    /// paints nothing and one of 1.001 paints one column; a 0.16-pixel window on a 32-pixel axis
    /// paints nothing. An outset only widens the window, so it always passes.
    /// </remarks>
    internal static bool LeavesAPixel(PictureCrop crop, MediaImage image) =>
        (WholeCrop - crop.Left - crop.Right) * image.Width >= WholeCrop
        && (WholeCrop - crop.Top - crop.Bottom) * image.Height >= WholeCrop;

    /// <summary>The crop, or <see langword="null"/> when the frame states none or one of nothing.</summary>
    private static PictureCrop? Cropped(PictureCrop? crop) =>
        crop is { } stated && (stated.Left != 0 || stated.Top != 0 || stated.Right != 0 || stated.Bottom != 0)
            ? stated
            : null;

    /// <summary>
    /// FS-09 §5's diagnose reading of <see cref="Plan"/>: the same occurrence and the same W3023,
    /// decided without a rectangle and without a page.
    /// </summary>
    /// <param name="frame">
    /// The frame — a picture, not hidden, and anchored by a rectangle its markup does not collapse;
    /// <see cref="DrawingLayer.Classify"/> settles all three first.
    /// </param>
    /// <param name="where">FS-09 §2's location for the frame.</param>
    /// <param name="media">The workbook's admitted media.</param>
    /// <param name="svgs">The sheet's SVG translations, for an SVG picture (FS-01 §2.1.1).</param>
    /// <param name="report">The run accumulator.</param>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// Nothing §14.1 grades reads a box: whether a picture prints, whether its bytes were admitted
    /// and which constructs it carries are facts about the frame and its payload, so the two verbs
    /// cannot disagree about a picture this method reaches. Where they can differ is FS-09 §5's
    /// narrowing of the rectangle — a two-cell span only the grid collapses is graded here and
    /// skipped by a conversion — and that is decided before this method is called.
    /// </para>
    /// <para>
    /// <b>An SVG picture's grade is the translator's, and the translator wants an extent</b> — the
    /// first picture grade that reads a box, so it takes the one FS-09 §5 grades every layer-7 frame
    /// in (<see cref="ShapeFramePainter.StatedBox"/>): a one-cell or absolute anchor's <c>xdr:ext</c>,
    /// exactly the size a conversion uses; a two-cell picture's own <c>a:xfrm/a:ext</c>, the extent it
    /// was authored at, since its size is the grid's and a diagnose measures none; and
    /// <see cref="ShapeFramePainter.UnstatedBox"/> for a picture that states neither. The letterbox is
    /// judged in the first two and not in the square, which stands in for a size the file does not
    /// give and so states no aspect to be out of.
    /// </para>
    /// </remarks>
    internal static void Grade(
        DrawingFrame frame,
        ReportLocation where,
        IReadOnlyDictionary<string, MediaImage> media,
        SvgPictureTranslations svgs,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(where);
        ArgumentNullException.ThrowIfNull(media);
        ArgumentNullException.ThrowIfNull(svgs);
        ArgumentNullException.ThrowIfNull(report);

        if (SvgPictureArm.Owns(frame))
        {
            IrRect? stated = ShapeFramePainter.StatedBox(frame);
            IrRect box = stated ?? ShapeFramePainter.UnstatedBox;
            _ = SvgPictureArm.Decide(
                frame, box.W, box.H, extentKnown: stated is not null, where, media, svgs, report);
            return;
        }

        _ = Decide(frame, where, media, report);
    }

    /// <summary>
    /// The occurrence a picture owes when <see cref="DrawingLayer"/> plans nothing for it: hidden,
    /// anchored by no rectangle, or by one with no area.
    /// </summary>
    /// <param name="frame">The frame.</param>
    /// <param name="where">Its location.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="reason">Which of the three cases this is.</param>
    /// <exception cref="ArgumentNullException">Any reference argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// <b>A picture that does not print is graded as one whatever its anchor says.</b>
    /// <c>@fPrintsWithSheet="0"</c> takes the frame off every page before any rectangle is asked
    /// for, so a non-printing picture whose anchor is incomplete is the faithful absence §14.1
    /// measured and not the unplaced picture §14 cannot draw. <c>@hidden</c> is decided first in
    /// <see cref="DrawingLayer"/> for the same reason and is recorded as itself here.
    /// </remarks>
    internal static void Skip(
        DrawingFrame frame,
        ReportLocation where,
        ReportBuilder report,
        ShapeFrameSkip reason)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(where);
        ArgumentNullException.ThrowIfNull(report);

        // An SVG picture takes FS-01 §2.1.1's id for every disposition, these three included: one
        // picture, one F-IMG-svg occurrence, whatever became of it.
        if (SvgPictureArm.Owns(frame))
        {
            SvgPictureArm.Skip(frame, where, report, reason);
            return;
        }

        if (reason == ShapeFrameSkip.Hidden)
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Skipped, where, HiddenDetail);
            return;
        }

        if (!frame.PrintsWithSheet)
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Skipped, where, UnprintedDetail);
            return;
        }

        if (reason == ShapeFrameSkip.NoRectangle)
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Unsupported, where, NoRectangleDetail);
            return;
        }

        report.Add(Features.F_IMG_Picture, FeatureStatus.Skipped, where, NoAreaDetail);
    }

    /// <summary>
    /// §14.1's decision for one picture that is not hidden and has a place on the sheet: the
    /// occurrence, any W3023, and the payload to draw — or <see langword="null"/> for none.
    /// </summary>
    private static MediaImage? Decide(
        DrawingFrame frame,
        ReportLocation where,
        IReadOnlyDictionary<string, MediaImage> media,
        ReportBuilder report)
    {
        // §14.1: "not painted at all" — on any page, so before the bytes are asked about.
        if (!frame.PrintsWithSheet)
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Skipped, where, UnprintedDetail);
            return null;
        }

        // A key's presence in the media table is the whole of "these bytes are usable"
        // (WorkbookModel.Media's own remarks), so one lookup answers every way a picture can have
        // none — and the frame's Source says which sentence FS-01 §2.1 owes it. The codec test is
        // the one refinement: the table holds SVG parts too since RE-1254, and an SVG payload is
        // never drawn as an image op, so a blip that names one has no bytes this arm can draw.
        if (frame.Source != PictureSource.Embedded
            || frame.ImagePartName is not { } part
            || !media.TryGetValue(part, out MediaImage? image)
            || !ImageTable.IsRaster(image))
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Unsupported, where, Byteless(frame.Source));
            return null;
        }

        // §14.1, measured: a crop that leaves no pixel of the source visible is painted by Excel on
        // no page, whatever else the picture states — so nothing else it states is a loss either.
        if (Cropped(frame.Crop) is { } crop && !LeavesAPixel(crop, image))
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Skipped, where, NoWindowDetail);
            return null;
        }

        if (Unapplied(frame) is { } constructs)
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Approximated, where, FallbackDetail);
            report.Warn(
                LayoutWarnings.PictureConstructNotApplied,
                LayoutWarnings.Severity(LayoutWarnings.PictureConstructNotApplied),
                [where.ObjectId ?? string.Empty, constructs],
                where);
        }
        else
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Rendered, where, RenderedDetail);
        }

        return image;
    }

    /// <summary>The sentence FS-01 §2.1 owes a picture with no usable bytes, by how it reached none.</summary>
    private static string Byteless(PictureSource source) => source switch
    {
        PictureSource.Dangling => DanglingDetail,
        PictureSource.Linked => LinkedDetail,
        PictureSource.None => NoBlipDetail,
        _ => NotAdmittedDetail,
    };

    /// <summary>
    /// Every §14.1 construct this picture carries that layer 7 does not reproduce yet, as W3023's
    /// second argument names them — or <see langword="null"/> when it carries none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>In a fixed order</b> — turn, the two mirrors, tile, then the rest in the order the markup
    /// states them — so the line a picture earns is a function of its markup. A turn that is a whole
    /// number of turns is no turn: it leaves the picture where it was, so drawing it unturned is
    /// faithful and is not listed.
    /// </para>
    /// <para>
    /// <b>The crop is never listed:</b> this arm draws it, through <see cref="Uncropped"/>, or draws
    /// nothing when it leaves no pixel visible, and either way nothing about it is lost. An SVG
    /// picture's paths are drawn uncropped, so <see cref="SvgPictureArm"/> asks for the name. An
    /// <c>a:stretch</c>, with or without an empty <c>a:fillRect</c>, is not a construct and the model
    /// does not carry it (§14.1: "its absence and its empty presence are the same instruction").
    /// </para>
    /// <para>
    /// Internal because an SVG picture's frame carries the same constructs and owes them the same
    /// W3023 line: <see cref="SvgPictureArm"/> asks this method rather than restating its list.
    /// </para>
    /// </remarks>
    /// <param name="frame">The picture.</param>
    /// <param name="cropDrawn">
    /// Whether the caller draws the frame's <c>a:srcRect</c>. This arm does and passes
    /// <see langword="true"/>; a caller that does not owes the construct its name.
    /// </param>
    internal static string? Unapplied(DrawingFrame frame, bool cropDrawn = true)
    {
        List<string>? constructs = null;

        if (frame.Transform is { } transform)
        {
            if (transform.Rotation % FullTurn != 0)
            {
                (constructs ??= []).Add(
                    "a:xfrm/@rot ("
                    + (transform.Rotation / UnitsPerDegree).ToString(DegreesFormat, CultureInfo.InvariantCulture)
                    + "°)");
            }

            if (transform.FlipHorizontal)
            {
                (constructs ??= []).Add("a:xfrm/@flipH");
            }

            if (transform.FlipVertical)
            {
                (constructs ??= []).Add("a:xfrm/@flipV");
            }
        }

        if (!cropDrawn && Cropped(frame.Crop) is not null)
        {
            (constructs ??= []).Add("a:srcRect");
        }

        if (frame.Tiled)
        {
            (constructs ??= []).Add("a:tile");
        }

        if (frame.Constructs is { } others)
        {
            (constructs ??= []).AddRange(others.Elements);
        }

        return constructs is null ? null : string.Join(", ", constructs);
    }
}

/// <summary>
/// One picture layer 7 will draw: the payload and §14's rectangle in sheet points, emitted once per
/// page that holds part of it.
/// </summary>
/// <remarks>
/// <para>
/// <b>The whole rectangle on every page, never the part a page shows.</b> §14.1 measured a straddling
/// picture "emitted on every page it reaches with the same matrix relative to the sheet, each
/// occurrence clipped to the part of the frame that page carries" — so the op's rectangle is the
/// frame mapped through the page's transform, and the clip <see cref="DrawingLayer"/> wraps around it
/// is what cuts it. Rescaling the picture into the visible part instead would draw a different
/// picture on each page.
/// </para>
/// <para>
/// <b>A cropped picture is the whole raster under a second clip.</b> §14.1's crop is drawn as
/// <c>clipRect(frameRect)</c> + <c>image</c> over <see cref="UncroppedRect"/>, both mapped through
/// the same page transform, so the window lands on the page exactly where an uncropped picture's
/// rectangle would. The clip is the plan's own and sits inside the
/// <c>save</c>/<c>clipRect</c>/<c>restore</c> <see cref="DrawingLayer"/> wraps around every frame,
/// so it intersects that page's clip and is popped with it — FS-08 §3.1's <c>clipRect</c>
/// intersects the current clip, and a straddling cropped picture is cut by both on each page.
/// </para>
/// <para>
/// <b>The id is taken at paint time</b>, from <see cref="ImageTable.Use"/>, because that is FS-08
/// §3's "first use": a plan made for a picture no page holds names no image. Like every plan, this
/// records nothing — the occurrence was written when it was made.
/// </para>
/// </remarks>
internal sealed class PictureFramePlan : IChartFramePlan
{
    private readonly ImageTable _images;

    internal PictureFramePlan(MediaImage image, IrRect sheetRect, ImageTable images, IrRect? uncropped)
    {
        Image = image;
        SheetRect = sheetRect;
        UncroppedRect = uncropped;
        _images = images;
    }

    /// <summary>The payload this picture draws.</summary>
    internal MediaImage Image { get; }

    /// <summary>§14's <c>frameRect</c>, in sheet points.</summary>
    internal IrRect SheetRect { get; }

    /// <summary>
    /// For a cropped picture, the rectangle its whole raster occupies in sheet points
    /// (<see cref="PictureFramePainter.Uncropped"/>); <see langword="null"/> for one that is not
    /// cropped, whose raster fills <see cref="SheetRect"/>.
    /// </summary>
    internal IrRect? UncroppedRect { get; }

    /// <inheritdoc/>
    public IReadOnlyList<IrOp> Paint(FrameTransform transform, IrRect clip)
    {
        int id = _images.Use(Image);
        return UncroppedRect is { } uncropped
            ? [new IrClipRectOp(transform.Map(SheetRect)), new IrImageOp(id, transform.Map(uncropped))]
            : [new IrImageOp(id, transform.Map(SheetRect))];
    }
}
