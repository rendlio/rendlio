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
/// a crop or any other construct FS-03 §14.1 lists is drawn by that section's documented fallback —
/// the whole picture, untransformed, in its anchor rectangle — and earns its <b>W3023</b> exactly as
/// a raster picture's does, while the occurrence it moves to <c>approximated</c> is this picture's
/// <c>F-IMG-svg</c> one. A second, <c>F-IMG-picture</c> occurrence for the same frame would count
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
    /// <summary>
    /// The smallest letterbox reported, pt: FS-08 §6's own quantum, below which the IR cannot tell a
    /// letterboxed fit from a stretched one.
    /// </summary>
    internal const double LetterboxQuantumPt = 1e-4;

    /// <summary>
    /// The W4105 rule for a picture whose frame is out of its viewBox's aspect, fitted by the initial
    /// <c>xMidYMid meet</c> (FS-01 §2.1.1's viewport rule).
    /// </summary>
    internal const string LetterboxRule =
        "the frame's aspect is not the viewBox's, and the initial xMidYMid meet keeps the viewBox's, so the "
        + "picture is letterboxed inside the frame rather than stretched onto it (FS-01 §2.1.1's viewport rule)";

    internal const string RenderedDetail =
        "§2.1.1: the SVG picture is translated to vector paths inside its anchor rectangle, every "
        + "construct it carries drawn exactly.";

    internal const string ApproximatedDetail =
        "§2.1.1: the SVG picture is drawn with a documented deviation — a construct approximated in "
        + "place while the picture stays vector, or the whole picture replaced by the package's own "
        + "PNG fallback blip because its SVG carries a construct this release does not carry or is "
        + "not in the package, or a turn, mirror, crop or other construct of its frame that layer 7 "
        + "does not reproduce yet (FS-03 §14.1). W4105 names each SVG construct and the rule that "
        + "fired; W3023 names each frame construct.";

    internal const string SkippedDetail =
        "§2.1.1 with FS-03 §14.1: the SVG picture does not print — it carries xdr:cNvPr/@hidden or "
        + "xdr:clientData/@fPrintsWithSheet=\"0\", or its rectangle has no area — so nothing is "
        + "drawn: a faithful absence rather than a loss.";

    /// <summary>The construct a W4105 names when the picture's <c>asvg:svgBlip</c> dangles.</summary>
    internal const string DanglingConstruct = "asvg:svgBlip/@r:embed";

    /// <summary>The construct a W4105 names when the picture's <c>asvg:svgBlip</c> links outside the package.</summary>
    internal const string LinkedConstruct = "asvg:svgBlip/@r:link";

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
    /// the occurrence, the codes, and what is drawn.
    /// </summary>
    /// <param name="frame">The picture; <see cref="Owns"/> holds for it.</param>
    /// <param name="width">The anchor rectangle's width, pt.</param>
    /// <param name="height">The anchor rectangle's height, pt.</param>
    /// <param name="extentKnown">
    /// Whether <paramref name="width"/> and <paramref name="height"/> are a size the picture has —
    /// always for a conversion, and for a diagnose wherever the markup states one
    /// (<see cref="ShapeFramePainter.StatedBox"/>), but not in the one-point square FS-09 §5 grades a
    /// picture in that states none. The letterbox is judged only then.
    /// </param>
    /// <param name="where">FS-09 §2's location for the frame.</param>
    /// <param name="media">The workbook's admitted media.</param>
    /// <param name="translations">The sheet's translations.</param>
    /// <param name="report">The run accumulator.</param>
    /// <returns>The vector translation to draw, or the fallback raster, or neither.</returns>
    internal static SvgPictureChoice Decide(
        DrawingFrame frame,
        double width,
        double height,
        bool extentKnown,
        ReportLocation where,
        IReadOnlyDictionary<string, MediaImage> media,
        SvgPictureTranslations translations,
        ReportBuilder report)
    {
        // FS-03 §14.1: "not painted at all" — on any page, so before either payload is asked about.
        if (!frame.PrintsWithSheet)
        {
            report.Add(Features.F_IMG_Svg, FeatureStatus.Skipped, where, SkippedDetail);
            return default;
        }

        string name = where.ObjectId ?? string.Empty;
        MediaImage? fallback = Fallback(frame, media);
        string? constructs = PictureFramePainter.Unapplied(frame, cropDrawn: false);

        if (frame.SvgSource != PictureSource.Embedded
            || frame.SvgPartName is not { } part
            || !media.TryGetValue(part, out MediaImage? svg)
            || !string.Equals(svg.Codec, MediaParts.SvgCodec, StringComparison.Ordinal))
        {
            (string construct, string reason) = Unreadable(frame.SvgSource);
            return FallBack(report, where, name, construct, reason, fallback, constructs);
        }

        SvgTranslation translation = translations.Translate(svg, width, height);

        if (translation.Outcome == SvgOutcome.Unsupported)
        {
            // §2.1.1: "exactly one entry, whatever else the picture contains" — the translator
            // already stopped at the first not-carried construct and hands back exactly one finding.
            string construct = translation.Findings[0].Construct;
            return FallBack(report, where, name, construct, NotCarriedReason(construct), fallback, constructs);
        }

        foreach (SvgFinding finding in translation.Findings)
        {
            report.Warn(
                ParseWarnings.SvgConstructNotCarried,
                WarningSeverity.Info,
                [name, finding.Construct, InPlaceRule(finding.Construct)],
                where);
        }

        // §2.1.1's viewport rule keeps the specification's fit where Excel's exporter stretches the
        // viewBox onto the frame, so a letterbox is a deviation — judged here because only here is the
        // frame known to be the picture's own. A root that states its own preserveAspectRatio was a
        // finding above and measures no letterbox, so the construct is never named twice.
        bool letterboxed = extentKnown && translation.Letterbox >= LetterboxQuantumPt;
        if (letterboxed)
        {
            report.Warn(
                ParseWarnings.SvgConstructNotCarried,
                WarningSeverity.Info,
                [name, SvgConstructs.PreserveAspectRatio, LetterboxRule],
                where);
        }

        Record(
            report,
            where,
            name,
            translation.Outcome == SvgOutcome.Rendered && !letterboxed ? FeatureStatus.Rendered : FeatureStatus.Approximated,
            constructs);

        return new SvgPictureChoice(translation, null);
    }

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
        SvgConstructs.PreserveAspectRatio =>
            "the viewBox is fitted to the frame as the SVG specification states (FS-01 §2.1.1's viewport rule)",
        SvgConstructs.Overflow =>
            "content outside the viewBox is drawn as the SVG specification states, inside the frame's clip (FS-01 §2.1.1's viewport rule)",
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

    /// <summary>The picture's own blip, when it is a raster an <c>image</c> op can draw.</summary>
    private static MediaImage? Fallback(DrawingFrame frame, IReadOnlyDictionary<string, MediaImage> media) =>
        frame.Source == PictureSource.Embedded
        && frame.ImagePartName is { } part
        && media.TryGetValue(part, out MediaImage? image)
        && ImageTable.IsRaster(image)
            ? image
            : null;

    /// <summary>The construct and the reason when the translator never sees the picture's SVG.</summary>
    private static (string Construct, string Reason) Unreadable(PictureSource source) => source switch
    {
        PictureSource.Dangling => (DanglingConstruct, "it names a part the package does not hold"),
        PictureSource.Linked => (LinkedConstruct, "the SVG is outside the package and is never read"),
        _ => (NotAdmittedConstruct, "its part is not one the images module admitted as an SVG"),
    };

    /// <summary>
    /// §2.1.1's not-carried path: the PNG fallback blip when the picture has one, nothing when it
    /// does not — and in both cases one W4105 naming why.
    /// </summary>
    private static SvgPictureChoice FallBack(
        ReportBuilder report,
        ReportLocation where,
        string name,
        string construct,
        string reason,
        MediaImage? fallback,
        string? constructs)
    {
        if (fallback is not null)
        {
            report.Warn(
                ParseWarnings.SvgConstructNotCarried,
                WarningSeverity.Info,
                [name, construct, reason + FallbackDrawn],
                where);

            Record(report, where, name, FeatureStatus.Approximated, constructs);
            return new SvgPictureChoice(null, fallback);
        }

        report.Warn(ParseWarnings.SvgNotRendered, WarningSeverity.Warn, [name], where);
        report.Warn(
            ParseWarnings.SvgConstructNotCarried,
            WarningSeverity.Info,
            [name, construct, reason + NothingDrawn],
            where);
        report.Add(Features.F_IMG_Svg, FeatureStatus.Unsupported, where, MediaParts.SvgNotDrawnDetail);
        return default;
    }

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

/// <summary>What FS-01 §2.1.1 decided to draw for one SVG picture.</summary>
/// <param name="Vector">The translation, when the picture is drawn as vector.</param>
/// <param name="Raster">The PNG fallback blip, when the picture falls back to it.</param>
/// <remarks>At most one is set; neither is when nothing is drawn.</remarks>
internal readonly record struct SvgPictureChoice(SvgTranslation? Vector, MediaImage? Raster);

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
/// part is read through <c>GuardedXml</c> (FS-12 §4) — and a refusal there is the run's, not the
/// picture's, so it is not caught here.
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
    /// <c>GuardedXml</c> refused the part — a <c>DOCTYPE</c> (W8009, exit 3), the depth cap (W8010,
    /// exit 4) or the string cap a <c>path/@d</c> can reach (W8102, exit 4). FS-01 §2.1.1: the cap
    /// "would refuse the whole conversion", so the refusal travels on as the run's.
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
    internal SvgPicturePlan(SvgTranslation translation, IrRect sheetRect)
    {
        Translation = translation;
        SheetRect = sheetRect;
    }

    /// <summary>The translation this picture draws, at the origin of its own size.</summary>
    internal SvgTranslation Translation { get; }

    /// <summary>§14's <c>frameRect</c>, in sheet points.</summary>
    internal IrRect SheetRect { get; }

    /// <inheritdoc/>
    public IReadOnlyList<IrOp> Paint(FrameTransform transform, IrRect clip)
    {
        // The frame's own origin on the page: the translation's (0, 0) is the frame's corner, and the
        // page transform's scale applies to the offsets inside it as to every sheet length.
        var placed = new FrameTransform(transform.MapX(SheetRect.X), transform.MapY(SheetRect.Y), transform.Scale);

        var ops = new IrOp[Translation.Ops.Count];
        for (int index = 0; index < ops.Length; index++)
        {
            ops[index] = Place(Translation.Ops[index], placed);
        }

        return ops;
    }

    /// <summary>One translated op, moved and scaled onto the page.</summary>
    /// <param name="op">An op the translator emitted.</param>
    /// <param name="transform">Frame-local points → page points.</param>
    /// <returns>The op in page points.</returns>
    /// <exception cref="InvalidOperationException">
    /// The op is one the translator does not emit — it writes <c>save</c>, <c>restore</c>,
    /// <c>clipRect</c>, <c>fillPath</c> and <c>strokePath</c> and nothing else, so another op here
    /// would be a translator change this mapping has not been taught.
    /// </exception>
    internal static IrOp Place(IrOp op, FrameTransform transform) => op switch
    {
        IrFillPathOp fill => fill with { Path = Place(fill.Path, transform) },
        IrStrokePathOp stroke => stroke with
        {
            Path = Place(stroke.Path, transform),
            WidthPt = transform.Scaled(stroke.WidthPt),
            Dash = stroke.Dash is { } dash ? [.. dash.Select(transform.Scaled)] : null,
        },
        IrClipRectOp clipRect => new IrClipRectOp(transform.Map(clipRect.Rect)),
        IrSaveOp or IrRestoreOp => op,
        _ => throw new InvalidOperationException(
            $"The SVG translator emitted a '{op.Op}' op, which an SVG picture's placement does not map."),
    };

    private static IrPathSeg[] Place(IReadOnlyList<IrPathSeg> path, FrameTransform transform)
    {
        var placed = new IrPathSeg[path.Count];
        for (int index = 0; index < placed.Length; index++)
        {
            IrPathSeg segment = path[index];
            double[] args = new double[segment.Args.Length];

            // Every command's arguments are (x, y) pairs — M and L one, C three, Z none.
            for (int at = 0; at + 1 < args.Length; at += 2)
            {
                args[at] = transform.MapX(segment.Args[at]);
                args[at + 1] = transform.MapY(segment.Args[at + 1]);
            }

            placed[index] = new IrPathSeg(segment.Cmd, args);
        }

        return placed;
    }
}
