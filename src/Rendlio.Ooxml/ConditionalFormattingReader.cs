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
/// reader had to <em>drop</em>, which owes an occurrence at the moment of the decision (FS-00 §3,
/// FS-09). <b>Which feature that occurrence lands on is FS-04's to say, not this file's.</b> The
/// default is <c>F-PARSE-worksheet</c> — markup this reader could not construct a model from is a
/// fact about the parse — but where FS-04 names the id, FS-04 wins: Open 45's discarded cfvo
/// carrier is "one <c>approximated</c> occurrence against the feature its type is registered
/// under", so it is raised against the rule's own <c>F-CF-*</c> id (see
/// <see cref="ReadValueObject"/>). A house rule about this reader does not outrank an FS
/// sentence about a row.</para>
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
        "A conditionalFormatting @sqref or xm:sqref token does not name an addressable A1 range, so that range "
        + "was dropped. No workbook can address it, so no formatting that would have printed was lost.";

    /// <summary>
    /// The wording for CF markup this build had to drop. One string, because FS-09 aggregates by
    /// (feature, status) and keeps the first non-null detail — a per-site wording would make
    /// which one the report shows depend on read order.
    /// </summary>
    internal const string RuleDroppedDetail =
        "A conditional-formatting rule or block could not be represented and was dropped: a cfRule with no @type "
        + "in ST_CfType or no positive @priority, a dataBar missing one of its two cfvo or its colour, or a "
        + "conditionalFormatting block whose @sqref addresses no cells. Formatting the file states is therefore "
        + "not applied.";

    /// <summary>
    /// The wording for a value object that stated its threshold twice. FS-04 §1's Open 45 gives
    /// the fallback — each element's own carrier wins — and the loser is discarded here, which is
    /// content this reader dropped and therefore owes an entry at the decision (FS-00 §3, FS-09).
    /// <c>approximated</c> and not <c>unsupported</c>: the threshold the winner states is applied
    /// and the rule still renders, which is FS-09 §3's second row. The row states the cadence and
    /// the id together — "the rule counts one <c>approximated</c> occurrence against the feature
    /// its type is registered under" — so the entry is raised once per rule against its
    /// <c>F-CF-*</c> id and never per cfvo, which <see cref="ReportBuilder.Add"/> would count.
    /// <para>Scoped, as §1 scopes it, to the value object the rule <em>renders</em> from: the
    /// classic <c>cfvo</c> children of the child §5 reads for its <c>@type</c>. A cfvo in another
    /// child of the same rule reached no rendering to deviate from, and an <c>x14:cfvo</c>'s pair
    /// is kept out of the bar altogether while Open 13 stands — see <see cref="ReadExtensionRule"/>,
    /// where the x14 direction's entry would otherwise be raised.</para>
    /// </summary>
    internal const string TwoCarrierCfvoDetail =
        "A conditional-format value object states its threshold both in @val and in an xm:f child, and which of "
        + "the two Excel takes is not known. @val is taken on a cfvo, xm:f on an x14:cfvo, and the other is "
        + "discarded. The rule is read from the one that was taken; what it sets is not drawn.";

    /// <summary>
    /// The detail of a <c>dataBar</c> rule without a <c>dataBar</c> element. Measured in Excel 16.0.20625 on
    /// 1 January 2027: its cells print without a bar and without their values.
    /// </summary>
    internal const string MissingDataBarDetail =
        "A conditional format asks for data bars and does not say which. Excel prints neither a bar nor the value in "
        + "its cells. The PDF shows the values and no bar.";

    /// <summary>
    /// The detail of an <c>iconSet</c> rule without an <c>iconSet</c> element. Measured the same day: every number has
    /// the upward arrow of Excel's first set.
    /// </summary>
    internal const string MissingIconSetDetail =
        "A conditional format asks for icons and does not say which. Excel prints an upward arrow in each of its cells "
        + "that holds a number. The PDF shows no icon.";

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

    /// <summary>
    /// <c>x14:cfIcon</c> — §5.10's per-position custom icon.
    /// </summary>
    private const string CustomIconElement = "cfIcon";

    /// <summary>
    /// <c>xm:f</c> — the <c>x14:cfvo</c> child §1's read list takes the threshold's formula text
    /// from. In the <c>xm:</c> moniker namespace, like <c>xm:sqref</c> beside it.
    /// </summary>
    private const string FormulaMonikerElement = "f";

    private readonly ReportBuilder _report;
    private readonly ResolvedTheme? _theme;
    private readonly IndexedPalette _palette;
    private readonly string _sheetName;
    private readonly List<CfBlock> _blocks = [];
    private readonly List<CfRuleExtension> _extensions = [];

    /// <summary>Creates the reader for one sheet.</summary>
    /// <param name="report">The run accumulator.</param>
    /// <param name="theme">
    /// The workbook's theme, or <see langword="null"/> when the caller has none — the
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
    /// Reads one <c>ext</c> whose <c>@uri</c> is <see cref="X14ConditionalFormattingUri"/> —
    /// FS-04 §1's x14 conditional-formatting extension (FS-01 §3: "x14 conditional formatting
    /// detected and handed to CF module").
    /// </summary>
    /// <param name="reader">
    /// The reader, positioned on the <c>ext</c> start tag. Left on its end tag.
    /// </param>
    /// <remarks>
    /// The <c>extLst</c> walk and the uri match are <see cref="SheetExtensionList"/>'s, not this
    /// type's: FS-04 §9.1 puts a <em>second</em> extension of this module's in the same list, and a
    /// reader that walked the list itself would have to know about the other one to leave it alone.
    /// </remarks>
    internal void ReadExtension(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        var location = ReportLocation.ForSheet(_sheetName);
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
        bool pivot = XmlAttributes.ReadBoolean(
            reader.GetAttribute("pivot"),
            "x14:conditionalFormatting/@pivot",
            _report,
            location);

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
            _extensions.Add(entry with { Ranges = ranges, Pivot = pivot });
        }

        if (ranges.Count == 0 && pending.Any(static entry => entry.Priority is not null))
        {
            // Rules of their own, as in ReadBlock. A twin without its cells keeps the classic rule's.
            Dropped(location);
        }
    }

    /// <summary>One <c>x14:cfRule</c> (FS-04 §1's x14 read list).</summary>
    private CfRuleExtension ReadExtensionRule(XmlReader reader, ReportLocation location)
    {
        string? id = reader.GetAttribute("id");
        CfRuleType? type = RuleTypeOf(reader.GetAttribute("type"), "x14:cfRule/@type", location);
        // Measured: zero and a negative priority count here, where Excel does not ask for a positive one.
        string? stated = reader.GetAttribute("priority");
        int? priority = int.TryParse(stated, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number)
            ? number
            : XmlAttributes.ReadIndex(stated, "x14:cfRule/@priority", _report, location);
        bool stopIfTrue = XmlAttributes.ReadBoolean(
            reader.GetAttribute("stopIfTrue"),
            "x14:cfRule/@stopIfTrue",
            _report,
            location);

        CfDataBarExtension? bar = null;
        IconSetSpec? icons = null;
        CfUnreadX14Content unread = CfUnreadX14Content.None;
        Children(reader, () =>
        {
            if (type == CfRuleType.IconSet && Named(reader, OoxmlNamespaces.SpreadsheetMlX14, IconSetElement))
            {
                icons = ReadExtensionIconSet(reader, location);
                return true;
            }

            if (!Named(reader, OoxmlNamespaces.SpreadsheetMlX14, DataBarElement))
            {
                // "Any other x14-only rule content" — an x14:colorScale, an x14:dxf, an x14:iconSet in
                // a rule of another type — is named for FS-04's W2501 and nothing is emitted here. Named
                // at the level this walk reaches and no deeper: Open 14's branch is an enum over the
                // element, "not the subtree".
                unread |= UnreadKindOf(reader);
                return false;
            }

            bar = ReadExtensionDataBar(reader, location, ref unread);
            return true;
        });

        // Open 45's occurrence is the classic direction's alone, and §1 now says so. An x14:cfvo
        // belongs to the twin's own pair, and §1's twin-merge bullet keeps that pair out of the
        // bar while Open 13 stands — "whether the twin's two x14:cfvo children replace the classic
        // Min/Max pair is Open 13, and until it is settled they do not". So the carrier this
        // element discarded was one of two readings of a threshold nothing renders from either
        // way, and `approximated` — FS-09 §3's "rendered, but a documented deviation applies" —
        // would charge a bar that is exactly the bar the classic pair asked for. What the merge
        // declines is the pair, whole, and that is Open 13's occurrence, raised where the decision
        // is (CfTwinMerge.Apply). The entry comes back with Open 13's answer, at the merge and not
        // here: this front cannot see whether the twin matches a rule at all.
        return new CfRuleExtension(id, type, [], bar, unread)
        {
            Priority = priority,
            StopIfTrue = stopIfTrue,
            IconSet = icons,
        };
    }

    /// <summary>One <c>x14:iconSet</c> (FS-04 §1, §5.10).</summary>
    /// <remarks>
    /// Its thresholds are the text of an <c>xm:f</c>, a bare number among them for every type but
    /// <c>formula</c>. A <c>num</c> that names a cell instead is what a <c>formula</c> is, and takes its way.
    /// </remarks>
    private IconSetSpec ReadExtensionIconSet(XmlReader reader, ReportLocation location)
    {
        const string path = "x14:iconSet";

        string setName = reader.GetAttribute(IconSetAttribute) ?? DefaultIconSet;
        bool showValue = XmlAttributes.ReadBoolean(
            reader.GetAttribute("showValue"),
            path + "/@showValue",
            _report,
            location,
            fallback: true);
        bool reverse = XmlAttributes.ReadBoolean(reader.GetAttribute("reverse"), path + "/@reverse", _report, location);
        bool custom = XmlAttributes.ReadBoolean(reader.GetAttribute("custom"), path + "/@custom", _report, location);

        var cfvos = new List<Cfvo>();
        var customIcons = new List<CfCustomIcon>();
        CfUnreadX14Content ignored = CfUnreadX14Content.None;
        bool discarded = false;
        Children(reader, () =>
        {
            if (Named(reader, OoxmlNamespaces.SpreadsheetMlX14, ValueObjectElement))
            {
                Cfvo cfvo = ReadValueObject(
                    reader,
                    path + "/x14:cfvo",
                    location,
                    extension: true,
                    ref ignored,
                    ref discarded);
                cfvos.Add(cfvo.Formula is string text && NumberOf(text) is double number
                    ? cfvo with { Val = number, Formula = null }
                    : cfvo is { Type: CfvoType.Num, Formula: not null } ? cfvo with { Type = CfvoType.Formula } : cfvo);
                return true;
            }

            if (Named(reader, OoxmlNamespaces.SpreadsheetMlX14, CustomIconElement))
            {
                customIcons.Add(new CfCustomIcon(
                    reader.GetAttribute(IconSetAttribute) ?? string.Empty,
                    XmlAttributes.ReadIndex(reader.GetAttribute("iconId"), path + "/x14:cfIcon/@iconId", _report, location)));
            }

            return false;
        });

        // Measured: the icons count only in a set that says it is a custom one.
        return new IconSetSpec(setName, cfvos, showValue, reverse)
        {
            Newer = true,
            CustomIcons = custom ? customIcons : null,
        };
    }

    /// <summary>
    /// Which <see cref="CfUnreadX14Content"/> the <c>x14:cfRule</c> child the reader is positioned
    /// on is — FS-04 §1's "any other x14-only rule content", named (Open 14).
    /// </summary>
    private static CfUnreadX14Content UnreadKindOf(XmlReader reader)
    {
        if (!string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMlX14, StringComparison.Ordinal))
        {
            return CfUnreadX14Content.Other;
        }

        return reader.LocalName switch
        {
            IconSetElement => CfUnreadX14Content.IconSet,
            ColorScaleElement => CfUnreadX14Content.ColorScale,
            CustomIconElement => CfUnreadX14Content.CfIconList,
            _ => CfUnreadX14Content.Other,
        };
    }

    private CfDataBarExtension ReadExtensionDataBar(
        XmlReader reader,
        ReportLocation location,
        ref CfUnreadX14Content unread)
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
        CfUnreadX14Content sawUnread = CfUnreadX14Content.None;

        // The answer to Open 45's contest for an x14:cfvo, taken and not passed on — the caller's
        // comment says why the x14 direction charges nothing while Open 13 stands. Named the way
        // `ignored` is in the three classic readers below, for the same reason: the parameter is
        // the shared reader's, and this call site is the one with no use for its answer.
        bool ignoredDiscard = false;

        Children(reader, () =>
        {
            if (!string.Equals(reader.NamespaceURI, OoxmlNamespaces.SpreadsheetMlX14, StringComparison.Ordinal))
            {
                sawUnread |= CfUnreadX14Content.Other;
                return false;
            }

            switch (reader.LocalName)
            {
                case ValueObjectElement:
                    cfvos.Add(ReadValueObject(
                        reader,
                        "x14:cfvo",
                        location,
                        extension: true,
                        ref sawUnread,
                        ref ignoredDiscard));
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
                    sawUnread |= CfUnreadX14Content.Other;
                    return false;
            }
        });

        unread |= sawUnread;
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

        // One flag per cfvo-bearing child and not one for the rule, because the occurrence below
        // is owed for the child §5 reads for this rule's @type and for no other: a <dataBar> hung
        // on a `colorScale` rule is read into the model the same way a <colorScale> hung on a
        // `cellIs` rule is, and neither is a child that rendered.
        bool scaleDiscarded = false;
        bool barDiscarded = false;
        bool iconsDiscarded = false;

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
                    colorScale = ReadColorScale(reader, location, out bool scaleDiscardedHere);
                    scaleDiscarded |= scaleDiscardedHere;
                    return true;

                case DataBarElement:
                    dataBar = ReadDataBar(reader, location, out barIncomplete, out bool barDiscardedHere);
                    barDiscarded |= barDiscardedHere;
                    return true;

                case IconSetElement:
                    iconSet = ReadIconSet(reader, location, out bool iconsDiscardedHere);
                    iconsDiscarded |= iconsDiscardedHere;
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

        // FS-04 Open 45's occurrence, once per rule and "against the feature its type is registered
        // under". After the drop check above, because a rule this reader could not represent
        // rendered nothing for a discarded threshold to have approximated. The three arms are the
        // only rule types §5 gives a cfvo-bearing child, and each is paired with its own child's
        // answer: §5 reads a rule's <colorScale>, <dataBar> or <iconSet> by the rule's @type, so a
        // <colorScale> hung on a `cellIs` rule — or a <dataBar> hung on a `colorScale` one, which
        // this reader attaches just as readily — is a child §5 never reads, nothing that rendered
        // took the winner's threshold, and there is no occurrence to record for it. `approximated`
        // is FS-09 §3's "rendered, but a documented deviation applies", and the deviation has to be
        // in what the feature rendered.
        //
        // Before them, the rule that asks for bars or icons and has no element that says which (§5.9,
        // §5.10). One that asks for a colour scale is §5.8's: a scale of no colours, reported there.
        switch (kind)
        {
            case CfRuleType.DataBar when dataBar is null:
                _report.Add(Features.F_CF_DataBar, FeatureStatus.Unsupported, At(ranges, location), MissingDataBarDetail);
                break;

            case CfRuleType.IconSet when iconSet is null:
                _report.Add(Features.F_CF_IconSet, FeatureStatus.Unsupported, At(ranges, location), MissingIconSetDetail);
                break;

            case CfRuleType.ColorScale when scaleDiscarded:
                _report.Add(Features.F_CF_ColorScale, FeatureStatus.Approximated, location, TwoCarrierCfvoDetail);
                break;

            case CfRuleType.DataBar when barDiscarded:
                _report.Add(Features.F_CF_DataBar, FeatureStatus.Approximated, location, TwoCarrierCfvoDetail);
                break;

            case CfRuleType.IconSet when iconsDiscarded:
                _report.Add(Features.F_CF_IconSet, FeatureStatus.Approximated, location, TwoCarrierCfvoDetail);
                break;

            default:
                break;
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
    /// <param name="reader">The reader, positioned on the <c>colorScale</c> start tag.</param>
    /// <param name="location">Where the rule is.</param>
    /// <param name="discardedCarrier">
    /// Set when one of the cfvos stated both of §1's carriers — FS-04 Open 45, whose occurrence
    /// the rule raises once (see <see cref="ReadValueObject"/>), and only where this is the child
    /// §5 reads for the rule's <c>@type</c>.
    /// </param>
    private ColorScaleSpec ReadColorScale(XmlReader reader, ReportLocation location, out bool discardedCarrier)
    {
        var cfvos = new List<Cfvo>();
        var colors = new List<Rgba>();
        CfUnreadX14Content ignored = CfUnreadX14Content.None;
        bool discarded = false;

        Children(reader, () => Named(reader, SpreadsheetMl, ValueObjectElement)
            ? Keep(() => cfvos.Add(ReadValueObject(
                reader,
                ColorScaleElement + "/cfvo",
                location,
                extension: false,
                ref ignored,
                ref discarded)))
            : Named(reader, SpreadsheetMl, ColorElement)
                && Keep(() => colors.Add(ReadColor(reader, ColorScaleElement + "/color", location))));

        discardedCarrier = discarded;
        return new ColorScaleSpec(cfvos, colors);
    }

    /// <summary>
    /// A <c>dataBar</c> child (§1). <paramref name="incomplete"/> is set when the element does not
    /// carry the two <c>cfvo</c> and the colour <see cref="DataBarSpec"/> needs, which is the one
    /// dataBar shape this reader cannot represent.
    /// </summary>
    /// <param name="reader">The reader, positioned on the <c>dataBar</c> start tag.</param>
    /// <param name="location">Where the rule is.</param>
    /// <param name="incomplete">Set when the element states fewer than two cfvos or no colour.</param>
    /// <param name="discardedCarrier">
    /// Set when one of the cfvos stated both of §1's carriers — FS-04 Open 45, whose occurrence
    /// the rule raises once (see <see cref="ReadValueObject"/>), and only where this is the child
    /// §5 reads for the rule's <c>@type</c>.
    /// </param>
    private DataBarSpec? ReadDataBar(
        XmlReader reader,
        ReportLocation location,
        out bool incomplete,
        out bool discardedCarrier)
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
        CfUnreadX14Content ignored = CfUnreadX14Content.None;
        bool discarded = false;

        Children(reader, () => Named(reader, SpreadsheetMl, ValueObjectElement)
            ? Keep(() => cfvos.Add(ReadValueObject(
                reader,
                path + "/cfvo",
                location,
                extension: false,
                ref ignored,
                ref discarded)))
            : Named(reader, SpreadsheetMl, ColorElement)
                && Keep(() => colors.Add(ReadColor(reader, path + "/color", location))));

        discardedCarrier = discarded;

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
        // on the oracle rig (Open 9, resolved; the unpublished oracle-probe record FS-04-open-9). Two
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
    /// <param name="reader">The reader, positioned on the <c>iconSet</c> start tag.</param>
    /// <param name="location">Where the rule is.</param>
    /// <param name="discardedCarrier">
    /// Set when one of the cfvos stated both of §1's carriers — FS-04 Open 45, whose occurrence
    /// the rule raises once (see <see cref="ReadValueObject"/>), and only where this is the child
    /// §5 reads for the rule's <c>@type</c>.
    /// </param>
    private IconSetSpec ReadIconSet(XmlReader reader, ReportLocation location, out bool discardedCarrier)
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
        CfUnreadX14Content ignored = CfUnreadX14Content.None;
        bool discarded = false;
        Children(reader, () => Named(reader, SpreadsheetMl, ValueObjectElement)
            && Keep(() => cfvos.Add(ReadValueObject(
                reader,
                path + "/cfvo",
                location,
                extension: false,
                ref ignored,
                ref discarded))));

        discardedCarrier = discarded;
        return new IconSetSpec(setName, cfvos, showValue, reverse);
    }

    /// <summary>
    /// One <c>cfvo</c> or <c>x14:cfvo</c> (§1, §4), with the two carriers a value object states a
    /// threshold in: <c>@val</c> and the text of an <c>xm:f</c> child.
    /// </summary>
    /// <remarks>
    /// <para><b>Both carriers reach the model.</b> §1's x14 read list names "the text of an
    /// <c>x14:cfvo</c>'s <c>xm:f</c> child, kept verbatim on §2's <c>Cfvo.Formula</c> and resolved
    /// by §4 through the external engine", and §2 puts a classic <c>type="formula"</c> cfvo's
    /// non-numeric <c>@val</c> in the same member. So neither is unread content any more, and
    /// neither is normalised here: the engine parses the text and any tokenising in this front
    /// would be the thing FS-11 §1 reserves to detection.</para>
    /// <para><b>An element stating both states one threshold twice</b>, and §1 gives no precedence
    /// — FS-04 <b>Open 45</b>. Its documented fallback is applied here: each element's own carrier
    /// wins, <c>@val</c> on a <c>cfvo</c> and <c>xm:f</c> on an <c>x14:cfvo</c>. That is what
    /// <paramref name="extension"/> is for, and it is why a classic <c>cfvo</c>'s <c>xm:f</c> is
    /// read past: "neither element has the other's carrier in its own schema" (Open 45), so on a
    /// classic <c>cfvo</c> the <c>xm:f</c> is out-of-schema markup and §1's classic bullet — "
    /// <c>&lt;cfvo&gt;</c>: <c>@type</c>, <c>@val</c>, <c>@gte</c>" — names no child at all.
    /// Exactly one of <c>Val</c> and <c>Formula</c> is therefore ever populated, and the discarded
    /// carrier is FS-04's to report as that row's <c>approximated</c> occurrence — raised by the
    /// rule this cfvo belongs to, because the row counts rules and not value objects, so all this
    /// method does with the fact is hand it up in <paramref name="discardedCarrier"/> — to a caller
    /// that has a rendering to charge it to. The three classic readers hand it on to the rule; the
    /// x14 one drops it, because §1 keeps the twin's own pair out of the bar while Open 13 stands
    /// (see <see cref="ReadExtensionRule"/>).</para>
    /// <para><b>An <c>xm:f</c> whose text trims to empty states no threshold</b>, and that one
    /// answer decides both halves: it is not kept on <c>Formula</c> — a <c>""</c> would be a
    /// formula text the file never wrote, and §4 would hand the engine an empty string to parse —
    /// and it is not a carrier the element discarded either, so it raises nothing. Keying the two
    /// on one value is what keeps the report from asserting a discard the model did not make.</para>
    /// </remarks>
    private Cfvo ReadValueObject(
        XmlReader reader,
        string path,
        ReportLocation location,
        bool extension,
        ref CfUnreadX14Content unread,
        ref bool discardedCarrier)
    {
        CfvoType type = ValueObjectTypeOf(reader.GetAttribute("type"), path + "/@type", location);
        string? rawValue = reader.GetAttribute("val");
        bool gte = XmlAttributes.ReadBoolean(
            reader.GetAttribute("gte"),
            path + "/@gte",
            _report,
            location,
            fallback: true);

        // The first xm:f that states a threshold is kept: a second states it twice over, and taking
        // the last would make the answer depend on how far the reader had walked. "That states
        // one" and not "that is there" — an empty child is not a threshold, here or anywhere else
        // below.
        string? monikerFormula = null;
        bool statedMoniker = false;
        CfUnreadX14Content other = CfUnreadX14Content.None;
        Children(reader, () =>
        {
            if (!Named(reader, OoxmlNamespaces.ExcelMonikers, FormulaMonikerElement))
            {
                // Neither §1's classic cfvo bullet nor its x14 read list names any other child.
                other = CfUnreadX14Content.Other;
                return false;
            }

            // Read on both elements, kept on one. A classic cfvo's own carrier is @val and §1's
            // classic bullet names no child at all, so its xm:f reaches no member — but whether it
            // stated a threshold is exactly what decides Open 45's contest below, and a child left
            // unread could not answer that.
            string text = XmlText.Read(reader).Trim();
            if (text.Length != 0)
            {
                statedMoniker = true;
                if (extension)
                {
                    monikerFormula ??= text;
                }
            }

            return true;
        });

        unread |= other;

        // §2: "Val=null for min/max/autoMin/autoMax". For the other four a null means the element
        // stated no number this reader could use, which §4 splits by type — the formula text below
        // for a `formula` cfvo that carries one, W2505 for the rest. Both are FS-04's to raise.
        double? value = type switch
        {
            CfvoType.Min or CfvoType.Max or CfvoType.AutoMin or CfvoType.AutoMax => null,
            _ => NumberOf(rawValue),
        };

        // Open 45's case, exactly as the row scopes it: an element carrying BOTH carriers. The
        // loser is discarded rather than handed on beside the winner — a record holding two
        // thresholds would leave every reader of it to re-decide the row — and discarded content
        // owes an entry at the decision (FS-00 §3). The decision is here; the entry is the
        // caller's, because Open 45 counts one occurrence per *rule* and a scale has as many
        // cfvos as it has stops. `@val` on a type that takes none is not one of the two: §2 makes
        // min/max/autoMin/autoMax valueless, so there was no threshold in it to lose.
        discardedCarrier |= statedMoniker
            && rawValue is not null
            && type is not (CfvoType.Min or CfvoType.Max or CfvoType.AutoMin or CfvoType.AutoMax);

        // §2: "Val is null in that case and Formula is null whenever Val is not".
        string? formula = FormulaOf(type, rawValue, monikerFormula, value);
        return new Cfvo(type, formula is null ? value : null, gte, formula);
    }

    /// <summary>
    /// §2's <c>Cfvo.Formula</c>: the value object's threshold as text, or <see langword="null"/>
    /// when it stated none this member carries.
    /// </summary>
    /// <param name="type">The <c>@type</c>, which decides whether <c>@val</c> can be a formula.</param>
    /// <param name="rawValue">The <c>@val</c> as written.</param>
    /// <param name="monikerFormula">The <c>xm:f</c> child's text, trimmed, or null.</param>
    /// <param name="value">The number <paramref name="rawValue"/> resolved to, if any.</param>
    /// <remarks>
    /// The <c>xm:f</c> arm comes first because the caller only offers one for the element whose
    /// carrier it is. The <c>@val</c> arm is narrow on purpose: a value that already resolved to a
    /// number is not also a formula — §4: "text that parses as a bare numeric literal is that
    /// number and nothing is evaluated" — and a non-numeric <c>@val</c> on any type but
    /// <c>formula</c> is W2505's malformed threshold rather than an expression the file asked to
    /// have evaluated.
    /// </remarks>
    private static string? FormulaOf(CfvoType type, string? rawValue, string? monikerFormula, double? value)
    {
        if (monikerFormula is not null)
        {
            return monikerFormula;
        }

        if (type != CfvoType.Formula || value is not null)
        {
            return null;
        }

        string text = rawValue?.Trim() ?? string.Empty;
        return text.Length == 0 ? null : text;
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
    /// since a CF range never reaches the cell budget (that counts the cells the file states,
    /// FS-12 §5).</para>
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

        // Excel writes one of these on every text rule. The rule is its formula, so there is nothing to keep.
        "containsText" or "notContains" or "beginsWith" or "endsWith" => null,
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

    /// <summary>The first range of a rule, or the sheet for a rule that has none.</summary>
    private ReportLocation At(IReadOnlyList<CellRange> ranges, ReportLocation sheet) => ranges.Count == 0
        ? sheet
        : ReportLocation.ForCell(_sheetName, ranges[0].From.ToA1() + ":" + ranges[0].To.ToA1());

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
    /// <see cref="XmlSubtree.Children"/>, under the name every visitor in this file already calls
    /// it by. Lifted out of this type when FS-04 §9.1's sparkline reader needed the same walk over
    /// the same <c>extLst</c>; a second copy of a cursor contract is two places for it to drift.
    /// </summary>
    private static void Children(XmlReader reader, Func<bool> visit) =>
        XmlSubtree.Children(reader, visit);
}
