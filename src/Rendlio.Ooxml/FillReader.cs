using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// Reads one <c>fills/fill</c> record — FS-01 §6.5's <c>patternFill</c> and <c>gradientFill</c> —
/// and reports that the workbook holds it.
/// </summary>
/// <remarks>
/// <para><b>Reading and resolving are two steps, deliberately.</b> A fill's colours go through
/// §6.7's ladder, whose <c>@indexed</c> rung needs the workbook's palette — and the palette comes
/// from <c>colors/indexedColors</c>, which <c>CT_Stylesheet</c>'s sequence puts <em>last</em> in the
/// part while <c>fills</c> is third. So <see cref="Read"/> lifts the markup into a
/// <see cref="FillDraft"/> holding raw <see cref="ColorAttributes"/>, and
/// <see cref="FillDraft.Resolve"/> runs once the whole part has been seen. It is the same reason
/// <see cref="StyleTableReader"/> defers §6.3's unknown-id check: a verdict must not depend on the
/// order a producer wrote the tables in.</para>
/// <para>What is <em>not</em> deferred is the markup's own W2010s — an unreadable
/// <c>@patternType</c>, <c>@degree</c> or <c>@position</c> is decided while the element is in hand,
/// because none of them needs the palette.</para>
/// </remarks>
internal static class FillReader
{
    private const string PatternFillElement = "patternFill";
    private const string GradientFillElement = "gradientFill";
    private const string ForegroundColorElement = "fgColor";
    private const string BackgroundColorElement = "bgColor";
    private const string StopElement = "stop";
    private const string ColorElement = "color";

    private const string PatternTypeAttribute = "patternType";
    private const string TypeAttribute = "type";
    private const string PositionAttribute = "position";

    /// <summary>
    /// The schema paths FS-09 §5's "name the place, never the value" rule needs for a colour that
    /// resolved to nothing.
    /// </summary>
    internal const string ForegroundColorPath = "patternFill/fgColor";
    internal const string BackgroundColorPath = "patternFill/bgColor";
    internal const string StopColorPath = "gradientFill/stop/color";

    private const string PatternTypePath = "patternFill/@patternType";
    private const string GradientTypePath = "gradientFill/@type";
    private const string StopPositionPath = "gradientFill/stop/@position";

    /// <summary>
    /// Lifts one <c>fill</c> element into a draft, leaving the reader on that element's end tag.
    /// </summary>
    /// <param name="reader">A reader positioned on a <c>fills/fill</c> element.</param>
    /// <param name="report">The run accumulator; the markup's own W2010s land here.</param>
    /// <param name="location">Where the record was — the style part (FS-01 OPEN-12's spelling).</param>
    /// <param name="within">The path of a fill that is no record of the <c>fills</c> table, for the W2010s.</param>
    /// <returns>The draft, with colours still unresolved.</returns>
    /// <remarks>
    /// <para>A <c>fill</c> with <b>no child</b> states no pattern and no gradient, and reads as
    /// <c>patternType="none"</c> — §6.5's value for an absent <c>@patternType</c>, which is the
    /// nearest thing the section says about an element that states nothing. No warning: an element
    /// present but empty equalling the default is the reading §6.2 already takes for
    /// <c>alignment</c> and <c>protection</c> (FS-01 <b>OPEN-29</b>).</para>
    /// <para>A <c>fill</c> carrying <b>both</b> children is markup <c>CT_Fill</c>'s choice forbids.
    /// The <em>first</em> wins and the second is consumed whole — the convention this project
    /// already uses for a slot the format admits exactly once (§6.1's <em>Normal</em> style,
    /// §6.7.1's <c>indexedColors</c>). OPEN-29 records it.</para>
    /// </remarks>
    internal static FillDraft Read(
        XmlReader reader,
        ReportBuilder report,
        ReportLocation location,
        string within = "")
    {
        FillDraft? draft = null;

        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
                {
                    break;
                }

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                // Ours() first, so a `patternFill` written one level inside a foreign wrapper is
                // consumed whole rather than adopted — §2.3, the reading FS-01 OPEN-23 (f) records.
                if (draft is null && Ours(reader) && reader.LocalName is PatternFillElement)
                {
                    draft = ReadPattern(reader, report, location, within);
                    continue;
                }

                if (draft is null && Ours(reader) && reader.LocalName is GradientFillElement)
                {
                    draft = ReadGradient(reader, report, location, within);
                    continue;
                }

                XmlSubtree.Skip(reader);
            }
        }

        return draft ?? FillDraft.Empty;
    }

    /// <summary>
    /// One <c>patternFill</c>, left on its end tag. <c>fgColor</c> and <c>bgColor</c> are lifted
    /// verbatim; §6.7's ladder runs later.
    /// </summary>
    /// <remarks>
    /// First of each colour wins — <c>CT_PatternFill</c> declares each once, so a second states
    /// nothing §6.5 defines. An <em>omitted</em> element and one present carrying none of §6.7's
    /// five attributes are the same document and both take <see cref="ColorAttributes.None"/>, which
    /// is why absence is tracked as a null draft rather than as an empty attribute set.
    /// </remarks>
    private static FillDraft.Pattern ReadPattern(
        XmlReader reader,
        ReportBuilder report,
        ReportLocation location,
        string within)
    {
        string? stated = reader.GetAttribute(PatternTypeAttribute);
        PatternType pattern = PatternTypeOf(stated, report, location, within);
        ColorAttributes? foreground = null;
        ColorAttributes? background = null;

        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
                {
                    break;
                }

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                // Every child is consumed whole below, so nothing deeper is ever reached and a
                // colour element one level inside a foreign wrapper cannot be mistaken for a child
                // of `patternFill` (§2.3, the reading FS-01 OPEN-23 (f) records).
                if (Ours(reader))
                {
                    switch (reader.LocalName)
                    {
                        case ForegroundColorElement:
                            foreground ??= ColorReader.Attributes(reader);
                            break;

                        case BackgroundColorElement:
                            background ??= ColorReader.Attributes(reader);
                            break;

                        default:
                            break;
                    }
                }

                XmlSubtree.Skip(reader);
            }
        }

        return new FillDraft.Pattern(
            pattern,
            foreground ?? ColorAttributes.None,
            background ?? ColorAttributes.None,
            StatesType: stated is not null);
    }

    /// <summary>One <c>gradientFill</c>, left on its end tag.</summary>
    private static FillDraft.Gradient ReadGradient(XmlReader reader, ReportBuilder report, ReportLocation location, string within)
    {
        GradientType type = GradientTypeOf(reader.GetAttribute(TypeAttribute), report, location, within);
        double degree = Numeric(reader, "degree", report, location, within);
        double left = Edge(reader, "left", report, location, within);
        double right = Edge(reader, "right", report, location, within);
        double top = Edge(reader, "top", report, location, within);
        double bottom = Edge(reader, "bottom", report, location, within);

        List<StopDraft> stops = [];

        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
                {
                    break;
                }

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (Ours(reader) && string.Equals(reader.LocalName, StopElement, StringComparison.Ordinal))
                {
                    // ReadStop consumes the stop's own subtree and leaves the reader on its end
                    // tag, so this arm must not skip afterwards — the loop's Read() moves straight
                    // to the next sibling.
                    if (ReadStop(reader, report, location, within) is StopDraft stop)
                    {
                        stops.Add(stop);
                    }

                    continue;
                }

                XmlSubtree.Skip(reader);
            }
        }

        return new FillDraft.Gradient(type, degree, left, right, top, bottom, stops);
    }

    /// <summary>
    /// One <c>gradientFill/stop</c>, or <see langword="null"/> when it names no point on §6.5's
    /// <c>0..1</c> axis.
    /// </summary>
    /// <remarks>
    /// <para>A stop with no readable <c>@position</c> is <b>dropped</b> rather than defaulted:
    /// §6.5 gives the attribute no default, the schema makes it required, and putting the stop at 0
    /// or at 0.5 would move a colour the file placed somewhere else. Two arms, because only one of
    /// them has a code that can say what happened (FS-01 <b>OPEN-29</b>):</para>
    /// <list type="bullet">
    /// <item><description>A value <em>present</em> and unreadable, or outside <c>0..1</c>, takes
    /// <b>W2010</b> quoting it — the module's only code for an attribute value outside its declared
    /// set, and OPEN-19's established reading.</description></item>
    /// <item><description>A value <em>absent</em> takes no warning: W2010's template quotes the
    /// value and there is none, so emitting it would produce the empty hole FS-01 OPEN-27 (a)
    /// refused for W1016 — the same reading OPEN-27 (a) takes for a <c>hyperlink</c> with no
    /// <c>@ref</c>. Excel refuses a file with such a stop (measured).</description></item>
    /// </list>
    /// </remarks>
    private static StopDraft? ReadStop(XmlReader reader, ReportBuilder report, ReportLocation location, string within)
    {
        string? raw = reader.GetAttribute(PositionAttribute);

        // ReadDouble raises the W2010 for the present-but-unreadable arm and refuses NaN and the
        // infinities, so `position` below is finite whenever it is non-null.
        double? position = XmlAttributes.ReadDouble(raw, within + StopPositionPath, report, location);

        ColorAttributes? color = null;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
                {
                    break;
                }

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (Ours(reader) && string.Equals(reader.LocalName, ColorElement, StringComparison.Ordinal))
                {
                    // First wins: CT_GradientStop declares `color` once, so a second states nothing
                    // §6.5 defines.
                    color ??= ColorReader.Attributes(reader);
                }

                XmlSubtree.Skip(reader);
            }
        }

        if (position is not double placed)
        {
            return null;
        }

        if (placed is < 0.0 or > 1.0)
        {
            // Lexically a double but outside the range §6.5 declares, so it names no point on the
            // axis — the same treatment the unreadable arm gets, and the same code.
            report.Warn(
                ParseWarnings.UnknownEnumValue,
                WarningSeverity.Warn,
                [raw, within + StopPositionPath],
                location);
            return null;
        }

        return new StopDraft(placed, color ?? ColorAttributes.None);
    }

    /// <summary>
    /// One of <c>gradientFill</c>'s five numeric attributes, the four edges and <c>@degree</c>: the
    /// value, or <c>0</c> when it is absent or outside <c>xsd:double</c>.
    /// </summary>
    /// <remarks>
    /// <c>0</c> for an absent one is Excel's too (§6.5, measured): the gradient runs to the right, and a
    /// path begins at the cell's top left corner. An unreadable value takes W2010 through
    /// <see cref="XmlAttributes.ReadDouble"/> and then the same <c>0</c>, which is OPEN-19's
    /// established reading.
    /// </remarks>
    private static double Numeric(XmlReader reader, string attribute, ReportBuilder report, ReportLocation location, string within) =>
        XmlAttributes.ReadDouble(
            reader.GetAttribute(attribute),
            within + "gradientFill/@" + attribute,
            report,
            location) ?? 0.0;

    /// <summary>
    /// One edge of the rectangle a path begins at: a share of the cell, <c>0..1</c>. A number outside it is one
    /// Excel refuses the file for, and reads as an unreadable one does (FS-01 <b>OPEN-29 (c)</b>).
    /// </summary>
    private static double Edge(XmlReader reader, string attribute, ReportBuilder report, ReportLocation location, string within)
    {
        double edge = Numeric(reader, attribute, report, location, within);
        if (edge is >= 0.0 and <= 1.0)
        {
            return edge;
        }

        report.Warn(
            ParseWarnings.UnknownEnumValue,
            WarningSeverity.Warn,
            [reader.GetAttribute(attribute), within + "gradientFill/@" + attribute],
            location);
        return 0.0;
    }

    /// <summary>
    /// <c>patternFill/@patternType</c>: one of §6.5's nineteen spellings, or
    /// <see cref="PatternType.None"/>.
    /// </summary>
    /// <remarks>
    /// Absent → <see cref="PatternType.None"/>, which §6.5 states outright. A value outside the
    /// nineteen takes <b>W2010</b> and the same <see cref="PatternType.None"/> — OPEN-19's reading
    /// applied to the value an absent attribute takes, because §6.5 gives the attribute no other
    /// default and no other value can be inferred from a name ST_PatternType does not contain
    /// (FS-01 <b>OPEN-29</b>).
    /// </remarks>
    private static PatternType PatternTypeOf(string? value, ReportBuilder report, ReportLocation location, string within) =>
        value switch
        {
            null => PatternType.None,
            "none" => PatternType.None,
            "solid" => PatternType.Solid,
            "gray0625" => PatternType.Gray0625,
            "gray125" => PatternType.Gray125,
            "lightGray" => PatternType.LightGray,
            "mediumGray" => PatternType.MediumGray,
            "darkGray" => PatternType.DarkGray,
            "lightHorizontal" => PatternType.LightHorizontal,
            "lightVertical" => PatternType.LightVertical,
            "lightDown" => PatternType.LightDown,
            "lightUp" => PatternType.LightUp,
            "lightGrid" => PatternType.LightGrid,
            "lightTrellis" => PatternType.LightTrellis,
            "darkHorizontal" => PatternType.DarkHorizontal,
            "darkVertical" => PatternType.DarkVertical,
            "darkDown" => PatternType.DarkDown,
            "darkUp" => PatternType.DarkUp,
            "darkGrid" => PatternType.DarkGrid,
            "darkTrellis" => PatternType.DarkTrellis,
            _ => OutOfSet(value, within + PatternTypePath, report, location, PatternType.None),
        };

    /// <summary>
    /// <c>gradientFill/@type</c>: <c>linear</c> or <c>path</c>. Absent, or a value outside the two,
    /// reads as <see cref="GradientType.Linear"/> — §6.5 states the default, and the unknown case is
    /// OPEN-19's reading of it (FS-01 <b>OPEN-29</b>).
    /// </summary>
    private static GradientType GradientTypeOf(string? value, ReportBuilder report, ReportLocation location, string within) =>
        value switch
        {
            null => GradientType.Linear,
            "linear" => GradientType.Linear,
            "path" => GradientType.Path,
            _ => OutOfSet(value, within + GradientTypePath, report, location, GradientType.Linear),
        };

    /// <summary>W2010 and the attribute's default — FS-01 OPEN-19's established reading.</summary>
    private static T OutOfSet<T>(
        string value,
        string attribute,
        ReportBuilder report,
        ReportLocation location,
        T fallback)
    {
        report.Warn(ParseWarnings.UnknownEnumValue, WarningSeverity.Warn, [value, attribute], location);
        return fallback;
    }

    private static bool Ours(XmlReader reader) =>
        string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMl, StringComparison.Ordinal);
}

/// <summary>One <c>gradientFill/stop</c> as read: its position, and its colour still unresolved.</summary>
/// <param name="Position">
/// <c>@position</c>, already known to be finite and inside §6.5's <c>0..1</c> — a stop that failed
/// either test never became a draft.
/// </param>
/// <param name="Color">
/// The <c>color</c> child's attributes, or <see cref="ColorAttributes.None"/> when the stop declares
/// none. Resolving those to §6.7's text default (opaque black) is the same reading §6.5 gives an
/// omitted <c>fgColor</c>, and the one <see cref="ConditionalFormattingReader"/> already takes for a
/// CF colour: a stop's colour is a foreground, not a fill background (FS-01 <b>OPEN-29</b>).
/// </param>
internal sealed record StopDraft(double Position, ColorAttributes Color);

/// <summary>
/// One <c>fills/fill</c> record after the markup has been read and before §6.7's ladder has run
/// (FS-01 §6.5).
/// </summary>
/// <remarks>
/// The hierarchy is closed, mirroring <see cref="Fill"/>'s: a draft is the same two kinds with the
/// colours not yet resolved, so <see cref="Resolve"/> is total and there is no third state for a
/// consumer to handle.
/// </remarks>
internal abstract record FillDraft
{
    private protected FillDraft()
    {
    }

    /// <summary>
    /// What a <c>fill</c> element with no child states: <c>patternType="none"</c> over §6.5's two
    /// omitted-colour defaults, with nothing reported.
    /// </summary>
    internal static FillDraft Empty { get; } =
        new Pattern(PatternType.None, ColorAttributes.None, ColorAttributes.None, StatesType: false);

    /// <summary>
    /// Resolves the record's colours through §6.7 and records that the workbook holds it.
    /// </summary>
    /// <param name="theme">The workbook's theme, or <see langword="null"/> when the caller has none.</param>
    /// <param name="palette">The workbook's legacy palette, override already applied (§6.7.1).</param>
    /// <param name="report">The run accumulator.</param>
    /// <param name="location">Where the record was.</param>
    /// <param name="selectable">
    /// Whether some <c>cellXfs</c> or <c>cellStyleXfs</c> entry names this fill's slot — that is,
    /// whether any format the workbook declares can select it. <see langword="false"/> builds the
    /// model record and reports <b>nothing</b> about it (FS-01 <b>OPEN-29 (k)</b>).
    /// </param>
    /// <param name="colorPathPrefix">
    /// What to put in front of this record's colour paths in a W2002/W2010 message — empty for a
    /// <c>fills</c> entry, whose colours report under the constants below, and
    /// <c>dxfs/dxf[n]/fill/</c> for the <c>fill</c> child of a differential format. FS-09 §5 asks
    /// the message to name the place, and a dxf's fill is a different place from the fill table's
    /// (FS-01 §6.2).
    /// </param>
    /// <returns>The model record.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="palette"/>, <paramref name="report"/> or <paramref name="colorPathPrefix"/>
    /// is null.
    /// </exception>
    /// <remarks>
    /// <para><b>An unselectable slot reports nothing, and that is the whole of what
    /// <paramref name="selectable"/> decides.</b> Excel writes a bare, unreferenced
    /// <c>&lt;patternFill patternType="gray125"/&gt;</c> at <c>fillId</c> 1 into every workbook it
    /// authors. Reporting per <em>slot</em> would therefore say of every real workbook that it
    /// holds a pattern no page shows.</para>
    /// <para><b>The colours are resolved either way</b>, and their own W2002/W2010 still fire:
    /// §6.7's opening sentence is unconditional ("every <c>color</c> element … resolves at model
    /// build to opaque sRGB"), and a malformed <c>@rgb</c> on an unselectable fill is still a true
    /// statement about the file. What is suppressed is only the claim about how the fill is
    /// <em>painted</em>, which is the claim that would be false.</para>
    /// </remarks>
    internal abstract Fill Resolve(
        ResolvedTheme? theme,
        IndexedPalette palette,
        ReportBuilder report,
        ReportLocation location,
        string colorPathPrefix,
        bool selectable);

    /// <summary>The record as the <c>fill</c> of a differential format: what it states and no default.</summary>
    /// <param name="theme">The workbook's theme, or <see langword="null"/>.</param>
    /// <param name="palette">The workbook's legacy palette.</param>
    /// <param name="report">The run accumulator, for a colour that does not resolve.</param>
    /// <param name="location">Where the record was.</param>
    /// <param name="colorPathPrefix">As <see cref="Resolve"/> takes it.</param>
    /// <returns>The model record.</returns>
    /// <remarks>
    /// Nothing is said about how the fill is painted: that is FS-04 §6's, which knows whether a rule
    /// reaches this format at all.
    /// </remarks>
    internal abstract DxfFill ResolveDifferential(
        ResolvedTheme? theme,
        IndexedPalette palette,
        ReportBuilder report,
        ReportLocation location,
        string colorPathPrefix);

    /// <summary>A <c>patternFill</c> as read.</summary>
    /// <param name="Type"><c>@patternType</c>.</param>
    /// <param name="Foreground"><c>fgColor</c>'s attributes, or none.</param>
    /// <param name="Background"><c>bgColor</c>'s attributes, or none.</param>
    /// <param name="StatesType">Whether the attribute was there, which a differential fill asks.</param>
    internal sealed record Pattern(
        PatternType Type,
        ColorAttributes Foreground,
        ColorAttributes Background,
        bool StatesType) : FillDraft
    {
        /// <inheritdoc/>
        internal override DxfFill ResolveDifferential(
            ResolvedTheme? theme,
            IndexedPalette palette,
            ReportBuilder report,
            ReportLocation location,
            string colorPathPrefix)
        {
            var resolved = (Fill.Pattern)Resolve(theme, palette, report, location, colorPathPrefix, selectable: false);
            return new DxfFill(
                StatesType ? Type : null,
                Foreground == ColorAttributes.None ? null : resolved.Foreground,
                Background == ColorAttributes.None ? null : resolved.Background);
        }

        /// <inheritdoc/>
        /// <remarks>
        /// <para><b>Both colours are resolved, including a <c>solid</c> fill's ignored
        /// <c>bgColor</c>.</b> §6.7's opening sentence is unconditional — "every <c>color</c>
        /// element … resolves at model build to opaque sRGB" — so a themed or malformed
        /// <c>bgColor</c> is reported wherever it is written, and the model records what the file
        /// said rather than what §6.5 then paints.</para>
        /// <para><b>One occurrence for each selectable record, and two features.</b> <c>none</c> and
        /// <c>solid</c> are <c>F-STY-fills-pattern</c>; the seventeen that are drawn dot by dot are
        /// <c>F-STY-fills-pattern-exact</c>.</para>
        /// </remarks>
        internal override Fill Resolve(
            ResolvedTheme? theme,
            IndexedPalette palette,
            ReportBuilder report,
            ReportLocation location,
            string colorPathPrefix,
            bool selectable)
        {
            ArgumentNullException.ThrowIfNull(palette);
            ArgumentNullException.ThrowIfNull(report);
            ArgumentNullException.ThrowIfNull(colorPathPrefix);

            Rgba foreground = ColorReader.Read(
                Foreground,
                ColorContext.TextOrBorder,
                theme,
                palette,
                report,
                colorPathPrefix + FillReader.ForegroundColorPath,
                location);

            Rgba background = ColorReader.Read(
                Background,
                ColorContext.FillBackground,
                theme,
                palette,
                report,
                colorPathPrefix + FillReader.BackgroundColorPath,
                location);

            if (!selectable)
            {
                // No format names this slot, so nothing paints it and there is nothing to say about
                // it — not even `rendered` (OPEN-29 (k)).
                return new Fill.Pattern(Type, foreground, background);
            }

            if (Type is PatternType.None or PatternType.Solid)
            {
                report.Add(Features.F_STY_FillsPattern, FeatureStatus.Rendered, location);
            }
            else
            {
                report.Add(Features.F_STY_FillsPatternExact, FeatureStatus.Rendered, location);
            }

            return new Fill.Pattern(Type, foreground, background);
        }
    }

    /// <summary>A <c>gradientFill</c> as read.</summary>
    /// <param name="Type"><c>@type</c>.</param>
    /// <param name="Degree"><c>@degree</c>.</param>
    /// <param name="Left"><c>@left</c>.</param>
    /// <param name="Right"><c>@right</c>.</param>
    /// <param name="Top"><c>@top</c>.</param>
    /// <param name="Bottom"><c>@bottom</c>.</param>
    /// <param name="Stops">The stops that named a point on the axis, in document order.</param>
    internal sealed record Gradient(
        GradientType Type,
        double Degree,
        double Left,
        double Right,
        double Top,
        double Bottom,
        IReadOnlyList<StopDraft> Stops) : FillDraft
    {
        /// <inheritdoc/>
        internal override DxfFill ResolveDifferential(
            ResolvedTheme? theme,
            IndexedPalette palette,
            ReportBuilder report,
            ReportLocation location,
            string colorPathPrefix)
        {
            var resolved = (Fill.Gradient)Resolve(theme, palette, report, location, colorPathPrefix, selectable: false);
            return DxfFill.None with { Gradient = resolved };
        }

        /// <inheritdoc/>
        /// <remarks>
        /// Every gradient a format can select is an occurrence of <c>F-STY-fills-gradient</c>. One that a
        /// page then draws in too few bands is reported there, with <b>W2004</b>
        /// (<c>Rendlio.Layout.CellFillLayer</c>).
        /// A gradient in a slot no format can select reports nothing at all, for the reason
        /// <see cref="FillDraft.Resolve"/> gives.
        /// </remarks>
        internal override Fill Resolve(
            ResolvedTheme? theme,
            IndexedPalette palette,
            ReportBuilder report,
            ReportLocation location,
            string colorPathPrefix,
            bool selectable)
        {
            ArgumentNullException.ThrowIfNull(palette);
            ArgumentNullException.ThrowIfNull(report);
            ArgumentNullException.ThrowIfNull(colorPathPrefix);

            List<GradientStop> stops = [];
            foreach (StopDraft stop in Stops)
            {
                stops.Add(new GradientStop(
                    stop.Position,
                    ColorReader.Read(
                        stop.Color,
                        ColorContext.TextOrBorder,
                        theme,
                        palette,
                        report,
                        colorPathPrefix + FillReader.StopColorPath,
                        location)));
            }

            if (selectable)
            {
                report.Add(Features.F_STY_FillsGradient, FeatureStatus.Rendered, location);
            }

            return new Fill.Gradient(Type, Degree, Left, Right, Top, Bottom, stops);
        }
    }
}
