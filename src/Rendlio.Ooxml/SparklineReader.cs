using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// The sheet's <c>x14:sparklineGroups</c> extension, read off the streamed worksheet pass
/// (FS-01 §3) into the records FS-04 §9.2 declares.
/// </summary>
/// <remarks>
/// <para><b>A sibling of <see cref="ConditionalFormattingReader"/>, not a part of it.</b> Both read
/// an <c>ext</c> out of the same worksheet <c>extLst</c> and both belong to FS-04, but the uris
/// differ — §9.1's <c>{05C60535-…}</c> against §1's <c>{78C0D931-…}</c> — and nothing in either
/// subtree refers to the other. <see cref="SheetExtensionList"/> is what walks the list and hands
/// each <c>ext</c> to whichever reader claims its uri.</para>
/// <para><b>What this owns and what it does not.</b> The XML → <c>SparklineGroup</c> mapping is
/// FS-04 §9.1–§9.2 implemented verbatim. Everything from §9.3 on — the cached values behind
/// <c>xm:f</c>, the plot geometry, the colour ladder, the paint — is the CF module's, and so is
/// §9.6's <c>approximated</c>/<c>unsupported</c> status, which is a statement about what was
/// <em>drawn</em> and cannot be made by a parse.</para>
/// <para><b>No W25xx code is emitted here</b>, for the reason
/// <see cref="ConditionalFormattingReader"/> gives and one more: §9.6 states outright that this
/// section raises none at all, so there is no code for a call site to reach for. What a reader
/// <em>drops</em> is still an <c>F-PARSE-worksheet</c> occurrence at the moment of the decision
/// (FS-00 §3, FS-09), the cadence §1's dropped rules already use.</para>
/// <para><b>What gets dropped.</b> Only a sparkline with no host: §9.1's last bullet — an
/// <c>xm:sqref</c> that is absent, unparseable, or names more than one cell. A sparkline whose
/// <c>xm:f</c> is outside §9.1's grammar is <em>not</em> dropped, because it still has a host cell
/// to report against: <see cref="Sparkline.Source"/> is null, <see cref="Sparkline.Formula"/> keeps
/// what the file said, and §9.6 makes it <c>unsupported</c> where the drawing would have been.</para>
/// </remarks>
internal sealed class SparklineReader
{
    /// <summary>The <c>ext/@uri</c> FS-04 §9.1 gives the sparkline extension.</summary>
    /// <remarks>
    /// A different extension from <see cref="ConditionalFormattingReader.X14ConditionalFormattingUri"/>,
    /// in the same <c>extLst</c>. Read off desktop Excel's own writer
    /// (the unpublished oracle-probe record FS-04-sparklines §3), and already present in the tree
    /// as the decoy uri <c>spec/fixtures/PARSE/cf-blocks-parse</c> carries.
    /// </remarks>
    internal const string X14SparklineUri = "{05C60535-1F16-4fd2-B633-F4F36F0B64E0}";

    /// <summary>
    /// The wording for a sparkline this build had to drop. One string, because FS-09 aggregates by
    /// (feature, status) and keeps the first non-null detail — a per-site wording would make which
    /// one the report shows depend on read order.
    /// </summary>
    internal const string SparklineDroppedDetail =
        "A sparkline could not be represented and was dropped: its xm:sqref is absent, is not an "
        + "A1 reference, or names more than one cell (FS-04 §9.1), so there is no host cell to "
        + "draw it in or to report it against. The sparkline the file states is not drawn.";

    private const string GroupsElement = "sparklineGroups";
    private const string GroupElement = "sparklineGroup";
    private const string SparklinesElement = "sparklines";
    private const string SparklineElement = "sparkline";
    private const string FormulaElement = "f";
    private const string SqrefElement = "sqref";

    private readonly ReportBuilder _report;
    private readonly ResolvedTheme? _theme;
    private readonly IndexedPalette _palette;
    private readonly string _sheetName;
    private readonly List<SparklineGroup> _groups = [];

    /// <summary>Creates the reader for one sheet.</summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="theme">The workbook's theme, or <see langword="null"/> when the caller has none.</param>
    /// <param name="palette">The workbook's legacy palette (FS-01 §6.7.1).</param>
    /// <param name="sheetName">The sheet's name, for the report locations this raises.</param>
    /// <exception cref="ArgumentNullException">Any reference argument but the theme is null.</exception>
    internal SparklineReader(
        ReportBuilder report,
        ResolvedTheme? theme,
        IndexedPalette palette,
        string sheetName)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(palette);
        ArgumentNullException.ThrowIfNull(sheetName);

        _report = report;
        _theme = theme;
        _palette = palette;
        _sheetName = sheetName;
    }

    /// <summary>The groups read so far, in document order (FS-04 §9.1).</summary>
    internal IReadOnlyList<SparklineGroup> Groups => _groups;

    /// <summary>
    /// Reads one <c>ext</c> whose <c>@uri</c> is <see cref="X14SparklineUri"/>.
    /// </summary>
    /// <param name="reader">
    /// The reader, positioned on the <c>ext</c> start tag. Left on its end tag, so the streamed
    /// pass continues with the next sibling.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is null.</exception>
    internal void ReadExtension(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        var location = ReportLocation.ForSheet(_sheetName);
        XmlSubtree.Children(reader, () =>
        {
            if (!Named(reader, GroupsElement))
            {
                return false;
            }

            XmlSubtree.Children(reader, () =>
            {
                if (!Named(reader, GroupElement))
                {
                    return false;
                }

                _groups.Add(ReadGroup(reader, location));
                return true;
            });

            return true;
        });
    }

    /// <summary>One <c>x14:sparklineGroup</c> (FS-04 §9.1).</summary>
    private SparklineGroup ReadGroup(XmlReader reader, ReportLocation location)
    {
        const string path = "x14:sparklineGroup";

        // Attributes before the children: XmlText.Read and XmlSubtree.Skip both move the reader,
        // and an XmlReader's attributes go with its position.
        SparklineType type = TypeOf(reader.GetAttribute("type"), path + "/@type", location);
        double weight = XmlAttributes.ReadDouble(reader.GetAttribute("lineWeight"), path + "/@lineWeight", _report, location)
            ?? SparklineGroup.DefaultLineWeightPt;
        if (weight > SparklineGroup.MaxLineWeightPt)
        {
            _report.Warn(
                ParseWarnings.UnknownEnumValue,
                WarningSeverity.Warn,
                [reader.GetAttribute("lineWeight"), path + "/@lineWeight"],
                location);
            weight = SparklineGroup.DefaultLineWeightPt;
        }

        SparklineEmptyCells empty = EmptyCellsOf(
            reader.GetAttribute("displayEmptyCellsAs"),
            path + "/@displayEmptyCellsAs",
            location);

        bool markers = Flag(reader, "markers", path, location);
        bool high = Flag(reader, "high", path, location);
        bool low = Flag(reader, "low", path, location);
        bool first = Flag(reader, "first", path, location);
        bool last = Flag(reader, "last", path, location);
        bool negative = Flag(reader, "negative", path, location);
        bool axis = Flag(reader, "displayXAxis", path, location);

        // Read BEFORE the `||` chain below, like the seven `Flag` lines above and for a stronger
        // reason: UnreadFlag raises the W2010, so leaving it inside a short-circuit would make that
        // warning depend on which OTHER attribute the group happens to state — a group written
        // `manualMin="5" rightToLeft="yes"` would be refused with no word about the value the
        // reader could not read. A refusal says the group was not drawn; only the W2010 says which
        // attribute did it.
        bool dateAxis = UnreadFlag(reader, "dateAxis", path, location);
        bool rightToLeft = UnreadFlag(reader, "rightToLeft", path, location);

        // §9.1's four unread families, collapsed to the one bit §9.6 acts on. `individual` is the
        // default AND the reading §9.4 implements, so a group stating it by name is not unread —
        // any other spelling is, malformed included, because the engine cannot tell which axis a
        // value it does not understand asks for. UnreadFlag applies that same rule to the two
        // booleans, which is §9.1's "a value this reader cannot read counts as stated".
        bool unread = Unread(reader.GetAttribute("minAxisType"))
            || Unread(reader.GetAttribute("maxAxisType"))
            || reader.GetAttribute("manualMin") is not null
            || reader.GetAttribute("manualMax") is not null
            || dateAxis
            || rightToLeft;

        Rgba? series = null;
        Rgba? negativeColor = null;
        Rgba? axisColor = null;
        Rgba? markerColor = null;
        Rgba? firstColor = null;
        Rgba? lastColor = null;
        Rgba? highColor = null;
        Rgba? lowColor = null;
        var sparklines = new List<Sparkline>();

        XmlSubtree.Children(reader, () =>
        {
            if (!string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMlX14, StringComparison.Ordinal))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case "colorSeries": series = ReadColor(reader, path + "/x14:colorSeries", location); return true;
                case "colorNegative": negativeColor = ReadColor(reader, path + "/x14:colorNegative", location); return true;
                case "colorAxis": axisColor = ReadColor(reader, path + "/x14:colorAxis", location); return true;
                case "colorMarkers": markerColor = ReadColor(reader, path + "/x14:colorMarkers", location); return true;
                case "colorFirst": firstColor = ReadColor(reader, path + "/x14:colorFirst", location); return true;
                case "colorLast": lastColor = ReadColor(reader, path + "/x14:colorLast", location); return true;
                case "colorHigh": highColor = ReadColor(reader, path + "/x14:colorHigh", location); return true;
                case "colorLow": lowColor = ReadColor(reader, path + "/x14:colorLow", location); return true;

                case SparklinesElement:
                    ReadSparklines(reader, sparklines, location);
                    return true;

                default:
                    return false;
            }
        });

        return new SparklineGroup(
            type,
            weight,
            empty,
            markers,
            high,
            low,
            first,
            last,
            negative,
            axis,
            unread,
            new SparklineColors(
                series,
                negativeColor,
                axisColor,
                markerColor,
                firstColor,
                lastColor,
                highColor,
                lowColor),
            sparklines);
    }

    /// <summary>The group's <c>x14:sparklines</c> list.</summary>
    private void ReadSparklines(XmlReader reader, List<Sparkline> into, ReportLocation location) =>
        XmlSubtree.Children(reader, () =>
        {
            if (!Named(reader, SparklineElement))
            {
                return false;
            }

            Sparkline? sparkline = ReadSparkline(reader, location);
            if (sparkline is not null)
            {
                into.Add(sparkline);
            }

            return true;
        });

    /// <summary>
    /// One <c>x14:sparkline</c>, or <see langword="null"/> when it has no host cell to be drawn in.
    /// </summary>
    private Sparkline? ReadSparkline(XmlReader reader, ReportLocation location)
    {
        string formula = string.Empty;
        string? host = null;

        XmlSubtree.Children(reader, () =>
        {
            if (!string.Equals(reader.NamespaceURI, OoxmlNamespaces.ExcelMonikers, StringComparison.Ordinal))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case FormulaElement:
                    formula = XmlText.Read(reader);
                    return true;

                case SqrefElement:
                    host = XmlText.Read(reader);
                    return true;

                default:
                    return false;
            }
        });

        // §9.1's last bullet. The host is decided first and independently of the formula, because a
        // sparkline with no host has nowhere to be drawn and nothing to be reported against, while
        // one with no usable formula still has both.
        if (host is null
            || !A1Reference.TryParseRectangle(host.AsSpan().Trim(), out CellRange rectangle)
            || rectangle.From != rectangle.To)
        {
            _report.Add(
                Features.F_PARSE_Worksheet,
                FeatureStatus.Unsupported,
                location,
                SparklineDroppedDetail);
            return null;
        }

        SparklineFormula.Parse(formula, out string? sheet, out CellRange? source);
        return new Sparkline(rectangle.From, sheet, source, formula);
    }

    /// <summary>An optional x14 flag, defaulting to clear — §9.1: absence is the default.</summary>
    private bool Flag(XmlReader reader, string name, string path, ReportLocation location) =>
        XmlAttributes.ReadBoolean(reader.GetAttribute(name), path + "/@" + name, _report, location);

    private Rgba ReadColor(XmlReader reader, string element, ReportLocation location)
    {
        ColorAttributes attributes = ColorReader.Attributes(reader);
        XmlSubtree.Skip(reader);

        // §9.1: the eight colour children are resolved by FS-01 §6 "exactly as a CF colour is", so
        // they take the same §6.5 default context §1's CF colours take.
        return ColorReader.Read(
            attributes,
            ColorContext.TextOrBorder,
            _theme,
            _palette,
            _report,
            element,
            location);
    }

    private SparklineType TypeOf(string? value, string attribute, ReportLocation location) => value switch
    {
        // Absent means `line`, measured on both sides of Excel: its writer emits no @type for a
        // line group and its reader resolves a part stating none back to one (probe §3, §5).
        null or "line" => SparklineType.Line,
        "column" => SparklineType.Column,
        "stacked" => SparklineType.Stacked,
        _ => OutOfSet(value, attribute, location, SparklineType.Line),
    };

    private SparklineEmptyCells EmptyCellsOf(string? value, string attribute, ReportLocation location) => value switch
    {
        // `zero` and not `gap`: `zero` is the one value Excel's own writer omits, and an absent
        // attribute is what its own reader resolves to (probe §5). The `gap` Excel puts on a group
        // it authors is its UI's default, not the attribute's.
        null or "zero" => SparklineEmptyCells.Zero,
        "gap" => SparklineEmptyCells.Gap,
        "span" => SparklineEmptyCells.Span,
        _ => OutOfSet(value, attribute, location, SparklineEmptyCells.Zero),
    };

    private T OutOfSet<T>(string value, string attribute, ReportLocation location, T fallback)
    {
        // FS-01 OPEN-19's reading, the same one XmlAttributes applies: a value outside its declared
        // set is W2010 with the schema default used, not a refusal.
        _report.Warn(ParseWarnings.UnknownEnumValue, WarningSeverity.Warn, [value, attribute], location);
        return fallback;
    }

    /// <summary>Whether an axis-type attribute names something other than §9.4's `individual`.</summary>
    private static bool Unread(string? value) =>
        value is not null && !string.Equals(value, "individual", StringComparison.Ordinal);

    /// <summary>
    /// Whether one of §9.1's unread flags is stated in a way that refuses the group: switched on,
    /// or stated at all in a spelling <c>xsd:boolean</c> does not admit.
    /// </summary>
    /// <param name="reader">The reader, positioned on the <c>x14:sparklineGroup</c>.</param>
    /// <param name="name">The attribute's local name.</param>
    /// <param name="path">The element path for the W2010 message.</param>
    /// <param name="location">The sheet the group was read from.</param>
    /// <returns><see langword="true"/> when §9.6 must refuse the group over this attribute.</returns>
    /// <remarks>
    /// The same reading <see cref="Unread"/> takes for the axis types, and for its reason: the
    /// engine cannot tell whether a value it does not understand asks for the behaviour §9.1 does
    /// not implement, so <c>&lt;x14:sparklineGroup rightToLeft="yes"&gt;</c> is `unsupported` rather
    /// than a sparkline drawn left-to-right against a direction the file states — the one outcome
    /// Opens 36 and 37's fallbacks exist to prevent. A flag stated <b>off</b> costs nothing and an
    /// <b>absent</b> one is not a statement at all; both leave the group drawable. A malformed one
    /// is W2010 on top, raised by the same helper every other attribute here reads through, which
    /// is why this asks <see cref="XmlAttributes.ReadOptionalBoolean"/> rather than matching the
    /// two on-spellings itself.
    /// </remarks>
    private bool UnreadFlag(XmlReader reader, string name, string path, ReportLocation location) =>
        reader.GetAttribute(name) is { } value
        && XmlAttributes.ReadOptionalBoolean(value, path + "/@" + name, _report, location) is not false;

    private static bool Named(XmlReader reader, string localName) =>
        string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMlX14, StringComparison.Ordinal)
        && string.Equals(reader.LocalName, localName, StringComparison.Ordinal);
}
