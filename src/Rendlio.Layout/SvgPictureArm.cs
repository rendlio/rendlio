using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// FS-01 §2.1.1 for one anchored SVG picture — a picture whose <c>a:blip</c> carries an
/// <c>asvg:svgBlip</c>: which of its two payloads layer 7 draws, and the one <c>F-IMG-svg</c>
/// occurrence, the <b>W4105</b>s and the <b>W4104</b> that decision owes (RE-1254).
/// </summary>
/// <remarks>
/// <para>
/// <b>Three outcomes, each the subsection's own.</b> The translator answers for the SVG:
/// <see cref="SvgOutcome.Rendered"/> and <see cref="SvgOutcome.Approximated"/> are drawn as vector,
/// the second with one W4105 per distinct construct the middle table names; and
/// <see cref="SvgOutcome.Unsupported"/> is §2.1.1's not-carried path, where "the package's own PNG
/// fallback blip is drawn into the anchor rectangle instead of the whole SVG, as one <c>image</c>
/// op, status <c>approximated</c>, W4105" — and where there is no usable blip, "nothing is drawn in
/// the anchor rectangle: status <c>unsupported</c>, W4104, exit 2", with the W4105 still naming the
/// construct, because W4104's sentence names the picture and nothing about why.
/// </para>
/// <para>
/// <b>An SVG the translator never sees takes the same path</b> — a <c>asvg:svgBlip</c> that
/// dangles, one that links outside the package, and one whose part the images module did not admit
/// as an SVG. The SVG is "not carried as written" in all three, for a reason the W4105 names, and the
/// picture falls back to its blip exactly as for a construct the translator refused. FS-01
/// <b>OPEN-43</b> (f) records that the first two are this engine's reading, not a measurement.
/// </para>
/// <para>
/// <b>One <c>F-IMG-svg</c> occurrence per picture, at the worst grade, and no <c>F-IMG-picture</c>
/// beside it.</b> §2.1.1: "whatever a picture collects, it takes one <c>F-IMG-svg</c> entry, at the
/// worst grade any construct in it took". That includes the picture's own frame: a turn, a mirror,
/// a crop or any other construct is drawn or approximated as FS-03 §14.1 states for a raster, and one
/// that is approximated earns the same <b>W3023</b>, while the occurrence it moves to
/// <c>approximated</c> is this picture's <c>F-IMG-svg</c> one. A second, <c>F-IMG-picture</c> occurrence for the same frame would count
/// one picture twice.
/// </para>
/// <para>
/// <b>Once per (sheet, frame), whatever pages hold it</b> — the rule <see cref="PictureFramePainter"/>
/// states for itself, for the same reason: every entry is written when the plan is made, and the
/// plan writes none.
/// </para>
/// </remarks>
internal static class SvgPictureArm
{
    internal const string RenderedDetail =
        "§2.1.1: the SVG picture is translated to vector paths inside its anchor rectangle, every "
        + "construct it carries drawn exactly.";

    internal const string ApproximatedDetail =
        "§2.1.1: the SVG picture is drawn with a documented deviation — a construct approximated in "
        + "place while the picture stays vector, or the whole picture replaced by the package's own "
        + "PNG fallback blip because its SVG carries a construct this release does not carry or is "
        + "not in the package or its frame is cropped, cut or turned, or a shape is filled with it — or another construct of its "
        + "frame that layer 7 does not reproduce yet (FS-03 §14.2). W4105 names each SVG construct and the rule that "
        + "fired; W3023 names each frame construct.";

    internal const string SkippedDetail =
        "§2.1.1 with FS-03 §14.1: the SVG picture does not print — it carries xdr:cNvPr/@hidden or "
        + "xdr:clientData/@fPrintsWithSheet=\"0\", its rectangle has no area, or its a:srcRect leaves no pixel — so "
        + "nothing is drawn: a faithful absence rather than a loss.";

    /// <summary>The construct a W4105 names when the picture's <c>asvg:svgBlip</c> dangles.</summary>
    internal const string DanglingConstruct = "asvg:svgBlip/@r:embed";

    /// <summary>The construct a W4105 names when the picture's <c>asvg:svgBlip</c> links outside the package.</summary>
    internal const string LinkedConstruct = "asvg:svgBlip/@r:link";

    /// <summary>The construct a W4105 names when the picture's frame crops it.</summary>
    internal const string CroppedConstruct = "a:srcRect";

    /// <summary>
    /// Why a cropped SVG picture is not drawn as paths. Excel's own export draws all of them under a
    /// clip, so what the author cropped away stays in its PDF; the fallback blip can be cut.
    /// </summary>
    internal const string CroppedReason =
        "the picture is cropped, and paths under a clip would leave what was cropped away in the document";

    /// <summary>The construct a W4105 names when the picture has an outline, a line, a fill or an effect of its own.</summary>
    internal const string FramedConstruct = "xdr:spPr";

    internal const string FramedReason =
        "the picture has an outline, a line, a fill or an effect of its own, which FS-03 §14.2 draws round pixels";

    /// <summary>The construct a W4105 names when the picture is turned and something of it is clipped.</summary>
    internal const string TurnedConstruct = "a:xfrm/@rot";

    internal const string TurnedReason =
        "the picture is turned by no multiple of 90° and something of it stands out over its view box, which an "
        + "upright clip cannot cut off";

    /// <summary>Why the SVG a shape is filled with is not drawn as paths (FS-19 §4.2).</summary>
    internal const string FillReason =
        "it fills a shape, whose outline cuts pixels and no paths" + FallbackDrawn;

    /// <summary>The construct a W4105 names when the picture's SVG part was not admitted as one.</summary>
    internal const string NotAdmittedConstruct = "asvg:svgBlip";

    private const string FallbackDrawn = ", so the package's PNG fallback blip is drawn in its place";

    private const string NothingDrawn = ", and the picture has no PNG fallback blip, so nothing is drawn";

    /// <summary>Whether a frame is an SVG picture — one §2.1.1 reports, rather than FS-03 §14.1 alone.</summary>
    /// <param name="frame">A picture frame.</param>
    /// <returns><see langword="true"/> when its blip carries an <c>asvg:svgBlip</c>, resolving or not.</returns>
    internal static bool Owns(DrawingFrame frame) =>
        frame.Kind == DrawingFrameKind.Picture && frame.SvgSource != PictureSource.None;

    /// <summary>
    /// §2.1.1's decision for one SVG picture that is not hidden and has a rectangle with an area:
    /// the occurrence, the codes, and the plan that draws it.
    /// </summary>
    /// <param name="frame">The picture; <see cref="Owns"/> holds for it.</param>
    /// <param name="box">Where it lies on the sheet.</param>
    /// <param name="extentKnown">
    /// Whether the box is a size the picture has — always for a conversion, and for a diagnose wherever
    /// the markup states one (<see cref="ShapeFramePainter.StatedBox"/>), but not in the one-point
    /// square FS-09 §5 grades a picture in that states none. A stroke's two widths are judged only then.
    /// </param>
    /// <param name="where">FS-09 §2's location for the picture.</param>
    /// <param name="sources">Where its two payloads come from.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>
    /// An <see cref="SvgPicturePlan"/> for the paths, the raster arm's plan for the fallback
    /// (<see cref="PictureFramePainter.Raster"/>), or <see langword="null"/> when nothing is drawn.
    /// </returns>
    /// <exception cref="ResourceLimitException">
    /// The run's deadline or its memory cap passed while the SVG part was read.
    /// </exception>
    /// <remarks>
    /// The frame's own constructs are asked about whichever payload is drawn: a mirror and a turn are drawn
    /// on both. An outline, a line, a fill or an effect of the frame is drawn on the raster, which is
    /// therefore the payload of such a picture; without a raster the paths are drawn and W3023 names the
    /// frame, as it names a blip effect on the paths.
    /// </remarks>
    internal static IChartFramePlan? Plan(
        DrawingFrame frame,
        PictureBox box,
        bool extentKnown,
        ReportLocation where,
        PictureSources sources,
        ReportBuilder report)
    {
        if (!frame.PrintsWithSheet)
        {
            report.Add(Features.F_IMG_Svg, FeatureStatus.Skipped, where, SkippedDetail);
            return null;
        }

        MediaImage? fallback = PictureFramePainter.Payload(frame, sources);
        PictureCrop? crop = PictureFramePainter.Cropped(frame.Crop);
        if (crop is { } cut && fallback is not null && !PictureWindow.LeavesAPixel(cut, fallback))
        {
            report.Add(Features.F_IMG_Svg, FeatureStatus.Skipped, where, SkippedDetail);
            return null;
        }

        string name = where.ObjectId ?? string.Empty;
        string? constructs = PictureFramePainter.Unapplied(frame, raster: false);

        if (frame.SvgSource != PictureSource.Embedded
            || frame.SvgPartName is not { } part
            || !sources.Images.Media.TryGetValue(part, out MediaImage? svg)
            || !string.Equals(svg.Codec, MediaParts.SvgCodec, StringComparison.Ordinal))
        {
            (string unreadable, string why) = Unreadable(frame.SvgSource);
            return FallBack(unreadable, why);
        }

        if (crop is not null)
        {
            return FallBack(CroppedConstruct, CroppedReason);
        }

        if (frame.Constructs?.Look is not null && fallback is not null)
        {
            return FallBack(FramedConstruct, FramedReason);
        }

        SvgTranslation translation = sources.Svgs.Translate(svg, box.Local.W, box.Local.H);

        if (translation.Outcome == SvgOutcome.Unsupported)
        {
            // §2.1.1: exactly one finding, the first construct the whole picture fell back on.
            string refused = translation.Findings[0].Construct;
            return FallBack(refused, NotCarriedReason(refused));
        }

        IReadOnlyList<IrOp> ops = translation.Ops;
        if (box.Orientation is null)
        {
            if (Unclipped(ops) is not { } whole)
            {
                return FallBack(TurnedConstruct, TurnedReason);
            }

            ops = whole;
        }

        // The square stands in for a size the file does not give, so it says nothing about how far apart
        // the two scales of a stroke are.
        SvgFinding[] findings = extentKnown
            ? [.. translation.Findings]
            : [.. translation.Findings.Where(static finding => finding.Construct != SvgConstructs.StrokeWidth)];

        foreach (SvgFinding finding in findings)
        {
            report.Warn(
                ParseWarnings.SvgConstructNotCarried,
                WarningSeverity.Info,
                [name, finding.Construct, InPlaceRule(finding.Construct)],
                where);
        }

        Record(
            report,
            where,
            name,
            findings.Length == 0 ? FeatureStatus.Rendered : FeatureStatus.Approximated,
            constructs);

        return new SvgPicturePlan(translation, box, ops);

        // §2.1.1's not-carried path: the PNG blip in place of the whole SVG, or nothing. A blip that
        // has to be cut or turned and does not decode is no blip.
        IChartFramePlan? FallBack(string construct, string reason)
        {
            RasterPicture raster = fallback is null
                ? default
                : PictureFramePainter.Raster(frame, box, fallback, sources, where, report);
            if (raster is { Decodes: true, Plan: null })
            {
                // §14.2: an outline that encloses nothing, and no line around it.
                report.Add(Features.F_IMG_Svg, FeatureStatus.Skipped, where, SkippedDetail);
                return null;
            }

            if (raster.Plan is null)
            {
                report.Warn(ParseWarnings.SvgNotRendered, WarningSeverity.Warn, [name], where);
            }

            report.Warn(
                ParseWarnings.SvgConstructNotCarried,
                WarningSeverity.Info,
                [name, construct, reason + (raster.Plan is null ? NothingDrawn : FallbackDrawn)],
                where);

            if (raster.Plan is null)
            {
                report.Add(Features.F_IMG_Svg, FeatureStatus.Unsupported, where, MediaParts.SvgNotDrawnDetail);
            }
            else
            {
                Record(report, where, name, FeatureStatus.Approximated, raster.Unapplied);
            }

            return raster.Plan;
        }
    }

    /// <summary>
    /// The ops of a translation without its clips, for a turn no clip follows — or <see langword="null"/>
    /// where a clip cuts something off.
    /// </summary>
    /// <param name="ops">What the translator emitted.</param>
    /// <returns>The fills and the strokes, in their order.</returns>
    internal static IReadOnlyList<IrOp>? Unclipped(IReadOnlyList<IrOp> ops)
    {
        List<IrOp> kept = [];
        Stack<IrRect?> outer = [];
        IrRect? clip = null;
        foreach (IrOp op in ops)
        {
            switch (op)
            {
                case IrSaveOp:
                    outer.Push(clip);
                    break;

                case IrRestoreOp:
                    clip = outer.Pop();
                    break;

                case IrClipRectOp { Rect: var rect }:
                    clip = clip is { } around ? Common(around, rect) : rect;
                    break;

                case IrFillPathOp fill when Within(fill.Path, 0.0, clip):
                case IrStrokePathOp stroke when Within(stroke.Path, stroke.WidthPt / 2.0, clip):
                    kept.Add(op);
                    break;

                default:
                    return null;
            }
        }

        return kept;

        static IrRect Common(IrRect one, IrRect other)
        {
            double left = Math.Max(one.X, other.X);
            double top = Math.Max(one.Y, other.Y);
            return new IrRect(
                left,
                top,
                Math.Min(one.X + one.W, other.X + other.W) - left,
                Math.Min(one.Y + one.H, other.Y + other.H) - top);
        }

        static bool Within(IReadOnlyList<IrPathSeg> path, double by, IrRect? clip) =>
            clip is not { } rect
            || !PathBounds.TryMeasure([.. path], out IrRect ink)
            || (ink.X - by >= rect.X - ClipSlackPt
                && ink.Y - by >= rect.Y - ClipSlackPt
                && ink.X + ink.W + by <= rect.X + rect.W + ClipSlackPt
                && ink.Y + ink.H + by <= rect.Y + rect.H + ClipSlackPt);
    }

    /// <summary>How far ink stands out over a clip that nobody misses: a tenth of a pixel at 150 to the inch.</summary>
    private const double ClipSlackPt = 0.05;

    /// <summary>
    /// The occurrence an SVG picture owes when layer 7 plans nothing for it: hidden, anchored by no
    /// rectangle, or by one with no area — <see cref="PictureFramePainter.Skip"/>'s three cases.
    /// </summary>
    /// <param name="frame">The picture; <see cref="Owns"/> holds for it.</param>
    /// <param name="where">Its location.</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="reason">Which of the three cases this is.</param>
    internal static void Skip(DrawingFrame frame, ReportLocation where, ReportBuilder report, ShapeFrameSkip reason)
    {
        // A picture that does not print is graded as one whatever its anchor says — the rule the
        // raster arm states, for the reason it gives.
        if (reason == ShapeFrameSkip.NoRectangle && frame.PrintsWithSheet)
        {
            // FS-03 §14 defines nothing for the anchor, so the picture is in the file and on no page:
            // "an SVG picture nothing drew", which is W4104's own sentence.
            report.Warn(ParseWarnings.SvgNotRendered, WarningSeverity.Warn, [where.ObjectId ?? string.Empty], where);
            report.Add(Features.F_IMG_Svg, FeatureStatus.Unsupported, where, MediaParts.SvgNotDrawnDetail);
            return;
        }

        report.Add(Features.F_IMG_Svg, FeatureStatus.Skipped, where, SkippedDetail);
    }

    /// <summary>
    /// The W4105 rule for a construct §2.1.1's middle table approximates in place, the picture
    /// staying vector.
    /// </summary>
    /// <param name="construct">The construct, as the translator names it.</param>
    /// <returns>The rule, as W4105's last hole reads it.</returns>
    internal static string InPlaceRule(string construct) => construct switch
    {
        SvgConstructs.Opacity =>
            "the group's opacity is folded into each child's own alpha, so overlapping children do not composite as one layer",
        SvgConstructs.StrokeDashOffset =>
            "the dash is drawn from phase 0, because the IR's dash carries no phase",
        SvgConstructs.StrokeMiterLimit =>
            "the emitter's miter limit of 10 is drawn, because the IR's stroke carries none",
        SvgConstructs.StrokeWidth =>
            "one width is drawn under a non-uniform scale, the geometric mean of the two axis scales",
        _ when construct.StartsWith("MsftOfcThm_", StringComparison.Ordinal) =>
            "the theme hook names a colour transform this release does not resolve, so the colour the file declares is painted (FS-01 OPEN-40)",
        _ => "it is approximated as FS-01 §2.1.1's table states",
    };

    /// <summary>
    /// Why a construct sent the whole picture down §2.1.1's not-carried path, as the first half of
    /// W4105's last hole; the consequence — the blip drawn, or nothing — is appended by the caller.
    /// </summary>
    /// <param name="construct">The construct, as the translator names it.</param>
    /// <returns>The reason.</returns>
    internal static string NotCarriedReason(string construct) => construct switch
    {
        SvgConstructs.MalformedXml => "the part is not well-formed XML",
        SvgConstructs.Root => "the part's root is not an SVG element",
        SvgConstructs.PathData => "a path's data is not well-formed",
        SvgConstructs.ViewBox => "no viewport extent can be resolved",
        SvgConstructs.PreserveAspectRatio => "its value is none the SVG specification spells",
        SvgConstructs.Viewport => "a viewport is not axis-aligned, so no clip rectangle can express it",
        SvgConstructs.ClipPath => "only a clip that is a single axis-aligned rectangle is carried",
        SvgConstructs.Use => "a reference cannot be followed",
        SvgConstructs.Style => "a style sheet uses CSS beyond the carried selector subset",
        SvgConstructs.StyleAttribute => "a style attribute is not well-formed",
        SvgConstructs.NonFiniteValue => "the mapping onto the frame sends a number out of range",
        "fill" or "stroke" =>
            "its paint is not one the subset carries — a url() reference such as a gradient or a pattern, or a colour spelled outside the subset",
        _ when construct.StartsWith("limit:", StringComparison.Ordinal) =>
            "the picture reaches one of the translator's limits (FS-01 §2.1.1)",
        _ => "FS-01 §2.1.1 does not carry it",
    };

    /// <summary>The construct and the reason when the translator never sees the picture's SVG.</summary>
    private static (string Construct, string Reason) Unreadable(PictureSource source) => source switch
    {
        PictureSource.Dangling => (DanglingConstruct, "it names a part the package does not hold"),
        PictureSource.Linked => (LinkedConstruct, "the SVG is outside the package and is never read"),
        _ => (NotAdmittedConstruct, "its part is not one the images module admitted as an SVG"),
    };

    /// <summary>
    /// The picture's one occurrence for something drawn, moved to <c>approximated</c> — with its
    /// W3023 — when its frame carries a construct FS-03 §14.1's arm does not reproduce yet.
    /// </summary>
    private static void Record(
        ReportBuilder report,
        ReportLocation where,
        string name,
        FeatureStatus status,
        string? constructs)
    {
        if (constructs is not null)
        {
            report.Warn(
                LayoutWarnings.PictureConstructNotApplied,
                LayoutWarnings.Severity(LayoutWarnings.PictureConstructNotApplied),
                [name, constructs],
                where);
            status = FeatureStatus.Approximated;
        }

        report.Add(
            Features.F_IMG_Svg,
            status,
            where,
            status == FeatureStatus.Rendered ? RenderedDetail : ApproximatedDetail);
    }
}

/// <summary>
/// One sheet's SVG translations: each SVG part translated <b>once per frame size</b>, however many
/// pictures of that size embed it (RE-1254).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why the size is in the key and the position is not.</b> The translator flattens every
/// transform into the coordinates it emits (FS-01 §2.1.1's <c>transform</c> row) and splits an arc by
/// the radius it reaches in points, so a picture translated into a 96 pt frame is not a 48 pt one
/// scaled — but it is the same picture moved. So a part is translated into a frame at the origin of
/// the size the picture's anchor rectangle has, and <see cref="SvgPicturePlan"/> moves the ops to
/// where the frame sits: five equal frames of one icon translate once and draw five times, and a
/// frame of a different size translates again.
/// </para>
/// <para>
/// <b>Per sheet, because the layer is.</b> <see cref="DrawingLayer.Plan"/> and
/// <see cref="DrawingLayer.Classify"/> are both asked one sheet at a time and each builds one of
/// these, so nothing outlives the sheet it was made for. The theme and the governor are the run's:
/// the theme because §2.1.1's <c>MsftOfcThm_*</c> rule resolves against it, the governor because the
/// part is read through <c>GuardedXml</c> (FS-12 §4), whose refusals <see cref="SvgTranslator"/> tells
/// apart: those about the size of one picture, which it answers, and the run's, which travel on.
/// </para>
/// </remarks>
internal sealed class SvgPictureTranslations
{
    private readonly ResolvedTheme? _theme;
    private readonly ResourceGovernor? _governor;
    private readonly SvgLimits _limits;
    private readonly Dictionary<(string Part, double Width, double Height), SvgTranslation> _translated = [];

    /// <summary>Starts an empty set of translations for one sheet.</summary>
    /// <param name="theme">The workbook's resolved theme, or <see langword="null"/>.</param>
    /// <param name="governor">
    /// The run's governor, or <see langword="null"/> for a host that composed none — which may lay a
    /// sheet out that has no SVG payload in its media table, and may not ask for a translation.
    /// </param>
    /// <param name="limits">The translator's four caps.</param>
    internal SvgPictureTranslations(ResolvedTheme? theme, ResourceGovernor? governor, SvgLimits limits)
    {
        _theme = theme;
        _governor = governor;
        _limits = limits;
    }

    /// <summary>How many translations have run — one per distinct (part, frame size).</summary>
    internal int Count => _translated.Count;

    /// <summary>The translation of one SVG part into a frame of one size, at the origin.</summary>
    /// <param name="svg">The admitted SVG payload.</param>
    /// <param name="width">The frame's width, pt.</param>
    /// <param name="height">The frame's height, pt.</param>
    /// <returns>The translation, from the cache when this part has been translated at this size.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="svg"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The host composed no governor. An SVG payload reaches the media table only through FS-01
    /// §2.1's images module, which runs under one, so a host holding such a payload and no governor
    /// has composed its layout stage without the input FS-12 §4 reads the part under.
    /// </exception>
    /// <exception cref="ContainerGuardException">
    /// <c>GuardedXml</c> refused the part for the run: a <c>DOCTYPE</c> (W8009, exit 3), the deadline or
    /// the memory cap (<see cref="SvgTranslator.Translate"/>).
    /// </exception>
    internal SvgTranslation Translate(MediaImage svg, double width, double height)
    {
        ArgumentNullException.ThrowIfNull(svg);

        (string Part, double Width, double Height) key = (svg.PartName, width, height);
        if (_translated.TryGetValue(key, out SvgTranslation? done))
        {
            return done;
        }

        if (_governor is null)
        {
            throw new InvalidOperationException(
                $"SVG part '{svg.PartName}' is in the media table and this layout run was composed without "
                + "the run's ResourceGovernor, which FS-01 §2.1.1's translator reads the part under (FS-12 §4).");
        }

        SvgTranslation translation = SvgTranslator.Translate(
            svg.Bytes.Span,
            new IrRect(0.0, 0.0, width, height),
            _limits,
            _theme,
            _governor,
            svg.PartName);

        _translated.Add(key, translation);
        return translation;
    }
}

/// <summary>
/// One SVG picture layer 7 draws as vector: the translation, made at the origin, and §14's rectangle
/// in sheet points, emitted once per page that holds part of it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Sheet space, then the page — FS-03 §5.3's order.</b> The translation is laid out in the
/// frame's own size in sheet points, as every painter lays its frame out
/// (<see cref="ChartFramePlanRequest"/>'s remarks), and each op is moved to where the frame sits and
/// mapped onto the page at emission: positions through <see cref="FrameTransform"/>, lengths — a
/// stroke's width and its dash entries — scaled and never moved. A straddling picture is therefore the
/// same picture on every page it reaches, cut by each page's own clip.
/// </para>
/// <para>
/// <b>Wrapped twice, and both clips are needed.</b> The translator wraps its ops in its own
/// <c>save</c>/<c>clipRect(frame or viewport)</c>/…/<c>restore</c> — §2.1.1's unconditional frame clip
/// — and <see cref="DrawingLayer"/> wraps whatever a plan paints in the page's
/// <c>save</c>/<c>clipRect(block ∩ body)</c>/…/<c>restore</c>, exactly as it does a raster picture's
/// <c>image</c> op. The ink a page shows is inside both.
/// </para>
/// </remarks>
internal sealed class SvgPicturePlan : IChartFramePlan
{
    private readonly IReadOnlyList<IrOp> _ops;

    /// <summary>Makes the plan.</summary>
    /// <param name="translation">The translation.</param>
    /// <param name="box">Where the picture lies.</param>
    /// <param name="ops">
    /// The ops to draw where they are not the translation's own: those of a turned picture, whose clips do not
    /// turn with it (<see cref="SvgPictureArm.Unclipped"/>).
    /// </param>
    internal SvgPicturePlan(SvgTranslation translation, PictureBox box, IReadOnlyList<IrOp>? ops = null)
    {
        Translation = translation;
        Box = box;
        _ops = ops ?? translation.Ops;
    }

    /// <summary>The translation this picture draws, at the origin of its own size.</summary>
    internal SvgTranslation Translation { get; }

    /// <summary>Where the picture lies on the sheet, and how it is mirrored and turned there.</summary>
    internal PictureBox Box { get; }

    /// <inheritdoc/>
    public IReadOnlyList<IrOp> Paint(FrameTransform transform, IrRect clip)
    {
        var page = new ShapeTransform(
            transform.Scale, 0.0, 0.0, transform.Scale, transform.OriginXPt, transform.OriginYPt);
        var placed = ShapeTransform.Compose(page, Box.Place);

        var ops = new IrOp[_ops.Count];
        for (int index = 0; index < ops.Length; index++)
        {
            ops[index] = Place(_ops[index], placed, transform.Scale);
        }

        return ops;
    }

    /// <summary>One translated op, moved, turned and scaled onto the page.</summary>
    /// <param name="op">An op the translator emitted.</param>
    /// <param name="place">Picture-local points → page points; for a clip it takes the axes onto the axes.</param>
    /// <param name="scale">The page's scale, for the lengths a turn does not change.</param>
    /// <returns>The op in page points.</returns>
    /// <exception cref="InvalidOperationException">
    /// The op is one the translator does not emit — it writes <c>save</c>, <c>restore</c>,
    /// <c>clipRect</c>, <c>fillPath</c> and <c>strokePath</c> and nothing else, so another op here
    /// would be a translator change this mapping has not been taught.
    /// </exception>
    internal static IrOp Place(IrOp op, ShapeTransform place, double scale) => op switch
    {
        IrFillPathOp fill => fill with { Path = Place(fill.Path, place) },
        IrStrokePathOp stroke => stroke with
        {
            Path = Place(stroke.Path, place),
            WidthPt = stroke.WidthPt * scale,
            Dash = stroke.Dash is { } dash ? [.. dash.Select(length => length * scale)] : null,
        },
        IrClipRectOp clipRect => new IrClipRectOp(Place(clipRect.Rect, place)),
        IrSaveOp or IrRestoreOp => op,
        _ => throw new InvalidOperationException(
            $"The SVG translator emitted a '{op.Op}' op, which an SVG picture's placement does not map."),
    };

    private static IrPathSeg[] Place(IReadOnlyList<IrPathSeg> path, ShapeTransform place)
    {
        var placed = new IrPathSeg[path.Count];
        for (int index = 0; index < placed.Length; index++)
        {
            IrPathSeg segment = path[index];
            double[] args = new double[segment.Args.Length];

            // Every segment kind's arguments are x, y pairs; the translator splits arcs into curves.
            for (int at = 0; at + 1 < args.Length; at += 2)
            {
                (args[at], args[at + 1]) = place.Apply(segment.Args[at], segment.Args[at + 1]);
            }

            placed[index] = new IrPathSeg(segment.Cmd, args);
        }

        return placed;
    }

    private static IrRect Place(IrRect rect, ShapeTransform place)
    {
        (double nearX, double nearY) = place.Apply(rect.X, rect.Y);
        (double farX, double farY) = place.Apply(rect.X + rect.W, rect.Y + rect.H);
        (double width, double height) = place is { B: 0.0, C: 0.0 }
            ? (rect.W * Math.Abs(place.A), rect.H * Math.Abs(place.D))
            : (Math.Abs(farX - nearX), Math.Abs(farY - nearY));
        return new IrRect(Math.Min(nearX, farX), Math.Min(nearY, farY), width, height);
    }
}
