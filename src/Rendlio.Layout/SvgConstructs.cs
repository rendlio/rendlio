namespace Rendlio.Layout;

/// <summary>
/// The construct names a <see cref="SvgFinding"/> carries — the <c>{construct}</c> of FS-01
/// §2.1.1's <b>W4105</b>, "SVG picture '{name}': construct '{construct}' not carried as written;
/// {rule}."
/// </summary>
/// <remarks>
/// <para><b>Stable strings, because a report is an interface.</b> FS-09's compat report is
/// machine-readable and its <c>detail</c> is what a consumer greps; a construct name that moved
/// between releases would break that consumer as surely as a renamed field. They are constants
/// here so the translator, the tests that pin one row of the construct table each, and the wiring
/// change that emits W4105 all spell them the same way.</para>
/// <para><b>An element or property that names itself takes its own name</b> — <c>filter</c>,
/// <c>text</c>, <c>stroke-miterlimit</c> — so the common case needs no entry in this file at all:
/// the translator passes the element's or property's own name through. What is listed below is
/// everything that is <em>not</em> spelled by the markup — the four limits, the two viewport rows,
/// and the handful of constructs whose FS row is about a shape rather than a name.</para>
/// </remarks>
internal static class SvgConstructs
{
    /// <summary>
    /// The root element itself: the part's root is not an <c>svg</c> in the SVG namespace, or the
    /// part has no element at all.
    /// </summary>
    internal const string Root = "svg";

    /// <summary>
    /// Markup that is not well-formed XML at all. Content rather than a guard refusal: the picture
    /// falls back and the conversion continues.
    /// </summary>
    internal const string MalformedXml = "xml";

    /// <summary><c>path/@d</c> that is not a well-formed path.</summary>
    internal const string PathData = "path/@d";

    /// <summary>The <c>viewBox</c>/<c>width</c>/<c>height</c> triple, when no extent can be resolved.</summary>
    internal const string ViewBox = "viewBox";

    /// <summary>A nested viewport's <c>preserveAspectRatio</c> that no keyword of SVG 1.1 §7.8 spells.</summary>
    internal const string PreserveAspectRatio = "preserveAspectRatio";

    /// <summary>
    /// A viewport whose rectangle is not axis-aligned under the CTM, so <c>clipRect</c> cannot
    /// express the clip <c>overflow: hidden</c> asks for.
    /// </summary>
    internal const string Viewport = "viewport";

    /// <summary><c>opacity</c> on a <c>g</c> with more than one overlapping child.</summary>
    internal const string Opacity = "opacity";

    /// <summary><c>stroke-width</c> under a non-uniform CTM scale.</summary>
    internal const string StrokeWidth = "stroke-width";

    /// <summary><c>stroke-miterlimit</c> other than 10.</summary>
    internal const string StrokeMiterLimit = "stroke-miterlimit";

    /// <summary><c>stroke-dashoffset</c> that does not land on an array-entry boundary.</summary>
    internal const string StrokeDashOffset = "stroke-dashoffset";

    /// <summary><c>clip-path</c> naming anything but a single axis-aligned <c>rect</c>.</summary>
    internal const string ClipPath = "clip-path";

    /// <summary>A <c>use</c> reference that cannot be followed: unresolvable, or part of a cycle.</summary>
    internal const string Use = "use";

    /// <summary>A <c>&lt;style&gt;</c> block using CSS beyond the selector subset.</summary>
    internal const string Style = "style";

    /// <summary>The <c>style</c> attribute, when its declarations are not well-formed.</summary>
    internal const string StyleAttribute = "style/@style";

    /// <summary>
    /// A number that no page can hold once the CTM has been applied: ±∞ or NaN produced by the
    /// mapping, which a denormal <c>viewBox</c> reaches, or one farther than
    /// <see cref="PageReach.FarthestPt"/>, which the file can simply state.
    /// </summary>
    /// <remarks>
    /// <para><b>A value and not specifically a coordinate</b>, because three different kinds of
    /// number reach the IR through the CTM and <c>IrValidator</c> treats them alike: a path
    /// segment's coordinates, a <c>clipRect</c>'s corners, and a stroke's <c>WidthPt</c> and dash
    /// entries, which are lengths rather than points and go through <c>CheckLength</c>. One name
    /// for one defect; splitting it by the kind of number would make a consumer grep for three
    /// strings to find one class of broken picture.</para>
    /// <para>Not one of the limits below, though it is abandoned by the same mechanism: a limit is
    /// a cap the host chose and can move, and this is arithmetic no cap governs.</para>
    /// </remarks>
    internal const string NonFiniteValue = "value:non-finite";

    /// <summary><see cref="SvgLimits.MaxElements"/>.</summary>
    internal const string ElementLimit = "limit:elements";

    /// <summary><see cref="SvgLimits.MaxPathSegments"/>.</summary>
    internal const string PathSegmentLimit = "limit:path-segments";

    /// <summary><see cref="SvgLimits.MaxNesting"/>.</summary>
    internal const string NestingLimit = "limit:nesting";

    /// <summary><see cref="SvgLimits.MaxUseInstantiations"/>.</summary>
    internal const string UseInstantiationLimit = "limit:use-instantiations";

    /// <summary>A value longer than FS-12 §5's <c>RENDLIO_MAX_STRING_LENGTH</c>.</summary>
    internal const string StringLimit = "limit:string-length";

    /// <summary>An element deeper than FS-12 §5's <c>RENDLIO_MAX_XML_DEPTH</c>.</summary>
    internal const string DepthLimit = "limit:xml-depth";
}
