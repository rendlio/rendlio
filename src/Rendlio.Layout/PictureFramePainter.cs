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
/// than one source pixel is painted by Excel on no page and is <c>skipped</c>. The blip effects
/// <see cref="PictureRecolour"/> carries are drawn the same way, by computing the samples (RE-1883).
/// </para>
/// <para>
/// <b>Any other turn, and everything the picture's own <c>xdr:spPr</c> gives it</b> — an outline that cuts
/// it, a line, a fill behind it, a shadow, a glow, soft edges — is drawn as §14.5 states, by the painter of
/// the shapes (<see cref="ShapeFramePainter.FramedPicture"/>): the same properties, read by the same reader.
/// </para>
/// <para>
/// <b>What is not drawn, and the grade each owes.</b> <c>cNvPr/@hidden</c> and
/// <c>clientData/@fPrintsWithSheet="0"</c> are faithful absences and earn <c>skipped</c>. A picture
/// with no usable bytes — dangling, linked, no <c>a:blip</c>, or a part the images module did not
/// admit — is <c>unsupported</c>, and so is one that has to be decoded to be drawn and does not decode. A picture whose anchor states no rectangle is
/// <c>unsupported</c>: §14 defines nothing for it and this module mints no code to carry the loss. A
/// rectangle with no area covers no part of any page and is <c>skipped</c>.
/// </para>
/// <para>
/// <b>What is drawn by the documented fallback.</b> The blip effects <see cref="PictureConstructs.Elements"/>
/// names, the effects §6 of FS-19 has no rule for and an outline that cannot be evaluated: the picture
/// without that construct, plus one occurrence at <c>approximated</c> whose
/// <c>detail</c> is one fixed sentence (FS-09 §6), and <b>W3023</b> (info) naming, per picture, every
/// construct it lost, so two losses on one picture are two names on one line.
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
    private const string RenderedDetail =
        "§14.1 and §14.5: the picture is drawn on every page it reaches, each time whole and clipped to that "
        + "page's own part of the sheet; a cropped one is the window its a:srcRect leaves, a recoloured one has "
        + "the colours and the transparency its blip's effects give it, and a turned or framed one has the turn, "
        + "the outline, the fill, the line and the effects its xdr:spPr and its xdr:style state.";

    private const string FallbackDetail =
        "§14.1 and §14.5: the picture carries a construct layer 7 does not reproduce exactly — an a:blip effect "
        + "with no stated rule, such as a duotone, an effect of its xdr:spPr with none, such as a blur or "
        + "a bevel, an outline that cannot be evaluated, or a fill or a line that a shape approximates too — so "
        + "the picture is drawn without that construct, or with the shape's approximation of it. W3023 names "
        + "the constructs a picture is drawn without; a W42xx names a rule of the shapes.";

    /// <summary>
    /// The one sentence of every picture that does not print. FS-09 §6 keeps the first <c>detail</c> an id
    /// and a status get and lists the rest under it, so the sentence speaks for all of them.
    /// </summary>
    private const string AbsentDetail =
        "§14.1: the picture does not print, so nothing is drawn for it: it carries xdr:cNvPr/@hidden or "
        + "xdr:clientData/@fPrintsWithSheet=\"0\", or its a:srcRect leaves less than one pixel of its source "
        + "visible, or its rectangle has no area, or the outline of its xdr:spPr encloses none and it has no "
        + "line. A faithful absence, so this is skipped rather than approximated.";

    /// <summary>The one sentence of every picture that is in the file and not on the page.</summary>
    private const string LostDetail =
        "§14.1 and FS-01 §2.1: the picture is in the file and nothing is drawn for it. The package does "
        + "not hold its bytes — a:blip/@r:embed resolves to no image part (W4106), or a:blip states only "
        + "@r:link, a file outside the package that is never read, or there is no a:blip — and no release "
        + "can draw bytes the file does not carry. Or its bytes are not a payload layer 7 draws, or do not "
        + "decode: W4102, W4103 or the guard's own entry names the media part. Or nothing places the "
        + "picture: its anchor leaves out an element its kind is defined by, or inside a group its a:xfrm "
        + "states no a:off or no a:ext.";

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
    /// The plan — a <see cref="PictureFramePlan"/> for a raster, a <see cref="ShapeFramePlan"/> for one that is
    /// turned or framed, an <see cref="SvgPicturePlan"/> for an SVG drawn as vector — or <see langword="null"/> when nothing is drawn. A null plan emits no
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
    /// no extent, whose aspect cannot be judged. The stroke-width grade reads the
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

        IrRect? stated = ShapeFramePainter.StatedBox(frame);
        var box = PictureBox.Of(stated ?? ShapeFramePainter.UnstatedBox, frame.Transform, ShapeTransform.Identity);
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
            report.Add(Features.F_IMG_Picture, FeatureStatus.Skipped, where, AbsentDetail);
            return null;
        }

        // A key's presence in the media table is the whole of "these bytes are usable"
        // (WorkbookModel.Media's own remarks), so one lookup answers every way a picture can have
        // none — and the frame's Source says which sentence FS-01 §2.1 owes it. An SVG payload under
        // this part name is another picture's (RE-1254) and is no raster an op can draw.
        if (Payload(frame, sources) is not { } image)
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Unsupported, where, LostDetail);
            return null;
        }

        // Measured: a crop that leaves no pixel of the source visible is painted by Excel on no page,
        // whatever else the picture states — so nothing else it states is a loss either.
        if (Cropped(frame.Crop) is { } crop && !PictureWindow.LeavesAPixel(crop, image))
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Skipped, where, AbsentDetail);
            return null;
        }

        RasterPicture drawn = Raster(frame, box, image, sources, where, report);
        if (!drawn.Decodes)
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Unsupported, where, LostDetail);
            return null;
        }

        if (drawn.Plan is null)
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Skipped, where, AbsentDetail);
            return null;
        }

        if (drawn.Unapplied is { } constructs)
        {
            report.Warn(
                LayoutWarnings.PictureConstructNotApplied,
                LayoutWarnings.Severity(LayoutWarnings.PictureConstructNotApplied),
                [where.ObjectId ?? string.Empty, constructs],
                where);
        }

        if (drawn.Unapplied is not null || drawn.Approximated)
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Approximated, where, FallbackDetail);
        }
        else
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Rendered, where, RenderedDetail);
        }

        return drawn.Plan;
    }

    /// <summary>One raster as its frame shows it: §14.1's rectangle, or §14.5's turned and framed picture.</summary>
    /// <param name="frame">The picture, whose crop leaves a pixel.</param>
    /// <param name="box">Where it lies.</param>
    /// <param name="image">The raster: the picture's own, or an SVG picture's fallback.</param>
    /// <param name="sources">Where payloads come from.</param>
    /// <param name="where">Its location.</param>
    /// <param name="report">The run accumulator: the W4103 a part that does not decode owes, once per part.</param>
    /// <returns>What is drawn, and what is not.</returns>
    internal static RasterPicture Raster(
        DrawingFrame frame,
        PictureBox box,
        MediaImage image,
        PictureSources sources,
        ReportLocation where,
        ReportBuilder report)
    {
        if (box.Orientation is not null && frame.Constructs?.Look is null)
        {
            PictureFramePlan? laid = Lay(frame, box, image, sources, report);
            return new RasterPicture(laid, laid is not null, Approximated: false, Unapplied(frame, raster: true));
        }

        (ShapeFramePlan? plan, bool decodes, bool approximated, string? geometry) =
            ShapeFramePainter.FramedPicture(frame, box, image, sources, where, report);
        return new RasterPicture(plan, decodes, approximated, Unapplied(frame, raster: true, geometry));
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
            report.Add(Features.F_IMG_Picture, FeatureStatus.Skipped, where, AbsentDetail);
            return;
        }

        if (!frame.PrintsWithSheet)
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Skipped, where, AbsentDetail);
            return;
        }

        if (reason == ShapeFrameSkip.NoRectangle)
        {
            report.Add(Features.F_IMG_Picture, FeatureStatus.Unsupported, where, LostDetail);
            return;
        }

        report.Add(Features.F_IMG_Picture, FeatureStatus.Skipped, where, AbsentDetail);
    }

    /// <summary>The raster a picture's own <c>a:blip</c> brings, or <see langword="null"/> for none usable.</summary>
    /// <param name="frame">The picture.</param>
    /// <param name="sources">Where payloads come from.</param>
    /// <returns>A <c>jpeg</c> or <c>png</c> payload.</returns>
    internal static MediaImage? Payload(DrawingFrame frame, PictureSources sources) =>
        Payload(frame.Source, frame.ImagePartName, sources);

    /// <summary>The same for a picture that hangs in no frame: a header's (§11.5).</summary>
    /// <param name="source">Where its bytes are.</param>
    /// <param name="partName">The media part, or <see langword="null"/>.</param>
    /// <param name="sources">The run's images.</param>
    /// <returns>The raster, or <see langword="null"/>.</returns>
    internal static MediaImage? Payload(PictureSource source, string? partName, PictureSources sources) =>
        source == PictureSource.Embedded
        && partName is { } part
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
        ReportBuilder report) =>
        Lay(box, Cropped(frame.Crop), frame.Constructs?.Recolour, image, sources, report);

    /// <summary>The same for a picture that hangs in no frame: a header's (§11.5).</summary>
    /// <param name="box">The box it is laid in.</param>
    /// <param name="crop">What is cut off its source, or <see langword="null"/>.</param>
    /// <param name="recolour">The effects on its colours, or <see langword="null"/>.</param>
    /// <param name="image">The raster.</param>
    /// <param name="sources">The run's images, and the governor it is decoded under.</param>
    /// <param name="report">The run accumulator; W4103 lands here.</param>
    /// <returns>The plan, or <see langword="null"/> when the raster does not decode.</returns>
    internal static PictureFramePlan? Lay(
        PictureBox box,
        PictureCrop? crop,
        PictureRecolour? recolour,
        MediaImage image,
        PictureSources sources,
        ReportBuilder report)
    {
        var window = PictureWindow.Of(box.Local, crop, image);
        var edit = new PictureEdit(window.Window, box.Orientation ?? ImageOrientation.Upright, recolour);

        if (sources.Images.Edits.Make(image, edit, sources.Governor, out bool firstRefusal) is not { } drawn)
        {
            if (firstRefusal)
            {
                WarnRefused(image, report);
            }

            return null;
        }

        return new PictureFramePlan(drawn, box.Map(window.Rect), sources.Images);
    }

    /// <summary>The W4103 of a part that does not decode.</summary>
    /// <param name="image">The part.</param>
    /// <param name="report">The run accumulator.</param>
    internal static void WarnRefused(MediaImage image, ReportBuilder report) => report.Warn(
        ParseWarnings.MediaNotRendered,
        WarningSeverity.Warn,
        [image.PartName, image.Codec],
        ReportLocation.ForObject(null, image.PartName));

    /// <summary>The crop, or <see langword="null"/> when the frame states none or one of nothing.</summary>
    internal static PictureCrop? Cropped(PictureCrop? crop) =>
        crop is { } stated && (stated.Left != 0 || stated.Top != 0 || stated.Right != 0 || stated.Bottom != 0)
            ? stated
            : null;

    /// <summary>
    /// Every construct this picture is drawn without, as W3023's second argument names them — or
    /// <see langword="null"/> when there is none.
    /// </summary>
    /// <param name="frame">The picture.</param>
    /// <param name="raster">
    /// Whether its raster is drawn, with its blip's effects and its frame, and not an SVG's paths.
    /// </param>
    /// <param name="geometry">The name of an outline that could not be drawn, or <see langword="null"/>.</param>
    /// <remarks>
    /// <b>In a fixed order</b> — the outline, what a blip's effects are named, the effects — so the line a
    /// picture earns is a function of its markup. A turn, a mirror, a crop and a tile are never listed: they are
    /// drawn, or nothing is.
    /// </remarks>
    internal static string? Unapplied(DrawingFrame frame, bool raster, string? geometry = null)
    {
        if (frame.Constructs is not { } constructs)
        {
            return null;
        }

        List<string> names = geometry is null ? [] : [geometry];
        if (!raster)
        {
            names.AddRange(constructs.Recolour?.Elements ?? []);
        }

        names.AddRange(constructs.Elements);
        if (constructs.Look is { } look)
        {
            if (!raster)
            {
                names.Add("xdr:spPr");
            }
            else
            {
                AddIf(look.Effects.HasOtherEffect, "a:effectLst");
                AddIf(look.Effects.HasScene3D, "a:scene3d");
                AddIf(look.Effects.HasShape3D, "a:sp3d");
            }
        }

        return names.Count == 0 ? null : string.Join(", ", names);

        void AddIf(bool carried, string name)
        {
            if (carried)
            {
                names.Add(name);
            }
        }
    }
}

/// <summary>What <see cref="PictureFramePainter.Raster"/> made of one raster.</summary>
/// <param name="Plan">What is drawn, or null for nothing.</param>
/// <param name="Decodes">Whether the raster could be read as far as it had to be.</param>
/// <param name="Approximated">Whether a rule of the shapes was met that is an approximation.</param>
/// <param name="Unapplied">W3023's names, or null for none.</param>
internal readonly record struct RasterPicture(IChartFramePlan? Plan, bool Decodes, bool Approximated, string? Unapplied);

/// <summary>What a picture's payload is made from, for one sheet of one run.</summary>
/// <param name="Images">The document's image table, which also holds the admitted media and the edits.</param>
/// <param name="Svgs">This sheet's SVG translations (FS-01 §2.1.1: once per part and frame size).</param>
/// <param name="Governor">
/// The run's governor, or <see langword="null"/> for a host that composed none: required as soon as a
/// picture has to be decoded to be drawn.
/// </param>
/// <param name="Scale">
/// What the sheet is printed at, 1 for 100 %: pictures painted here have their pixels for the size on the paper.
/// </param>
/// <param name="Paper">
/// Where the top left corner of the paper lies on the sheet, in points: the patterns of FS-19 §4.1 begin there.
/// </param>
internal sealed record PictureSources(
    ImageTable Images,
    SvgPictureTranslations Svgs,
    ResourceGovernor? Governor,
    double Scale = 1.0,
    (double X, double Y) Paper = default);

/// <summary>
/// Where one picture lies on the sheet: the box its markup sizes, unturned, and the transform that
/// mirrors and turns that box, down the whole chain of groups it stands in.
/// </summary>
/// <param name="Local">The unturned box at the origin, in points.</param>
/// <param name="Place">Box coordinates to sheet points. It never scales: the box already has its size.</param>
internal readonly record struct PictureBox(IrRect Local, ShapeTransform Place)
{
    /// <summary>How the picture's pixels lie, or <see langword="null"/> when no permutation of them says so.</summary>
    internal ImageOrientation? Orientation { get; } = ImageOrientation.Of(Place.A, Place.B, Place.C, Place.D);

    /// <summary>The upright rectangle around the box on the sheet.</summary>
    internal IrRect Bounds => ShapeFramePainter.Bounds(Local, Place);

    /// <summary>The box of an anchored picture.</summary>
    /// <param name="frame">The picture.</param>
    /// <param name="rect">§14's <c>frameRect</c>.</param>
    /// <returns>The box.</returns>
    internal static PictureBox Anchored(DrawingFrame frame, IrRect rect) =>
        Of(TurnedBox.Unturned(rect, ShapeFramePainter.KeptTurn(frame)), frame.Transform, ShapeTransform.Identity);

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
            ShapeTransform.Compose(outer, ShapeTransform.ForFrame(box, own.FlipHorizontal, own.FlipVertical, own.Rotation)));
    }

    /// <summary>Takes a rectangle of the box to the sheet.</summary>
    /// <param name="part">A rectangle in the box's own coordinates.</param>
    /// <returns>The rectangle <see cref="Place"/> lays it on; the box has an <see cref="Orientation"/>.</returns>
    internal IrRect Map(IrRect part)
    {
        // Sizes are carried across rather than taken as a difference of two corners, so a rectangle
        // that is only moved keeps its exact width and height.
        bool across = Orientation is { Transposes: true };
        (double nearX, double nearY) = Place.Apply(part.X, part.Y);
        (double farX, double farY) = Place.Apply(part.X + part.W, part.Y + part.H);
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

    internal PictureFramePlan(EditedPicture picture, IrRect sheetRect, ImageTable images)
    {
        Picture = picture;
        SheetRect = sheetRect;
        _images = images;
    }

    /// <summary>The payload this picture draws, and where the picture begins in it.</summary>
    internal EditedPicture Picture { get; }

    /// <summary>The payload: the part's own, or the one an edit made of it.</summary>
    internal MediaImage Image => Picture.Image;

    /// <summary>Where the picture goes, in sheet points: its rectangle, or the part of it a crop fills.</summary>
    internal IrRect SheetRect { get; }

    /// <inheritdoc/>
    /// <remarks>
    /// One <c>image</c> op, and round it a clip of its own when the payload begins before the picture: a
    /// photograph's blocks begin where they do, and the clip cuts the filling off.
    /// </remarks>
    public IReadOnlyList<IrOp> Paint(FrameTransform transform, IrRect clip)
    {
        return PaintIn(transform.Map(SheetRect));
    }

    /// <summary>The picture in a rectangle of the page.</summary>
    /// <param name="picture">The rectangle.</param>
    /// <returns>The ops.</returns>
    internal IReadOnlyList<IrOp> PaintIn(IrRect picture)
    {
        IrRect payload = Picture.Around(picture);
        var image = new IrImageOp(_images.Use(Image), payload);
        return payload == picture
            ? [image]
            : [new IrSaveOp(), new IrClipRectOp(picture), image, new IrRestoreOp()];
    }
}
