using System.Globalization;
using System.Text;
using System.Xml;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Ooxml;

/// <summary>
/// The <c>conditionalFormatting</c> blocks and the sheet's x14 conditional-formatting extension,
/// read off the streamed worksheet pass (FS-01 §3) into the records FS-04 §2 declares.
/// </summary>
/// <remarks>
/// <para><b>What this owns and what it does not.</b> The XML → <c>CfBlock</c>/<c>CfRule</c>
/// mapping is FS-04 §1–§2 implemented verbatim, and it lives here because a single streamed
/// forward pass cannot hand a raw subtree across a module boundary. Everything from FS-04 §3
/// onward — collecting rules across blocks, the ascending priority sort, <c>stopIfTrue</c>,
/// range statistics, matching, dxf composition and paint — belongs to the CF module, as does
/// §1's twin key (both halves of which this reader records: <see cref="CfRule.TwinId"/> and
/// <see cref="CfRuleExtension.Id"/>) and its rule that "the x14 attributes it <em>states</em>
/// override the classic ones". So this reader records document order and never sorts, and it
/// parses the x14 side into a parallel <see cref="CfRuleExtension"/> carrier that it never
/// merges.</para>
/// <para><b>No W25xx code is emitted here.</b> FS-04 owns that range, and every one of its codes
/// is a statement about evaluation — an operand that is not a literal, a cfvo that will not
/// resolve, a missing dxf, an unknown icon set. Faithful model building is not a deviation and
/// reports nothing at all. Two things are: an attribute value outside its declared set, which is
/// FS-01's own W2010 (OPEN-19's reading, through <see cref="XmlAttributes"/>), and content this
/// reader had to <em>drop</em>, which is a <c>F-PARSE-worksheet</c> occurrence at the moment of
/// the decision (FS-00 §3, FS-09).</para>
/// <para><b>What gets dropped.</b> Only what cannot be constructed: a <c>cfRule</c> with no
/// usable <c>@type</c> or <c>@priority</c>, a <c>dataBar</c> missing one of the two <c>cfvo</c>
/// or its colour, and a block whose <c>@sqref</c> addresses nothing. A <c>colorScale</c> with a
/// cfvo/colour count outside §1's 2–3 is <em>not</em> dropped: <see cref="ColorScaleSpec"/>
/// holds lists, so the markup round-trips and §5.8 — which reads <c>m</c> off the count — keeps
/// the decision. The same line puts operand arity and icon-set cfvo counts on FS-04's side.</para>
/// <para><b>Bounding.</b> No cfRule cap is enforced here. FS-04 §8's caps are evaluation caps
/// (its W2512), and the parse is already bounded by FS-12 §3's per-entry decompressed-byte limit
/// — a <c>cfRule</c> cannot be written in fewer bytes than it costs to hold — so a second,
/// FS-less limit would be an invention.</para>
/// </remarks>
internal sealed class ConditionalFormattingReader
{
    /// <summary>The <c>ext/@uri</c> FS-04 §1 gives the x14 conditional-formatting extension.</summary>
    internal const string X14ConditionalFormattingUri = "{78C0D931-6437-407d-A8EE-F0AAD7539E65}";

    /// <summary>
    /// The <c>ext/@uri</c> FS-04 §1 gives the classic half of the twin key —
    /// <c>cfRule/extLst/ext[@uri=…]/x14:id</c>, which reaches <see cref="CfRule.TwinId"/>.
    /// </summary>
    internal const string ClassicTwinIdUri = "{B025F937-C7B1-47D3-B67F-A62EFF666E3E}";

    /// <summary>FS-04 §1's default for <c>iconSet/@iconSet</c>.</summary>
    internal const string DefaultIconSet = "3TrafficLights1";

    /// <summary>FS-04 §1's default for <c>dataBar/@minLength</c>.</summary>
    internal const int DefaultDataBarMinLength = 10;

    /// <summary>FS-04 §1's default for <c>dataBar/@maxLength</c>.</summary>
    internal const int DefaultDataBarMaxLength = 90;

    /// <summary>
    /// The wording for a CF range that names no addressable cells. Its own status: §4.2's range
    /// admits nothing outside it in any workbook, so nothing that would have printed was lost.
    /// </summary>
    internal const string RangeNotAddressableDetail =
        "A conditionalFormatting @sqref or xm:sqref token does not name an addressable A1 range "
        + "(FS-01 §4.2), so that range was dropped. No workbook can address it, so no formatting "
        + "that would have printed was lost.";

    /// <summary>
    /// The wording for CF markup this build had to drop. One string, because FS-09 aggregates by
    /// (feature, status) and keeps the first non-null detail — a per-site wording would make
    /// which one the report shows depend on read order.
    /// </summary>
    internal const string RuleDroppedDetail =
        "A conditional-formatting rule or block could not be represented and was dropped: a "
        + "cfRule with no @type in ST_CfType or no positive @priority (FS-04 §1 makes both "
        + "required), a dataBar missing one of its two cfvo or its colour, or a "
        + "conditionalFormatting block whose @sqref addresses no cells. Formatting the file "
        + "states is therefore not applied.";

    private const string SpreadsheetMl = OoxmlNamespaces.SpreadsheetMl;

    private const string ConditionalFormattingElement = "conditionalFormatting";
    private const string RuleElement = "cfRule";
    private const string FormulaElement = "formula";
    private const string ColorScaleElement = "colorScale";
    private const string DataBarElement = "dataBar";
    private const string IconSetElement = "iconSet";
    private const string IconSetAttribute = "iconSet";
    private const string ValueObjectElement = "cfvo";
    private const string ColorElement = "color";
    private const string ExtensionListElement = "extLst";
    private const string ExtensionElement = "ext";
    private const string IdElement = "id";
    private const string UriAttribute = "uri";

    private const string ConditionalFormattingsElement = "conditionalFormattings";
    private const string BorderColorElement = "borderColor";
    private const string NegativeFillColorElement = "negativeFillColor";
    private const string NegativeBorderColorElement = "negativeBorderColor";
    private const string AxisColorElement = "axisColor";
    private const string SqrefElement = "sqref";

    private readonly ReportBuilder _report;
    private readonly ResolvedTheme? _theme;
    private readonly IndexedPalette _palette;
    private readonly string _sheetName;
    private readonly List<CfBlock> _blocks = [];
    private readonly List<CfRuleExtension> _extensions = [];

    /// <summary>Creates the reader for one sheet.</summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="theme">
    /// The workbook's theme, or <see langword="null"/> when the package holds none — the
    /// <c>@theme</c> half of FS-01 §6.7's ladder.
    /// </param>
    /// <param name="palette">The workbook's legacy palette (FS-01 §6.7.1).</param>
    /// <param name="sheetName">The sheet's name, for the report locations this raises.</param>
    /// <exception cref="ArgumentNullException"><paramref name="report"/> or <paramref name="palette"/> is null.</exception>
    internal ConditionalFormattingReader(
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

    /// <summary>The blocks read so far, in document order (FS-01 §4.1).</summary>
    internal IReadOnlyList<CfBlock> Blocks => _blocks;

    /// <summary>The x14 carrier entries read so far, in document order (FS-04 §1).</summary>
    internal IReadOnlyList<CfRuleExtension> Extensions => _extensions;

    /// <summary>
    /// Reads one <c>conditionalFormatting</c> block (FS-04 §1).
    /// </summary>
    /// <param name="reader">
    /// The reader, positioned on the element's start tag. Left on its end tag, so the streamed
    /// pass continues with the next sibling.
    /// </param>
    internal void ReadBlock(XmlReader reader)
    {
        var location = ReportLocation.ForSheet(_sheetName);

        // Attributes before the children: XmlText.Read and XmlSubtree.Skip both move the reader,
        // and an XmlReader's attributes go with its position.
        List<CellRange> ranges = ReadSqref(reader.GetAttribute(SqrefElement), location);
        bool pivot = XmlAttributes.ReadBoolean(
            reader.GetAttribute("pivot"),
            ConditionalFormattingElement + "/@pivot",
            _report,
            location);

        var rules = new List<CfRule>();
        Children(reader, () =>
        {
            if (!Named(reader, SpreadsheetMl, RuleElement))
            {
                return false;
            }

            if (ReadRule(reader, ranges, location) is CfRule rule)
            {
                rules.Add(rule);
            }

            return true;
        });

        if (ranges.Count == 0)
        {
            // §3 step 1 attaches "each rule's range union", and a block with no union contributes
            // rules that can never match any cell. Reported only when there was a rule to lose:
            // §7's status policy makes lost formatting `unsupported` (exit 2), and an empty
            // `conditionalFormatting` element — which a producer or an mc:Fallback can leave
            // behind — loses nothing, so calling it unsupported would fail a clean file.
            if (rules.Count > 0)
            {
                Dropped(location);
            }

            return;
        }

        _blocks.Add(new CfBlock(ranges, rules, pivot));
    }

    /// <summary>
    /// Reads the sheet's <c>extLst</c>, keeping only FS-04 §1's x14 conditional-formatting
    /// extension (FS-01 §3: "x14 conditional formatting detected and handed to CF module").
    /// </summary>
    /// <param name="reader">
    /// The reader, positioned on the <c>extLst</c> start tag. Left on its end tag.
    /// </param>
    internal void ReadExtensionList(XmlReader reader)
    {
        var location = ReportLocation.ForSheet(_sheetName);
        Children(reader, () =>
        {
            // The uri is a GUID in registry format, whose hex digits are case-insensitive
            // (RFC 4122 §3), so matching ordinal-exact against §1's one spelling would refuse a
            // producer that wrote the same GUID in another case. Every other ext — and there are
            // several in ordinary Excel output — is consumed untouched.
            if (!Named(reader, SpreadsheetMl, ExtensionElement)
                || !string.Equals(
                    reader.GetAttribute(UriAttribute),
                    X14ConditionalFormattingUri,
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            Children(reader, () =>
            {
                if (!Named(reader, OoxmlNamespaces.SpreadsheetMlX14, ConditionalFormattingsElement))
                {
                    return false;
                }

                Children(reader, () =>
                {
                    if (!Named(reader, OoxmlNamespaces.SpreadsheetMlX14, ConditionalFormattingElement))
                    {
                        return false;
                    }

                    ReadExtensionBlock(reader, location);
                    return true;
                });

                return true;
            });

            return true;
        });
    }

    /// <summary>
    /// One <c>x14:conditionalFormatting</c>: its <c>x14:cfRule</c> children and the
    /// <c>xm:sqref</c> sibling that keys them (FS-04 §1).
    /// </summary>
    /// <remarks>
    /// The two are collected and combined afterwards because <c>xm:sqref</c> follows the rules in
    /// document order, so a rule's own key is not known while the rule is being read.
    /// </remarks>
    private void ReadExtensionBlock(XmlReader reader, ReportLocation location)
    {
        var pending = new List<CfRuleExtension>();
        List<CellRange> ranges = [];

        Children(reader, () =>
        {
            if (Named(reader, OoxmlNamespaces.SpreadsheetMlX14, RuleElement))
            {
                pending.Add(ReadExtensionRule(reader, location));
                return true;
            }

            if (Named(reader, OoxmlNamespaces.ExcelMonikers, SqrefElement))
            {
                ranges = ReadSqref(XmlText.Read(reader), location);
                return true;
            }

            return false;
        });

        foreach (CfRuleExtension entry in pending)
        {
            _extensions.Add(entry with { Ranges = ranges });
        }
    }

    /// <summary>One <c>x14:cfRule</c> (FS-04 §1's x14 read list).</summary>
    private CfRuleExtension ReadExtensionRule(XmlReader reader, ReportLocation location)
    {
        string? id = reader.GetAttribute("id");
        CfRuleType? type = RuleTypeOf(reader.GetAttribute("type"), "x14:cfRule/@type", location);

        CfDataBarExtension? bar = null;
        bool unread = false;
        Children(reader, () =>
        {
            if (!Named(reader, OoxmlNamespaces.SpreadsheetMlX14, DataBarElement))
            {
                // §1 reads exactly one x14 child. "Any other x14-only rule content" — an
                // x14:iconSet, an x14:colorScale, an x14:cfIcon list — is detected for FS-04's
                // W2507/W2501 and nothing is emitted here.
                unread = true;
                return false;
            }

            bar = ReadExtensionDataBar(reader, location, ref unread);
            return true;
        });

        return new CfRuleExtension(id, type, [], bar, unread);
    }

    private CfDataBarExtension ReadExtensionDataBar(XmlReader reader, ReportLocation location, ref bool unread)
    {
        const string path = "x14:dataBar";

        int? minLength = XmlAttributes.ReadIndex(
            reader.GetAttribute("minLength"),
            path + "/@minLength",
            _report,
            location);
        int? maxLength = XmlAttributes.ReadIndex(
            reader.GetAttribute("maxLength"),
            path + "/@maxLength",
            _report,
            location);
        // Five of the six flags are read *optionally* — an absent attribute is null and not the x14
        // schema default. FS-04 §1's twin merge is keyed on which attributes the element states
        // ("an attribute the x14 element omits overrides nothing") and its no-twin column for two
        // of these is not the x14 default, so a default written in here would be a value the file
        // never stated and the merge could not tell from one it did. See CfDataBarExtension.
        bool? border = XmlAttributes.ReadOptionalBoolean(
            reader.GetAttribute("border"),
            path + "/@border",
            _report,
            location);
        bool? gradient = XmlAttributes.ReadOptionalBoolean(
            reader.GetAttribute("gradient"),
            path + "/@gradient",
            _report,
            location);
        DataBarDirection? direction = DirectionOf(reader.GetAttribute("direction"), path + "/@direction", location);
        DataBarAxisPosition? axis = AxisPositionOf(
            reader.GetAttribute("axisPosition"),
            path + "/@axisPosition",
            location);
        bool? negativeFillSame = XmlAttributes.ReadOptionalBoolean(
            reader.GetAttribute("negativeBarColorSameAsPositive"),
            path + "/@negativeBarColorSameAsPositive",
            _report,
            location);
        bool negativeBorderSame = XmlAttributes.ReadBoolean(
            reader.GetAttribute("negativeBarBorderColorSameAsPositive"),
            path + "/@negativeBarBorderColorSameAsPositive",
            _report,
            location,
            fallback: true);

        var cfvos = new List<Cfvo>();
        Rgba? borderColor = null;
        Rgba? negativeFill = null;
        Rgba? negativeBorder = null;
        Rgba? axisColor = null;
        bool sawUnread = false;

        Children(reader, () =>
        {
            if (!string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMlX14, StringComparison.Ordinal))
            {
                sawUnread = true;
                return false;
            }

            switch (reader.LocalName)
            {
                case ValueObjectElement:
                    cfvos.Add(ReadValueObject(reader, "x14:cfvo", location, ref sawUnread));
                    return true;

                case BorderColorElement:
                    borderColor = ReadColor(reader, path + "/x14:borderColor", location);
                    return true;

                case NegativeFillColorElement:
                    negativeFill = ReadColor(reader, path + "/x14:negativeFillColor", location);
                    return true;

                case NegativeBorderColorElement:
                    negativeBorder = ReadColor(reader, path + "/x14:negativeBorderColor", location);
                    return true;

                case AxisColorElement:
                    axisColor = ReadColor(reader, path + "/x14:axisColor", location);
                    return true;

                default:
                    sawUnread = true;
                    return false;
            }
        });

        unread = unread || sawUnread;
        return new CfDataBarExtension(
            minLength,
            maxLength,
            border,
            gradient,
            direction,
            axis,
            negativeFillSame,
            negativeBorderSame,
            borderColor,
            negativeFill,
            negativeBorder,
            axisColor,
            cfvos);
    }

    /// <summary>One <c>cfRule</c>, or <see langword="null"/> when it cannot be represented.</summary>
    private CfRule? ReadRule(XmlReader reader, IReadOnlyList<CellRange> ranges, ReportLocation location)
    {
        const string path = RuleElement;

        CfRuleType? type = RuleTypeOf(reader.GetAttribute("type"), path + "/@type", location);
        int? priority = XmlAttributes.ReadIndex(
            reader.GetAttribute("priority"),
            path + "/@priority",
            _report,
            location);
        int? dxfId = XmlAttributes.ReadIndex(reader.GetAttribute("dxfId"), path + "/@dxfId", _report, location);
        bool stopIfTrue = XmlAttributes.ReadBoolean(
            reader.GetAttribute("stopIfTrue"),
            path + "/@stopIfTrue",
            _report,
            location);
        CfOperator? comparison = OperatorOf(reader.GetAttribute("operator"), path + "/@operator", location);
        string? text = reader.GetAttribute("text");
        TimePeriod? period = TimePeriodOf(reader.GetAttribute("timePeriod"), path + "/@timePeriod", location);
        int? rank = XmlAttributes.ReadIndex(reader.GetAttribute("rank"), path + "/@rank", _report, location);
        bool percent = XmlAttributes.ReadBoolean(
            reader.GetAttribute("percent"),
            path + "/@percent",
            _report,
            location);
        bool bottom = XmlAttributes.ReadBoolean(reader.GetAttribute("bottom"), path + "/@bottom", _report, location);
        bool aboveAverage = XmlAttributes.ReadBoolean(
            reader.GetAttribute("aboveAverage"),
            path + "/@aboveAverage",
            _report,
            location,
            fallback: true);
        bool equalAverage = XmlAttributes.ReadBoolean(
            reader.GetAttribute("equalAverage"),
            path + "/@equalAverage",
            _report,
            location);
        int? stdDev = XmlAttributes.ReadIndex(reader.GetAttribute("stdDev"), path + "/@stdDev", _report, location);

        var operands = new List<CfOperand>();
        ColorScaleSpec? colorScale = null;
        DataBarSpec? dataBar = null;
        IconSetSpec? iconSet = null;
        string? twinId = null;
        bool barIncomplete = false;

        Children(reader, () =>
        {
            if (!string.Equals(reader.NamespaceURI, SpreadsheetMl, StringComparison.Ordinal))
            {
                return false;
            }

            switch (reader.LocalName)
            {
                case FormulaElement:
                    // §5.1's operand grammar, applied to every rule type. §2's comment scopes who
                    // *reads* Operands to cellIs and §5 ignores them elsewhere, but discarding
                    // them at parse would also discard an `expression` rule's formula — which §5
                    // pointedly does not call ignorable and which M4's recalc needs.
                    operands.Add(ReadOperand(reader));
                    return true;

                case ColorScaleElement:
                    colorScale = ReadColorScale(reader, location);
                    return true;

                case DataBarElement:
                    dataBar = ReadDataBar(reader, location, out barIncomplete);
                    return true;

                case IconSetElement:
                    iconSet = ReadIconSet(reader, location);
                    return true;

                case ExtensionListElement:
                    // Where a producer keeps the classic side of §1's twin key. Read for its
                    // {B025F937-…} ext only; every other ext under it is consumed unread, the way
                    // anything else a producer adds to a cfRule is. Document order fills the slot,
                    // the tie-break §1 already applies to a duplicate @priority.
                    ReadTwinId(reader, ref twinId);
                    return true;

                default:
                    return false;
            }
        });

        // §1 makes @type and @priority required, and neither has a stated fallback: a rule with
        // no type has no semantics and one with no positive priority has no place in §3 step 2's
        // sort. Dropped and reported, which is FS-01 OPEN-20's reading of schema-invalid markup
        // — not repaired with a value the file never wrote.
        if (type is not CfRuleType kind || priority is not > 0 || barIncomplete)
        {
            Dropped(location);
            return null;
        }

        return new CfRule(
            priority.Value,
            kind,
            stopIfTrue,
            dxfId,
            ranges,
            comparison,
            text,
            period,
            rank,
            percent,
            bottom,
            aboveAverage,
            equalAverage,
            stdDev,
            operands,
            colorScale,
            dataBar,
            iconSet,
            twinId);
    }

    /// <summary>
    /// The classic half of FS-04 §1's twin key — the <c>x14:id</c> under this <c>extLst</c>'s
    /// <c>{B025F937-…}</c> <c>ext</c> — into <paramref name="twinId"/> when that slot is still
    /// empty and the list holds one.
    /// </summary>
    /// <param name="reader">
    /// The reader, positioned on a <c>cfRule</c>'s <c>extLst</c> start tag. Left on its end tag.
    /// </param>
    /// <param name="twinId">The rule's <c>TwinId</c> so far.</param>
    /// <remarks>
    /// The <c>extLst</c> is walked whether or not the slot is already filled, because a claiming
    /// visitor owes <see cref="Children"/> the child's end tag — a second <c>extLst</c> left
    /// unconsumed would have its own children read as the rule's.
    /// </remarks>
    private static void ReadTwinId(XmlReader reader, ref string? twinId)
    {
        string? id = null;

        Children(reader, () =>
        {
            // Matched ordinal-case-insensitively for the same reason ReadExtensionList matches
            // the x14 CF uri that way: a uri in registry GUID format has case-insensitive hex
            // digits (RFC 4122 §3), so an ordinal-exact test against §1's one spelling would drop
            // a producer that wrote another case — and here that would silently cost the rule the
            // half of its twin key that separates it from its siblings.
            if (!Named(reader, SpreadsheetMl, ExtensionElement)
                || !string.Equals(
                    reader.GetAttribute(UriAttribute),
                    ClassicTwinIdUri,
                    StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            Children(reader, () =>
            {
                if (!Named(reader, OoxmlNamespaces.SpreadsheetMlX14, IdElement))
                {
                    return false;
                }

                // Verbatim, not normalised: §1 compares it to an x14:cfRule/@id as an ASCII
                // case-insensitive string, and `@id` itself arrives here exactly as written — so
                // trimming or re-casing one side only would decide the match in the wrong module.
                string text = XmlText.Read(reader);
                id ??= text;
                return true;
            });

            return true;
        });

        twinId ??= id;
    }

    /// <summary>A <c>colorScale</c> child: cfvos and colours, both in document order (§1, §5.8).</summary>
    private ColorScaleSpec ReadColorScale(XmlReader reader, ReportLocation location)
    {
        var cfvos = new List<Cfvo>();
        var colors = new List<Rgba>();
        bool ignored = false;

        Children(reader, () => Named(reader, SpreadsheetMl, ValueObjectElement)
            ? Keep(() => cfvos.Add(ReadValueObject(reader, ColorScaleElement + "/cfvo", location, ref ignored)))
            : Named(reader, SpreadsheetMl, ColorElement)
                && Keep(() => colors.Add(ReadColor(reader, ColorScaleElement + "/color", location))));

        return new ColorScaleSpec(cfvos, colors);
    }

    /// <summary>
    /// A <c>dataBar</c> child (§1). <paramref name="incomplete"/> is set when the element does not
    /// carry the two <c>cfvo</c> and the colour <see cref="DataBarSpec"/> needs, which is the one
    /// dataBar shape this reader cannot represent.
    /// </summary>
    private DataBarSpec? ReadDataBar(XmlReader reader, ReportLocation location, out bool incomplete)
    {
        const string path = DataBarElement;

        int minLength = XmlAttributes.ReadIndex(
            reader.GetAttribute("minLength"),
            path + "/@minLength",
            _report,
            location) ?? DefaultDataBarMinLength;
        int maxLength = XmlAttributes.ReadIndex(
            reader.GetAttribute("maxLength"),
            path + "/@maxLength",
            _report,
            location) ?? DefaultDataBarMaxLength;
        bool showValue = XmlAttributes.ReadBoolean(
            reader.GetAttribute("showValue"),
            path + "/@showValue",
            _report,
            location,
            fallback: true);

        var cfvos = new List<Cfvo>();
        var colors = new List<Rgba>();
        bool ignored = false;

        Children(reader, () => Named(reader, SpreadsheetMl, ValueObjectElement)
            ? Keep(() => cfvos.Add(ReadValueObject(reader, path + "/cfvo", location, ref ignored)))
            : Named(reader, SpreadsheetMl, ColorElement)
                && Keep(() => colors.Add(ReadColor(reader, path + "/color", location))));

        // §1: "2 cfvo + 1 color". Counted rather than taken from the front, so a second colour is
        // a reported drop and not a value quietly ignored.
        if (cfvos.Count != 2 || colors.Count != 1)
        {
            incomplete = true;
            return null;
        }

        incomplete = false;

        // The ten members below have no classic source: §1 states their defaults only on the x14
        // element, so a classic dataBar with no twin has no stated rule there (FS-04 Open 9).
        // Five of them — @gradient, @border, @direction, @axisPosition and
        // @negativeBarColorSameAsPositive — now come from §1's *classic* default column, measured
        // on the oracle rig (Open 9, resolved; docs/internal/oracle-probes/FS-04-open-9.md). Two
        // of those five are NOT the x14 default: Excel applies neither `axisPosition=automatic`
        // nor `negativeBarColorSameAsPositive=0` to a twinless element, and taking those would
        // draw an axis line and paint negative bars sRGB(255,0,0) where Excel paints plain
        // leading-edge bars in the positive colour.
        //
        // The other five — the four colours and NegativeBorderSameAsPositive — the probe did not
        // measure (§5.9's negative outline is Open 10, which came after it), so for them the x14
        // defaults remain the only values the spec states anywhere. One defaults to 1 rather than
        // 0: §1's twin-merge bullet makes NegativeBorderSameAsPositive "the twin's
        // @negativeBarBorderColorSameAsPositive when there is a twin and that attribute's own
        // default 1 when there is not", so `default` would be wrong for it where it is right for
        // the rest.
        //
        // Nothing is lost when a twin exists — the x14 side stays unmerged, so §1's override still
        // runs — and the three classic values above are never touched by x14's own 0/100/1
        // defaults, which would destroy what this element states.
        return new DataBarSpec(
            cfvos[0],
            cfvos[1],
            colors[0],
            minLength,
            maxLength,
            showValue,
            Gradient: true,
            Border: false,

            // Unset, not materialised: the file states none of the four, and §5.9 derives the
            // effective colour from the flags. Excel's object model does report a concrete colour
            // for each, but only as an echo of the flag it resolved.
            BorderColor: null,
            NegativeFill: null,
            NegativeBorderColor: null,
            AxisColor: null,
            DataBarDirection.Context,
            DataBarAxisPosition.None,
            NegativeSameAsPositive: true,
            NegativeBorderSameAsPositive: true);
    }

    /// <summary>An <c>iconSet</c> child (§1). <c>@percent</c> is ignored: cfvo types decide (§1).</summary>
    private IconSetSpec ReadIconSet(XmlReader reader, ReportLocation location)
    {
        const string path = IconSetElement;

        string setName = reader.GetAttribute(IconSetAttribute) ?? DefaultIconSet;
        bool showValue = XmlAttributes.ReadBoolean(
            reader.GetAttribute("showValue"),
            path + "/@showValue",
            _report,
            location,
            fallback: true);
        bool reverse = XmlAttributes.ReadBoolean(
            reader.GetAttribute("reverse"),
            path + "/@reverse",
            _report,
            location);

        var cfvos = new List<Cfvo>();
        bool ignored = false;
        Children(reader, () => Named(reader, SpreadsheetMl, ValueObjectElement)
            && Keep(() => cfvos.Add(ReadValueObject(reader, path + "/cfvo", location, ref ignored))));

        return new IconSetSpec(setName, cfvos, showValue, reverse);
    }

    /// <summary>
    /// One <c>cfvo</c> or <c>x14:cfvo</c> (§1, §4). <paramref name="unread"/> is set when the
    /// element carries an <c>xm:f</c> — a formula whose text this record cannot hold, which §1
    /// sends to FS-04's W2501 rather than to a guess.
    /// </summary>
    private Cfvo ReadValueObject(XmlReader reader, string path, ReportLocation location, ref bool unread)
    {
        CfvoType type = ValueObjectTypeOf(reader.GetAttribute("type"), path + "/@type", location);
        string? rawValue = reader.GetAttribute("val");
        bool gte = XmlAttributes.ReadBoolean(
            reader.GetAttribute("gte"),
            path + "/@gte",
            _report,
            location,
            fallback: true);

        bool sawFormula = false;
        Children(reader, () =>
        {
            sawFormula = sawFormula || Named(reader, OoxmlNamespaces.ExcelMonikers, "f");
            return false;
        });

        unread = unread || sawFormula;

        // §2: "Val=null for min/max/autoMin/autoMax". For the other four a null means the element
        // stated no number this reader could use, which §4 splits by type — W2501 for a formula
        // that is not a bare numeric literal, W2505 for the rest. Both are FS-04's to raise.
        double? value = type switch
        {
            CfvoType.Min or CfvoType.Max or CfvoType.AutoMin or CfvoType.AutoMax => null,
            _ => NumberOf(rawValue),
        };

        return new Cfvo(type, value, gte);
    }

    /// <summary>
    /// One <c>formula</c> child, classified against FS-04 §5.1's operand grammar.
    /// </summary>
    /// <remarks>
    /// <para>Anything the grammar does not admit — a function call, arithmetic, or a
    /// sheet-qualified reference, which <see cref="CellRef"/> cannot hold and which §5.1 puts out
    /// of scope at M1 (FS-04 Open 10 (b), resolved) — comes back as
    /// <see cref="CfOperandKind.Expression"/> with the text verbatim, which is what §5.1's W2501
    /// quotes. It coerces nothing: dropping a sheet name to make the reference fit would silently
    /// retarget it at this sheet's own cell.</para>
    /// <para><b>A <c>cellref</c> keeps its <c>$</c> markers</b>, unlike every other reference this
    /// reader parses. §5.1 shifts an operand's row/column parts by the evaluated cell's Δ from the
    /// rule's anchor and holds the <c>$</c>-marked parts fixed, so absoluteness decides whether the
    /// reference moves — which is why FS-01 §4.2's blanket "accepted and discarded" was amended in
    /// the same change and why this is the one call site taking
    /// <see cref="A1Reference"/>'s five-out overload.</para>
    /// </remarks>
    private static CfOperand ReadOperand(XmlReader reader)
    {
        string formula = XmlText.Read(reader);
        ReadOnlySpan<char> token = formula.AsSpan().Trim();

        if (Number(token) is double number)
        {
            return new CfOperand(CfOperandKind.Number, number, null, null, null, false, false);
        }

        if (TryReadStringLiteral(token, out string? literal))
        {
            return new CfOperand(CfOperandKind.Text, null, literal, null, null, false, false);
        }

        if (token.Equals("TRUE", StringComparison.OrdinalIgnoreCase))
        {
            return new CfOperand(CfOperandKind.Boolean, null, null, true, null, false, false);
        }

        if (token.Equals("FALSE", StringComparison.OrdinalIgnoreCase))
        {
            return new CfOperand(CfOperandKind.Boolean, null, null, false, null, false, false);
        }

        return A1Reference.TryParse(token, out int column, out int row, out bool columnAbsolute, out bool rowAbsolute)
            == A1TokenKind.Cell
                ? new CfOperand(
                    CfOperandKind.Reference,
                    null,
                    null,
                    null,
                    new CellRef(row, column),
                    columnAbsolute,
                    rowAbsolute)
                : new CfOperand(CfOperandKind.Expression, null, formula, null, null, false, false);
    }

    /// <summary>
    /// §5.1's <c>string</c> production: a double-quoted literal in which <c>""</c> escapes one
    /// quote.
    /// </summary>
    private static bool TryReadStringLiteral(ReadOnlySpan<char> token, out string? literal)
    {
        literal = null;
        if (token.Length < 2 || token[0] != '"' || token[^1] != '"')
        {
            return false;
        }

        var text = new StringBuilder(token.Length - 2);
        for (int index = 1; index < token.Length - 1; index++)
        {
            if (token[index] != '"')
            {
                text.Append(token[index]);
                continue;
            }

            // An unescaped quote inside the literal ends it early, so the token as a whole is not
            // one string — which the grammar refuses rather than repairs.
            if (index + 1 >= token.Length - 1 || token[index + 1] != '"')
            {
                return false;
            }

            text.Append('"');
            index++;
        }

        literal = text.ToString();
        return true;
    }

    /// <summary>
    /// §5.1's <c>number</c> production, read in the invariant culture:
    /// <c>['-'] digits ['.' digits] [('E'|'e') ['+'|'-'] digits]</c>.
    /// </summary>
    /// <remarks>
    /// The production is narrower than <see cref="NumberStyles.Float"/>, which also admits a
    /// leading <c>+</c>, surrounding whitespace and the invariant culture's <c>NaN</c> /
    /// <c>Infinity</c> spellings. It is walked by hand so that a token outside it is refused
    /// rather than accepted as a number the file did not write — and so a value that overflows
    /// the type, which <see cref="double.TryParse(string?, NumberStyles, IFormatProvider?, out double)"/>
    /// returns as ±∞ since .NET Core 3.0, is refused too.
    /// </remarks>
    private static double? Number(ReadOnlySpan<char> token)
    {
        if (!Matches(token))
        {
            return null;
        }

        return double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            && double.IsFinite(value)
            ? value
            : null;
    }

    private static double? NumberOf(string? value) => value is null ? null : Number(value.AsSpan().Trim());

    private static bool Matches(ReadOnlySpan<char> token)
    {
        int index = 0;
        if (index < token.Length && token[index] == '-')
        {
            index++;
        }

        if (!Digits(token, ref index))
        {
            return false;
        }

        if (index < token.Length && token[index] == '.')
        {
            index++;
            if (!Digits(token, ref index))
            {
                return false;
            }
        }

        if (index < token.Length && (token[index] == 'E' || token[index] == 'e'))
        {
            index++;
            if (index < token.Length && (token[index] == '+' || token[index] == '-'))
            {
                index++;
            }

            if (!Digits(token, ref index))
            {
                return false;
            }
        }

        return index == token.Length;
    }

    private static bool Digits(ReadOnlySpan<char> token, ref int index)
    {
        int start = index;
        while (index < token.Length && token[index] is >= '0' and <= '9')
        {
            index++;
        }

        return index > start;
    }

    /// <summary>
    /// FS-04 §1's <c>@sqref</c>: a whitespace-separated list of A1 ranges, in document order.
    /// </summary>
    /// <remarks>
    /// §1's "A1 ranges": a cell (<c>A1</c>), a rectangle (<c>A1:B10</c>), and the two whole-band
    /// forms <c>A:C</c> and <c>1:3</c>, expanded per FS-01 §4.6 — see <see cref="TryReadRange"/>.
    /// A token that is none of those names no cell at all, and is reported rather than repaired.
    /// <para><c>$</c> markers are accepted and <b>discarded here</b>, which is FS-01 §4.2's rule
    /// for a reference naming a <em>fixed area</em>: a range does not move, so <c>$A$1:$B$3</c> and
    /// <c>A1:B3</c> are the same set of cells. The markers are kept only on the one reference §4.2
    /// calls <em>shifted</em> — FS-04 §5.1's <c>cellIs</c> operand, read by
    /// <see cref="ReadOperand"/> a few hundred lines up. Two rules, one section, and this is the
    /// side of it that discards.</para>
    /// </remarks>
    private List<CellRange> ReadSqref(string? value, ReportLocation location)
    {
        var ranges = new List<CellRange>();
        if (value is null)
        {
            return ranges;
        }

        ReadOnlySpan<char> rest = value;
        while (!rest.IsEmpty)
        {
            int end = 0;
            while (end < rest.Length && !char.IsWhiteSpace(rest[end]))
            {
                end++;
            }

            ReadOnlySpan<char> token = rest[..end];
            rest = end < rest.Length ? rest[(end + 1)..] : default;
            if (token.IsEmpty)
            {
                continue;
            }

            if (TryReadRange(token, out CellRange range))
            {
                ranges.Add(range);
                continue;
            }

            // W1016 is FS-01's only code for a reference it could not place, and every token that
            // reaches here names no cell — `1A`, `AAAA1`, `A1:B2:C3` — which is exactly the scope
            // OPEN-23 (a) puts on reusing it, and the same reading OPEN-23 (b) applies to a whole
            // off-grid row. A token that *does* name cells is expanded above, not reported here:
            // saying `A:C` is "outside sheet limits" would be a false sentence in the compat
            // report, which this project treats as a product defect (see ColorReader).
            _report.Warn(
                ParseWarnings.CellOutsideSheetLimits,
                WarningSeverity.Warn,
                [token.ToString()],
                location);
            _report.Add(
                Features.F_PARSE_Worksheet,
                FeatureStatus.Skipped,
                location,
                RangeNotAddressableDetail);
        }

        return ranges;
    }

    /// <summary>
    /// One <c>ST_Ref</c> token: a cell (<c>A1</c>), a rectangle (<c>A1:B10</c>), a whole-column
    /// band (<c>A:C</c>) or a whole-row band (<c>1:3</c>) — corners ordered either way.
    /// </summary>
    /// <remarks>
    /// <para>The two band forms are expanded to the extent <b>FS-01 §4.6 states</b>: "a row range
    /// spans columns 1..16 384 and a column range rows 1..1 048 576, which is also the clamp FS-03
    /// §4.1 asks a consumer to apply". So the value is not inferred — it is this module's own
    /// documented convention, already implemented once for defined names in
    /// <see cref="DefinedNameGrammar"/>, and this reads the same three token kinds off the same
    /// <see cref="A1Reference"/>.</para>
    /// <para>Refusing them instead would drop every rule in the block (§7's status policy makes
    /// that <c>unsupported</c>, exit 2) on markup <c>ST_Sqref</c> admits and FS-04 expects to
    /// receive: its <b>W2509</b> exists for a "whole-column CF range" and its §8 caps a
    /// statistics domain at four million cells, which is what a whole column costs. Excel's own
    /// output spells a whole column <c>A1:A1048576</c> and parses through the rectangle arm, so
    /// this arm serves a hand-authored or third-party producer — and costs two ints either way,
    /// since a CF range never reaches the used-range budget (that is computed from actual
    /// cells, FS-01 §3).</para>
    /// <para>A bare band token with no <c>':'</c> — <c>A</c>, <c>1</c> — is <em>not</em> expanded,
    /// for the same reason <see cref="DefinedNameGrammar"/> does not: §4.6's grammar spells both
    /// band forms with a separator, so a lone letter or digit run matches no production.</para>
    /// </remarks>
    private static bool TryReadRange(ReadOnlySpan<char> token, out CellRange range)
    {
        range = default;

        int separator = token.IndexOf(':');
        if (separator < 0)
        {
            if (A1Reference.TryParse(token, out int column, out int row) != A1TokenKind.Cell)
            {
                return false;
            }

            range = new CellRange(new CellRef(row, column), new CellRef(row, column));
            return true;
        }

        // A second ':' lands in the right-hand token, which A1Reference then refuses.
        A1TokenKind fromKind = A1Reference.TryParse(token[..separator], out int fromColumn, out int fromRow);
        A1TokenKind toKind = A1Reference.TryParse(token[(separator + 1)..], out int toColumn, out int toRow);

        // Both ends have to be the same shape: `A1:C` and `A:C3` are neither a rectangle nor a
        // band, and picking one reading for them would invent a corner the token does not carry.
        if (fromKind != toKind)
        {
            return false;
        }

        // The corners are ordered here rather than at every consumer, because "B5:A1" names the
        // same rectangle as "A1:B5" — the same rule FS-01 §4.6's areas already follow.
        switch (fromKind)
        {
            case A1TokenKind.Cell:
                range = Ordered(fromRow, fromColumn, toRow, toColumn);
                return true;

            case A1TokenKind.Column:
                range = Ordered(1, fromColumn, CellRef.MaxRow, toColumn);
                return true;

            case A1TokenKind.Row:
                range = Ordered(fromRow, 1, toRow, CellRef.MaxColumn);
                return true;

            default:
                return false;
        }
    }

    private static CellRange Ordered(int rowA, int columnA, int rowB, int columnB) => new(
        new CellRef(Math.Min(rowA, rowB), Math.Min(columnA, columnB)),
        new CellRef(Math.Max(rowA, rowB), Math.Max(columnA, columnB)));

    private Rgba ReadColor(XmlReader reader, string element, ReportLocation location)
    {
        ColorAttributes attributes = ColorReader.Attributes(reader);
        XmlSubtree.Skip(reader);

        // §1: "All <color> elements … are resolved to sRGB RGBA by Rendlio.Model per FS-01 before
        // this module runs." A CF colour is a fill or a bar, which §6.5 puts on the same default
        // as a font or a border rather than on a fill's bgColor.
        return ColorReader.Read(
            attributes,
            ColorContext.TextOrBorder,
            _theme,
            _palette,
            _report,
            element,
            location);
    }

    private CfRuleType? RuleTypeOf(string? value, string attribute, ReportLocation location) => value switch
    {
        null => null,
        "cellIs" => CfRuleType.CellIs,
        "containsText" => CfRuleType.ContainsText,
        "notContainsText" => CfRuleType.NotContainsText,
        "beginsWith" => CfRuleType.BeginsWith,
        "endsWith" => CfRuleType.EndsWith,
        "containsBlanks" => CfRuleType.ContainsBlanks,
        "notContainsBlanks" => CfRuleType.NotContainsBlanks,
        "containsErrors" => CfRuleType.ContainsErrors,
        "notContainsErrors" => CfRuleType.NotContainsErrors,
        "duplicateValues" => CfRuleType.DuplicateValues,
        "uniqueValues" => CfRuleType.UniqueValues,
        "top10" => CfRuleType.Top10,
        "aboveAverage" => CfRuleType.AboveAverage,
        "timePeriod" => CfRuleType.TimePeriod,
        "colorScale" => CfRuleType.ColorScale,
        "dataBar" => CfRuleType.DataBar,
        "iconSet" => CfRuleType.IconSet,
        "expression" => CfRuleType.Expression,
        _ => OutOfSet<CfRuleType?>(value, attribute, location, null),
    };

    private CfOperator? OperatorOf(string? value, string attribute, ReportLocation location) => value switch
    {
        null => null,
        "lessThan" => CfOperator.LessThan,
        "lessThanOrEqual" => CfOperator.LessThanOrEqual,
        "equal" => CfOperator.Equal,
        "notEqual" => CfOperator.NotEqual,
        "greaterThanOrEqual" => CfOperator.GreaterThanOrEqual,
        "greaterThan" => CfOperator.GreaterThan,
        "between" => CfOperator.Between,
        "notBetween" => CfOperator.NotBetween,
        _ => OutOfSet<CfOperator?>(value, attribute, location, null),
    };

    private TimePeriod? TimePeriodOf(string? value, string attribute, ReportLocation location) => value switch
    {
        null => null,
        "today" => TimePeriod.Today,
        "yesterday" => TimePeriod.Yesterday,
        "tomorrow" => TimePeriod.Tomorrow,
        "last7Days" => TimePeriod.Last7Days,
        "thisWeek" => TimePeriod.ThisWeek,
        "lastWeek" => TimePeriod.LastWeek,
        "nextWeek" => TimePeriod.NextWeek,
        "thisMonth" => TimePeriod.ThisMonth,
        "lastMonth" => TimePeriod.LastMonth,
        "nextMonth" => TimePeriod.NextMonth,
        _ => OutOfSet<TimePeriod?>(value, attribute, location, null),
    };

    /// <summary>
    /// A <c>cfvo/@type</c>. The schema makes it required and states no default, so an absent or
    /// unknown value falls to <see cref="CfvoType.Num"/> — the one type whose meaning is entirely
    /// in <c>@val</c>, so that a cfvo with no usable number reaches FS-04's W2505 instead of
    /// silently becoming a min or a max the file never wrote.
    /// </summary>
    private CfvoType ValueObjectTypeOf(string? value, string attribute, ReportLocation location) => value switch
    {
        "min" => CfvoType.Min,
        "max" => CfvoType.Max,
        "num" => CfvoType.Num,
        "percent" => CfvoType.Percent,
        "percentile" => CfvoType.Percentile,
        "formula" => CfvoType.Formula,
        "autoMin" => CfvoType.AutoMin,
        "autoMax" => CfvoType.AutoMax,
        null => CfvoType.Num,
        _ => OutOfSet(value, attribute, location, CfvoType.Num),
    };

    /// <summary>
    /// An <c>x14:dataBar/@direction</c>, or <see langword="null"/> when the element states none or
    /// states one outside its set. Null and not <see cref="DataBarDirection.Context"/>: FS-04 §1's
    /// twin merge owns the default, and it needs to see that the attribute was absent.
    /// </summary>
    private DataBarDirection? DirectionOf(string? value, string attribute, ReportLocation location) => value switch
    {
        null => null,
        "context" => DataBarDirection.Context,
        "leftToRight" => DataBarDirection.LeftToRight,
        "rightToLeft" => DataBarDirection.RightToLeft,
        _ => OutOfSet<DataBarDirection?>(value, attribute, location, null),
    };

    /// <summary>
    /// An <c>x14:dataBar/@axisPosition</c>, or <see langword="null"/> when unstated or out of set.
    /// The reading that matters most of the six: §1's no-twin column is <c>none</c> and this
    /// attribute's own x14 default is <c>automatic</c>, and §5.9 draws an axis line under one and
    /// not the other.
    /// </summary>
    private DataBarAxisPosition? AxisPositionOf(string? value, string attribute, ReportLocation location) =>
        value switch
        {
            null => null,
            "automatic" => DataBarAxisPosition.Automatic,
            "middle" => DataBarAxisPosition.Middle,
            "none" => DataBarAxisPosition.None,
            _ => OutOfSet<DataBarAxisPosition?>(value, attribute, location, null),
        };

    /// <summary>
    /// W2010, FS-01 OPEN-19's reading: a value outside an attribute's declared set is reported and
    /// the attribute's default used. FS-04 owns no code for this and minting one here would put a
    /// second code on the same fact.
    /// </summary>
    private T OutOfSet<T>(string value, string attribute, ReportLocation location, T fallback)
    {
        _report.Warn(ParseWarnings.UnknownEnumValue, WarningSeverity.Warn, [value, attribute], location);
        return fallback;
    }

    private void Dropped(ReportLocation location) =>
        _report.Add(Features.F_PARSE_Worksheet, FeatureStatus.Unsupported, location, RuleDroppedDetail);

    private static bool Named(XmlReader reader, string ns, string localName) =>
        string.Equals(reader.NamespaceURI, ns, StringComparison.Ordinal)
        && string.Equals(reader.LocalName, localName, StringComparison.Ordinal);

    /// <summary>
    /// Runs <paramref name="claim"/> and reports the element as claimed — the expression-bodied
    /// spelling the <c>Children</c> visitors need, since a <c>void</c> call cannot be an operand
    /// of <c>&amp;&amp;</c>.
    /// </summary>
    private static bool Keep(Action claim)
    {
        claim();
        return true;
    }

    /// <summary>
    /// Walks the children of the element the reader is on, offering each element child to
    /// <paramref name="visit"/> and consuming whole every child it does not claim.
    /// </summary>
    /// <param name="reader">A reader positioned on an element; left on that element's end tag.</param>
    /// <param name="visit">
    /// Reads the child the reader is positioned on and returns whether it claimed it. A claiming
    /// visitor owns the child and must leave the reader on its end tag — the contract
    /// <see cref="XmlText.Read"/> and <see cref="XmlSubtree.Skip"/> already keep.
    /// </param>
    /// <remarks>
    /// The depth test is what keeps a nested element from being read as a child of this one, the
    /// same rule <see cref="WorksheetReader"/>'s own dispatch applies: a <c>cfvo</c> inside an
    /// <c>extLst</c> inside a <c>dataBar</c> is not the data bar's, and a visitor that forgot to
    /// consume its child cannot make it so.
    /// </remarks>
    private static void Children(XmlReader reader, Func<bool> visit)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                return;
            }

            if (reader.NodeType != XmlNodeType.Element || reader.Depth != depth + 1)
            {
                continue;
            }

            if (!visit())
            {
                XmlSubtree.Skip(reader);
            }
        }
    }
}
