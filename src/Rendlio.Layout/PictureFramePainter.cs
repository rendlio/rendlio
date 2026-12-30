using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-03 §14.1 and FS-01 §2.1 for one <c>xdr:pic</c>, anchored or inside a group: whether layer 7
/// draws it, what it draws, and the one <c>F-IMG-picture</c> occurrence that decision owes.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is drawn: one <c>image</c> op over the picture's box.</b> The payload is the one FS-01
/// §2.1's images module admitted to <see cref="WorkbookModel.Media"/>, scaled into the box, which is
/// what <c>a:stretch</c> means and what §14.1 measured every ordinary picture to be.
/// <see cref="DrawingLayer"/> maps the box onto every page whose slice it reaches and wraps each
/// page's op in that page's own clip, so a picture straddling a break is drawn whole on each page and
/// cut differently.
/// </para>
/// <para>
/// <b>A crop, a mirror and a quarter turn are drawn, by moving pixels.</b> None of the three has an
/// operator in FS-08 §3.1, and all three keep every pixel they show unchanged, so
/// <see cref="PictureEdits"/> makes a payload that holds exactly what the page shows. That is also
/// what keeps the part an author cropped away out of the document (RE-1887). A crop that leaves less
/// than one source pixel is painted by Excel on no page and is <c>skipped</c>.
/// </para>
/// <para>
/// <b>What is not drawn, and the grade each owes.</b> <c>cNvPr/@hidden</c> and
/// <c>clientData/@fPrintsWithSheet="0"</c> are faithful absences and earn <c>skipped</c>. A picture
/// with no usable bytes — dangling, linked, no <c>a:blip</c>, or a part the images module did not
/// admit — is <c>unsupported</c>, in the words FS-01 §2.1 owes each, and so is one that has to be
/// cropped or turned and does not decode. A picture whose anchor states no rectangle is
/// <c>unsupported</c>: §14 defines nothing for it and this module mints no code to carry the loss. A
/// rectangle with no area covers no part of any page and is <c>skipped</c>.
/// </para>
/// <para>
/// <b>What is drawn by the documented fallback.</b> A turn that is no multiple of 90°, a tile, and
/// everything <see cref="PictureConstructs"/> names. §14.1: the untransformed picture in its own box —
/// through its crop when it states one — plus one occurrence at <c>approximated</c> whose
/// <c>detail</c> is one fixed sentence (FS-09 §6), and <b>W3023</b> (info) naming, per picture, every
/// construct it carries, so two losses on one picture are two names on one line.
/// </para>
/// <para>
/// <b>Once per (sheet, picture), whatever pages hold it.</b> Every entry is written when the plan is
/// made (FS-00 §3 R2) and <see cref="PictureFramePlan.Paint"/>, which runs once per page, writes none.
/// A diagnose asks the same question without a page through <see cref="Grade"/>. No other stage
/// reports a picture (FS-19 §11). An SVG picture's one sentence is <c>F-IMG-svg</c>, written by
/// <see cref="SvgPictureArm"/> whichever of its two payloads is drawn (RE-1254).
/// </para>
/// </remarks>
internal static class PictureFramePainter
{
    /// <summary>A quarter turn in <c>@rot</c>'s 60000ths of a degree.</summary>
    private const int QuarterTurn = 5_400_000;

    /// <summary><c>@rot</c>'s units per degree.</summary>
    private const double UnitsPerDegree = 60_000.0;

    /// <summary>
    /// How a turn is written into W3023: degrees, to six places — enough that no turn
    /// <see cref="Unapplied"/> lists rounds to a multiple of 90°, since <c>@rot</c>'s smallest step is
    /// 1/60000°.
    /// </summary>
    private const string DegreesFormat = "0.######";

    private const string RenderedDetail =
        "§14.1: the picture is drawn into its rectangle on every page that rectangle reaches, each "
        + "time whole and clipped to that page's own part of the sheet; a cropped one is the window "
        + "its a:srcRect leaves, a mirrored or quarter-turned one its own pixels rearranged.";

    private const string FallbackDetail =
        "§14.1: the picture carries a construct layer 7 does not reproduce yet — a turn that is no "
        + "multiple of 90°, a tile or a stated a:fillRect, an a:blip effect such as a recolour or a "
        + "transparency, or an outline, fill, geometry or effect in its xdr:spPr — so the documented "
        + "fallback is drawn instead: the picture without that construct, stretched to its rectangle. "
        + "W3023 names which constructs each picture carries.";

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

    private const string UndecodableDetail =
        "A picture that is cropped, mirrored or turned is decoded to be drawn, and this one's bytes do "
        + "not decode, so nothing is drawn in its rectangle (FS-03 §14.1). W4103 names the media part.";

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
    /// <c>unsupported</c>, and draws nothing.
    /// </remarks>
    internal static bool Draws(DrawingFrameKind kind) => kind == DrawingFrameKind.Picture;

    /// <summary>
    /// Plans one anchored picture whose rectangle has an area, recording the occurrence it owes.
    /// </summary>
    /// <param name="frame">The frame — a picture, not hidden; <see cref="DrawingLayer"/> settles both.</param>
    /// <param name="rect">FS-03 §14's <c>frameRect</c> in sheet points, with a positive area.</param>
    /// <param name="where">FS-09 §2's location for the frame (<c>DrawingFrames.Locate</c>).</param>
    /// <param name="sources">Where the picture's payloads come from.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>
    /// The plan — a <see cref="PictureFramePlan"/> for a raster, an <see cref="SvgPicturePlan"/> for
    /// an SVG drawn as vector — or <see langword="null"/> when nothing is drawn. A null plan emits no
    /// op and no <c>save</c>/<c>restore</c> pair; the occurrence is written either way.
    /// </returns>
    /// <exception cref="ArgumentNullException">Any reference argument is <see langword="null"/>.</exception>
    internal static IChartFramePlan? Plan(
        DrawingFrame frame,
        IrRect rect,
        ReportLocation where,
        PictureSources sources,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(frame);

        return PlanIn(frame, PictureBox.Anchored(frame, rect), extentKnown: true, where, sources, report);
    }

    /// <summary>
    /// FS-09 §5's diagnose reading of <see cref="Plan"/>:
    /// the same occurrence and the same W3023, decided without a page.
    /// </summary>
    /// <param name="frame">
    /// The frame — a picture, not hidden, and anchored by a rectangle its markup does not collapse;
    /// <see cref="DrawingLayer.Classify"/> settles all three first.
    /// </param>
    /// <param name="where">FS-09 §2's location for the frame.</param>
    /// <param name="sources">Where the picture's payloads come from.</param>
    /// <param name="report">The run accumulator.</param>
    /// <exception cref="ArgumentNullException">Any argument is <see langword="null"/>.</exception>
    /// <remarks>
    /// <para>
    /// Nothing §14.1 grades reads a box, so the two verbs cannot disagree about a raster picture this
    /// method reaches: a picture that has to be cropped or turned is decoded here too, because whether
    /// it decodes is its grade.
    /// </para>
    /// <para>
    /// <b>An SVG picture is graded in the box FS-09 §5 gives every frame</b>
    /// (<see cref="ShapeFramePainter.StatedBox"/>), or in its one-point square when the picture states
    /// no extent, whose aspect cannot be judged. The letterbox and the stroke-width grade read the
    /// box's proportions and the path-segment limit its size, so the two verbs differ over an SVG
    /// picture only where a two-cell anchor's span disagrees with the extent the picture was authored
    /// at, or where the picture states no extent at all.
    /// </para>
    /// </remarks>
    internal static void Grade(
        DrawingFrame frame,
        ReportLocation where,
        PictureSources sources,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(frame);

        // A one-cell or absolute anchor states its own extent, turned as an anchor keeps it; a two-cell
        // picture's extent is its a:xfrm's, which is the unturned box.
        IrRect? stated = ShapeFramePainter.StatedBox(frame);
        IrRect size = stated ?? ShapeFramePainter.UnstatedBox;
        PictureBox box = frame.Anchor.Kind == DrawingAnchorKind.TwoCell
            ? PictureBox.Of(size, frame.Transform, ShapeTransform.Identity)
            : PictureBox.Anchored(frame, size);
        _ = PlanIn(frame, box, stated is not null, where, sources, report);
    }

    /// <summary>Plans one picture in a box that is already known.</summary>
    /// <param name="frame">The picture; anchored, or a group's member read as one.</param>
    /// <param name="box">Where it lies on the sheet.</param>
    /// <param name="extentKnown">Whether the box's proportions are the picture's own (FS-09 §5).</param>
    /// <param name="where">Its location.</param>
    /// <param name="sources">Where its payloads come from.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>The plan, or <see langword="null"/> when nothing is drawn.</returns>
    /// <exception cref="ArgumentNullException">Any reference argument is <see langword="null"/>.</exception>
    internal static IChartFramePlan? PlanIn(
        DrawingFrame frame,
        PictureBox box,
        bool extentKnown,
        ReportLocation where,
        PictureSources sources,
        ReportBuilder report)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ArgumentNullException.ThrowIfNull(where);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(report);

        if (SvgPictureArm.Owns(frame))
        {
            return SvgPictureArm.Plan(frame, box, extentKnown, where, sources, report);
        }

        // §14.1: "not painted at all" — on any page, so before the bytes are asked about.
        if (!frame.PrintsWithSheet)
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Skipped, where, UnprintedDetail);
            return null;
        }

        // A key's presence in the media table is the whole of "these bytes are usable"
        // (WorkbookModel.Media's own remarks), so one lookup answers every way a picture can have
        // none — and the frame's Source says which sentence FS-01 §2.1 owes it. An SVG payload under
        // this part name is another picture's (RE-1254) and is no raster an op can draw.
        if (Payload(frame, sources) is not { } image)
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Unsupported, where, Byteless(frame.Source));
            return null;
        }

        // Measured: a crop that leaves no pixel of the source visible is painted by Excel on no page,
        // whatever else the picture states — so nothing else it states is a loss either.
        if (Cropped(frame.Crop) is { } crop && !PictureWindow.LeavesAPixel(crop, image))
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Skipped, where, NoWindowDetail);
            return null;
        }

        if (Lay(frame, box, image, sources, report) is not { } plan)
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Unsupported, where, UndecodableDetail);
            return null;
        }

        if (Unapplied(frame, box) is { } constructs)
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

        return plan;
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

    /// <summary>The raster a picture's own <c>a:blip</c> brings, or <see langword="null"/> for none usable.</summary>
    /// <param name="frame">The picture.</param>
    /// <param name="sources">Where payloads come from.</param>
    /// <returns>A <c>jpeg</c> or <c>png</c> payload.</returns>
    internal static MediaImage? Payload(DrawingFrame frame, PictureSources sources) =>
        frame.Source == PictureSource.Embedded
        && frame.ImagePartName is { } part
        && sources.Images.Media.TryGetValue(part, out MediaImage? image)
        && ImageTable.IsRaster(image)
            ? image
            : null;

    /// <summary>
    /// The plan that draws <paramref name="image"/> as the picture's crop, mirrors and turns leave it.
    /// </summary>
    /// <param name="frame">The picture, whose crop leaves a pixel.</param>
    /// <param name="box">Where it lies.</param>
    /// <param name="image">The raster: the picture's own, or an SVG picture's fallback.</param>
    /// <param name="sources">Where payloads come from.</param>
    /// <param name="report">
    /// The run accumulator: the W4103 a part that does not decode owes, once per part.
    /// </param>
    /// <returns>The plan, or <see langword="null"/> when the raster had to be decoded and does not.</returns>
    internal static PictureFramePlan? Lay(
        DrawingFrame frame,
        PictureBox box,
        MediaImage image,
        PictureSources sources,
        ReportBuilder report)
    {
        var window = PictureWindow.Of(box.Local, Cropped(frame.Crop), image);
        var edit = new PictureEdit(window.Window, box.Orientation ?? ImageOrientation.Upright);

        if (sources.Images.Edits.Make(image, edit, sources.Governor, out bool firstRefusal) is not { } drawn)
        {
            if (firstRefusal)
            {
                report.Warn(
                    ParseWarnings.MediaNotRendered,
                    WarningSeverity.Warn,
                    [image.PartName, image.Codec],
                    ReportLocation.ForObject(null, image.PartName));
            }

            return null;
        }

        return new PictureFramePlan(drawn, box.Map(window.Rect), sources.Images);
    }

    /// <summary>The crop, or <see langword="null"/> when the frame states none or one of nothing.</summary>
    internal static PictureCrop? Cropped(PictureCrop? crop) =>
        crop is { } stated && (stated.Left != 0 || stated.Top != 0 || stated.Right != 0 || stated.Bottom != 0)
            ? stated
            : null;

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
    /// <param name="frame">The picture.</param>
    /// <param name="box">Where it lies; its orientation says whether the turns were drawn.</param>
    /// <remarks>
    /// <para>
    /// <b>In a fixed order</b> — turn, the two mirrors, a group's turn, tile, then the rest in the order
    /// the markup states them — so the line a picture earns is a function of its markup.
    /// </para>
    /// <para>
    /// <b>A mirror is a loss only beside a turn that is one.</b> Turns and mirrors compose, and the
    /// fallback for a turn no permutation of pixels expresses is the picture without any of them. A
    /// crop is never listed: this arm draws it, or draws nothing where it leaves no pixel. An
    /// <c>a:stretch</c>, with or without an empty <c>a:fillRect</c>, is not a construct and the model
    /// does not carry it.
    /// </para>
    /// </remarks>
    internal static string? Unapplied(DrawingFrame frame, PictureBox box)
    {
        List<string>? constructs = null;

        if (box.Orientation is null)
        {
            constructs = [];
            PictureTransform own = frame.Transform ?? default;
            if (own.Rotation % QuarterTurn != 0)
            {
                constructs.Add(
                    "a:xfrm/@rot ("
                    + (own.Rotation / UnitsPerDegree).ToString(DegreesFormat, CultureInfo.InvariantCulture)
                    + "°)");
            }

            if (own.FlipHorizontal)
            {
                constructs.Add("a:xfrm/@flipH");
            }

            if (own.FlipVertical)
            {
                constructs.Add("a:xfrm/@flipV");
            }

            if (box.InTurnedGroup)
            {
                constructs.Add("xdr:grpSpPr/a:xfrm/@rot");
            }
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

/// <summary>What a picture's payload is made from, for one sheet of one run.</summary>
/// <param name="Images">The document's image table, which also holds the admitted media and the edits.</param>
/// <param name="Svgs">This sheet's SVG translations (FS-01 §2.1.1: once per part and frame size).</param>
/// <param name="Governor">
/// The run's governor, or <see langword="null"/> for a host that composed none: required as soon as a
/// picture has to be decoded to be drawn.
/// </param>
internal sealed record PictureSources(ImageTable Images, SvgPictureTranslations Svgs, ResourceGovernor? Governor);

/// <summary>
/// Where one picture lies on the sheet: the box its markup sizes, unturned, and the transform that
/// mirrors and turns that box, down the whole chain of groups it stands in.
/// </summary>
/// <param name="Local">The unturned box at the origin, in points.</param>
/// <param name="Place">Box coordinates to sheet points. It never scales: the box already has its size.</param>
/// <param name="InTurnedGroup">Whether a group around the picture is turned by no multiple of 90°.</param>
internal readonly record struct PictureBox(IrRect Local, ShapeTransform Place, bool InTurnedGroup)
{
    /// <summary>How the picture's pixels lie, or <see langword="null"/> when no permutation of them says so.</summary>
    internal ImageOrientation? Orientation { get; } = ImageOrientation.Of(Place.A, Place.B, Place.C, Place.D);

    /// <summary>
    /// What takes the box to the sheet when it is drawn: <see cref="Place"/>, or for turns this module
    /// cannot draw §14.1's fallback, the box unturned about the point its centre is taken to.
    /// </summary>
    internal ShapeTransform Drawn
    {
        get
        {
            if (Orientation is not null)
            {
                return Place;
            }

            (double x, double y) = Place.Apply(Local.W / 2.0, Local.H / 2.0);
            return new ShapeTransform(1.0, 0.0, 0.0, 1.0, x - (Local.W / 2.0), y - (Local.H / 2.0));
        }
    }

    /// <summary>The box of an anchored picture.</summary>
    /// <param name="frame">The picture.</param>
    /// <param name="rect">§14's <c>frameRect</c>.</param>
    /// <returns>The box.</returns>
    internal static PictureBox Anchored(DrawingFrame frame, IrRect rect) =>
        Of(TurnedBox.Unturned(rect, frame.Transform?.Rotation ?? 0), frame.Transform, ShapeTransform.Identity);

    /// <summary>The box of a picture whose unturned rectangle is known.</summary>
    /// <param name="box">The unturned rectangle, in the space <paramref name="outer"/> takes to the sheet.</param>
    /// <param name="turn">The picture's own turn and mirrors, or <see langword="null"/>.</param>
    /// <param name="outer">The composed turns and mirrors of the groups around it.</param>
    /// <returns>The box.</returns>
    internal static PictureBox Of(IrRect box, PictureTransform? turn, ShapeTransform outer)
    {
        PictureTransform own = turn ?? default;
        return new PictureBox(
            new IrRect(0.0, 0.0, box.W, box.H),
            ShapeTransform.Compose(outer, ShapeTransform.ForFrame(box, own.FlipHorizontal, own.FlipVertical, own.Rotation)),
            ImageOrientation.Of(outer.A, outer.B, outer.C, outer.D) is null);
    }

    /// <summary>Takes a rectangle of the box to the sheet.</summary>
    /// <param name="part">A rectangle in the box's own coordinates.</param>
    /// <returns>The rectangle <see cref="Drawn"/> lays it on.</returns>
    internal IrRect Map(IrRect part)
    {
        // Sizes are carried across rather than taken as a difference of two corners, so a rectangle
        // that is only moved keeps its exact width and height.
        bool across = Orientation is { Transposes: true };
        ShapeTransform drawn = Drawn;
        (double nearX, double nearY) = drawn.Apply(part.X, part.Y);
        (double farX, double farY) = drawn.Apply(part.X + part.W, part.Y + part.H);
        return new IrRect(
            Math.Min(nearX, farX),
            Math.Min(nearY, farY),
            across ? part.H : part.W,
            across ? part.W : part.H);
    }
}

/// <summary>
/// One picture layer 7 will draw: the payload and its rectangle in sheet points, emitted once per page
/// that holds part of it.
/// </summary>
/// <remarks>
/// <para>
/// <b>The whole rectangle on every page, never the part a page shows.</b> §14.1 measured a straddling
/// picture "emitted on every page it reaches with the same matrix relative to the sheet, each
/// occurrence clipped to the part of the frame that page carries" — so the op's rectangle is the
/// picture's mapped through the page's transform, and the clip <see cref="DrawingLayer"/> wraps around
/// it is what cuts it.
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

    /// <summary>The payload this picture draws: the part's own, or the one an edit made of it.</summary>
    internal MediaImage Image { get; }

    /// <summary>Where the payload goes, in sheet points: the picture's rectangle, or the part of it a crop fills.</summary>
    internal IrRect SheetRect { get; }

    /// <inheritdoc/>
    public IReadOnlyList<IrOp> Paint(FrameTransform transform, IrRect clip) =>
        [new IrImageOp(_images.Use(Image), transform.Map(SheetRect))];
}
