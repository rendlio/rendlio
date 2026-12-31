namespace Rendlio.Model;

/// <summary>
/// The eighteen <c>ST_CfType</c> values a <c>cfRule/@type</c> can carry (FS-04 §1, §5). Every one
/// of them is parsed into the model; which of them this milestone can <em>evaluate</em> is FS-04
/// §5's disposition, not this enum's.
/// </summary>
public enum CfRuleType
{
    /// <summary><c>cellIs</c> — compare the cell against one or two operands (§5.1).</summary>
    CellIs,

    /// <summary><c>containsText</c> (§5.2).</summary>
    ContainsText,

    /// <summary><c>notContainsText</c> (§5.2).</summary>
    NotContainsText,

    /// <summary><c>beginsWith</c> (§5.2).</summary>
    BeginsWith,

    /// <summary><c>endsWith</c> (§5.2).</summary>
    EndsWith,

    /// <summary><c>containsBlanks</c> (§5.3).</summary>
    ContainsBlanks,

    /// <summary><c>notContainsBlanks</c> (§5.3).</summary>
    NotContainsBlanks,

    /// <summary><c>containsErrors</c> (§5.3).</summary>
    ContainsErrors,

    /// <summary><c>notContainsErrors</c> (§5.3).</summary>
    NotContainsErrors,

    /// <summary><c>duplicateValues</c> (§5.4).</summary>
    DuplicateValues,

    /// <summary><c>uniqueValues</c> (§5.4).</summary>
    UniqueValues,

    /// <summary><c>top10</c> — rank, percent and bottom variants (§5.5).</summary>
    Top10,

    /// <summary><c>aboveAverage</c> — all six variants plus <c>@stdDev</c> (§5.6).</summary>
    AboveAverage,

    /// <summary><c>timePeriod</c> (§5.7).</summary>
    TimePeriod,

    /// <summary><c>colorScale</c> (§5.8).</summary>
    ColorScale,

    /// <summary><c>dataBar</c> (§5.9).</summary>
    DataBar,

    /// <summary><c>iconSet</c> (§5.10).</summary>
    IconSet,

    /// <summary>
    /// <c>expression</c> — "M1, evaluated through the external engine per §5.11" (§5): the rule's
    /// condition is the text of <c>cfRule/formula[1]</c>, which reaches the model as this rule's
    /// one <see cref="CfOperandKind.Expression"/> operand. <c>rendered</c> against
    /// <c>F-CF-expression</c> when it ran, <c>unsupported</c> + W2502 once per rule when §5.11's
    /// preflight refused it.
    /// </summary>
    Expression,
}

/// <summary>
/// The eight <c>cellIs</c> operators of FS-04 §5.1. The first six take one operand;
/// <see cref="Between"/> and <see cref="NotBetween"/> take two.
/// </summary>
public enum CfOperator
{
    /// <summary><c>lessThan</c>.</summary>
    LessThan,

    /// <summary><c>lessThanOrEqual</c>.</summary>
    LessThanOrEqual,

    /// <summary><c>equal</c>.</summary>
    Equal,

    /// <summary><c>notEqual</c>.</summary>
    NotEqual,

    /// <summary><c>greaterThanOrEqual</c>.</summary>
    GreaterThanOrEqual,

    /// <summary><c>greaterThan</c>.</summary>
    GreaterThan,

    /// <summary>
    /// <c>between</c> — two operands, inclusive at both bounds, and §5.1 normalises a reversed
    /// pair (measured, Open 2 resolved).
    /// </summary>
    Between,

    /// <summary>
    /// <c>notBetween</c> — two operands, normalising the same way. §5.1 negates
    /// <see cref="Between"/>'s comparison but not its two no-match rules: an error cell and an
    /// error-valued bound refuse the rule outright, so it is false there rather than true.
    /// </summary>
    NotBetween,
}

/// <summary>The ten <c>timePeriod</c> windows of FS-04 §5.7's table.</summary>
public enum TimePeriod
{
    /// <summary><c>today</c>.</summary>
    Today,

    /// <summary><c>yesterday</c>.</summary>
    Yesterday,

    /// <summary><c>tomorrow</c>.</summary>
    Tomorrow,

    /// <summary><c>last7Days</c>.</summary>
    Last7Days,

    /// <summary><c>thisWeek</c>.</summary>
    ThisWeek,

    /// <summary><c>lastWeek</c>.</summary>
    LastWeek,

    /// <summary><c>nextWeek</c>.</summary>
    NextWeek,

    /// <summary><c>thisMonth</c>.</summary>
    ThisMonth,

    /// <summary><c>lastMonth</c>.</summary>
    LastMonth,

    /// <summary><c>nextMonth</c>.</summary>
    NextMonth,
}

/// <summary>
/// A <c>cfvo</c>'s <c>@type</c> (FS-04 §1, §4). The first six are the classic
/// <c>ST_CfvoType</c> values; <see cref="AutoMin"/> and <see cref="AutoMax"/> are the two the
/// x14 extension adds for data bars.
/// </summary>
public enum CfvoType
{
    /// <summary><c>min</c> — the minimum of the rule's numeric values (§4).</summary>
    Min,

    /// <summary><c>max</c> — the maximum (§4).</summary>
    Max,

    /// <summary><c>num</c> — the literal <c>@val</c> (§4).</summary>
    Num,

    /// <summary><c>percent</c> — a percentage of the min…max span (§4).</summary>
    Percent,

    /// <summary><c>percentile</c> — PERCENTILE.INC of the values (§4).</summary>
    Percentile,

    /// <summary>
    /// <c>formula</c> — resolved here only when the text is a bare numeric literal, which lands in
    /// <see cref="Cfvo.Val"/>. Anything else is a formula and lands verbatim in
    /// <see cref="Cfvo.Formula"/> for §4 to resolve through the external engine; until an engine is
    /// integrated the whole rule is unsupported (§4, FS-04's W2501).
    /// </summary>
    Formula,

    /// <summary><c>autoMin</c> (x14) — <c>min(0, min(V))</c> (§4).</summary>
    AutoMin,

    /// <summary><c>autoMax</c> (x14) — <c>max(0, max(V))</c> (§4).</summary>
    AutoMax,
}

/// <summary>
/// How a <see cref="CfOperand"/>'s payload is to be read — the four literal shapes FS-04 §5.1's
/// operand grammar admits, plus the one outside it.
/// </summary>
public enum CfOperandKind
{
    /// <summary>§5.1's <c>number</c> production. The value is in <see cref="CfOperand.Number"/>.</summary>
    Number,

    /// <summary>
    /// §5.1's <c>string</c> production — a quoted literal, with <c>""</c> already unescaped. The
    /// value is in <see cref="CfOperand.Str"/>.
    /// </summary>
    Text,

    /// <summary>§5.1's <c>boolean</c> production. The value is in <see cref="CfOperand.Bool"/>.</summary>
    Boolean,

    /// <summary>
    /// §5.1's <c>cellref</c> production — an address on the rule's own sheet, in
    /// <see cref="CfOperand.Ref"/>, with its two <c>$</c> markers on
    /// <see cref="CfOperand.ColAbsolute"/> and <see cref="CfOperand.RowAbsolute"/>.
    /// A <em>sheet-qualified</em> reference is not this kind, and is no longer refused for it:
    /// "an operand that <em>is</em> a <c>cellref</c> is resolved here, by the two <c>$</c> markers
    /// and the Δ rule above, and no engine is asked for it" — so this kind is §5.1's literal
    /// grammar's fast path, and a sheet-qualified reference arrives as <see cref="Expression"/>
    /// with its text verbatim and is evaluated (FS-04 §5.1, Open 10 (b) superseded).
    /// </summary>
    Reference,

    /// <summary>
    /// Not one of §5.1's four productions — a function call, arithmetic, or the sheet-qualified
    /// reference §5.1 sends here. <see cref="CfOperand.Str"/> carries the <c>formula</c> element's
    /// text verbatim, because §5.1 hands that text to the external engine; nothing is coerced into
    /// a value.
    /// </summary>
    Expression,
}

/// <summary>Which way a data bar grows inside its cell (FS-04 §1, §5.9).</summary>
public enum DataBarDirection
{
    /// <summary><c>context</c> — the sheet's reading direction; LTR at M1, RTL at M5 (§5.9).</summary>
    Context,

    /// <summary><c>leftToRight</c>.</summary>
    LeftToRight,

    /// <summary><c>rightToLeft</c> — every x inside the cell is mirrored (§5.9).</summary>
    RightToLeft,
}

/// <summary>Where a data bar's zero axis sits (FS-04 §1, §5.9).</summary>
public enum DataBarAxisPosition
{
    /// <summary><c>automatic</c> — the axis position follows the value range (§5.9).</summary>
    Automatic,

    /// <summary><c>middle</c> — the axis is at half the cell's usable width (§5.9).</summary>
    Middle,

    /// <summary><c>none</c> — no axis line; negative values use the negative fill (§5.9).</summary>
    None,
}

/// <summary>
/// One <c>cfvo</c> — a conditional-format value object (FS-04 §1, §2).
/// </summary>
/// <param name="Type">The <c>@type</c>.</param>
/// <param name="Val">
/// The <c>@val</c> as an invariant double, or <see langword="null"/>. FS-04 §2: null for
/// <see cref="CfvoType.Min"/>, <see cref="CfvoType.Max"/>, <see cref="CfvoType.AutoMin"/> and
/// <see cref="CfvoType.AutoMax"/>, which take no value. For the other four types null means the
/// element stated no usable number — which §4 splits by type: a
/// <see cref="CfvoType.Formula"/> whose <c>@val</c> is not a bare numeric literal states its
/// threshold in <see cref="Formula"/> instead, and a missing or non-numeric <c>@val</c> on the
/// rest is FS-04's W2505.
/// </param>
/// <param name="Gte">
/// <c>@gte</c>, default <see langword="true"/> — "meaningful only for iconSet thresholds" (§1).
/// </param>
/// <param name="Formula">
/// The value object's formula exactly as the file wrote it, or <see langword="null"/> when it
/// stated none — "the <c>@val</c> of a <c>type="formula"</c> cfvo whose text is not a bare
/// numeric literal, or the text of an <c>x14:cfvo</c>'s <c>xm:f</c> child (§1), trimmed of
/// surrounding whitespace and otherwise unnormalised, because the engine parses it" (FS-04 §2).
/// <see cref="Val"/> is null whenever this is not, and this is null whenever <see cref="Val"/> is
/// not; §4 resolves the text through the external engine and enters the typed result into cfvo
/// resolution as a <see cref="CfvoType.Num"/> of that value would be.
/// </param>
/// <remarks>
/// <b>Why the parse keeps text it cannot use.</b> Before this member the text was dropped here and
/// §4 had nothing to resolve but the number, so a threshold the file stated reached the engine as
/// a silence. Normalising it would be this front tokenising a formula, which FS-11 §1 reserves to
/// detection — hence verbatim but for the trim. An element stating <em>both</em> carriers states
/// one threshold twice and FS-04 §1 gives no precedence: its documented fallback (Open 45) is that
/// each element's own carrier wins — <c>@val</c> on a <c>cfvo</c>, <c>xm:f</c> on an
/// <c>x14:cfvo</c> — so exactly one of the two members is ever populated.
/// </remarks>
public sealed record Cfvo(CfvoType Type, double? Val, bool Gte, string? Formula);

/// <summary>
/// One <c>cellIs</c> operand: a <c>cfRule/formula</c> child classified against FS-04 §5.1's
/// operand grammar (§2).
/// </summary>
/// <param name="Kind">Which payload below carries the value.</param>
/// <param name="Number">The number, when <paramref name="Kind"/> is <see cref="CfOperandKind.Number"/>.</param>
/// <param name="Str">
/// The string literal when <paramref name="Kind"/> is <see cref="CfOperandKind.Text"/>, or the
/// element's verbatim text when it is <see cref="CfOperandKind.Expression"/>.
/// </param>
/// <param name="Bool">The boolean, when <paramref name="Kind"/> is <see cref="CfOperandKind.Boolean"/>.</param>
/// <param name="Ref">
/// The address, when <paramref name="Kind"/> is <see cref="CfOperandKind.Reference"/> — always
/// on the rule's own sheet, which is §5.1's decision and not this record's silence. §5.1 shifts
/// it per evaluated cell; the parse stores it as written, with the <c>$</c> markers
/// <b>preserved</b> on the two flags below (FS-01 §4.2).
/// </param>
/// <param name="ColAbsolute">
/// Whether the <c>cellref</c> wrote a <c>$</c> before its column letters. <see langword="false"/>
/// on every kind but <see cref="CfOperandKind.Reference"/>.
/// </param>
/// <param name="RowAbsolute">
/// Whether the <c>cellref</c> wrote a <c>$</c> before its row digits. <see langword="false"/> on
/// every kind but <see cref="CfOperandKind.Reference"/>.
/// </param>
/// <remarks>
/// <b>The two markers are kept, and FS-01 §4.2 was amended to say so.</b> §5.1 shifts the
/// row/column parts that carry no <c>$</c> by the evaluated cell's Δ from the rule's anchor and
/// holds the parts that do carry one fixed, so absoluteness is exactly what decides whether an
/// operand reference moves — a record that dropped it would make §5.1 unimplementable rather than
/// merely under-specified. That is why this doc no longer cites §4.2's old "<c>$</c> markers are
/// accepted and discarded (absoluteness is irrelevant to cached rendering)": that sentence was
/// true of every consumer §4.2 had when it was written and false of §5.1's, and its replacement
/// states the discriminator instead — a reference naming a <em>fixed area</em> (a cell address, a
/// merge, a hyperlink target, a CF <c>@sqref</c> range) discards the markers because a fixed area
/// does not move, and a reference that is <em>shifted</em> keeps them. FS-04 §2 carries the same
/// reconciliation from its own side.
/// </remarks>
public sealed record CfOperand(
    CfOperandKind Kind,
    double? Number,
    string? Str,
    bool? Bool,
    CellRef? Ref,
    bool ColAbsolute,
    bool RowAbsolute);

/// <summary>
/// A <c>colorScale</c> child (FS-04 §1, §2): two or three <c>cfvo</c> and an equal count of
/// resolved colours, both in XML order (§5.8 reads them positionally).
/// </summary>
/// <param name="Cfvos">The thresholds, in document order.</param>
/// <param name="Colors">The colours, in document order — one per threshold.</param>
public sealed record ColorScaleSpec(IReadOnlyList<Cfvo> Cfvos, IReadOnlyList<Rgba> Colors);

/// <summary>
/// A <c>dataBar</c> child (FS-04 §1, §2), after the classic element and before FS-04 §1's x14
/// twin-merge — which is FS-04's, not the parse's.
/// </summary>
/// <param name="Min">The first <c>cfvo</c>.</param>
/// <param name="Max">The second <c>cfvo</c>.</param>
/// <param name="Fill">The bar colour, resolved to sRGB (FS-01 §6.7).</param>
/// <param name="MinLength"><c>@minLength</c>, default 10 (§1).</param>
/// <param name="MaxLength"><c>@maxLength</c>, default 90 (§1).</param>
/// <param name="ShowValue"><c>@showValue</c>, default <see langword="true"/> (§1).</param>
/// <param name="Gradient"><c>@gradient</c> — x14 only; see the remarks.</param>
/// <param name="Border"><c>@border</c> — x14 only; see the remarks.</param>
/// <param name="BorderColor"><c>x14:borderColor</c>, or <see langword="null"/> when unstated.</param>
/// <param name="NegativeFill"><c>x14:negativeFillColor</c>, or <see langword="null"/>.</param>
/// <param name="NegativeBorderColor"><c>x14:negativeBorderColor</c>, or <see langword="null"/>.</param>
/// <param name="AxisColor"><c>x14:axisColor</c>, or <see langword="null"/>.</param>
/// <param name="Direction"><c>@direction</c> — x14 only; see the remarks.</param>
/// <param name="AxisPosition"><c>@axisPosition</c> — x14 only; see the remarks.</param>
/// <param name="NegativeSameAsPositive">
/// <c>@negativeBarColorSameAsPositive</c> — x14 only; see the remarks.
/// </param>
/// <param name="NegativeBorderSameAsPositive">
/// <c>@negativeBarBorderColorSameAsPositive</c> — x14 only; see the remarks. §5.9 draws a
/// negative bar's outline from it and, when it is clear, from
/// <paramref name="NegativeBorderColor"/>.
/// </param>
/// <remarks>
/// <para>Ten of these members have <b>no classic source at all</b> —
/// <paramref name="Gradient"/>, <paramref name="Border"/>, <paramref name="Direction"/>,
/// <paramref name="AxisPosition"/>, <paramref name="NegativeSameAsPositive"/>,
/// <paramref name="NegativeBorderSameAsPositive"/> and the four nullable colours — because FS-04
/// §1 states them only on the x14 <c>x14:dataBar</c> element. A classic <c>dataBar</c> with no
/// x14 twin therefore has no stated value for them. For five of them that was
/// <b>FS-04 Open 9</b>, and it is <b>resolved</b>: §1 now carries a <i>classic</i> default column
/// measured on the oracle rig, which the parse applies — <c>gradient</c> 1, <c>border</c> 0,
/// <c>axisPosition</c> <c>none</c>, <c>negativeBarColorSameAsPositive</c> 1,
/// <c>direction</c> <c>context</c>. The remaining five keep §1's x14 defaults, still the only
/// values the spec states for them: <paramref name="NegativeBorderSameAsPositive"/>
/// <see langword="true"/> — the one member of the class whose x14 default is 1, so
/// <c>default</c> would be wrong for it where it is right for the rest — and the four colours
/// <see langword="null"/>, because nothing in the file states them and §5.9 derives the effective
/// colour from the flags.</para>
/// <para><b>The probed five are deliberately not §1's x14 defaults.</b> Excel applies neither
/// <c>axisPosition</c> automatic nor <c>negativeBarColorSameAsPositive</c> 0 to a twinless element,
/// and taking those two — as this type's documentation and the parse both did before the probe —
/// draws an axis line and paints negative bars sRGB(255,0,0) where Excel paints plain
/// leading-edge bars in the positive colour. Evidence:
/// The unpublished oracle-probe record FS-04-open-9.</para>
/// <para>Nothing is lost when a twin does exist: the x14 side is parsed into an unmerged
/// <see cref="CfRuleExtension"/>, so FS-04 §1's twin merge — "the x14 attributes it
/// <em>states</em> override the classic ones … an attribute the x14 element omits overrides
/// nothing" — still has every value it needs. In particular the parse never writes an x14
/// default over <paramref name="MinLength"/>, <paramref name="MaxLength"/> or <paramref name="ShowValue"/>,
/// which do have a classic source: x14's own defaults are 0 and 100, and materialising them here
/// would silently destroy the 10/90/1 the classic element states.</para>
/// <para><paramref name="NegativeBorderColor"/> can be null even where
/// <paramref name="NegativeBorderSameAsPositive"/> is clear and §5.9 needs a colour:
/// <c>x14:negativeBorderColor</c> is the one member of that class §1 gives no default, which is
/// <b>FS-04 Open 11</b>. §5.9 states the fallback — the negative bar's own fill colour — and the
/// parse stands in for it with nothing.</para>
/// </remarks>
public sealed record DataBarSpec(
    Cfvo Min,
    Cfvo Max,
    Rgba Fill,
    int MinLength,
    int MaxLength,
    bool ShowValue,
    bool Gradient,
    bool Border,
    Rgba? BorderColor,
    Rgba? NegativeFill,
    Rgba? NegativeBorderColor,
    Rgba? AxisColor,
    DataBarDirection Direction,
    DataBarAxisPosition AxisPosition,
    bool NegativeSameAsPositive,
    bool NegativeBorderSameAsPositive);

/// <summary>An <c>iconSet</c> child (FS-04 §1, §2).</summary>
/// <param name="SetName">
/// <c>@iconSet</c>, default <c>3TrafficLights1</c> (§1). Kept as the file's own string rather
/// than an enum: §5.10 resolves it against its built-in table and reports an unknown name with
/// its own W2508, so narrowing it here would decide that case in the wrong module.
/// </param>
/// <param name="Cfvos">The thresholds, in document order — <c>n</c> for an <c>n</c>-icon set (§5.10).</param>
/// <param name="ShowValue"><c>@showValue</c>, default <see langword="true"/> (§1).</param>
/// <param name="Reverse"><c>@reverse</c>, default <see langword="false"/> (§1).</param>
/// <remarks>
/// <c>@percent</c> is deliberately absent: §1 says it is "ignored — cfvo types are
/// authoritative".
/// </remarks>
public sealed record IconSetSpec(string SetName, IReadOnlyList<Cfvo> Cfvos, bool ShowValue, bool Reverse)
{
    /// <summary>
    /// Whether the set stands in an <c>x14:iconSet</c>, which has more names than the classic element:
    /// stars, triangles and boxes (§5.10).
    /// </summary>
    public bool Newer { get; init; }

    /// <summary>
    /// The <c>x14:cfIcon</c>s of an <c>x14:iconSet</c> with <c>@custom</c>, one for each position from the
    /// lowest up, or <see langword="null"/> for a set that is drawn as it is named.
    /// </summary>
    public IReadOnlyList<CfCustomIcon>? CustomIcons { get; init; }
}

/// <summary>One <c>x14:cfIcon</c>: an icon taken out of a named set (FS-04 §5.10).</summary>
/// <param name="SetName"><c>@iconSet</c>; <c>NoIcons</c> stands for no icon at all.</param>
/// <param name="IconId"><c>@iconId</c>, counted from 0 at the set's lowest, or null when it is no number.</param>
public sealed record CfCustomIcon(string SetName, int? IconId);

/// <summary>
/// One <c>cfRule</c> (FS-04 §1, §2), as written — no priority sort, no <c>stopIfTrue</c>
/// interpretation, no x14 merge. Those are FS-04 §3's and §1's, and this record is their input.
/// </summary>
/// <param name="Priority">
/// <c>@priority</c> — "required, positive int, unique per sheet; duplicates broken by document
/// order" (§1). Recorded as written; the ascending sort is §3 step 2's.
/// </param>
/// <param name="Type">The <c>@type</c>.</param>
/// <param name="StopIfTrue"><c>@stopIfTrue</c>, default <see langword="false"/> (§1).</param>
/// <param name="DxfId">
/// <c>@dxfId</c> — an index into <c>styles.xml</c>'s <c>dxfs</c>, or <see langword="null"/> when
/// the rule claims no differential format. An index that addresses nothing is §3 step 6's W2504.
/// </param>
/// <param name="Ranges">
/// The union of the owning block's <c>@sqref</c>, in document order — §2's "union of sqref,
/// document order".
/// </param>
/// <param name="Operator"><c>@operator</c> (<c>cellIs</c> only), or <see langword="null"/>.</param>
/// <param name="Text"><c>@text</c> (the four text types, §5.2), or <see langword="null"/>.</param>
/// <param name="TimePeriod"><c>@timePeriod</c> (§5.7), or <see langword="null"/>.</param>
/// <param name="Rank"><c>@rank</c> (<c>top10</c>, §5.5), or <see langword="null"/>.</param>
/// <param name="Percent"><c>@percent</c> (<c>top10</c>), default <see langword="false"/>.</param>
/// <param name="Bottom"><c>@bottom</c> (<c>top10</c>), default <see langword="false"/>.</param>
/// <param name="AboveAverage"><c>@aboveAverage</c>, default <see langword="true"/> (§1).</param>
/// <param name="EqualAverage"><c>@equalAverage</c>, default <see langword="false"/> (§1).</param>
/// <param name="StdDev"><c>@stdDev</c> (§5.6), or <see langword="null"/>.</param>
/// <param name="Operands">
/// The <c>formula</c> children classified per §5.1 — 0 to 3 of them. §5 ignores them for every
/// type but <c>cellIs</c>, so they are parsed for every rule and interpreted by none.
/// </param>
/// <param name="ColorScale">The <c>colorScale</c> child, or <see langword="null"/>.</param>
/// <param name="DataBar">The <c>dataBar</c> child, or <see langword="null"/>.</param>
/// <param name="IconSet">The <c>iconSet</c> child, or <see langword="null"/>.</param>
/// <param name="TwinId">
/// <c>extLst/ext[@uri="{B025F937-C7B1-47D3-B67F-A62EFF666E3E}"]/x14:id</c> — the classic half of
/// §1's twin key, or <see langword="null"/> when the rule states no such ext. Kept exactly as
/// written, because §1 compares it to an <c>x14:cfRule/@id</c> "as an ASCII case-insensitive
/// string (a GUID's hex digits are case-insensitive, RFC 4122 §3)" — and that comparison, like
/// the merge it keys and the W2514 it can fail with, is FS-04's.
/// </param>
public sealed record CfRule(
    int Priority,
    CfRuleType Type,
    bool StopIfTrue,
    int? DxfId,
    IReadOnlyList<CellRange> Ranges,
    CfOperator? Operator,
    string? Text,
    TimePeriod? TimePeriod,
    int? Rank,
    bool Percent,
    bool Bottom,
    bool AboveAverage,
    bool EqualAverage,
    int? StdDev,
    IReadOnlyList<CfOperand> Operands,
    ColorScaleSpec? ColorScale,
    DataBarSpec? DataBar,
    IconSetSpec? IconSet,
    string? TwinId)
{
    /// <summary>
    /// Whether FS-04 §1's twin merge took the rule out of the run: its x14 half holds content this
    /// engine does not read, which is reported there. A withheld rule keeps its place, its priority
    /// and its ranges, matches no cell, and owes the report nothing further. Never set by the parse.
    /// </summary>
    public bool Withheld { get; init; }
}

/// <summary>
/// One <c>conditionalFormatting</c> block of a worksheet (FS-01 §3, §4.1; FS-04 §1).
/// </summary>
/// <param name="Ranges">
/// <c>@sqref</c> — the space-separated A1 ranges, in document order. Every rule in the block
/// carries the same union on <see cref="CfRule.Ranges"/>; the block keeps it too, because §3
/// step 1 collects rules "from all <c>conditionalFormatting</c> blocks of the sheet" and the
/// block is what document order is defined over.
/// </param>
/// <param name="Rules">The block's <c>cfRule</c> children, in document order.</param>
/// <param name="Pivot">
/// <c>@pivot</c>. FS-04 §Scope detects pivot-table conditional formatting and reports it
/// <c>unsupported</c> with its own W2513, so the flag is carried for that decision and acted on
/// nowhere in the parse.
/// </param>
public sealed record CfBlock(IReadOnlyList<CellRange> Ranges, IReadOnlyList<CfRule> Rules, bool Pivot);

/// <summary>
/// The <c>x14:dataBar</c> half of an x14 conditional-formatting twin (FS-04 §1), parsed and
/// <b>not</b> merged onto the classic <see cref="DataBarSpec"/>.
/// </summary>
/// <param name="MinLength">
/// <c>@minLength</c>, or <see langword="null"/> when the element states none. Deliberately
/// nullable: §1 gives the x14 attribute a default of 0, and materialising that default here
/// would make an <em>absent</em> attribute indistinguishable from an explicit <c>0</c> — after
/// which §1's "x14 attributes override the classic ones (including minLength/maxLength)" would
/// silently overwrite the classic 10 with a value the file never wrote.
/// </param>
/// <param name="MaxLength">
/// <c>@maxLength</c>, or <see langword="null"/> — the same reading, against a classic 90 and an
/// x14 default of 100.
/// </param>
/// <param name="Border">
/// <c>@border</c>, or <see langword="null"/> when the element states none. Nullable for the same
/// reason as <paramref name="MinLength"/> — see the remarks.
/// </param>
/// <param name="Gradient"><c>@gradient</c>, or <see langword="null"/> when unstated.</param>
/// <param name="Direction"><c>@direction</c>, or <see langword="null"/> when unstated.</param>
/// <param name="AxisPosition"><c>@axisPosition</c>, or <see langword="null"/> when unstated.</param>
/// <param name="NegativeBarColorSameAsPositive">
/// <c>@negativeBarColorSameAsPositive</c>, or <see langword="null"/> when unstated.
/// </param>
/// <param name="NegativeBarBorderColorSameAsPositive">
/// <c>@negativeBarBorderColorSameAsPositive</c>, default <see langword="true"/> (§1) — the x14
/// side of what §5.9 reads off <see cref="DataBarSpec.NegativeBorderSameAsPositive"/>, kept here
/// unmerged like every other attribute of this record. The one attribute of the six that is
/// <b>not</b> nullable; the remarks say why.
/// </param>
/// <param name="BorderColor"><c>x14:borderColor</c>, resolved to sRGB, or <see langword="null"/>.</param>
/// <param name="NegativeFillColor"><c>x14:negativeFillColor</c>, or <see langword="null"/>.</param>
/// <param name="NegativeBorderColor"><c>x14:negativeBorderColor</c>, or <see langword="null"/>.</param>
/// <param name="AxisColor"><c>x14:axisColor</c>, or <see langword="null"/>.</param>
/// <param name="Cfvos">
/// The <c>x14:cfvo</c> children in document order — where §1's <see cref="CfvoType.AutoMin"/>
/// and <see cref="CfvoType.AutoMax"/> appear.
/// </param>
/// <remarks>
/// <para><b>Statedness is what this record is for.</b> FS-04 §1's twin merge turns on which
/// attributes the x14 element <em>stated</em> — "an attribute the x14 element omits overrides
/// nothing" — so every attribute whose absence the merge has to see is nullable, and an absent one
/// arrives <see langword="null"/> rather than as the x14 schema default. Materialising that
/// default here would make an absent attribute indistinguishable from an explicitly written one,
/// after which the merge could not tell them apart. That is the hazard <paramref name="MinLength"/>
/// and <paramref name="MaxLength"/> have always been nullable for, and for
/// <paramref name="AxisPosition"/> and <paramref name="NegativeBarColorSameAsPositive"/> it is
/// <b>observable</b>: §1's classic default column reads <c>none</c> and <c>1</c> where the x14
/// defaults read <c>automatic</c> and <c>0</c>, and those two between them draw an axis line and
/// paint negative bars sRGB(255,0,0) on data §5.9 otherwise renders as plain leading-edge bars in
/// the positive colour. <paramref name="Border"/>, <paramref name="Gradient"/> and
/// <paramref name="Direction"/> are nullable for the same honesty rather than for a difference:
/// their two columns happen to agree.</para>
/// <para><b>Why <paramref name="NegativeBarBorderColorSameAsPositive"/> alone is not.</b> It is
/// the one member of the class whose x14 default (<c>1</c>) is also the value §1's merge applies
/// when no twin states it — that bullet sends it to "this section's x14 defaults", not to the
/// classic default column. Its statedness therefore carries no information: an explicit
/// <c>1</c> and an absent attribute merge to the same <see langword="true"/>, and a nullable
/// member would offer a distinction with nothing behind it.</para>
/// <para><b>A malformed value reads as unstated.</b> <c>axisPosition="sideways"</c> is reported
/// (W2010) and arrives <see langword="null"/> — the answer
/// <c>XmlAttributes.ReadOptionalBoolean</c>, <c>ReadIndex</c> and <c>ReadDouble</c> already give:
/// "the file stated nothing usable, W2010 says so, and the module that owns the default applies
/// it". The module that owns these defaults is FS-04 §1.</para>
/// </remarks>
public sealed record CfDataBarExtension(
    int? MinLength,
    int? MaxLength,
    bool? Border,
    bool? Gradient,
    DataBarDirection? Direction,
    DataBarAxisPosition? AxisPosition,
    bool? NegativeBarColorSameAsPositive,
    bool NegativeBarBorderColorSameAsPositive,
    Rgba? BorderColor,
    Rgba? NegativeFillColor,
    Rgba? NegativeBorderColor,
    Rgba? AxisColor,
    IReadOnlyList<Cfvo> Cfvos);

/// <summary>
/// Which content of an <c>x14:cfRule</c> subtree FS-04 §1's x14 read list does not name — the
/// subject FS-04's W2501 reports, named rather than counted (FS-04 Open 14).
/// </summary>
/// <remarks>
/// <para><b>The element, never the subtree.</b> Open 14's branch is "widen
/// <see cref="CfRuleExtension"/> to name the unread element (an enum, not the subtree — FS-01 §3
/// owns the read list and this must not become a second parse of x14)". So each member names an
/// element the reader <em>met and did not read</em>, at the one level it walks, and nothing is
/// modelled from inside it. A flags enum and not a plain one because a rule may hold more than one
/// such element, and an OR is order-free where "the first one seen" would make the report depend
/// on document order.</para>
/// <para><b>Why <see cref="CfIconList"/> is narrow.</b> An <c>x14:cfIcon</c> belongs into an
/// <c>x14:iconSet</c>, where it is read (§5.10). This member is one written as a direct child of
/// <c>x14:cfRule</c>.</para>
/// </remarks>
[Flags]
public enum CfUnreadX14Content
{
    /// <summary>Everything the subtree holds is on §1's read list.</summary>
    None = 0,

    /// <summary>An <c>x14:iconSet</c> child of an <c>x14:cfRule</c> of another type than <c>iconSet</c>.</summary>
    IconSet = 1,

    /// <summary>An <c>x14:colorScale</c> child of the <c>x14:cfRule</c>.</summary>
    ColorScale = 2,

    /// <summary>An <c>x14:cfIcon</c> child of the <c>x14:cfRule</c> itself.</summary>
    CfIconList = 4,

    /// <summary>
    /// Anything else: another <c>x14:cfRule</c> child (an <c>xm:f</c>, an <c>x14:dxf</c>, …), or a
    /// child of the <c>x14:dataBar</c> that is neither <c>x14:cfvo</c> nor one of §1's four
    /// colours.
    /// </summary>
    Other = 8,
}

/// <summary>
/// One <c>x14:cfRule</c> from the sheet's <c>extLst</c> (FS-04 §1) — the unmerged parallel
/// carrier the twin-merge reads.
/// </summary>
/// <param name="Id">
/// <c>@id</c>, this half of the GUID §1's twin key matches on — the other half is the classic
/// rule's own <c>x14:id</c> ext. <see langword="null"/> when the element states none, which §1
/// makes unmatchable (its W2514).
/// </param>
/// <param name="Type">
/// <c>@type</c> when it names one of §5's eighteen values, otherwise <see langword="null"/>.
/// </param>
/// <param name="Ranges">
/// The sibling <c>xm:sqref</c>, parsed as A1 ranges in document order — the other half of §1's
/// twin key. Kept as written: §1 compares it to the classic rule's ranges <em>as a cell set</em>,
/// not element-wise, so the order and the split of the ranges here carry no meaning for the match.
/// </param>
/// <param name="DataBar">
/// The <c>x14:dataBar</c> child, or <see langword="null"/> when the rule carries none.
/// </param>
/// <param name="UnreadContent">
/// Which content §1's read list does not name the <c>x14:cfRule</c> subtree was found to hold, or
/// <see cref="CfUnreadX14Content.None"/> when it holds none. §1 sends "any other x14-only rule
/// content" to FS-04's W2501, so the fact is detected here and reported there — and it is
/// an enum rather than a boolean so that the report can name the element (FS-04 Open 14 (b)).
/// An <c>x14:cfvo</c> carrying an <c>xm:f</c> is <em>not</em> among them since RE-1177: §1 puts
/// that text on the read list and it reaches <see cref="Cfvo.Formula"/>.
/// </param>
/// <remarks>
/// <b>Never merged onto the classic rule</b> here. FS-04 §1 owns the override — "when a twin exists,
/// the x14 attributes it <em>states</em> override the classic ones … an attribute the x14 element
/// omits overrides nothing" — and a merge performed at parse would consume the one distinction
/// that rule needs: which values the x14 element actually stated. <see cref="Id"/> is likewise
/// only one half of §1's twin key; the other is the classic rule's own
/// <c>extLst/ext[@uri="{B025F937-C7B1-47D3-B67F-A62EFF666E3E}"]/x14:id</c>, which reaches
/// <see cref="CfRule.TwinId"/>. Both halves have to agree, because <c>xm:sqref</c> alone cannot
/// choose between rules that all share their block's <c>@sqref</c> — and testing them, like the
/// merge they key, is FS-04's.
/// </remarks>
public sealed record CfRuleExtension(
    string? Id,
    CfRuleType? Type,
    IReadOnlyList<CellRange> Ranges,
    CfDataBarExtension? DataBar,
    CfUnreadX14Content UnreadContent)
{
    /// <summary>
    /// <c>@priority</c>, any whole number, zero and below among them. A rule that states one stands by
    /// itself, beside the classic ones; one that states none only adds to the classic rule of its id (§1,
    /// measured).
    /// </summary>
    public int? Priority { get; init; }

    /// <summary><c>@stopIfTrue</c>.</summary>
    public bool StopIfTrue { get; init; }

    /// <summary>The <c>x14:iconSet</c> child of a rule of that type (§5.10).</summary>
    public IconSetSpec? IconSet { get; init; }

    /// <summary><c>@pivot</c> of the <c>x14:conditionalFormatting</c> the rule stands in.</summary>
    public bool Pivot { get; init; }
}
