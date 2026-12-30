using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout;

/// <summary>
/// One translation in progress: the traversal that turns a parsed <see cref="SvgDocument"/> into
/// IR ops and graded findings, per FS-01 §2.1.1's three construct tables.
/// </summary>
/// <remarks>
/// <para><b>The three tables are the three exits.</b> A construct in the <c>rendered</c> table is
/// emitted and says nothing; one in the <c>approximated</c> table is emitted and calls
/// <see cref="Approximate"/>; one in the not-carried table calls <see cref="Refuse"/>, after which
/// nothing else is examined and the whole picture falls back. §2.1.1 is explicit that the third is
/// terminal — "exactly one entry, whatever else the picture contains" — so <see cref="Refused"/> is
/// tested at every step rather than at the end.</para>
/// <para><b>Recursion, bounded by <see cref="SvgLimits.MaxNesting"/>.</b> The document <em>read</em>
/// is iterative because a hostile part may nest past any bound the walk would accept; the walk is
/// recursive because FS-01 §2.1.1's group-opacity row needs each child's flattened bounding box
/// back from its subtree, which a hand-rolled stack would have to carry anyway. The depth test is
/// the first thing <see cref="Visit"/> does, so ten thousand nested <c>g</c> is a finding and not a
/// stack overflow.</para>
/// </remarks>
internal sealed partial class SvgWalker
{
    /// <summary>
    /// The one miter limit FS-07 §4 writes on every stroke, and therefore the one value §2.1.1's
    /// miter-limit row calls exact. SVG's own initial value is 4, which is why that row "fires for
    /// essentially every miter join".
    /// </summary>
    private const double EmittedMiterLimit = 10.0;

    /// <summary>
    /// How close two sums of user-unit lengths must be to count as landing on the same dash
    /// boundary. "Exactly", over a sum of binary64 lengths, cannot mean bit-equality: the same
    /// boundary reached by adding entries and by writing the offset out are two different roundings
    /// of one real number. Relative to the period, so it scales with the numbers the file wrote.
    /// </summary>
    private const double DashBoundaryTolerance = 1e-12;

    /// <summary>
    /// How much a transformed rectangle's off-axis terms may be, relative to its on-axis ones,
    /// before <c>clipRect</c> cannot express it. A chain of composed transforms that is
    /// axis-aligned in exact arithmetic leaves a few ulps of shear behind; a genuine <c>rotate</c>
    /// is orders of magnitude away from this.
    /// </summary>
    private const double AxisAlignmentTolerance = 1e-9;

    /// <summary>
    /// How many bounding-box pairs the group-opacity overlap test compares before it answers
    /// "overlapping" without finishing. §2.1.1 makes the error one-sided on purpose — "a false
    /// positive costs a W4105 on a picture that was exact, where a false negative would be the
    /// silent deviation FS-09 §3 does not allow" — so the bounded answer is the safe one.
    /// </summary>
    private const int MaximumOverlapComparisons = 100_000;

    private readonly SvgDocument _document;
    private readonly SvgLimits _limits;
    private readonly ResolvedTheme? _theme;
    private readonly List<IrOp> _ops = [];
    private readonly List<SvgFinding> _findings = [];
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);
    private readonly List<SvgRule> _rules = [];

    private int _segmentBudget;
    private int _useInstantiations;
    private string _refusedConstruct = string.Empty;
    private string _refusedPath = string.Empty;
    private double _letterbox;

    /// <summary>Creates a walker for one picture.</summary>
    /// <param name="document">The parsed part.</param>
    /// <param name="limits">The translator's caps.</param>
    /// <param name="theme">The workbook theme, or null.</param>
    internal SvgWalker(SvgDocument document, SvgLimits limits, ResolvedTheme? theme)
    {
        _document = document;
        _limits = limits;
        _theme = theme;
        _segmentBudget = limits.MaxPathSegments;
    }

    private bool Refused => _refusedConstruct.Length > 0;

    /// <summary>Runs the traversal.</summary>
    /// <param name="frame">The anchor rectangle, pt.</param>
    /// <returns>The translation.</returns>
    internal SvgTranslation Run(IrRect frame)
    {
        foreach (string sheet in _document.Stylesheets)
        {
            int order = _rules.Count == 0 ? 0 : _rules[^1].Order + 1;
            if (!SvgCss.TryParseStylesheet(sheet, order, out List<SvgRule> parsed))
            {
                return SvgTranslator.NotCarried(SvgConstructs.Style, _document.Root.Path);
            }

            _rules.AddRange(parsed);
        }

        SvgComputedStyle root = ComputeStyle(_document.Root, SvgComputedStyle.Initial);
        if (Refused)
        {
            return Fallback();
        }

        // display:none on the root hides the whole picture, and section 2.1.1 says an author's own
        // hidden element is not a fidelity gap. Nothing is drawn and nothing is reported.
        if (root.DisplayNone || frame.W <= 0 || frame.H <= 0)
        {
            return new SvgTranslation([], [], SvgOutcome.Rendered);
        }

        if (!TryRootViewport(root, frame, out SvgAffine ctm, out IrRect clip, out double viewportWidth, out double viewportHeight))
        {
            return Refused ? Fallback() : new SvgTranslation([], [], SvgOutcome.Rendered);
        }

        _ops.Add(new IrSaveOp());
        _ops.Add(new IrClipRectOp(clip));

        // The root carries `clip-path` like any other container, and it does not pass through
        // Visit -- see TryPushClipPath's remarks, and FS-01 OPEN-45 for the space it resolves in.
        bool rootClipped = TryPushClipPath(_document.Root, root, ctm);
        if (Refused)
        {
            return Fallback();
        }

        VisitChildren(_document.Root, ctm, root, root.Opacity, 1, null, viewportWidth, viewportHeight);
        if (Refused)
        {
            return Fallback();
        }

        if (rootClipped)
        {
            _ops.Add(new IrRestoreOp());
        }

        _ops.Add(new IrRestoreOp());

        return new SvgTranslation(
            _ops,
            _findings,
            _findings.Count == 0 ? SvgOutcome.Rendered : SvgOutcome.Approximated,
            _letterbox);
    }

    private SvgTranslation Fallback() => SvgTranslator.NotCarried(_refusedConstruct, _refusedPath);

    /// <summary>Records the first not-carried construct; every later one is ignored.</summary>
    private void Refuse(string construct, string elementPath)
    {
        if (Refused)
        {
            return;
        }

        _refusedConstruct = construct;
        _refusedPath = elementPath;
    }

    /// <summary>Records a deviation, once per distinct construct (§2.1.1).</summary>
    private void Approximate(string construct, string elementPath)
    {
        if (_findings.Count >= SvgTranslator.MaximumFindings || !_reported.Add(construct))
        {
            return;
        }

        _findings.Add(new SvgFinding(construct, elementPath, FeatureStatus.Approximated));
    }

    // ---------------------------------------------------------------- viewport

    private bool TryRootViewport(
        SvgComputedStyle style,
        IrRect frame,
        out SvgAffine ctm,
        out IrRect clip,
        out double viewportWidth,
        out double viewportHeight)
    {
        ctm = SvgAffine.Identity;
        clip = frame;
        viewportWidth = 0;
        viewportHeight = 0;

        SvgElement root = _document.Root;

        if (!TryExtent(root, frame.W, frame.H, out double boxX, out double boxY, out double boxWidth, out double boxHeight))
        {
            return false;
        }

        if (boxWidth == 0 || boxHeight == 0)
        {
            // SVG 1.1 section 7.7: a zero width or height "disables rendering of the element". The
            // author asked for nothing to be drawn, which is not a fidelity gap.
            return false;
        }

        if (!TryAspectRatio(root, out SvgAspectRatio ratio))
        {
            return false;
        }

        SvgViewportFit fit = SvgViewport.Fit(
            boxX, boxY, boxWidth, boxHeight, frame.X, frame.Y, frame.W, frame.H, ratio);

        if (ratio == SvgAspectRatio.Default && root.Attribute("viewBox") is not null)
        {
            // Measured, not graded: SvgTranslation.Letterbox says why the caller decides.
            double scale = Math.Min(frame.W / boxWidth, frame.H / boxHeight);
            double letterbox = Math.Max(frame.W - (scale * boxWidth), frame.H - (scale * boxHeight));
            _letterbox = double.IsFinite(letterbox) && letterbox > 0 ? letterbox : 0;
        }

        ctm = fit.Transform;
        if (!TryOwnTransform(root, ref ctm))
        {
            return false;
        }

        viewportWidth = fit.ContentWidth;
        viewportHeight = fit.ContentHeight;

        if (style.OverflowVisible)
        {
            // Honoured as written, which Excel's exporter does not do — section 2.1.1 grades the
            // divergence rather than hiding it. The frame clip stays unconditional.
            Approximate(SvgConstructs.Overflow, root.Path);
            clip = frame;
            return true;
        }

        if (!TryAxisAlignedRect(fit.Transform, fit.ContentX, fit.ContentY, fit.ContentWidth, fit.ContentHeight, out IrRect viewport))
        {
            Refuse(SvgConstructs.Viewport, root.Path);
            return false;
        }

        clip = Intersect(frame, viewport);
        return clip is { W: > 0, H: > 0 };
    }

    /// <summary>
    /// The user-unit rectangle a viewport-establishing element's content lives in: its
    /// <c>viewBox</c>, or — when it has none — its intrinsic size, which §2.1.1 says
    /// <c>width</c>/<c>height</c> supply and which is "used only when <c>viewBox</c> is absent".
    /// </summary>
    private bool TryExtent(
        SvgElement element,
        double defaultWidth,
        double defaultHeight,
        out double x,
        out double y,
        out double width,
        out double height)
    {
        x = 0;
        y = 0;
        width = 0;
        height = 0;

        string? viewBox = element.Attribute("viewBox");
        if (viewBox is not null)
        {
            if (!SvgNumbers.TryParseNumberList(viewBox, 4, out double[] box) || box.Length != 4)
            {
                Refuse(SvgConstructs.ViewBox, element.Path);
                return false;
            }

            // SVG 1.1 section 7.7: a negative width or height is an error.
            if (box[2] < 0 || box[3] < 0)
            {
                Refuse(SvgConstructs.ViewBox, element.Path);
                return false;
            }

            (x, y, width, height) = (box[0], box[1], box[2], box[3]);
            return true;
        }

        // No viewBox: the intrinsic size is the extent. An ABSENT width or height is SVG 1.1
        // section 7.2's `100%`, which for the root is the frame and for a nested viewport is the
        // one above it -- so the caller's fallback is the answer and not a gap. A length that is
        // PRESENT and unreadable -- a percentage, a unit suffix -- is a value no table names, and
        // section 2.1.1's closing rule puts it on the not-carried path.
        if (!TryLength(element, "width", defaultWidth, out width)
            || !TryLength(element, "height", defaultHeight, out height)
            || width < 0
            || height < 0)
        {
            Refuse(SvgConstructs.ViewBox, element.Path);
            return false;
        }

        return true;
    }

    private bool TryAspectRatio(SvgElement element, out SvgAspectRatio ratio)
    {
        ratio = SvgAspectRatio.Default;

        string? text = element.Attribute("preserveAspectRatio");
        if (text is null)
        {
            return true;
        }

        if (!SvgViewport.TryParseAspectRatio(text, out ratio))
        {
            Refuse(SvgConstructs.PreserveAspectRatio, element.Path);
            return false;
        }

        if (ratio != SvgAspectRatio.Default)
        {
            // Carried per the specification, which is not what Excel's exporter draws: it ignores
            // preserveAspectRatio entirely and stretches the viewBox onto the frame. Reported so
            // the divergence from a side-by-side Excel export is on the record.
            Approximate(SvgConstructs.PreserveAspectRatio, element.Path);
        }

        return true;
    }

    // ---------------------------------------------------------------- traversal

    private IrRect? Visit(
        SvgElement element,
        SvgAffine parentCtm,
        SvgComputedStyle parentStyle,
        double groupOpacity,
        int depth,
        SvgUseChain? chain,
        double viewportWidth,
        double viewportHeight)
    {
        if (Refused)
        {
            return null;
        }

        if (depth > _limits.MaxNesting)
        {
            Refuse(SvgConstructs.NestingLimit, element.Path);
            return null;
        }

        switch (element.Name)
        {
            // Scripting and animation: ignored, no entry. Never executed, and a static export of an
            // animated document is its initial state (section 2.1.1's last rendered row).
            case "script":
            case "animate":
            case "animateColor":
            case "animateMotion":
            case "animateTransform":
            case "set":
            case "mpath":
            case "discard":

            // Elements that carry neither paint nor geometry -- section 2.1.1's first exception.
            case "title":
            case "desc":
            case "metadata":
            case "view":

            // Read elsewhere: the stylesheet at Run(), the rest only through a reference.
            case "style":
            case "defs":
            case "symbol":
            case "clipPath":
                return null;

            // The not-carried table, by name. Every one of these would leave a hole or a spill.
            case "linearGradient":
            case "radialGradient":
            case "pattern":
            case "mask":
            case "filter":
            case "text":
            case "tspan":
            case "textPath":
            case "image":
            case "marker":
            case "foreignObject":
            case "switch":
                {
                    // ...unless the author has hidden it. Section 2.1.1's display:none row says the
                    // subtree "is not drawn and is not reported", and that has to read the same way
                    // for `<filter display="none"/>` as it already does for
                    // `<g display="none"><filter/></g>`, where the group is skipped one level up
                    // before this switch ever sees the child. Two spellings of one author intent
                    // cannot mean a fallback and an exact picture.
                    //
                    // DeclaresDisplayNone rather than ComputeStyle, and the difference is not
                    // tidiness. The full cascade REFUSES on the first presentation property outside
                    // the subset, and these elements are exactly the ones that carry such
                    // properties: `<text font-size="12">` would report construct `font-size` where
                    // it should report `text`, and `<text display="none" font-size="12">` would
                    // fall the picture back although the author hid it -- the very case this arm
                    // exists for. Resolving `display` alone cannot refuse, so it answers both.
                    if (!DeclaresDisplayNone(element, parentStyle))
                    {
                        Refuse(element.Name, element.Path);
                    }

                    return null;
                }

            default:
                break;
        }

        SvgComputedStyle style = ComputeStyle(element, parentStyle);
        if (Refused || style.DisplayNone)
        {
            return null;
        }

        SvgAffine ctm = parentCtm;
        if (!TryOwnTransform(element, ref ctm))
        {
            return null;
        }

        bool clipped = TryPushClipPath(element, style, ctm);
        if (Refused)
        {
            return null;
        }

        double opacity = groupOpacity * style.Opacity;

        IrRect? bounds = element.Name switch
        {
            "svg" => NestedViewport(element, ctm, style, opacity, depth, chain, viewportWidth, viewportHeight),
            "g" or "a" => VisitChildren(element, ctm, style, opacity, depth, chain, viewportWidth, viewportHeight),
            "use" => Instantiate(element, ctm, style, opacity, depth, chain, viewportWidth, viewportHeight),
            "path" or "rect" or "circle" or "ellipse" or "line" or "polyline" or "polygon" =>
                Draw(element, ctm, style, opacity),
            _ => Unknown(element),
        };

        if (clipped)
        {
            _ops.Add(new IrRestoreOp());
        }

        return bounds;
    }

    private IrRect? Unknown(SvgElement element)
    {
        // Section 2.1.1: "an unrecognised element that may draw is not carried rather than
        // half-drawn". Everything that is safe to skip has already been skipped above.
        Refuse(element.Name, element.Path);
        return null;
    }

    /// <summary>
    /// Applies §2.1.1's <c>clip-path</c> row to one element, pushing a <c>save</c> +
    /// <c>clipRect</c> pair when the reference resolves to a single axis-aligned rectangle.
    /// </summary>
    /// <remarks>
    /// <para><b>A helper rather than one inline block, because the walk reaches a
    /// <c>clip-path</c>-carrying element by three routes and only one of them is
    /// <see cref="Visit"/>:</b> <c>Run</c> takes the root <c>svg</c> straight to
    /// <c>VisitChildren</c>, and <see cref="Instantiate"/> takes a <c>symbol</c> or <c>svg</c>
    /// straight to <see cref="Viewport"/>. While this lived inline, both of those resolved the
    /// property and then dropped it — content drawn unclipped with no entry, which is the "spill"
    /// §2.1.1's not-carried table exists to prevent and the silent deviation FS-09 §3 forbids.
    /// </para>
    /// <para><b>The CTM is the caller's, and it is deliberately not the same one on every
    /// route.</b> <c>clipPathUnits="userSpaceOnUse"</c> is the user space "for the element
    /// referencing the clipPath" (SVG 1.1 §14.3.5), so an ordinary element — and a nested
    /// <c>svg</c> or a <c>symbol</c>, whose own <c>viewBox</c> establishes a space for its
    /// *children* rather than for itself — resolves it in the space it sits in, before that
    /// viewBox. The root <c>svg</c> is the one case with no enclosing user space to name, and
    /// which space it resolves in is FS-01 <b>OPEN-45</b>.</para>
    /// </remarks>
    /// <param name="element">The element carrying the property; names the finding.</param>
    /// <param name="style">Its computed style, whose <c>ClipPath</c> is the resolved reference.</param>
    /// <param name="ctm">The user space the clip rectangle is resolved in — see the remarks.</param>
    /// <returns>
    /// <see langword="true"/> when a clip was pushed and the caller owes a matching
    /// <c>restore</c>. <see langword="false"/> both when the element declares no <c>clip-path</c>
    /// and when it declares one the row does not carry; the caller separates those two by testing
    /// <see cref="Refused"/>, exactly as it already does after <c>ComputeStyle</c>.
    /// </returns>
    private bool TryPushClipPath(SvgElement element, SvgComputedStyle style, SvgAffine ctm)
    {
        if (style.ClipPath is not string fragment)
        {
            return false;
        }

        if (!TryClipRect(fragment, ctm, out IrRect clipRect))
        {
            Refuse(SvgConstructs.ClipPath, element.Path);
            return false;
        }

        _ops.Add(new IrSaveOp());
        _ops.Add(new IrClipRectOp(clipRect));
        return true;
    }

    /// <summary>
    /// Visits a container's children and applies §2.1.1's group-opacity rule to what they drew.
    /// </summary>
    private IrRect? VisitChildren(
        SvgElement element,
        SvgAffine ctm,
        SvgComputedStyle style,
        double opacity,
        int depth,
        SvgUseChain? chain,
        double viewportWidth,
        double viewportHeight)
    {
        var drawn = new List<IrRect>();

        foreach (SvgElement child in element.Children)
        {
            IrRect? bounds = Visit(child, ctm, style, opacity, depth + 1, chain, viewportWidth, viewportHeight);
            if (Refused)
            {
                return null;
            }

            if (bounds is IrRect rect)
            {
                drawn.Add(rect);
            }
        }

        // "opacity < 1 on a g with MORE THAN ONE OVERLAPPING CHILD": folded into each child's
        // alpha, which is not the same picture — the group's children composite opaquely among
        // themselves before the group's alpha applies. A single child, or children that do not
        // overlap, is exact and stays `rendered`.
        if (style.Opacity < 1.0 && drawn.Count > 1 && AnyOverlap(drawn))
        {
            Approximate(SvgConstructs.Opacity, element.Path);
        }

        return Union(drawn);
    }

    private IrRect? NestedViewport(
        SvgElement element,
        SvgAffine ctm,
        SvgComputedStyle style,
        double opacity,
        int depth,
        SvgUseChain? chain,
        double viewportWidth,
        double viewportHeight)
    {
        if (!TryLength(element, "x", 0, out double x)
            || !TryLength(element, "y", 0, out double y)
            || !TryLength(element, "width", viewportWidth, out double width)
            || !TryLength(element, "height", viewportHeight, out double height)
            || width < 0
            || height < 0)
        {
            Refuse(SvgConstructs.Viewport, element.Path);
            return null;
        }

        return Viewport(element, ctm, style, opacity, depth, chain, x, y, width, height);
    }

    /// <summary>
    /// The shared body of a nested <c>svg</c> and a <c>symbol</c> instantiated by <c>use</c>: a new
    /// viewport, its transform, and <c>overflow</c>'s clip.
    /// </summary>
    private IrRect? Viewport(
        SvgElement element,
        SvgAffine ctm,
        SvgComputedStyle style,
        double opacity,
        int depth,
        SvgUseChain? chain,
        double x,
        double y,
        double width,
        double height)
    {
        if (width == 0 || height == 0)
        {
            return null;
        }

        if (!TryAspectRatio(element, out SvgAspectRatio ratio))
        {
            return null;
        }

        SvgViewportFit fit;
        if (element.Attribute("viewBox") is not null)
        {
            if (!TryExtent(element, width, height, out double boxX, out double boxY, out double boxWidth, out double boxHeight))
            {
                return null;
            }

            if (boxWidth == 0 || boxHeight == 0)
            {
                return null;
            }

            fit = SvgViewport.Fit(boxX, boxY, boxWidth, boxHeight, x, y, width, height, ratio);
        }
        else
        {
            // No viewBox: the viewport is established and the content is not scaled, which is SVG
            // 1.1's rule for both elements.
            fit = new SvgViewportFit(SvgAffine.Translate(x, y), 0, 0, width, height);
        }

        var inner = SvgAffine.Concat(ctm, fit.Transform);
        bool clipped = false;

        if (style.OverflowVisible)
        {
            Approximate(SvgConstructs.Overflow, element.Path);
        }
        else
        {
            if (!TryAxisAlignedRect(inner, fit.ContentX, fit.ContentY, fit.ContentWidth, fit.ContentHeight, out IrRect clip))
            {
                // clipRect is axis-aligned only, so a viewport under a rotate or a skew has no IR
                // expression at all -- the spill section 2.1.1's not-carried table is about.
                Refuse(SvgConstructs.Viewport, element.Path);
                return null;
            }

            _ops.Add(new IrSaveOp());
            _ops.Add(new IrClipRectOp(clip));
            clipped = true;
        }

        IrRect? bounds = VisitChildren(
            element, inner, style, opacity, depth, chain, fit.ContentWidth, fit.ContentHeight);

        if (clipped && !Refused)
        {
            _ops.Add(new IrRestoreOp());
        }

        return bounds;
    }

    private IrRect? Instantiate(
        SvgElement element,
        SvgAffine ctm,
        SvgComputedStyle style,
        double opacity,
        int depth,
        SvgUseChain? chain,
        double viewportWidth,
        double viewportHeight)
    {
        string? href = element.Attribute("href") ?? element.Attribute(SvgDocumentReader.XlinkHref);
        string? fragment = href is null ? null : SvgReferences.Fragment(href);

        if (fragment is null || !_document.ById.TryGetValue(fragment, out SvgElement? target))
        {
            // "An unresolvable internal reference is the same as an unrecognised construct", and an
            // external one is never followed (FS-12).
            Refuse(SvgConstructs.Use, element.Path);
            return null;
        }

        if (chain is not null && chain.Contains(target))
        {
            // "Reference cycles are refused -- the picture takes the not-carried path below."
            Refuse(SvgConstructs.Use, element.Path);
            return null;
        }

        if (++_useInstantiations > _limits.MaxUseInstantiations)
        {
            Refuse(SvgConstructs.UseInstantiationLimit, element.Path);
            return null;
        }

        if (!TryLength(element, "x", 0, out double x) || !TryLength(element, "y", 0, out double y))
        {
            Refuse(SvgConstructs.Use, element.Path);
            return null;
        }

        var placed = SvgAffine.Concat(ctm, SvgAffine.Translate(x, y));
        var inner = new SvgUseChain(target, chain);

        if (target.Name is "symbol" or "svg")
        {
            // width/height on the use override the referenced element's own, and default to the
            // current viewport -- SVG 1.1 section 5.6's rule for both, and the only place a `use`
            // attribute reaches the geometry.
            if (!TryLength(element, "width", viewportWidth, out double width)
                || !TryLength(element, "height", viewportHeight, out double height)
                || width < 0
                || height < 0)
            {
                Refuse(SvgConstructs.Use, element.Path);
                return null;
            }

            SvgComputedStyle symbolStyle = ComputeStyle(target, style);
            if (Refused || symbolStyle.DisplayNone)
            {
                return null;
            }

            // The referenced symbol/svg carries `clip-path` like any other container, and this arm
            // does not pass through Visit either. `placed` rather than the viewBox-composed CTM:
            // the element's own viewBox establishes a space for its children, not for itself.
            bool symbolClipped = TryPushClipPath(target, symbolStyle, placed);
            if (Refused)
            {
                return null;
            }

            IrRect? instantiated = Viewport(
                target,
                placed,
                symbolStyle,
                opacity * symbolStyle.Opacity,
                depth + 1,
                inner,
                0,
                0,
                width,
                height);

            if (symbolClipped)
            {
                _ops.Add(new IrRestoreOp());
            }

            return instantiated;
        }

        return Visit(target, placed, style, opacity, depth + 1, inner, viewportWidth, viewportHeight);
    }

    // ---------------------------------------------------------------- painting

    private IrRect? Draw(SvgElement element, SvgAffine ctm, SvgComputedStyle style, double opacity)
    {
        // visibility:hidden -- the subtree is not drawn and is not reported. Tested before the
        // geometry so a hidden element costs no segment budget and refuses nothing.
        if (!style.Visible)
        {
            return null;
        }

        var builder = new SvgPathBuilder(ctm, _segmentBudget);
        bool fillable = true;

        switch (element.Name)
        {
            case "path":
                if (!BuildPath(element, builder))
                {
                    return null;
                }

                break;

            case "rect":
                if (!BuildRect(element, builder))
                {
                    return null;
                }

                break;

            case "circle":
            case "ellipse":
                if (!BuildEllipse(element, builder))
                {
                    return null;
                }

                break;

            case "line":
                // A line has no interior, so `fill` produces nothing whatever it names. One
                // fillPath over two points would be an op that paints no pixel.
                fillable = false;
                if (!BuildLine(element, builder))
                {
                    return null;
                }

                break;

            default:
                if (!BuildPolygon(element, builder))
                {
                    return null;
                }

                break;
        }

        if (builder.NonFinite)
        {
            Refuse(SvgConstructs.NonFiniteValue, element.Path);
            return null;
        }

        if (builder.Overflowed)
        {
            Refuse(SvgConstructs.PathSegmentLimit, element.Path);
            return null;
        }

        if (builder.IsEmpty)
        {
            return null;
        }

        _segmentBudget -= builder.Count;
        IrPathSeg[] path = builder.ToPath();

        // Paint order is fill then stroke, per element, and each emits at most one op.
        if (fillable && style.Fill.Kind != SvgPaintKind.None)
        {
            _ops.Add(new IrFillPathOp(
                path,
                SvgColors.WithAlpha(Resolve(style.Fill, style), style.FillOpacity * opacity),
                style.FillRule));
        }

        if (style.Stroke.Kind != SvgPaintKind.None && style.StrokeWidth > 0)
        {
            Stroke(element, ctm, style, opacity, path);
        }

        return builder.Bounds();
    }

    private void Stroke(
        SvgElement element,
        SvgAffine ctm,
        SvgComputedStyle style,
        double opacity,
        IrPathSeg[] path)
    {
        (double maxScale, _) = ctm.SingularValues();

        // The scale is tested BEFORE it is classified, and that ordering is the point. At a CTM
        // near 1e302 the sums of squares inside SingularValues overflow, so `difference` becomes
        // Inf - Inf = NaN and every comparison in IsUniformScale is false: an exactly uniform map
        // would be called non-uniform and earn a stroke-width W4105 that is not true of the file,
        // after which MeanScale returns sqrt(Inf). Refusing here means the spurious entry cannot
        // be emitted at all, rather than being emitted and then discarded by the fallback.
        if (!double.IsFinite(maxScale))
        {
            Refuse(SvgConstructs.NonFiniteValue, element.Path);
            return;
        }

        bool uniform = ctm.IsUniformScale();
        double scale = uniform ? maxScale : ctm.MeanScale();

        if (!double.IsFinite(scale))
        {
            Refuse(SvgConstructs.NonFiniteValue, element.Path);
            return;
        }

        // The THIRD route a mapped number reaches the IR by, beside a path segment and a clipRect:
        // FS-08's WidthPt is a length, and IrValidator.CheckLength calls CheckFinite on it exactly
        // as CheckPath does on a coordinate. A finite scale is not enough on its own -- the file's
        // own stroke-width can be large enough that only the PRODUCT overflows, which is why this
        // is tested rather than inferred from the two guards above.
        double widthPt = style.StrokeWidth * scale;
        if (!double.IsFinite(widthPt))
        {
            Refuse(SvgConstructs.NonFiniteValue, element.Path);
            return;
        }

        if (!uniform)
        {
            // "One IR width cannot be two; the geometric mean of the two axis scales is used."
            Approximate(SvgConstructs.StrokeWidth, element.Path);
        }

        if (style.StrokeMiterLimit != EmittedMiterLimit)
        {
            // strokePath carries no miter-limit field, so the emitter's PDF default of 10 stands
            // and a declared 10 is the one value that renders exactly.
            Approximate(SvgConstructs.StrokeMiterLimit, element.Path);
        }

        double[]? dash = ResolveDash(element, style, scale);
        if (Refused)
        {
            return;
        }

        _ops.Add(new IrStrokePathOp(
            path,
            SvgColors.WithAlpha(Resolve(style.Stroke, style), style.StrokeOpacity * opacity),
            widthPt,
            dash,
            style.StrokeLineCap,
            style.StrokeLineJoin));
    }

    private static Rgba Resolve(SvgPaint paint, SvgComputedStyle style) =>
        paint.Kind == SvgPaintKind.CurrentColor ? style.Color : paint.Color;

    /// <summary>
    /// FS-01 §2.1.1's dash rules: the array as written when the offset is absent, zero or a whole
    /// number of periods; <b>rotated</b> when the offset lands on an entry boundary the phase-less
    /// IR can still express; dropped and reported otherwise.
    /// </summary>
    /// <remarks>
    /// <b>The boundary has to be an even-indexed one, and that is arithmetic rather than a
    /// narrowing of the rule.</b> A dash array alternates on, off, on, off; rotating it left by an
    /// <em>odd</em> number of entries starts the pattern at a gap, and the first entry of the
    /// rotated array would then be painted as a dash. There is no phase-less array that draws it,
    /// so an odd boundary takes the same "otherwise" arm as an offset that lands mid-entry: the
    /// offset is dropped and the deviation is reported, which is the outcome §2.1.1 states for
    /// every offset it cannot make exact.
    /// </remarks>
    private double[]? ResolveDash(SvgElement element, SvgComputedStyle style, double scale)
    {
        if (style.StrokeDashArray is not { Length: > 0 } dashes)
        {
            return null;
        }

        double period = 0;
        foreach (double entry in dashes)
        {
            period += entry;
        }

        if (period <= 0)
        {
            return null;
        }

        // Decided in USER units, over the file's own numbers, rather than after the CTM: "lands
        // exactly on an entry boundary" is a property of what the file wrote.
        double offset = style.StrokeDashOffset % period;
        if (offset < 0)
        {
            offset += period;
        }

        double[] rotated = dashes;
        if (offset > period * DashBoundaryTolerance)
        {
            int boundary = -1;
            double cumulative = 0;
            for (int i = 0; i < dashes.Length - 1; i++)
            {
                cumulative += dashes[i];
                if (Math.Abs(cumulative - offset) <= period * DashBoundaryTolerance)
                {
                    boundary = i + 1;
                    break;
                }
            }

            if (boundary > 0 && boundary % 2 == 0)
            {
                rotated = new double[dashes.Length];
                for (int i = 0; i < dashes.Length; i++)
                {
                    rotated[i] = dashes[(i + boundary) % dashes.Length];
                }
            }
            else
            {
                Approximate(SvgConstructs.StrokeDashOffset, element.Path);
            }
        }

        double[] points = new double[rotated.Length];
        for (int i = 0; i < rotated.Length; i++)
        {
            points[i] = rotated[i] * scale;

            // The same third route as WidthPt above: a dash entry is an FS-08 length and reaches
            // IrValidator.CheckLength's CheckFinite. The caller has already proved `scale` finite,
            // so what is caught here is an entry the FILE wrote large enough that the product is
            // not -- reachable with every coordinate of the path perfectly in range.
            if (!double.IsFinite(points[i]))
            {
                Refuse(SvgConstructs.NonFiniteValue, element.Path);
                return null;
            }
        }

        return points;
    }
}
