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
/// <c>a:stretch</c>'s default meaning and what §14.1 measured every ordinary picture to be.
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
/// <b>What is drawn by the documented fallback.</b> §14.1: "any construct it cannot reproduce ships
/// the documented fallback and is reported at the moment of decision … the untransformed picture
/// in its anchor rectangle, plus one <c>F-IMG-picture</c> occurrence at <c>approximated</c>". This
/// arm reproduces none of them yet, so every one the frame carries takes that fallback: a turn
/// (<c>a:xfrm/@rot</c>), the two mirrors (<c>@flipH</c>, <c>@flipV</c>), a crop (<c>a:srcRect</c>), a
/// tile (<c>a:tile</c>), and everything <see cref="PictureConstructs"/> names — a blip's recolour and
/// transparency effects, a stated <c>a:fillRect</c>, Office's artistic effects, and the outline,
/// fill, geometry and effect blocks of the picture's own <c>xdr:spPr</c>. The occurrence's
/// <c>detail</c> is one fixed sentence for that whole rule (FS-09 §6), and <b>W3023</b> (info) names,
/// per picture, every construct it carries — so a turned-and-outlined picture is two losses on one
/// line rather than one loss in the count. Rotation and mirror need an IR transform (FS-08 §3.2 has
/// none; IR-RFC-002 is the proposal); the crop is expressible today and is RE-1298's to make
/// faithful, with the recolour transfer functions §14.1 measured.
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

    private const string RenderedDetail =
        "§14.1: the picture is drawn into its anchor rectangle, whole, on every page that rectangle "
        + "reaches, each time clipped to that page's own part of the sheet.";

    private const string FallbackDetail =
        "§14.1: the picture carries a construct layer 7 does not reproduce yet — a turn or a mirror "
        + "(a:xfrm/@rot, @flipH, @flipV), a crop (a:srcRect), a tile or a stated a:fillRect, an "
        + "a:blip effect such as a recolour or a transparency, or an outline, fill, geometry or "
        + "effect in its xdr:spPr — so the documented fallback is drawn instead: the whole, "
        + "untransformed picture stretched to its anchor rectangle. W3023 names which constructs "
        + "each picture carries.";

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
    /// not print, or one with no usable bytes. A null plan emits no op and no
    /// <c>save</c>/<c>restore</c> pair; the occurrence is written either way.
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
                { Raster: { } fallback } => new PictureFramePlan(fallback, rect, images),
                _ => null,
            };
        }

        return Decide(frame, where, images.Media, report) is { } image
            ? new PictureFramePlan(image, rect, images)
            : null;
    }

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
    /// <b>In a fixed order</b> — turn, the two mirrors, crop, tile, then the rest in the order the
    /// markup states them — so the line a picture earns is a function of its markup. A turn that is a
    /// whole number of turns is no turn: it leaves the picture where it was, so drawing it unturned
    /// is faithful and is not listed.
    /// </para>
    /// <para>
    /// <b>A crop is a crop when any side is non-zero</b>, inward or outward: §14.1's formula is
    /// stated over all four and an outset moves the picture as surely as an inset does. An
    /// <c>a:stretch</c>, with or without an empty <c>a:fillRect</c>, is not a construct and the model
    /// does not carry it (§14.1: "its absence and its empty presence are the same instruction").
    /// </para>
    /// <para>
    /// Internal because an SVG picture's frame carries the same constructs and owes them the same
    /// W3023 line: <see cref="SvgPictureArm"/> asks this method rather than restating its list.
    /// </para>
    /// </remarks>
    internal static string? Unapplied(DrawingFrame frame)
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

        if (frame.Crop is { } crop
            && (crop.Left != 0 || crop.Top != 0 || crop.Right != 0 || crop.Bottom != 0))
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
/// <b>The id is taken at paint time</b>, from <see cref="ImageTable.Use"/>, because that is FS-08
/// §3's "first use": a plan made for a picture no page holds names no image. Like every plan, this
/// records nothing — the occurrence was written when it was made.
/// </para>
/// </remarks>
internal sealed class PictureFramePlan : IChartFramePlan
{
    private readonly ImageTable _images;

    internal PictureFramePlan(MediaImage image, IrRect sheetRect, ImageTable images)
    {
        Image = image;
        SheetRect = sheetRect;
        _images = images;
    }

    /// <summary>The payload this picture draws.</summary>
    internal MediaImage Image { get; }

    /// <summary>§14's <c>frameRect</c>, in sheet points.</summary>
    internal IrRect SheetRect { get; }

    /// <inheritdoc/>
    public IReadOnlyList<IrOp> Paint(FrameTransform transform, IrRect clip) =>
        [new IrImageOp(_images.Use(Image), transform.Map(SheetRect))];
}
