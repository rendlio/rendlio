using System.Globalization;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// The DrawingML half of a drawing part — everything under an <c>a:</c> namespace that FS-19 §1
/// lists: geometry, transforms, fills, lines, effect flags, the style matrix and text bodies.
/// </summary>
/// <remarks>
/// <para><b>Why it is separate from <see cref="DrawingReader"/>.</b> That reader dispatches on
/// <c>xdr:</c> — anchors, content elements, <c>xdr:clientData</c> — and its walk is stated over the
/// spreadsheet drawing schema. This one is stated over the DrawingML one, is reached from a shape,
/// a connector, a group and (for <c>a:fmtScheme</c>) from <see cref="ThemeReader"/>, and knows
/// nothing about anchors. Two schemas, two walks.</para>
/// <para><b>Nothing here is evaluated, converted or drawn.</b> Lengths stay in EMU, angles in
/// 60000ths of a degree, percentages in thousandths of a percent, geometry formulas in the string
/// the file wrote — FS-19 §2.3's guide language is RE-1162 phase 3's and FS-00 §6's points are the
/// layout stage's. The one thing that <em>is</em> resolved here is colour, because FS-00 §6 states
/// that nothing downstream of MODEL sees a theme reference.</para>
/// <para><b>It reports W2010 and W2002 and nothing else.</b> A value outside an attribute's stated
/// set takes W2010 and the attribute's default (FS-01 OPEN-19's reading, applied here); a colour
/// element that names no colour takes W2002 and contributes none. Every other FS-19 code belongs to
/// the front that <em>paints</em>, at the moment it decides (FS-00 §3 R2) — this reader paints
/// nothing, so it has no deviation of its own to state.</para>
/// <para><b>Unknown elements are consumed whole</b> (FS-01 §2.3), which is what
/// <see cref="XmlSubtree.Children"/> does for every child a visitor does not claim. The walks are
/// depth-relative throughout: <c>a:solidFill</c> occurs inside a shape's <c>a:spPr</c>, inside its
/// <c>a:ln</c>, inside a run's <c>a:rPr</c> and inside every <c>a:fillStyleLst</c> entry, so
/// matching the name alone would read one of them as another.</para>
/// </remarks>
internal sealed class DrawingMlReader
{
    // Transform.
    private const string TransformElement = "xfrm";
    private const string OffsetElement = "off";
    private const string ExtentElement = "ext";
    private const string ChildOffsetElement = "chOff";
    private const string ChildExtentElement = "chExt";

    // Geometry.
    private const string PresetGeometryElement = "prstGeom";
    private const string CustomGeometryElement = "custGeom";
    private const string AdjustListElement = "avLst";
    private const string GuideListElement = "gdLst";
    private const string GuideElement = "gd";
    private const string TextRectangleElement = "rect";
    private const string PathListElement = "pathLst";
    private const string PathElement = "path";
    private const string PointElement = "pt";

    // Fill.
    private const string NoFillElement = "noFill";
    private const string SolidFillElement = "solidFill";
    private const string GradientFillElement = "gradFill";
    private const string PatternFillElement = "pattFill";
    private const string BlipFillElement = "blipFill";
    private const string GroupFillElement = "grpFill";
    private const string GradientStopListElement = "gsLst";
    private const string GradientStopElement = "gs";
    private const string LinearShadeElement = "lin";
    private const string FillToRectangleElement = "fillToRect";
    private const string TileRectangleElement = "tileRect";
    private const string ForegroundColorElement = "fgClr";
    private const string BackgroundColorElement = "bgClr";
    private const string BlipElement = "blip";
    private const string StretchElement = "stretch";
    private const string TileElement = "tile";

    // Line.
    private const string LineElement = "ln";
    private const string PresetDashElement = "prstDash";
    private const string CustomDashElement = "custDash";
    private const string DashStopElement = "ds";
    private const string RoundJoinElement = "round";
    private const string BevelJoinElement = "bevel";
    private const string MiterJoinElement = "miter";
    private const string HeadEndElement = "headEnd";
    private const string TailEndElement = "tailEnd";

    // Effects.
    private const string EffectListElement = "effectLst";
    private const string Scene3DElement = "scene3d";
    private const string Shape3DElement = "sp3d";

    // Style matrix.
    private const string FormatSchemeElement = "fmtScheme";
    private const string FillStyleListElement = "fillStyleLst";
    private const string LineStyleListElement = "lnStyleLst";
    private const string EffectStyleListElement = "effectStyleLst";
    private const string EffectStyleElement = "effectStyle";
    private const string BackgroundFillStyleListElement = "bgFillStyleLst";
    private const string LineReferenceElement = "lnRef";
    private const string FillReferenceElement = "fillRef";
    private const string EffectReferenceElement = "effectRef";
    private const string FontReferenceElement = "fontRef";

    // Text.
    private const string BodyPropertiesElement = "bodyPr";
    private const string ParagraphElement = "p";
    private const string ParagraphPropertiesElement = "pPr";
    private const string LineSpacingElement = "lnSpc";
    private const string SpaceBeforeElement = "spcBef";
    private const string SpaceAfterElement = "spcAft";
    private const string SpacingPercentElement = "spcPct";
    private const string SpacingPointsElement = "spcPts";
    private const string BulletNoneElement = "buNone";
    private const string BulletFontElement = "buFont";
    private const string BulletCharElement = "buChar";
    private const string BulletAutoNumberElement = "buAutoNum";
    private const string RunElement = "r";
    private const string BreakElement = "br";
    private const string FieldElement = "fld";
    private const string RunPropertiesElement = "rPr";
    private const string EndParagraphPropertiesElement = "endParaRPr";
    private const string TextElement = "t";
    private const string LatinElement = "latin";
    private const string ListStyleElement = "lstStyle";
    private const string DefaultRunPropertiesElement = "defRPr";
    private const string PresetTextWarpElement = "prstTxWarp";
    private const string EffectDagElement = "effectDag";
    private const string HighlightElement = "highlight";
    private const string UnderlineLineElement = "uLn";
    private const string UnderlineFillElement = "uFill";
    private const string RightToLeftElement = "rtl";
    private const string HyperlinkClickElement = "hlinkClick";
    private const string NoAutofitElement = "noAutofit";
    private const string NormalAutofitElement = "normAutofit";
    private const string ShapeAutofitElement = "spAutoFit";

    // Colours.
    private const string SrgbColorElement = "srgbClr";
    private const string SystemColorElement = "sysClr";
    private const string SchemeColorElement = "schemeClr";
    private const string PresetColorElement = "prstClr";
    private const string ScRgbColorElement = "scrgbClr";
    private const string HslColorElement = "hslClr";

    // Connections.
    private const string StartConnectionElement = "stCxn";
    private const string EndConnectionElement = "endCxn";

    private const string ValueAttribute = "val";

    /// <summary>
    /// The theme's minor latin face, <see langword="null"/> when the workbook has no usable theme.
    /// </summary>
    private readonly string? _minorLatin;

    /// <summary>The theme's major latin face, or null.</summary>
    private readonly string? _majorLatin;

    /// <summary>
    /// One <c>a:clrScheme</c> slot's colour, or null when the theme declares nothing usable for it.
    /// A delegate rather than a <see cref="ResolvedTheme"/> because <see cref="ThemeReader"/>
    /// reaches this type while it is still <em>building</em> one: <c>a:clrScheme</c> precedes
    /// <c>a:fmtScheme</c> in <c>a:themeElements</c>, so the slots are known and the theme object is
    /// not.
    /// </summary>
    private readonly Func<ThemeColorSlot, Rgba?> _slot;

    private readonly ReportBuilder _report;
    private readonly ReportLocation _where;
    private readonly Func<string, string?> _resolve;

    /// <summary>Whether this reads a theme's style matrix, whose <c>phClr</c> a reference fills later.</summary>
    private readonly bool _styleMatrix;

    /// <summary>Creates a reader for one drawing part.</summary>
    /// <param name="report">The run accumulator; W2002 and W2010 land here.</param>
    /// <param name="where">Where those entries point — the part being read.</param>
    /// <param name="theme">
    /// The workbook's theme, or <see langword="null"/> when it has no usable theme part. Supplies
    /// the <c>a:schemeClr</c> slots (FS-01 §6.7.2) and the <c>+mn-lt</c>/<c>+mj-lt</c> faces
    /// (FS-19 §7.3).
    /// </param>
    /// <param name="resolve">
    /// Resolves an <c>r:id</c> declared by this part to the OPC part name it addresses, returning
    /// <see langword="null"/> for a dangling or external one.
    /// </param>
    internal DrawingMlReader(
        ReportBuilder report,
        ReportLocation where,
        ResolvedTheme? theme,
        Func<string, string?> resolve)
    {
        _report = report;
        _where = where;
        _resolve = resolve;
        _slot = theme is null ? static _ => null : theme.Color;
        _majorLatin = theme?.MajorLatinTypeface;
        _minorLatin = theme?.MinorLatinTypeface;
    }

    /// <summary>
    /// Creates a reader for the <b>theme part's own</b> <c>a:fmtScheme</c>, whose colour scheme is
    /// still being filled in and which declares no relationships this type follows.
    /// </summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="where">The theme part.</param>
    /// <param name="slot">Reads a slot out of the in-progress scheme.</param>
    private DrawingMlReader(ReportBuilder report, ReportLocation where, Func<ThemeColorSlot, Rgba?> slot)
    {
        _report = report;
        _where = where;
        _slot = slot;
        _resolve = static _ => null;
        _styleMatrix = true;
    }

    /// <summary>A reader for a theme part's style matrix.</summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="where">The theme part, for the W2002/W2010 entries.</param>
    /// <param name="slot">Reads a colour-scheme slot out of the scheme read moments earlier.</param>
    /// <returns>The reader.</returns>
    internal static DrawingMlReader ForTheme(
        ReportBuilder report,
        ReportLocation where,
        Func<ThemeColorSlot, Rgba?> slot) => new(report, where, slot);

    /// <summary>Whether a DrawingML local name is one of <c>EG_FillProperties</c>' six elements.</summary>
    /// <param name="localName">The element's local name.</param>
    /// <returns>Whether it is a fill element.</returns>
    internal static bool IsFill(string localName) => localName switch
    {
        NoFillElement or SolidFillElement or GradientFillElement
            or PatternFillElement or BlipFillElement or GroupFillElement => true,
        _ => false,
    };

    /// <summary>Whether a DrawingML local name is one of <c>EG_Geometry</c>' two elements.</summary>
    /// <param name="localName">The element's local name.</param>
    /// <returns>Whether it is a geometry element.</returns>
    internal static bool IsGeometry(string localName) =>
        string.Equals(localName, PresetGeometryElement, StringComparison.Ordinal)
        || string.Equals(localName, CustomGeometryElement, StringComparison.Ordinal);

    /// <summary>
    /// Reads one <c>a:xfrm</c>, leaving the reader on its end tag (FS-19 §3, §9.1).
    /// </summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <returns>The transform, with every member the element did not state left null.</returns>
    internal ShapeTransform ReadTransform(XmlReader reader)
    {
        int? rotation = Angle(reader, "rot", "xfrm/@rot");
        bool? flipH = XmlAttributes.ReadOptionalBoolean(reader.GetAttribute("flipH"), "xfrm/@flipH", _report, _where);
        bool? flipV = XmlAttributes.ReadOptionalBoolean(reader.GetAttribute("flipV"), "xfrm/@flipV", _report, _where);

        EmuVector? offset = null;
        EmuVector? extent = null;
        EmuVector? childOffset = null;
        EmuVector? childExtent = null;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case OffsetElement:
                    offset ??= Point(reader, "x", "y", "xfrm/a:off");
                    return false;

                case ExtentElement:
                    extent ??= Size(reader, "cx", "cy", "xfrm/a:ext");
                    return false;

                case ChildOffsetElement:
                    childOffset ??= Point(reader, "x", "y", "xfrm/a:chOff");
                    return false;

                case ChildExtentElement:
                    childExtent ??= Size(reader, "cx", "cy", "xfrm/a:chExt");
                    return false;

                default:
                    return false;
            }
        });

        return new ShapeTransform(offset, extent, childOffset, childExtent, rotation, flipH, flipV);
    }

    /// <summary>
    /// Reads the turn and the mirrors a picture's own <c>a:xfrm</c> states (FS-03 §14.1), leaving
    /// the reader where it is.
    /// </summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <returns>
    /// The transform, with every attribute the element did not state at its default and no extent.
    /// </returns>
    /// <remarks>
    /// Attributes only: <c>a:off</c> and <c>a:ext</c> are the element's children, and the caller's
    /// walk reaches them in document order — <c>a:ext</c> through <see cref="ReadPictureExtent"/>,
    /// and for a grouped picture alone <c>a:off</c> through <see cref="ReadPictureOffset"/>, because a
    /// top-level picture's rectangle is its anchor's (<see cref="PictureTransform"/> says why). The same <c>@rot</c>, <c>@flipH</c> and <c>@flipV</c>
    /// readers <see cref="ReadTransform"/> uses, so a malformed value takes the same W2010 and the same
    /// default on both paths.
    /// </remarks>
    internal PictureTransform ReadPictureTransform(XmlReader reader) => new(
        Angle(reader, "rot", "xfrm/@rot") ?? 0,
        XmlAttributes.ReadOptionalBoolean(reader.GetAttribute("flipH"), "xfrm/@flipH", _report, _where) ?? false,
        XmlAttributes.ReadOptionalBoolean(reader.GetAttribute("flipV"), "xfrm/@flipV", _report, _where) ?? false);

    /// <summary>
    /// Reads the <c>a:ext</c> of a picture's own <c>a:xfrm</c> — the extent it was authored at, which
    /// FS-09 §5's diagnose grades a two-cell picture in — leaving the reader where it is.
    /// </summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <returns>The extent, with each side the element does not state, or spells outside its type, at 0.</returns>
    /// <remarks>
    /// The reader <see cref="ReadTransform"/> reads a shape's <c>a:ext</c> with, so a negative or
    /// malformed side takes the same W2010 on both paths.
    /// </remarks>
    internal EmuVector? ReadPictureExtent(XmlReader reader) => Size(reader, "cx", "cy", "xfrm/a:ext");

    /// <summary>
    /// Reads the <c>a:off</c> of a grouped picture's <c>a:xfrm</c>, which places it in the group's
    /// child space (FS-19 §9.1), leaving the reader where it is.
    /// </summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <returns>The offset, with each side the element does not state at 0.</returns>
    internal EmuVector? ReadPictureOffset(XmlReader reader) => Point(reader, "x", "y", "xfrm/a:off");

    /// <summary>
    /// Reads a picture's <c>a:srcRect</c> (FS-03 §14.1), leaving the reader where it is.
    /// </summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <returns>The four insets as written, <c>0</c> for each one the element does not state.</returns>
    internal PictureCrop ReadSourceRectangle(XmlReader reader) => new(
        Percent(reader, "l", "srcRect/@l") ?? 0,
        Percent(reader, "t", "srcRect/@t") ?? 0,
        Percent(reader, "r", "srcRect/@r") ?? 0,
        Percent(reader, "b", "srcRect/@b") ?? 0);

    /// <summary>
    /// Whether a <c>CT_RelativeRect</c> — an <c>a:fillRect</c>, say — states any side other than
    /// zero, leaving the reader where it is.
    /// </summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <param name="element">The element's local name, for the W2010 path of a malformed side.</param>
    /// <returns>
    /// <see langword="true"/> when at least one of <c>@l</c>, <c>@t</c>, <c>@r</c>, <c>@b</c> is
    /// present and non-zero — FS-03 §14.1's "stated" <c>a:fillRect</c>, as against the empty one
    /// every ordinary picture carries.
    /// </returns>
    internal bool StatesInsets(XmlReader reader, string element) =>
        (Percent(reader, "l", string.Concat(element, "/@l")) ?? 0) != 0
        | (Percent(reader, "t", string.Concat(element, "/@t")) ?? 0) != 0
        | (Percent(reader, "r", string.Concat(element, "/@r")) ?? 0) != 0
        | (Percent(reader, "b", string.Concat(element, "/@b")) ?? 0) != 0;

    /// <summary>
    /// Reads one <c>a:prstGeom</c> or <c>a:custGeom</c>, leaving the reader on its end tag
    /// (FS-19 §2.1).
    /// </summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <returns>The geometry, unevaluated.</returns>
    internal ShapeGeometry ReadGeometry(XmlReader reader) =>
        string.Equals(reader.LocalName, PresetGeometryElement, StringComparison.Ordinal)
            ? ReadPresetGeometry(reader)
            : ReadCustomGeometry(reader);

    /// <summary>
    /// Reads one of <c>EG_FillProperties</c>' six elements, leaving the reader on its end tag
    /// (FS-19 §4).
    /// </summary>
    /// <param name="reader">A reader positioned on a fill element.</param>
    /// <returns>
    /// The fill, or <see langword="null"/> when the element is not one of the six — which a caller
    /// that tested <see cref="IsFill"/> first cannot reach.
    /// </returns>
    internal ShapeFill? ReadFill(XmlReader reader) => reader.LocalName switch
    {
        NoFillElement => Consume(reader, ShapeFill.Nothing),
        GroupFillElement => Consume(reader, ShapeFill.FromGroup),
        // The null goes through. ReadColorContainer returns one exactly when the colour element
        // named nothing this module can resolve and raised its own W2002 saying so: the shape is
        // drawn with no fill. Substituting a colour here would make the record indistinguishable
        // from the one a file stating that colour outright produces.
        SolidFillElement => new ShapeFill.Solid(ReadColorContainer(reader)),
        GradientFillElement => ReadGradientFill(reader),
        PatternFillElement => ReadPatternFill(reader),
        BlipFillElement => ReadBlipFill(reader),
        _ => null,
    };

    /// <summary>Reads one <c>a:ln</c>, leaving the reader on its end tag (FS-19 §5).</summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <returns>The line, with every member the element did not state left null.</returns>
    internal ShapeLine ReadLine(XmlReader reader)
    {
        long? width = PositiveEmu(reader, "w", "ln/@w");
        LineCap? cap = Cap(reader.GetAttribute("cap"));
        LineCompound? compound = Compound(reader.GetAttribute("cmpd"));
        LineAlignment? alignment = Alignment(reader.GetAttribute("algn"));

        LineDash? dash = null;
        LineJoinKind? join = null;
        int? miterLimit = null;
        LineEnd? head = null;
        LineEnd? tail = null;
        ShapeFill? fill = null;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            string element = reader.LocalName;
            if (IsFill(element))
            {
                fill ??= ReadFill(reader);
                return true;
            }

            switch (element)
            {
                case PresetDashElement:
                    dash ??= new LineDash.Preset(reader.GetAttribute(ValueAttribute) ?? string.Empty);
                    return false;

                case CustomDashElement:
                    dash ??= ReadCustomDash(reader);
                    return true;

                case RoundJoinElement:
                    join ??= LineJoinKind.Round;
                    return false;

                case BevelJoinElement:
                    join ??= LineJoinKind.Bevel;
                    return false;

                case MiterJoinElement:
                    if (join is null)
                    {
                        join = LineJoinKind.Miter;
                        miterLimit = Percent(reader, "lim", "miter/@lim");
                    }

                    return false;

                case HeadEndElement:
                    head ??= ReadLineEnd(reader, HeadEndElement);
                    return false;

                case TailEndElement:
                    tail ??= ReadLineEnd(reader, TailEndElement);
                    return false;

                default:
                    return false;
            }
        });

        return new ShapeLine(width, cap, compound, alignment, dash, join, miterLimit, head, tail, fill);
    }

    /// <summary>
    /// Reads one <c>xdr:style</c> block's four references, leaving the reader on its end tag
    /// (FS-19 §4, §7.3).
    /// </summary>
    /// <param name="reader">A reader positioned on the <c>xdr:style</c> element.</param>
    /// <returns>The references as written; a member is null when the block states none.</returns>
    /// <remarks>
    /// The four children are DrawingML even though their parent is not, which is why this walk
    /// lives here rather than in <see cref="DrawingReader"/>.
    /// </remarks>
    internal StyleMatrixReferences ReadStyleReferences(XmlReader reader)
    {
        StyleReference? line = null;
        StyleReference? fill = null;
        StyleReference? effect = null;
        FontReference? font = null;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case LineReferenceElement:
                    line ??= ReadStyleReference(reader, LineReferenceElement);
                    return true;

                case FillReferenceElement:
                    fill ??= ReadStyleReference(reader, FillReferenceElement);
                    return true;

                case EffectReferenceElement:
                    effect ??= ReadStyleReference(reader, EffectReferenceElement);
                    return true;

                case FontReferenceElement:
                    font ??= ReadFontReference(reader);
                    return true;

                default:
                    return false;
            }
        });

        return new StyleMatrixReferences(line, fill, effect, font);
    }

    /// <summary>Reads one <c>a:fmtScheme</c>, leaving the reader on its end tag (FS-19 §4, §5).</summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <returns>The four style lists, each empty when the scheme declares none.</returns>
    internal FormatScheme ReadFormatScheme(XmlReader reader)
    {
        List<ShapeFill> fills = [];
        List<ShapeLine> lines = [];
        List<ShapeEffects> effects = [];
        List<ShapeFill> backgrounds = [];

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case FillStyleListElement:
                    ReadFillStyleList(reader, fills);
                    return true;

                case LineStyleListElement:
                    ReadLineStyleList(reader, lines);
                    return true;

                case EffectStyleListElement:
                    ReadEffectStyleList(reader, effects);
                    return true;

                case BackgroundFillStyleListElement:
                    ReadFillStyleList(reader, backgrounds);
                    return true;

                default:
                    return false;
            }
        });

        return new FormatScheme(fills, lines, effects, backgrounds);
    }

    /// <summary>
    /// The fill FS-19 §4's last row resolves an <c>a:fillRef</c> to, with <c>phClr</c> substituted.
    /// </summary>
    /// <param name="reference">The reference, or null when the frame states none.</param>
    /// <param name="scheme">The theme's style matrix, or null when it declares none.</param>
    /// <returns>
    /// The resolved fill, or <see langword="null"/> when the reference is absent, when its
    /// <c>@idx</c> is 0 or addresses no entry, or when the theme states no <c>a:fmtScheme</c> —
    /// §4's "no fill" and "the theme has none" arms, which are the same answer and neither of which
    /// throws.
    /// </returns>
    internal static ShapeFill? ResolveFill(StyleReference? reference, FormatScheme? scheme)
    {
        if (reference is null || scheme is null)
        {
            return null;
        }

        // §4's table: 0 is none; 1-3 index a:fillStyleLst; 1001+ index a:bgFillStyleLst.
        IReadOnlyList<ShapeFill> list = reference.Index >= BackgroundFillIndexBase
            ? scheme.BackgroundFillStyles
            : scheme.FillStyles;
        int at = (reference.Index >= BackgroundFillIndexBase
            ? reference.Index - BackgroundFillIndexBase
            : reference.Index - 1);

        return at >= 0 && at < list.Count ? Substitute(list[at], reference.Color) : null;
    }

    /// <summary>The line FS-19 §5's last row resolves an <c>a:lnRef</c> to, with <c>phClr</c> substituted.</summary>
    /// <param name="reference">The reference, or null.</param>
    /// <param name="scheme">The theme's style matrix, or null.</param>
    /// <returns>The resolved line, or null when the reference addresses no entry (§5's "no line").</returns>
    internal static ShapeLine? ResolveLine(StyleReference? reference, FormatScheme? scheme)
    {
        if (reference is null || scheme is null)
        {
            return null;
        }

        int at = reference.Index - 1;
        return at >= 0 && at < scheme.LineStyles.Count
            ? Substitute(scheme.LineStyles[at], reference.Color)
            : null;
    }

    /// <summary>
    /// A line of a shape's own over the one its style brings: whatever the <c>a:ln</c> does not state is
    /// the style's, attribute by attribute and element by element (FS-19 §5).
    /// </summary>
    /// <param name="stated">The shape's own <c>a:ln</c>, or null.</param>
    /// <param name="styled">What <see cref="ResolveLine"/> gave, or null.</param>
    /// <returns>The line, or null where there is neither.</returns>
    internal static ShapeLine? InheritLine(ShapeLine? stated, ShapeLine? styled) =>
        stated is null || styled is null
            ? stated ?? styled
            : new ShapeLine(
                stated.Width ?? styled.Width,
                stated.Cap ?? styled.Cap,
                stated.Compound ?? styled.Compound,
                stated.Alignment ?? styled.Alignment,
                stated.Dash ?? styled.Dash,
                stated.Join ?? styled.Join,
                stated.Join is null ? styled.MiterLimit : stated.MiterLimit,
                stated.Head ?? styled.Head,
                stated.Tail ?? styled.Tail,
                stated.Fill ?? styled.Fill);

    /// <summary>The effect flags an <c>a:effectRef</c> resolves to (FS-19 §6).</summary>
    /// <param name="reference">The reference, or null.</param>
    /// <param name="scheme">The theme's style matrix, or null.</param>
    /// <returns>
    /// The entry's flags, or <see cref="ShapeEffects.None"/> when the reference addresses none. An
    /// <c>a:effectStyle</c> whose <c>a:effectLst</c> is empty carries nothing to lose, which is
    /// what §6's "non-empty" qualifier is about — every stock Office theme writes exactly that.
    /// </returns>
    internal static ShapeEffects ResolveEffects(StyleReference? reference, FormatScheme? scheme)
    {
        if (reference is null || scheme is null)
        {
            return ShapeEffects.None;
        }

        int at = reference.Index - 1;
        return at >= 0 && at < scheme.EffectStyles.Count ? scheme.EffectStyles[at] : ShapeEffects.None;
    }

    /// <summary>Reads one <c>xdr:txBody</c>, leaving the reader on its end tag (FS-19 §7).</summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <returns>The body. Its paragraph list is empty when the element declares none.</returns>
    /// <remarks>
    /// <b>The list style is spent here</b>, as the style matrix is: a paragraph and a run arrive with
    /// what <c>a:lstStyle</c> and the paragraph's own <c>a:defRPr</c> give them, so nothing downstream
    /// reads a level but the count of a list (FS-19 §7.3).
    /// </remarks>
    internal TextBody ReadTextBody(XmlReader reader)
    {
        BodyProperties properties = BodyProperties.Default;
        List<TextParagraph> paragraphs = [];
        var levels = new ParagraphStyle?[Levels];
        bool bodyTaken = false;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case BodyPropertiesElement when !bodyTaken:
                    bodyTaken = true;
                    properties = ReadBodyProperties(reader);
                    return true;

                case ListStyleElement:
                    ReadListStyle(reader, levels);
                    return true;

                case ParagraphElement:
                    paragraphs.Add(ReadParagraph(reader, levels));
                    return true;

                default:
                    return false;
            }
        });

        return new TextBody(properties, paragraphs);
    }

    /// <summary>
    /// A body whose runs that name no face take the theme's: the major latin where the shape's
    /// <c>a:fontRef</c> says so, and the minor one everywhere else, also without a reference
    /// (FS-19 §7.3).
    /// </summary>
    /// <param name="body">The body, or null.</param>
    /// <param name="font">The shape's <c>a:fontRef</c>, or null.</param>
    /// <returns>The body.</returns>
    internal TextBody? WithFace(TextBody? body, FontReference? font) =>
        body is null ? null : body with { Typeface = font?.Index == FontCollectionIndex.Major ? _majorLatin : _minorLatin };

    /// <summary>Reads one <c>a:stCxn</c> or <c>a:endCxn</c> (FS-19 §8).</summary>
    /// <param name="reader">A reader positioned on the element.</param>
    /// <param name="element">The element's local name, for the W2010 path.</param>
    /// <returns>
    /// The attachment, or <see langword="null"/> when either attribute is absent or unreadable — an
    /// end that names half a connection names none, and §8 spends neither half.
    /// </returns>
    internal ShapeConnection? ReadConnection(XmlReader reader, string element)
    {
        int? id = XmlAttributes.ReadIndex(
            reader.GetAttribute("id"),
            string.Concat(element, "/@id"),
            _report,
            _where);
        int? index = XmlAttributes.ReadIndex(
            reader.GetAttribute("idx"),
            string.Concat(element, "/@idx"),
            _report,
            _where);

        return id is { } shape && index is { } site ? new ShapeConnection(shape, site) : null;
    }

    /// <summary>
    /// Reads the colour a <c>CT_Color</c>-shaped container states — its first
    /// <c>EG_ColorChoice</c> child — leaving the reader on the container's end tag.
    /// </summary>
    /// <param name="reader">
    /// A reader positioned on the container: an <c>a:solidFill</c>, an <c>a:fgClr</c>, an
    /// <c>a:gs</c>, an <c>a:lnRef</c>, an <c>a:fontRef</c>.
    /// </param>
    /// <returns>
    /// The colour, or <see langword="null"/> when the container states none, or states one this
    /// module has no rule for — which took its own <b>W2002</b> as it was read.
    /// </returns>
    /// <remarks>
    /// The <b>first</b> child wins. <c>CT_Color</c> declares exactly one, so a second is markup the
    /// schema forbids and the container is already described by the one that arrived — the
    /// convention FS-01 §6.5 (b) states for every slot the format admits once.
    /// </remarks>
    internal ShapeColor? ReadColorContainer(XmlReader reader)
    {
        ShapeColor? color = null;

        XmlSubtree.Children(reader, () =>
        {
            if (color is not null || !IsDrawingMl(reader) || !IsColorChoice(reader.LocalName))
            {
                return false;
            }

            color = ReadColor(reader);
            return true;
        });

        return color;
    }

    /// <summary>The levels of a list style, <c>a:lvl1pPr</c> to <c>a:lvl9pPr</c>.</summary>
    private const int Levels = 9;

    /// <summary>How far each level sets a paragraph in that nothing else gives a margin: half an inch, in EMU.</summary>
    private const long LevelMarginEmu = 457_200;

    /// <summary>
    /// What one <c>a:pPr</c> or one level of an <c>a:lstStyle</c> states: the paragraph's half, its runs' and how its
    /// bullet looks.
    /// </summary>
    private sealed record ParagraphStyle(ParagraphProperties Paragraph, TextRunProperties? Run, BulletLook Look);

    /// <summary>
    /// Whether a bullet has a font, a colour and a size of its own (<see langword="true"/>), its text's (<c>a:buFontTx</c>,
    /// <c>a:buClrTx</c>, <c>a:buSzTx</c>: <see langword="false"/>), or what its level gives it (<see langword="null"/>).
    /// </summary>
    private readonly record struct BulletLook(bool? Font, bool? Color, bool? Size)
    {
        /// <summary>Each of the three is inherited by itself, also under a bullet of the paragraph's own (FS-19 §7.3).</summary>
        internal BulletLook Or(BulletLook level) => new(Font ?? level.Font, Color ?? level.Color, Size ?? level.Size);

        /// <summary>A number is never in the font of an <c>a:buFont</c> (FS-19 §7.3, measured).</summary>
        internal bool IsOwn(TextBullet? bullet) => bullet switch
        {
            TextBullet.Character => (Font ?? false) || (Color ?? false) || (Size ?? false),
            TextBullet.AutoNumber => (Color ?? false) || (Size ?? false),
            _ => false,
        };
    }

    /// <summary>The <c>@idx</c> above which FS-19 §4's table indexes <c>a:bgFillStyleLst</c>.</summary>
    private const int BackgroundFillIndexBase = 1001;

    private static bool IsColorChoice(string localName) => localName switch
    {
        SrgbColorElement or SystemColorElement or SchemeColorElement
            or PresetColorElement or ScRgbColorElement or HslColorElement => true,
        _ => false,
    };

    private static bool IsDrawingMl(XmlReader reader) =>
        string.Equals(reader.NamespaceURI, OoxmlNamespaces.DrawingMl, StringComparison.Ordinal);

    private static T Consume<T>(XmlReader reader, T value)
    {
        XmlSubtree.Skip(reader);
        return value;
    }

    /// <summary>
    /// One <c>EG_ColorChoice</c> element, resolved to sRGB with FS-01 §6.7.2's transforms applied
    /// (FS-19 §4).
    /// </summary>
    /// <remarks>
    /// The names and the values are <see cref="DrawingMlColors"/>', so a shape and a chart read one
    /// colour alike. What is this reader's own is <c>phClr</c>: in a theme's style matrix it is the
    /// placeholder FS-19 §4 substitutes into, and in a frame's own markup, where nothing is left to
    /// substitute, Excel paints the theme's <c>dk1</c>.
    /// </remarks>
    private ShapeColor? ReadColor(XmlReader reader)
    {
        string element = reader.LocalName;
        string? value = reader.GetAttribute(ValueAttribute);
        string path = string.Concat("a:", element);

        // The child transforms are read first in every arm, so that a form this module cannot
        // resolve still consumes its own subtree and leaves the reader where the contract says.
        Rgba? resolved;
        switch (element)
        {
            case SystemColorElement:
                // @val decides; @lastClr is ignored even when present and disagreeing, and an
                // unknown name is black + W2002 — FS-01 §6.7.2, OPEN-6 resolved.
                resolved = ThemeColors.TryGetSystemColor(value ?? string.Empty, out Rgba system)
                    ? system
                    : null;
                if (resolved is null)
                {
                    resolved = ThemeColors.UnknownSystemColorFallback;
                    InvalidColor(path);
                }

                break;

            case SchemeColorElement:
                if (string.Equals(value, ShapeColor.PlaceholderValue, StringComparison.Ordinal))
                {
                    if (_styleMatrix)
                    {
                        return ShapeColor.Placeholder(ReadColorTransforms(reader));
                    }

                    value = "dk1";
                }

                resolved = value is not null && DrawingMlColors.SlotFor(value) is { } slot ? _slot(slot) : null;
                break;

            default:
                resolved = DrawingMlColors.Literal(reader);
                break;
        }

        IReadOnlyList<ColorTransform> transforms = ReadColorTransforms(reader);
        if (resolved is not { } color)
        {
            // The element named nothing this module can resolve: a value outside its own type, a
            // scheme name outside ST_SchemeColorVal, or a slot the theme declares nothing for. W2002 is
            // §6.7 rule 2's code for exactly that sentence, and the caller contributes no colour.
            InvalidColor(path);
            return null;
        }

        return ShapeColor.Resolved(color, transforms);
    }

    /// <summary>
    /// The <c>EG_ColorTransform</c> children of a colour element, in document order, leaving the
    /// reader on its end tag.
    /// </summary>
    /// <remarks>
    /// Every child is collected: <see cref="ShapeColor"/> applies what FS-01 §6.7.2 has a formula for
    /// and records the rest on <see cref="ShapeColor.DroppedTransforms"/>, so the front that spends
    /// the colour can report the deviation at the moment it paints (FS-00 §3 R2).
    /// </remarks>
    private List<ColorTransform> ReadColorTransforms(XmlReader reader)
    {
        List<ColorTransform>? transforms = null;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            string element = reader.LocalName;
            (transforms ??= []).Add(new ColorTransform(
                element,
                Percent(reader, ValueAttribute, string.Concat("a:", element, "/@val"))));
            return false;
        });

        return transforms ?? [];
    }

    private static ShapeGeometry.Preset ReadPresetGeometry(XmlReader reader)
    {
        string name = reader.GetAttribute("prst") ?? string.Empty;
        List<GeometryGuide> adjustments = [];

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader)
                || !string.Equals(reader.LocalName, AdjustListElement, StringComparison.Ordinal))
            {
                return false;
            }

            ReadGuideList(reader, adjustments);
            return true;
        });

        return new ShapeGeometry.Preset(name, adjustments);
    }

    private ShapeGeometry.Custom ReadCustomGeometry(XmlReader reader)
    {
        List<GeometryGuide> adjustments = [];
        List<GeometryGuide> guides = [];
        GeometryRectangle? rectangle = null;
        List<GeometryPath> paths = [];

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case AdjustListElement:
                    ReadGuideList(reader, adjustments);
                    return true;

                case GuideListElement:
                    ReadGuideList(reader, guides);
                    return true;

                case TextRectangleElement:
                    rectangle ??= new GeometryRectangle(
                        reader.GetAttribute("l") ?? string.Empty,
                        reader.GetAttribute("t") ?? string.Empty,
                        reader.GetAttribute("r") ?? string.Empty,
                        reader.GetAttribute("b") ?? string.Empty);
                    return false;

                case PathListElement:
                    ReadPathList(reader, paths);
                    return true;

                default:
                    // a:ahLst and a:cxnLst among them: §2.1 omits an adjust handle (an editing
                    // affordance) and a connection site (§8 records the attachment and never
                    // resolves it), so neither has a model member to land in.
                    return false;
            }
        });

        return new ShapeGeometry.Custom(adjustments, guides, rectangle, paths);
    }

    private static void ReadGuideList(XmlReader reader, List<GeometryGuide> guides) =>
        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader)
                || !string.Equals(reader.LocalName, GuideElement, StringComparison.Ordinal))
            {
                return false;
            }

            // Both attributes as written. §2.3's language is the evaluator's, so a formula that is
            // not `val N` is a string here exactly as one that is.
            guides.Add(new GeometryGuide(
                reader.GetAttribute("name") ?? string.Empty,
                reader.GetAttribute("fmla") ?? string.Empty));
            return false;
        });

    private void ReadPathList(XmlReader reader, List<GeometryPath> paths) =>
        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader)
                || !string.Equals(reader.LocalName, PathElement, StringComparison.Ordinal))
            {
                return false;
            }

            paths.Add(ReadPath(reader));
            return true;
        });

    private GeometryPath ReadPath(XmlReader reader)
    {
        long? width = PositiveEmu(reader, "w", "path/@w");
        long? height = PositiveEmu(reader, "h", "path/@h");
        PathFillMode fill = PathFill(reader.GetAttribute("fill"));
        bool stroke = XmlAttributes.ReadBoolean(
            reader.GetAttribute("stroke"),
            "path/@stroke",
            _report,
            _where,
            fallback: true);
        bool extrusion = XmlAttributes.ReadBoolean(
            reader.GetAttribute("extrusionOk"),
            "path/@extrusionOk",
            _report,
            _where,
            fallback: true);

        List<PathCommand> commands = [];
        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            commands.Add(ReadPathCommand(reader));
            return true;
        });

        return new GeometryPath(width, height, fill, stroke, extrusion, commands);
    }

    private static PathCommand ReadPathCommand(XmlReader reader)
    {
        string element = reader.LocalName;
        PathCommandKind kind = element switch
        {
            "moveTo" => PathCommandKind.MoveTo,
            "lnTo" => PathCommandKind.LineTo,
            "arcTo" => PathCommandKind.ArcTo,
            "quadBezTo" => PathCommandKind.QuadraticBezierTo,
            "cubicBezTo" => PathCommandKind.CubicBezierTo,
            "close" => PathCommandKind.Close,
            _ => PathCommandKind.Other,
        };

        List<string> arguments = [];
        if (kind == PathCommandKind.ArcTo)
        {
            // The four attributes in the order §2.3 rule 4 states them. An omitted one contributes
            // no entry, so a malformed command arrives short rather than padded with a value
            // nothing stated.
            foreach (string attribute in (string[])["wR", "hR", "stAng", "swAng"])
            {
                if (reader.GetAttribute(attribute) is { } value)
                {
                    arguments.Add(value);
                }
            }

            XmlSubtree.Skip(reader);
            return new PathCommand(kind, element, arguments);
        }

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader)
                || !string.Equals(reader.LocalName, PointElement, StringComparison.Ordinal))
            {
                return false;
            }

            if (reader.GetAttribute("x") is { } x)
            {
                arguments.Add(x);
            }

            if (reader.GetAttribute("y") is { } y)
            {
                arguments.Add(y);
            }

            return false;
        });

        return new PathCommand(kind, element, arguments);
    }

    private ShapeFill.Gradient ReadGradientFill(XmlReader reader)
    {
        bool rotate = XmlAttributes.ReadBoolean(
            reader.GetAttribute("rotWithShape"),
            "gradFill/@rotWithShape",
            _report,
            _where,
            fallback: true);

        List<GradientStopEntry> stops = [];
        GradientShading? shading = null;
        GradientRectangle? tile = null;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case GradientStopListElement:
                    ReadGradientStops(reader, stops);
                    return true;

                case LinearShadeElement:
                    shading ??= new GradientShading.Linear(
                        Angle(reader, "ang", "lin/@ang") ?? 0,
                        XmlAttributes.ReadBoolean(reader.GetAttribute("scaled"), "lin/@scaled", _report, _where));
                    return false;

                case PathElement:
                    shading ??= ReadPathShading(reader);
                    return true;

                case TileRectangleElement:
                    tile ??= Rectangle(reader, TileRectangleElement);
                    return false;

                default:
                    return false;
            }
        });

        return new ShapeFill.Gradient(stops, shading, rotate, tile);
    }

    private void ReadGradientStops(XmlReader reader, List<GradientStopEntry> stops) =>
        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader)
                || !string.Equals(reader.LocalName, GradientStopElement, StringComparison.Ordinal))
            {
                return false;
            }

            // The null goes through, for the reason ReadFill's solid arm gives: a stop whose colour
            // named nothing is a stop this module cannot place on the ramp, and a substituted black
            // would be a band the file never asked for.
            int position = Percent(reader, "pos", "gs/@pos") ?? 0;
            stops.Add(new GradientStopEntry(position, ReadColorContainer(reader)));
            return true;
        });

    private GradientShading.Path ReadPathShading(XmlReader reader)
    {
        string? kind = reader.GetAttribute(PathElement);
        GradientRectangle? fillTo = null;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader)
                || !string.Equals(reader.LocalName, FillToRectangleElement, StringComparison.Ordinal))
            {
                return false;
            }

            fillTo ??= Rectangle(reader, FillToRectangleElement);
            return false;
        });

        return new GradientShading.Path(kind, fillTo);
    }

    private ShapeFill.Pattern ReadPatternFill(XmlReader reader)
    {
        string? preset = reader.GetAttribute("prst");
        ShapeColor? foreground = null;
        ShapeColor? background = null;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case ForegroundColorElement:
                    foreground ??= ReadColorContainer(reader);
                    return true;

                case BackgroundColorElement:
                    background ??= ReadColorContainer(reader);
                    return true;

                default:
                    return false;
            }
        });

        return new ShapeFill.Pattern(preset, foreground, background);
    }

    private ShapeFill.Blip ReadBlipFill(XmlReader reader)
    {
        string? image = null;
        BlipFillMode mode = BlipFillMode.Unspecified;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case BlipElement:
                    // a:blip/@r:embed. A linked picture states @r:link instead and has no bytes in
                    // the package, so it resolves to nothing here rather than being invented — the
                    // reading DrawingReader already takes for an anchored picture.
                    image ??= reader.GetAttribute("embed", OoxmlNamespaces.OfficeDocumentRelationships)
                        is { } embed
                        ? _resolve(embed)
                        : null;
                    return false;

                case StretchElement:
                    if (mode == BlipFillMode.Unspecified)
                    {
                        mode = BlipFillMode.Stretch;
                    }

                    return false;

                case TileElement:
                    if (mode == BlipFillMode.Unspecified)
                    {
                        mode = BlipFillMode.Tile;
                    }

                    return false;

                default:
                    return false;
            }
        });

        return new ShapeFill.Blip(image, mode);
    }

    private LineDash.Custom ReadCustomDash(XmlReader reader)
    {
        List<DashStop> stops = [];

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader)
                || !string.Equals(reader.LocalName, DashStopElement, StringComparison.Ordinal))
            {
                return false;
            }

            stops.Add(new DashStop(
                Percent(reader, "d", "ds/@d") ?? 0,
                Percent(reader, "sp", "ds/@sp") ?? 0));
            return false;
        });

        return new LineDash.Custom(stops);
    }

    /// <summary>
    /// One line end, or null for an element without <c>@type</c>: Excel writes an empty one on every line
    /// of an old workbook, and it leaves the style's end where it is (FS-19 §5).
    /// </summary>
    private LineEnd? ReadLineEnd(XmlReader reader, string element) =>
        reader.GetAttribute("type") is not { } type
            ? null
            : new LineEnd(
                LineEndKind(type, element),
                LineEndScale(reader.GetAttribute("w"), element, "w"),
                LineEndScale(reader.GetAttribute("len"), element, "len"));

    private StyleReference ReadStyleReference(XmlReader reader, string element)
    {
        // @idx is ST_StyleMatrixColumnIndex, an unsigned integer; an unreadable one indexes
        // nothing, which is the same answer §4's table gives 0.
        int index = XmlAttributes.ReadIndex(
            reader.GetAttribute("idx"),
            string.Concat(element, "/@idx"),
            _report,
            _where) ?? 0;

        if (index == 0)
        {
            // It addresses no style, so its colour is never spent and whether it names one is no fact
            // about the page. Excel writes such a reference on every text box it inserts.
            return new StyleReference(index, Consume<ShapeColor?>(reader, null));
        }

        return new StyleReference(index, ReadColorContainer(reader));
    }

    private FontReference ReadFontReference(XmlReader reader)
    {
        FontCollectionIndex index = reader.GetAttribute("idx") switch
        {
            "major" => FontCollectionIndex.Major,
            "minor" => FontCollectionIndex.Minor,
            "none" or null => FontCollectionIndex.None,
            { } value => OutOfSet(value, "fontRef/@idx", FontCollectionIndex.None),
        };

        return new FontReference(index, ReadColorContainer(reader));
    }

    private void ReadFillStyleList(XmlReader reader, List<ShapeFill> fills) =>
        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader) || !IsFill(reader.LocalName))
            {
                return false;
            }

            if (ReadFill(reader) is { } fill)
            {
                fills.Add(fill);
            }

            return true;
        });

    private void ReadLineStyleList(XmlReader reader, List<ShapeLine> lines) =>
        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader)
                || !string.Equals(reader.LocalName, LineElement, StringComparison.Ordinal))
            {
                return false;
            }

            lines.Add(ReadLine(reader));
            return true;
        });

    private static void ReadEffectStyleList(XmlReader reader, List<ShapeEffects> effects) =>
        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader)
                || !string.Equals(reader.LocalName, EffectStyleElement, StringComparison.Ordinal))
            {
                return false;
            }

            ShapeEffects entry = ShapeEffects.None;
            XmlSubtree.Children(reader, () =>
            {
                bool consumed;
                (entry, consumed) = Effects(reader, entry);
                return consumed;
            });

            effects.Add(entry);
            return true;
        });

    /// <summary>
    /// Folds the element the reader is on into a frame's effect flags (FS-19 §6).
    /// </summary>
    /// <param name="reader">A reader positioned on an element.</param>
    /// <param name="effects">The flags so far.</param>
    /// <returns>
    /// The flags with this element's contribution, and whether this method <em>consumed</em> the
    /// element — true only for an <c>a:effectLst</c>, whose children it had to walk. A caller
    /// inside <see cref="XmlSubtree.Children"/> must return that flag, because a claiming visitor
    /// owns its child and a non-claiming one has its child skipped for it.
    /// </returns>
    /// <remarks>
    /// <para><b>An empty <c>a:effectLst</c> sets nothing.</b> The theme's own
    /// <c>a:effectStyleLst</c> entries are written exactly that way, so a flag set by the element's
    /// presence alone would report a deviation on every themed frame in a real workbook —
    /// <see cref="ShapeEffects"/>' own remarks state it and this is the one place that decides
    /// it.</para>
    /// <para><b>"Empty" is "has no element child", not "is a self-closing tag".</b>
    /// <see cref="XmlReader.IsEmptyElement"/> is true only for <c>&lt;a:effectLst/&gt;</c> — it is
    /// false for <c>&lt;a:effectLst&gt;&lt;/a:effectLst&gt;</c> and false for the pretty-printed
    /// <c>&lt;a:effectLst&gt;\n&lt;/a:effectLst&gt;</c>, which is the likelier producer. Testing
    /// the tag form would set the flag for both, which is the deviation-on-every-themed-frame the
    /// paragraph above exists to prevent. <see cref="XmlSubtree.Children"/> offers element children
    /// only, so a whitespace-only body is correctly no child at all.</para>
    /// </remarks>
    internal static (ShapeEffects Effects, bool Consumed) Effects(XmlReader reader, ShapeEffects effects)
    {
        if (!IsDrawingMl(reader))
        {
            return (effects, false);
        }

        return reader.LocalName switch
        {
            // Only this arm consumes: it has to walk the children to answer the question, and the
            // arms below answer theirs from the element's own name.
            EffectListElement =>
                (effects with { HasEffectList = effects.HasEffectList || HasElementChild(reader) }, true),
            Scene3DElement => (effects with { HasScene3D = true }, false),
            Shape3DElement => (effects with { HasShape3D = true }, false),
            _ => (effects, false),
        };
    }

    /// <summary>
    /// Whether the element the reader is on has at least one <em>element</em> child, leaving the
    /// reader on its end tag.
    /// </summary>
    private static bool HasElementChild(XmlReader reader)
    {
        bool any = false;

        // The visitor claims nothing — every child is skipped for it — so this walks the subtree
        // whole and answers the one question without reading any of it.
        XmlSubtree.Children(reader, () =>
        {
            any = true;
            return false;
        });

        return any;
    }

    private BodyProperties ReadBodyProperties(XmlReader reader)
    {
        long? left = Emu(reader, "lIns", "bodyPr/@lIns");
        long? top = Emu(reader, "tIns", "bodyPr/@tIns");
        long? right = Emu(reader, "rIns", "bodyPr/@rIns");
        long? bottom = Emu(reader, "bIns", "bodyPr/@bIns");
        TextWrap? wrap = reader.GetAttribute("wrap") switch
        {
            "square" => TextWrap.Square,
            "none" => TextWrap.None,
            null => null,
            { } value => OutOfSet<TextWrap?>(value, "bodyPr/@wrap", null),
        };
        TextAnchor? anchor = reader.GetAttribute("anchor") switch
        {
            "t" => TextAnchor.Top,
            "ctr" => TextAnchor.Center,
            "b" => TextAnchor.Bottom,
            null => null,
            { } value => OutOfSet<TextAnchor?>(value, "bodyPr/@anchor", null),
        };
        bool? anchorCentre = XmlAttributes.ReadOptionalBoolean(
            reader.GetAttribute("anchorCtr"),
            "bodyPr/@anchorCtr",
            _report,
            _where);
        TextVertical? vertical = reader.GetAttribute("vert") switch
        {
            "horz" => TextVertical.Horizontal,
            "vert" => TextVertical.Vertical,
            "vert270" => TextVertical.Vertical270,
            "wordArtVert" => TextVertical.WordArtVertical,
            "eaVert" => TextVertical.EastAsianVertical,
            "mongolianVert" => TextVertical.MongolianVertical,
            "wordArtVertRtl" => TextVertical.WordArtVerticalRightToLeft,
            null => null,
            { } value => OutOfSet<TextVertical?>(value, "bodyPr/@vert", null),
        };
        int? rotation = Angle(reader, "rot", "bodyPr/@rot");
        bool? upright = XmlAttributes.ReadOptionalBoolean(
            reader.GetAttribute("upright"),
            "bodyPr/@upright",
            _report,
            _where);
        TextOverflow? verticalOverflow = reader.GetAttribute("vertOverflow") switch
        {
            "overflow" => TextOverflow.Overflow,
            "clip" => TextOverflow.Clip,
            "ellipsis" => TextOverflow.Ellipsis,
            null => null,
            { } value => OutOfSet<TextOverflow?>(value, "bodyPr/@vertOverflow", null),
        };
        TextOverflow? horizontalOverflow = reader.GetAttribute("horzOverflow") switch
        {
            "overflow" => TextOverflow.Overflow,
            "clip" => TextOverflow.Clip,
            null => null,
            { } value => OutOfSet<TextOverflow?>(value, "bodyPr/@horzOverflow", null),
        };

        int? columns = Whole(reader, "numCol", "bodyPr/@numCol");
        bool? compatibleLineSpacing = XmlAttributes.ReadOptionalBoolean(
            reader.GetAttribute("compatLnSpc"),
            "bodyPr/@compatLnSpc",
            _report,
            _where);
        bool? spaceFirstLast = XmlAttributes.ReadOptionalBoolean(
            reader.GetAttribute("spcFirstLastPara"),
            "bodyPr/@spcFirstLastPara",
            _report,
            _where);

        TextAutofit? autofit = null;
        string? warp = null;
        bool threeD = false;
        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                // FS-19's scope table: WordArt's warp is not applied and §7's approximated covers
                // it, so the preset is carried for the front that grades. @prst is required; a warp
                // element stating none states a warp of no known shape, which is not textNoShape.
                case PresetTextWarpElement when warp is null:
                    warp = reader.GetAttribute("prst") ?? string.Empty;
                    return false;

                // 3-D text, graded with the warp (FS-19 §7.6).
                case Scene3DElement:
                case Shape3DElement:
                    threeD = true;
                    return false;

                case NoAutofitElement when autofit is null:
                    autofit = new TextAutofit(TextAutofitKind.None, null, null);
                    return false;

                case ShapeAutofitElement when autofit is null:
                    autofit = new TextAutofit(TextAutofitKind.Shape, null, null);
                    return false;

                case NormalAutofitElement when autofit is null:
                    autofit = new TextAutofit(
                        TextAutofitKind.Normal,
                        Percent(reader, "fontScale", "normAutofit/@fontScale"),
                        Percent(reader, "lnSpcReduction", "normAutofit/@lnSpcReduction"));
                    return false;

                default:
                    return false;
            }
        });

        return new BodyProperties(
            left,
            top,
            right,
            bottom,
            wrap,
            anchor,
            anchorCentre,
            vertical,
            rotation,
            upright,
            verticalOverflow,
            horizontalOverflow,
            autofit)
        {
            Warp = warp,
            HasThreeD = threeD,
            Columns = columns,
            CompatibleLineSpacing = compatibleLineSpacing,
            SpaceFirstLastParagraph = spaceFirstLast,
        };
    }

    private void ReadListStyle(XmlReader reader, ParagraphStyle?[] levels) =>
        XmlSubtree.Children(reader, () =>
        {
            // a:defPPr is the one other child, and Excel gives nothing by it (FS-19 §7.3).
            if (!IsDrawingMl(reader)
                || reader.LocalName is not ['l', 'v', 'l', >= '1' and <= '9' and var digit, 'p', 'P', 'r'])
            {
                return false;
            }

            levels[digit - '1'] ??= ReadParagraphStyle(reader);
            return true;
        });

    /// <summary>
    /// One paragraph with what its level of the list style gives it: the paragraph's own properties
    /// first, then the level's, and a margin of half an inch per level where neither states one.
    /// </summary>
    private static TextParagraph Inherited(
        ParagraphStyle? own,
        ParagraphStyle?[] levels,
        List<TextRun> runs,
        TextRunProperties? end)
    {
        ParagraphProperties stated = own?.Paragraph ?? ParagraphProperties.Inherited;
        ParagraphStyle? level = levels[stated.Level];
        ParagraphProperties paragraph = level is null ? stated : Inherit(stated, level.Paragraph);
        if (paragraph.Level > 0 && paragraph.MarginLeft is null)
        {
            paragraph = paragraph with { MarginLeft = paragraph.Level * LevelMarginEmu };
        }

        BulletLook look = (own?.Look ?? default).Or(level?.Look ?? default);
        paragraph = paragraph with { BulletHasOwnLook = look.IsOwn(paragraph.Bullet) };

        TextRunProperties? run = Inherit(own?.Run, level?.Run);

        // An a:pPr that stated nothing at all collapses to null, so "the paragraph carries
        // properties" means the file said something — the device RichTextReader uses for an rPr.
        return new TextParagraph(
            paragraph == ParagraphProperties.Inherited ? null : paragraph,
            run is null ? runs : [.. runs.Select(each => WithProperties(each, Inherit(each.RunProperties, run)))],
            // An end that the file does not state makes no line higher (FS-19 §7.6). The level's properties are for a
            // paragraph of nothing, and a run without a letter is nothing.
            end is not null || runs.TrueForAll(static each => each is TextRun.Text { Characters.Length: 0 }) ? Inherit(end, run) : null);
    }

    private static TextRun WithProperties(TextRun run, TextRunProperties? properties) => run switch
    {
        TextRun.Text text => text with { Properties = properties },
        TextRun.Field field => field with { Properties = properties },
        TextRun.Break line => line with { Properties = properties },
        _ => run,
    };

    private static ParagraphProperties Inherit(ParagraphProperties own, ParagraphProperties from) => new(
        own.Alignment ?? from.Alignment,
        own.MarginLeft ?? from.MarginLeft,
        own.Indent ?? from.Indent,
        own.LineSpacing ?? from.LineSpacing,
        own.SpaceBefore ?? from.SpaceBefore,
        own.SpaceAfter ?? from.SpaceAfter,
        own.Bullet ?? from.Bullet)
    {
        Level = own.Level,
        MarginRight = own.MarginRight ?? from.MarginRight,
        FontAlignment = own.FontAlignment ?? from.FontAlignment,
        RightToLeft = own.RightToLeft ?? from.RightToLeft,
        EastAsianLineBreak = own.EastAsianLineBreak ?? from.EastAsianLineBreak,
        HangingPunctuation = own.HangingPunctuation ?? from.HangingPunctuation,
    };

    private static TextRunProperties? Inherit(TextRunProperties? own, TextRunProperties? from)
    {
        if (own is null || from is null)
        {
            return own ?? from;
        }

        // A fill is one property, whichever of its elements states it: a run with a gradient of its own
        // does not take the list style's colour as well.
        TextRunProperties fill = own.Color is not null || own.NonSolidFill is not null ? own : from;
        TextRunProperties face = own.Typeface is not null ? own : from;
        return new TextRunProperties(
            own.SizeHundredths ?? from.SizeHundredths,
            own.Bold ?? from.Bold,
            own.Italic ?? from.Italic,
            own.Underline ?? from.Underline,
            own.Strike ?? from.Strike,
            own.Baseline ?? from.Baseline,
            fill.Color,
            face.Typeface,
            face.TypefaceScheme)
        {
            NonSolidFill = fill.NonSolidFill,
            HasOutline = own.HasOutline || from.HasOutline,
            HasEffects = own.HasEffects || from.HasEffects,
            HasHighlight = own.HasHighlight || from.HasHighlight,
            HasUnderlineStyle = own.HasUnderlineStyle || from.HasUnderlineStyle,
            Capitals = own.Capitals ?? from.Capitals,
            CharacterSpacing = own.CharacterSpacing ?? from.CharacterSpacing,
            KerningThreshold = own.KerningThreshold ?? from.KerningThreshold,
            NormalizeHeight = own.NormalizeHeight ?? from.NormalizeHeight,
            RightToLeft = own.RightToLeft ?? from.RightToLeft,
            HasHyperlink = own.HasHyperlink || from.HasHyperlink,
        };
    }

    private TextParagraph ReadParagraph(XmlReader reader, ParagraphStyle?[] levels)
    {
        ParagraphStyle? properties = null;
        List<TextRun> runs = [];
        TextRunProperties? endProperties = null;
        TextAlignment? formula = null;

        XmlSubtree.Children(reader, () =>
        {
            if (MathText.Is(reader))
            {
                formula = MathText.Read(reader, ReadRunProperties, runs);
                return true;
            }

            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case ParagraphPropertiesElement when properties is null:
                    properties = ReadParagraphStyle(reader);
                    return true;

                case RunElement:
                    runs.Add(ReadTextRun(reader));
                    return true;

                case BreakElement:
                    runs.Add(new TextRun.Break(ReadRunPropertiesChild(reader)));
                    return true;

                case FieldElement:
                    runs.Add(ReadFieldRun(reader));
                    return true;

                case EndParagraphPropertiesElement when endProperties is null:
                    // Kept where it says nothing as well: it stands at the end of the line in the font of the shape (FS-19 §7.6).
                    endProperties = ReadRunProperties(reader) ?? TextRunProperties.Inherited;
                    return true;

                default:
                    return false;
            }
        });

        // A formula that has the line for itself stands where it says, and not where the paragraph does.
        TextParagraph paragraph = Inherited(properties, levels, runs, endProperties);
        return formula is not null && runs.TrueForAll(static run => run is TextRun.Text { Formula: true })
            ? paragraph with
            {
                Properties = (paragraph.Properties ?? ParagraphProperties.Inherited) with { Alignment = formula },
            }
            : paragraph;
    }

    /// <summary>An <c>a:pPr</c> or one level of an <c>a:lstStyle</c>: one type, <c>CT_TextParagraphProperties</c>.</summary>
    private ParagraphStyle ReadParagraphStyle(XmlReader reader)
    {
        int? level = Whole(reader, "lvl", "pPr/@lvl");
        if (level is < 0 or >= Levels)
        {
            level = OutOfSet<int?>(reader.GetAttribute("lvl")!, "pPr/@lvl", null);
        }

        TextAlignment? alignment = reader.GetAttribute("algn") switch
        {
            "l" => TextAlignment.Left,
            "ctr" => TextAlignment.Center,
            "r" => TextAlignment.Right,
            "just" => TextAlignment.Justify,
            "dist" => TextAlignment.Distributed,
            null => null,
            { } value => OutOfSet<TextAlignment?>(value, "pPr/@algn", null),
        };
        long? marginLeft = Emu(reader, "marL", "pPr/@marL");
        long? marginRight = Emu(reader, "marR", "pPr/@marR");
        long? indent = Emu(reader, "indent", "pPr/@indent");

        // A raw token, as the run's @u is: FS-19 OPEN-53 says which values change the line.
        string? fontAlignment = reader.GetAttribute("fontAlgn");
        bool? rightToLeft = XmlAttributes.ReadOptionalBoolean(reader.GetAttribute("rtl"), "pPr/@rtl", _report, _where);
        bool? eastAsianBreak = XmlAttributes.ReadOptionalBoolean(
            reader.GetAttribute("eaLnBrk"),
            "pPr/@eaLnBrk",
            _report,
            _where);
        bool? hangingPunctuation = XmlAttributes.ReadOptionalBoolean(
            reader.GetAttribute("hangingPunct"),
            "pPr/@hangingPunct",
            _report,
            _where);

        TextSpacing? lineSpacing = null;
        TextSpacing? before = null;
        TextSpacing? after = null;
        TextBullet? bullet = null;
        BulletLook look = default;
        TextRunProperties? run = null;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case LineSpacingElement:
                    lineSpacing ??= ReadSpacing(reader, LineSpacingElement);
                    return true;

                case SpaceBeforeElement:
                    before ??= ReadSpacing(reader, SpaceBeforeElement);
                    return true;

                case SpaceAfterElement:
                    after ??= ReadSpacing(reader, SpaceAfterElement);
                    return true;

                case BulletNoneElement:
                    bullet ??= TextBullet.Nothing;
                    return false;

                case BulletCharElement:
                    bullet ??= new TextBullet.Character(reader.GetAttribute("char"));
                    return false;

                case BulletAutoNumberElement:
                    bullet ??= new TextBullet.AutoNumber(
                        reader.GetAttribute("type"),
                        XmlAttributes.ReadIndex(
                            reader.GetAttribute("startAt"),
                            "buAutoNum/@startAt",
                            _report,
                            _where));
                    return false;

                case DefaultRunPropertiesElement:
                    run ??= ReadRunProperties(reader);
                    return true;

                case BulletFontElement or "buFontTx":
                    look = look with { Font = look.Font ?? (reader.GetAttribute("typeface") is { Length: > 0 }) };
                    return false;

                case "buClr" or "buClrTx":
                    look = look with { Color = look.Color ?? (reader.LocalName == "buClr") };
                    return false;

                case "buSzPct" or "buSzPts" or "buSzTx":
                    look = look with { Size = look.Size ?? (reader.LocalName != "buSzTx") };
                    return false;

                default:
                    // a:tabLst among them: a tab is drawn as a space (FS-06 OPEN-6).
                    return false;
            }
        });

        var paragraph = new ParagraphProperties(alignment, marginLeft, indent, lineSpacing, before, after, bullet)
        {
            Level = level ?? 0,
            MarginRight = marginRight,
            FontAlignment = fontAlignment,
            RightToLeft = rightToLeft,
            EastAsianLineBreak = eastAsianBreak,
            HangingPunctuation = hangingPunctuation,
        };

        return new ParagraphStyle(paragraph, run, look);
    }

    private TextSpacing? ReadSpacing(XmlReader reader, string element)
    {
        TextSpacing? spacing = null;

        XmlSubtree.Children(reader, () =>
        {
            if (spacing is not null || !IsDrawingMl(reader))
            {
                return false;
            }

            spacing = reader.LocalName switch
            {
                SpacingPercentElement => Percent(reader, ValueAttribute, string.Concat(element, "/a:spcPct/@val"))
                    is { } percent
                    ? new TextSpacing(TextSpacingUnit.Percent, percent)
                    : null,
                SpacingPointsElement => Whole(reader, ValueAttribute, string.Concat(element, "/a:spcPts/@val"))
                    is { } points
                    ? new TextSpacing(TextSpacingUnit.Points, points)
                    : null,
                _ => null,
            };

            return false;
        });

        return spacing;
    }

    private TextRun.Text ReadTextRun(XmlReader reader)
    {
        TextRunProperties? properties = null;
        string? text = null;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case RunPropertiesElement when properties is null:
                    properties = ReadRunProperties(reader);
                    return true;

                case TextElement when text is null:
                    text = XmlText.Read(reader, blanksAlone: true);
                    return true;

                default:
                    return false;
            }
        });

        return new TextRun.Text(text ?? string.Empty, properties);
    }

    private TextRun.Field ReadFieldRun(XmlReader reader)
    {
        string? type = reader.GetAttribute("type");
        TextRunProperties? properties = null;
        string? text = null;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case RunPropertiesElement when properties is null:
                    properties = ReadRunProperties(reader);
                    return true;

                case TextElement when text is null:
                    text = XmlText.Read(reader, blanksAlone: true);
                    return true;

                default:
                    // a:pPr among them: a field may restate the paragraph's properties, which §7.3
                    // does not read — the paragraph's own a:pPr is the one that applies.
                    return false;
            }
        });

        // Null rather than "" when the field cached nothing: §7.3 draws nothing for it, which is a
        // different fact from a field that cached the empty string.
        return new TextRun.Field(type, text, properties);
    }

    /// <summary>
    /// The <c>a:rPr</c> child of a run-like element, or null when it carries none — the shape
    /// <c>a:br</c> takes, whose properties are its whole content.
    /// </summary>
    private TextRunProperties? ReadRunPropertiesChild(XmlReader reader)
    {
        TextRunProperties? properties = null;

        XmlSubtree.Children(reader, () =>
        {
            if (properties is not null
                || !IsDrawingMl(reader)
                || !string.Equals(reader.LocalName, RunPropertiesElement, StringComparison.Ordinal))
            {
                return false;
            }

            properties = ReadRunProperties(reader);
            return true;
        });

        return properties;
    }

    private TextRunProperties? ReadRunProperties(XmlReader reader)
    {
        int? size = Whole(reader, "sz", "rPr/@sz");
        bool? bold = XmlAttributes.ReadOptionalBoolean(reader.GetAttribute("b"), "rPr/@b", _report, _where);
        bool? italic = XmlAttributes.ReadOptionalBoolean(reader.GetAttribute("i"), "rPr/@i", _report, _where);
        string? underline = reader.GetAttribute("u");
        string? strike = reader.GetAttribute("strike");
        int? baseline = Percent(reader, "baseline", "rPr/@baseline");

        // FS-19 OPEN-52's facts: what the run states that §7.3 does not name and that changes the
        // ink. Raw tokens and plain numbers, as the model records what the file said.
        string? capitals = reader.GetAttribute("cap");
        int? spacing = Whole(reader, "spc", "rPr/@spc");
        int? kerning = Whole(reader, "kern", "rPr/@kern");
        bool? normalizeHeight = XmlAttributes.ReadOptionalBoolean(
            reader.GetAttribute("normalizeH"),
            "rPr/@normalizeH",
            _report,
            _where);

        ShapeColor? color = null;
        string? nonSolidFill = null;
        string? typeface = null;
        FontScheme? scheme = null;
        bool outline = false;
        bool effects = false;
        bool highlight = false;
        bool underlineStyle = false;
        bool? rightToLeft = null;
        bool hyperlink = false;

        XmlSubtree.Children(reader, () =>
        {
            if (!IsDrawingMl(reader))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case SolidFillElement when color is null && nonSolidFill is null:
                    color = ReadColorContainer(reader);
                    return true;

                // EG_FillProperties is a choice, so the first fill element is the run's fill.
                case NoFillElement or GradientFillElement or BlipFillElement or PatternFillElement or GroupFillElement
                    when color is null && nonSolidFill is null:
                    nonSolidFill = reader.LocalName;
                    return false;

                case LatinElement when typeface is null && scheme is null:
                    (typeface, scheme) = Typeface(reader.GetAttribute("typeface"));
                    return false;

                case LineElement:
                    outline |= LinePaints(reader);
                    return true;

                case EffectListElement or EffectDagElement:
                    effects |= HasElementChild(reader);
                    return true;

                case HighlightElement:
                    highlight = true;
                    return false;

                case UnderlineLineElement or UnderlineFillElement:
                    underlineStyle = true;
                    return false;

                // DrawingML's CT_Boolean: @val is an ST_OnOff, false where omitted.
                case RightToLeftElement when rightToLeft is null:
                    rightToLeft = XmlAttributes.ReadBoolean(reader.GetAttribute("val"), "rtl/@val", _report, _where);
                    return false;

                case HyperlinkClickElement:
                    hyperlink = true;
                    return false;

                default:
                    // a:ea, a:cs, a:sym, a:hlinkMouseOver, a:uLnTx and a:uFillTx among them.
                    // FS-19 OPEN-52 reads them for nothing and says why: §7.3's face is a:latin, a
                    // pointer resting on a link prints nothing, and the two -Tx elements say the
                    // underline follows the text, which is what is drawn.
                    return false;
            }
        });

        var properties = new TextRunProperties(
            size,
            bold,
            italic,
            underline,
            strike,
            baseline,
            color,
            typeface,
            scheme)
        {
            NonSolidFill = nonSolidFill,
            HasOutline = outline,
            HasEffects = effects,
            HasHighlight = highlight,
            HasUnderlineStyle = underlineStyle,
            Capitals = capitals,
            CharacterSpacing = spacing,
            KerningThreshold = kerning,
            NormalizeHeight = normalizeHeight,
            RightToLeft = rightToLeft,
            HasHyperlink = hyperlink,
        };

        return properties == TextRunProperties.Inherited ? null : properties;
    }

    /// <summary>
    /// Whether the <c>a:ln</c> the reader is on states a paint — a fill child other than
    /// <c>a:noFill</c> — leaving the reader on its end tag.
    /// </summary>
    /// <remarks>
    /// An <c>a:ln</c> stating no fill child, or <c>a:noFill</c>, paints nothing: FS-19 §5's measured
    /// reading for an outline (OPEN-12), which OPEN-52 takes for a text outline. So a run whose
    /// outline element says nothing is not reported as an outline that was not drawn.
    /// </remarks>
    private static bool LinePaints(XmlReader reader)
    {
        bool paints = false;

        XmlSubtree.Children(reader, () =>
        {
            if (IsDrawingMl(reader) && reader.LocalName is SolidFillElement or GradientFillElement or PatternFillElement)
            {
                paints = true;
            }

            return false;
        });

        return paints;
    }

    /// <summary>
    /// <c>a:latin/@typeface</c>, with FS-19 §7.3's two theme forms resolved here so that nothing
    /// downstream of MODEL holds a theme reference (FS-00 §6).
    /// </summary>
    /// <remarks>
    /// <para><c>+mn-lt</c> and <c>+mj-lt</c> are the two §7.3 names, and they are the two
    /// <see cref="ResolvedTheme"/> carries. The other four <c>+mn-ea</c>, <c>+mj-ea</c>,
    /// <c>+mn-cs</c>, <c>+mj-cs</c> are kept <b>as the raw string</b>: §7.3 states no rule for them
    /// and the theme reader does not read the faces they name (FS-01 §6.4 — the east-asian and
    /// complex-script faces are the text module's at shaping time), so there is nothing to resolve
    /// them against and inventing one would be the guess CONTRIBUTING.md forbids.</para>
    /// <para>A scheme face the theme does not declare resolves to <see langword="null"/> while the
    /// scheme is still recorded, so "the run asked for the minor face and the workbook has no
    /// theme" stays distinguishable from "the run named no face".</para>
    /// </remarks>
    private (string? Typeface, FontScheme? Scheme) Typeface(string? typeface) => typeface switch
    {
        null => (null, null),
        "+mn-lt" => (_minorLatin, FontScheme.Minor),
        "+mj-lt" => (_majorLatin, FontScheme.Major),

        // typeface="" is how DrawingML spells "no face here"; it is not a font name.
        "" => (null, null),
        _ => (typeface, null),
    };

    /// <summary>
    /// A style-matrix template with FS-19 §4's <c>phClr</c> substitution applied through every
    /// colour it holds.
    /// </summary>
    private static ShapeFill Substitute(ShapeFill fill, ShapeColor? supplied) => fill switch
    {
        // `?.` throughout: a template colour that named nothing stays named nothing, exactly as a
        // pattern's two already do. Substituting into a null would invent the colour the read
        // declined to invent one line earlier.
        ShapeFill.Solid solid => new ShapeFill.Solid(solid.Color?.Substituted(supplied)),
        ShapeFill.Gradient gradient => new ShapeFill.Gradient(
            [.. gradient.Stops.Select(stop => stop with { Color = stop.Color?.Substituted(supplied) })],
            gradient.Shading,
            gradient.RotateWithShape,
            gradient.TileRect),
        ShapeFill.Pattern pattern => new ShapeFill.Pattern(
            pattern.Preset,
            pattern.Foreground?.Substituted(supplied),
            pattern.Background?.Substituted(supplied)),
        _ => fill,
    };

    private static ShapeLine Substitute(ShapeLine line, ShapeColor? supplied) =>
        line.Fill is { } fill ? line with { Fill = Substitute(fill, supplied) } : line;

    private void InvalidColor(string element) => _report.Warn(
        ParseWarnings.InvalidColour,
        WarningSeverity.Warn,
        [element],
        _where);

    private T OutOfSet<T>(string value, string attribute, T fallback)
    {
        _report.Warn(ParseWarnings.UnknownEnumValue, WarningSeverity.Warn, [value, attribute], _where);
        return fallback;
    }

    private LineCap? Cap(string? value) => value switch
    {
        "flat" => LineCap.Flat,
        "rnd" => LineCap.Round,
        "sq" => LineCap.Square,
        null => null,
        _ => OutOfSet<LineCap?>(value, "ln/@cap", null),
    };

    private LineCompound? Compound(string? value) => value switch
    {
        "sng" => LineCompound.SingleLine,
        "dbl" => LineCompound.DoubleLine,
        "thickThin" => LineCompound.ThickThin,
        "thinThick" => LineCompound.ThinThick,
        "tri" => LineCompound.Triple,
        null => null,
        _ => OutOfSet<LineCompound?>(value, "ln/@cmpd", null),
    };

    private LineAlignment? Alignment(string? value) => value switch
    {
        "ctr" => LineAlignment.Center,
        "in" => LineAlignment.Inset,
        null => null,
        _ => OutOfSet<LineAlignment?>(value, "ln/@algn", null),
    };

    private PathFillMode PathFill(string? value) => value switch
    {
        "norm" or null => PathFillMode.Normal,
        "none" => PathFillMode.None,
        "lighten" => PathFillMode.Lighten,
        "lightenLess" => PathFillMode.LightenLess,
        "darken" => PathFillMode.Darken,
        "darkenLess" => PathFillMode.DarkenLess,
        _ => OutOfSet(value, "path/@fill", PathFillMode.Normal),
    };

    private LineEndType LineEndKind(string value, string element) => value switch
    {
        "none" => LineEndType.None,
        "triangle" => LineEndType.Triangle,
        "stealth" => LineEndType.Stealth,
        "diamond" => LineEndType.Diamond,
        "oval" => LineEndType.Oval,
        "arrow" => LineEndType.Arrow,
        _ => OutOfSet(value, string.Concat(element, "/@type"), LineEndType.None),
    };

    private LineEndSize? LineEndScale(string? value, string element, string attribute) => value switch
    {
        "sm" => LineEndSize.Small,
        "med" => LineEndSize.Medium,
        "lg" => LineEndSize.Large,
        null => null,
        _ => OutOfSet<LineEndSize?>(value, string.Concat(element, "/@", attribute), null),
    };

    private GradientRectangle Rectangle(XmlReader reader, string element) => new(
        Percent(reader, "l", string.Concat(element, "/@l")) ?? 0,
        Percent(reader, "t", string.Concat(element, "/@t")) ?? 0,
        Percent(reader, "r", string.Concat(element, "/@r")) ?? 0,
        Percent(reader, "b", string.Concat(element, "/@b")) ?? 0);

    private EmuVector? Point(XmlReader reader, string x, string y, string element) =>
        new EmuVector(
            Emu(reader, x, string.Concat(element, "/@", x)) ?? 0,
            Emu(reader, y, string.Concat(element, "/@", y)) ?? 0);

    private EmuVector? Size(XmlReader reader, string cx, string cy, string element) =>
        new EmuVector(
            PositiveEmu(reader, cx, string.Concat(element, "/@", cx)) ?? 0,
            PositiveEmu(reader, cy, string.Concat(element, "/@", cy)) ?? 0);

    /// <summary>
    /// A signed <c>ST_Coordinate</c> attribute in EMU, or <see langword="null"/> when it is absent.
    /// </summary>
    /// <remarks>
    /// <see cref="NumberStyles.AllowLeadingSign"/> and nothing else, in the invariant culture
    /// (FS-01 §7 forbids locale reads). <b>A negative value is legal here</b> — a member's
    /// <c>a:off</c> and a paragraph's <c>@indent</c> are both routinely negative — so only a value
    /// outside the lexical space takes <b>W2010</b>.
    /// </remarks>
    private long? Emu(XmlReader reader, string attribute, string path)
    {
        if (reader.GetAttribute(attribute) is not { } value)
        {
            return null;
        }

        return long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long emu)
            ? emu
            : OutOfSet<long?>(value, path, null);
    }

    /// <summary>
    /// A <c>ST_PositiveCoordinate</c> attribute in EMU, or null when absent.
    /// </summary>
    /// <remarks>
    /// The difference from <see cref="Emu"/> is the sign: an extent, a path's own width and a
    /// line's <c>@w</c> are lengths, and a negative one names no distance. It takes <b>W2010</b>
    /// and the null every unreadable value takes, so that "the file stated no width" survives
    /// (FS-19 §5's <b>OPEN-12</b> arm depends on it). <b>No upper bound is checked</b>: the
    /// standard's own <c>maxInclusive</c> for the type is a number this tree cannot quote (FS-19
    /// <b>OPEN-21</b>), so the bound applied is the one <see langword="long"/> gives.
    /// </remarks>
    private long? PositiveEmu(XmlReader reader, string attribute, string path)
    {
        if (reader.GetAttribute(attribute) is not { } value)
        {
            return null;
        }

        return long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long emu)
            ? emu
            : OutOfSet<long?>(value, path, null);
    }

    /// <summary>
    /// A <c>ST_Percentage</c> attribute in thousandths of a percent, in either of its spellings
    /// (<see cref="DrawingMlPercentage"/>), or null when it is absent.
    /// </summary>
    private int? Percent(XmlReader reader, string attribute, string path)
    {
        if (reader.GetAttribute(attribute) is not { } value)
        {
            return null;
        }

        return DrawingMlPercentage.Read(value) ?? OutOfSet<int?>(value, path, null);
    }

    /// <summary>The same for an attribute of an element <see cref="DrawingReader"/> walks itself.</summary>
    internal int? ReadPercentage(XmlReader reader, string attribute, string path) => Percent(reader, attribute, path);

    /// <summary>
    /// A signed whole number that is no percentage: hundredths of a point, 60000ths of a degree, a
    /// count. Null when it is absent.
    /// </summary>
    private int? Whole(XmlReader reader, string attribute, string path)
    {
        if (reader.GetAttribute(attribute) is not { } value)
        {
            return null;
        }

        return int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number)
            ? number
            : OutOfSet<int?>(value, path, null);
    }

    private int? Angle(XmlReader reader, string attribute, string path) => Whole(reader, attribute, path);
}
