using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The generator behind the FS-04 <b>open-decision probe inputs</b> under
/// <c>spec/fixtures/CF/open-*/</c>. A sibling of <see cref="CfFixtures"/> rather than more methods
/// on it: that type owns FS-04 Open 9's workbook, which is also a parse fixture with its own
/// assertions, and these nine exist only to be handed to desktop Excel so an open decision can be
/// settled by measurement instead of inference (<c>docs/DEVELOPMENT.md</c> §5, clean-room rule).
/// </summary>
/// <remarks>
/// <para>
/// Every workbook here is an <b>oracle-probe input, not a render fixture</b>. Nothing asserts what
/// Rendlio draws for one; the assertions in <c>CfProbeFixtureTests</c> pin the markup that makes
/// each one a valid question, because a probe input whose rules drifted would answer a different
/// question than its record claims.
/// </para>
/// <para>
/// Three constraints every workbook here obeys, all three of them measured rather than assumed —
/// they are the causes the unpublished oracle-probe record cf-blocks-parse-refusal §4 isolated
/// for a package desktop Excel refused to open, and an oracle input Excel refuses is not an oracle
/// input at all:
/// </para>
/// <list type="number">
/// <item>every <c>cfRule/@dxfId</c> resolves to a <c>dxf</c> this generator writes (§4.2);</item>
/// <item>every <c>cellIs</c> rule states <c>@operator</c> (§4.3);</item>
/// <item>no theme part exists and no colour is stated by theme index (§4.1) — every colour is an
/// explicit <c>@rgb</c>, which also keeps the readings independent of theme resolution.</item>
/// </list>
/// </remarks>
internal static class CfProbeFixtures
{
    /// <summary>FS-04 Open 1 — mixed-type ordering in <c>cellIs</c> (Number vs Text vs Bool).</summary>
    internal const string MixedTypeOrdering = "CF/open-1-mixed-type-ordering";

    /// <summary>FS-04 Open 2 — whether Excel swaps a reversed <c>between</c>'s operands.</summary>
    internal const string ReversedBetween = "CF/open-2-reversed-between";

    /// <summary>FS-04 Open 3 — text-rule serialization of a numeric cell: General or display.</summary>
    internal const string TextRuleNumericSerialization = "CF/open-3-text-rule-numeric-serialization";

    /// <summary>FS-04 Open 4 — <c>duplicateValues</c> keying: number 1 vs text "1", and G15 equality.</summary>
    internal const string DuplicateKeying = "CF/open-4-duplicate-keying";

    /// <summary>FS-04 Open 5 — how <c>top10</c> rounds <c>n × rank / 100</c>.</summary>
    internal const string Top10PercentRounding = "CF/open-5-top10-percent-rounding";

    /// <summary>FS-04 Open 6 — whether an <c>automatic</c> data-bar axis is purely proportional.</summary>
    internal const string DataBarAutomaticAxis = "CF/open-6-data-bar-automatic-axis";

    /// <summary>FS-04 Open 7 — icon glyph size and placement at three row heights.</summary>
    internal const string IconGlyphMetrics = "CF/open-7-icon-glyph-metrics";

    /// <summary>FS-04 Open 8 — what a <c>colorScale</c> paints when every value is equal.</summary>
    internal const string ColorScaleDegenerate = "CF/open-8-color-scale-degenerate";

    /// <summary>FS-04 Open 11 — a negative bar's border when <c>x14:negativeBorderColor</c> is absent.</summary>
    internal const string NegativeBorderColorAbsent = "CF/open-11-negative-border-color-absent";

    /// <summary>FS-04 Open 13 — whether a twin's <c>x14:cfvo</c> pair replaces the classic pair.</summary>
    internal const string X14CfvoTwin = "CF/open-13-x14-cfvo-twin";

    /// <summary>The sheet name every workbook here declares.</summary>
    internal const string ProbeSheet = "Probe";

    /// <summary>
    /// The second sheet <see cref="X14CfvoTwin"/> declares, carrying the <c>xm:f</c> arm of FS-04
    /// Open 13. The only probe input in this set with more than one sheet: the row names two twin
    /// shapes — <c>autoMin</c>/<c>autoMax</c> and <c>formula</c> — and putting them on one sheet
    /// would make every bar on it answer two questions at once.
    /// </summary>
    internal const string X14CfvoTwinFormulaSheet = "Fx";

    /// <summary>
    /// Column width, in Excel character units, of every probed column. Wide enough that a data
    /// bar's length and an icon's leading inset are tens of points rather than single digits, so
    /// the geometry probes (Open 6, Open 7) need no sub-point measurement.
    /// </summary>
    internal const double ProbeColumnWidth = 18d;

    /// <summary>
    /// The four row heights Open 7 measures an icon at, in points, shortest first. The first three
    /// are the size bands — 9 and 12 pt are the two where §5.10's clamp is active, and it takes both
    /// of them to identify the constant it subtracts rather than merely refute one; 15 pt is the
    /// shortest that does not clamp. The last is the placement band, tall enough that four vertical
    /// alignments put four glyphs in four different places. <see cref="BuildIconGlyphMetrics"/>
    /// reads its bands from here, so this list and the workbook cannot drift apart.
    /// </summary>
    internal static IReadOnlyList<double> IconRowHeights => [9d, 12d, 15d, 60d];

    // --- Highlight colours. Deliberately far apart in sRGB: every matching-semantics probe reads
    // its answer off `Range.DisplayFormat.Interior.Color`, which returns one packed integer per
    // cell, so two colours that a human would call "both blue" are the same failure as no reading
    // at all.
    private const string Red = "FFFF0000";
    private const string Green = "FF00B050";
    private const string Blue = "FF0070C0";
    private const string Amber = "FFFFC000";
    private const string Purple = "FF7030A0";
    private const string Teal = "FF00B0B0";
    private const string Pink = "FFFF66CC";
    private const string Olive = "FF808000";
    private const string Maroon = "FF993300";
    private const string Navy = "FF002060";
    private const string Lime = "FF92D050";
    private const string Orange = "FFED7D31";
    private const string Slate = "FF595959";

    // --- Data-bar colours for the geometry probes, chosen so each candidate answer is a distinct
    // PDF operand triple.
    private const string BarFill = "FF0000FF";           // 0 0 1 rg
    private const string BarBorder = "FF00B050";         // the positive border
    private const string NegativeFill = "FFFF00FF";      // the negative bar's own fill
    private const string StatedNegativeBorder = "FFFFC000";
    private const string AxisBlack = "FF000000";

    /// <summary>The grey a "ruler" cell is filled with — see <see cref="BuildDataBarAutomaticAxis"/>.</summary>
    private const string RulerGrey = "FFD9D9D9";

    private const string StylesContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string OfficeDocumentRelationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    // --- The two x14 twin ids Open 6 and Open 11 use. Fixed literals, never generated: FS-00 §3 R4
    // is about the engine, but a fixture whose bytes changed run to run could not carry a SHA-256
    // in a probe record at all.
    private const string AxisTwinA = "{4B1F2C60-0A11-4E5B-9C33-1D7E8A2F5601}";
    private const string AxisTwinB = "{4B1F2C60-0A11-4E5B-9C33-1D7E8A2F5602}";
    private const string AxisTwinC = "{4B1F2C60-0A11-4E5B-9C33-1D7E8A2F5603}";
    private const string BorderTwinA = "{9E33A7D4-51C8-4A20-8B6F-2C0D4E7B1101}";
    private const string BorderTwinB = "{9E33A7D4-51C8-4A20-8B6F-2C0D4E7B1102}";

    /// <summary>Every fixture this generator can produce, in open-decision order.</summary>
    internal static IReadOnlyList<string> All =>
    [
        MixedTypeOrdering,
        ReversedBetween,
        TextRuleNumericSerialization,
        DuplicateKeying,
        Top10PercentRounding,
        DataBarAutomaticAxis,
        IconGlyphMetrics,
        ColorScaleDegenerate,
        NegativeBorderColorAbsent,
        X14CfvoTwin,
    ];

    /// <summary>
    /// The subset that is <b>queued to the FS-13 oracle rig</b> rather than observed on a dev box.
    /// Open 3's answer has a locale surface (both candidate serializations carry locale-dependent
    /// separators), so it may not be settled ad-hoc — the RE-34 precedent. Its workbook is authored all
    /// the same, because a queue entry with no input is a wish.
    /// </summary>
    internal static IReadOnlyList<string> QueuedToRig => [TextRuleNumericSerialization];

    /// <summary>
    /// The two whose rows were answered from another workbook, <c>fs04-cf-paint-author.py</c>'s, on
    /// 2026-12-29, beside a dozen more of a bar's colours and thresholds (FS-04 §1).
    /// </summary>
    internal static IReadOnlyList<string> AnsweredByThePaintProbe => [NegativeBorderColorAbsent, X14CfvoTwin];

    /// <summary>Builds a fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id of one of <see cref="All"/>.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static byte[] Build(string fixture) => fixture switch
    {
        MixedTypeOrdering => BuildMixedTypeOrdering(),
        ReversedBetween => BuildReversedBetween(),
        TextRuleNumericSerialization => BuildTextRuleNumericSerialization(),
        DuplicateKeying => BuildDuplicateKeying(),
        Top10PercentRounding => BuildTop10PercentRounding(),
        DataBarAutomaticAxis => BuildDataBarAutomaticAxis(),
        IconGlyphMetrics => BuildIconGlyphMetrics(),
        ColorScaleDegenerate => BuildColorScaleDegenerate(),
        NegativeBorderColorAbsent => BuildNegativeBorderColorAbsent(),
        X14CfvoTwin => BuildX14CfvoTwin(),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown CF probe fixture."),
    };

    // ---------------------------------------------------------------------------------------
    // Open 1 — mixed-type ordering in cellIs.
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// FS-04 §5.1's mixed-class table, asked exactly as the Open 1 row words it: a column of
    /// <c>1</c>, <c>"1"</c>, <c>"a"</c>, <c>TRUE</c> and blank, under the three rules
    /// <c>&gt;0</c>, <c>="a"</c> and <c>&lt;"b"</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// One rule per column over seven identical copies of the data, rather than seven rules over
    /// one column. Overlapping matches on a single column would compose by §6's facet rules and
    /// priority, so a cell's resolved fill would no longer say which rule matched it — and the
    /// question is per rule.
    /// </para>
    /// <para>
    /// Columns D, E and F are beyond the three rules the Open 1 row names, and they are not scope
    /// creep: §5.1's mixed-class bullet is <b>one sentence</b> covering five clauses — equal,
    /// notEqual, the ordering operators, between and notBetween — and the row's three rules reach
    /// only two of them. An amendment that corrected the clauses those three measure and left the
    /// other three saying something the same probe could have checked would be exactly the guess
    /// this spike exists to remove.
    /// </para>
    /// </remarks>
    private static byte[] BuildMixedTypeOrdering()
    {
        // Row 6 is written nowhere: a truly absent cell is what §5.1's "Blank cell" row is about,
        // and an empty `<c/>` is a different construct.
        ProbeRow[] rows =
        [
            Row(2, [.. Copies(7, column => Number(column, "1"))]),
            Row(3, [.. Copies(7, column => Text(column, "1"))]),
            Row(4, [.. Copies(7, column => Text(column, "a"))]),
            Row(5, [.. Copies(7, column => Bool(column, true))]),
        ];

        ProbeBlock[] blocks =
        [
            new("A2:A6", CellIs(0, 1, "greaterThan", "0")),
            new("B2:B6", CellIs(1, 2, "equal", "\"a\"")),
            new("C2:C6", CellIs(2, 3, "lessThan", "\"b\"")),
            new("D2:D6", CellIs(3, 4, "notEqual", "\"a\"")),
            new("E2:E6", CellIs(4, 5, "between", "0", "100")),
            new("F2:F6", CellIs(5, 6, "notBetween", "0", "100")),

            // Both of E's operands are Numbers, so E and F cannot separate "mixed classes never
            // match an ordering operator" from "the classes are ranked and Text outranks every
            // Number" — both predict exactly what E highlights. G's operands STRADDLE the class
            // boundary, and there the two models disagree on every Text cell.
            new("G2:G6", CellIs(6, 7, "between", "0", "\"z\"")),
        ];

        return Package(
            Sheet("A2:G6", 1, 7, rows, blocks),
            Styles(dxfFills: [Red, Green, Blue, Amber, Purple, Teal, Pink]));
    }

    // ---------------------------------------------------------------------------------------
    // Open 2 — a reversed `between`.
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// FS-04 §5.1's <c>between</c> bullet: the Open 2 row's "between 5 and 1 over 0..6", with the
    /// correctly-ordered rule beside it as the control and both <c>notBetween</c> orderings after
    /// it.
    /// </summary>
    /// <remarks>
    /// The control is what makes the reversed column readable: a reversed <c>between</c> that
    /// highlights nothing is the FS's documented answer, and it is also what a rule Excel declined
    /// to evaluate at all would look like. §5.1 states <c>notBetween</c> as <c>between</c>'s
    /// negation, so whether a swap propagates to it is measured here rather than inferred from the
    /// <c>between</c> reading.
    /// </remarks>
    private static byte[] BuildReversedBetween()
    {
        ProbeRow[] rows =
        [
            .. Enumerable.Range(0, 7).Select(offset => Row(
                2 + offset,
                [
                    Number(1, offset), Number(2, offset), Number(3, offset), Number(4, offset),
                ])),
        ];

        ProbeBlock[] blocks =
        [
            new("A2:A8", CellIs(0, 1, "between", "5", "1")),
            new("B2:B8", CellIs(1, 2, "between", "1", "5")),
            new("C2:C8", CellIs(2, 3, "notBetween", "5", "1")),
            new("D2:D8", CellIs(3, 4, "notBetween", "1", "5")),
        ];

        return Package(
            Sheet("A2:D8", 1, 4, rows, blocks),
            Styles(dxfFills: [Red, Green, Blue, Amber]));
    }

    // ---------------------------------------------------------------------------------------
    // Open 3 — text rules over numeric cells. QUEUED to the FS-13 rig.
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// FS-04 §5.2's "Number → the cached value formatted with the General format", asked against
    /// three numeric cells whose display differs from their General serialization in three
    /// different ways: a date serial, a grouped decimal, and a percentage.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each rule carries the derived <c>&lt;formula&gt;</c> Excel's own writer emits for a text
    /// rule. FS-04 §5 ignores those formulas for every type but <c>cellIs</c>, so their presence
    /// changes nothing Rendlio reads — but a text rule Excel wrote always has one, and this
    /// workbook has to be the shape Excel evaluates rather than the minimum Rendlio parses.
    /// </para>
    /// <para>
    /// That formula is also the confound this fixture is queued for. <c>SEARCH</c> coerces its
    /// second argument through a serialization of its own, so if Excel's <c>containsText</c> is
    /// driven by the derived formula the answer is one thing, and if it is driven by an internal
    /// display-text path it is another — and both candidate serializations carry locale-dependent
    /// separators. Neither may be settled on one dev box in one locale.
    /// </para>
    /// </remarks>
    private static byte[] BuildTextRuleNumericSerialization()
    {
        // 45366 is 2024-03-15 in the 1900 date system; 1234.5 and 0.25 differ from their General
        // serialization in the group separator and the percent sign respectively.
        ProbeRow[] rows =
        [
            Row(2, [Number(1, 45366, 1), Number(2, 45366, 1), Number(3, 45366, 1)]),
            Row(3, [Number(1, 1234.5, 2), Number(2, 1234.5, 2), Number(3, 1234.5, 2)]),
            Row(4, [Number(1, 0.25, 3), Number(2, 0.25, 3), Number(3, 0.25, 3)]),
        ];

        ProbeBlock[] blocks =
        [
            new("A2:A4", ContainsText(0, 1, "2024", "A2")),
            new("B2:B4", ContainsText(1, 2, "1234.5", "B2")),
            new("C2:C4", ContainsText(2, 3, "%", "C2")),
        ];

        return Package(
            Sheet("A2:C4", 1, 3, rows, blocks),
            Styles(
                numberFormats: ["yyyy\\-mm\\-dd", "#,##0.00", "0%"],
                cellFormats: [new(164, null), new(165, null), new(166, null)],
                dxfFills: [Red, Green, Blue]));
    }

    // ---------------------------------------------------------------------------------------
    // Open 4 — duplicateValues keying.
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// FS-04 §5.4's key function, asked in both halves the Open 4 row names: whether number
    /// <c>1</c> and text <c>"1"</c> share a key, and whether <c>G15</c> equality makes
    /// <c>0.1 + 0.2</c> a duplicate of <c>0.3</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Column C is the positive control and is not decoration: "nothing highlighted" is the FS's
    /// documented answer for both halves, and it is also what a <c>duplicateValues</c> rule Excel
    /// declined to evaluate would produce. Column D asks the first half through
    /// <c>uniqueValues</c>, whose answer must be the exact complement of column A's — a pair that
    /// disagreed would mean the reading is not measuring the key function at all.
    /// </para>
    /// <para>
    /// Columns E, F and G go past the Open 4 row's wording for the reason column D through F of
    /// <see cref="BuildMixedTypeOrdering"/> do: §5.4's key function is <b>one expression</b> and
    /// the row's two halves reach only part of it. E asks whether the <c>caseFold</c> in
    /// <c>"T:" + caseFold(s)</c> is real; F and G ask whether <c>"B:TRUE"</c> is a key of its own
    /// or collapses into the text or numeric one — the same cross-class question as A, from the
    /// two remaining sides. Any amendment to that expression has to state all four.
    /// </para>
    /// </remarks>
    private static byte[] BuildDuplicateKeying()
    {
        // 0.30000000000000004 is the IEEE-754 double nearest 0.1 + 0.2, written to 17 significant
        // digits — the form a round-tripping producer stores, and the one whose G15 rendering is
        // exactly "0.3".
        ProbeRow[] rows =
        [
            Row(2, [
                Number(1, "1"), Number(2, "0.30000000000000004"), Number(3, "5"), Number(4, "1"),
                Text(5, "a"), Bool(6, true), Number(7, "1"), Number(8, "1"), Number(9, "1")]),
            Row(3, [
                Text(1, "1"), Number(2, "0.3"), Number(3, "5"), Text(4, "1"),
                Text(5, "A"), Text(6, "TRUE"), Bool(7, true), Text(8, "1.0"), Text(9, "01")]),
            Row(4, [
                Number(1, "2"), Number(2, "2"), Number(3, "7"), Number(4, "2"),
                Text(5, "b"), Number(6, "2"), Number(7, "2"), Number(8, "2"), Number(9, "2")]),
        ];

        ProbeBlock[] blocks =
        [
            new("A2:A4", Simple("duplicateValues", 0, 1)),
            new("B2:B4", Simple("duplicateValues", 0, 2)),
            new("C2:C4", Simple("duplicateValues", 0, 3)),
            new("D2:D4", Simple("uniqueValues", 1, 4)),
            new("E2:E4", Simple("duplicateValues", 0, 5)),
            new("F2:F4", Simple("duplicateValues", 0, 6)),
            new("G2:G4", Simple("duplicateValues", 0, 7)),

            // H and I exist because column A can only report THAT number 1 and text "1" share a
            // key, and §5.4 has to state a key function rather than a coincidence. Two mechanisms
            // predict A equally: the text is parsed as a number, or the number is serialized as
            // text. "1.0" and "01" parse to 1 and serialize to neither, so they separate the two —
            // and the second mechanism would also explain the G15 equality column B measures,
            // which the first would not.
            new("H2:H4", Simple("duplicateValues", 0, 8)),
            new("I2:I4", Simple("duplicateValues", 0, 9)),
        ];

        return Package(
            Sheet("A2:I4", 1, 9, rows, blocks),
            Styles(dxfFills: [Red, Green]));
    }

    // ---------------------------------------------------------------------------------------
    // Open 5 — top10 percent rounding.
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// FS-04 §5.5's <c>k = floor(n × rank / 100)</c>, asked at six percent ranks over the Open 5
    /// row's seven values so floor, round and ceiling each predict a different count — and then, in
    /// a second block of twenty, at the two <c>@rank="0"</c> forms those seven cannot tell apart.
    /// </summary>
    /// <remarks>
    /// <para>
    /// In the narrow block, columns A–I, n = 7 and the six percent ranks are chosen so that no two
    /// candidate rules agree across all of them — a single rank can refute <c>floor</c> without
    /// identifying what replaced it:
    /// </para>
    /// <list type="bullet">
    /// <item>rank 10 → 0.7: floor 0 (no highlight at all), round 1, ceiling 1;</item>
    /// <item>rank 30 → 2.1: floor 2, round 2, ceiling 3;</item>
    /// <item>rank 50 → 3.5: floor 3, round 4 (half up or half even), ceiling 4;</item>
    /// <item>rank 80 → 5.6: floor 5, round 6, ceiling 6 — the case that separates
    /// <c>max(1, floor)</c> from <c>round half down</c>, which ranks 10, 30 and 50 alone cannot;</item>
    /// <item>rank 1 → 0.07: floor 0, <c>max(1, floor)</c> 1, round 0 — the same separation from the
    /// other end, and the only rank here that can reach §5.5's "k ≤ 0 → no matches" clause at all
    /// if a floor with no minimum is what Excel does;</item>
    /// <item>rank 100 → 7: every candidate says all seven, which is §5.5's <c>k ≥ n</c> clause.</item>
    /// </list>
    /// <para>
    /// Columns H and I state <c>rank="0"</c> — H through the percent branch, I through the plain
    /// one — which is the only input that can reach §5.5's "k ≤ 0 → no matches" clause at all.
    /// Column D states a plain <c>@rank</c> of 3, a rule form whose count the FS does not leave
    /// open, so an empty percent column is distinguishable from a <c>top10</c> the read-out never
    /// saw.
    /// </para>
    /// <para>
    /// <b>The wide block, columns J–M over twenty values, exists because n = 7 cannot say what
    /// <c>@rank="0"</c> means.</b> Two models fit H = 1 and I = 7 equally: a substitution of the
    /// attribute's default 10 before either branch runs, and no substitution at all — the percent
    /// branch's own <c>max(1, floor)</c> giving H, and a plain branch that treats <c>k ≤ 0</c> as
    /// "every numeric cell" giving I. At n = 20 they separate on both branches at once, and each of
    /// the four outcomes names one model rather than merely refuting one:
    /// </para>
    /// <list type="bullet">
    /// <item><b>J</b> — <c>rank=0 percent</c>: 2 under substitution (<c>floor(20 × 10 / 100)</c>),
    /// 1 without it (<c>max(1, floor(0))</c>).</item>
    /// <item><b>K</b> — plain <c>rank=0</c>: 10 under substitution, all 20 without it.</item>
    /// <item><b>L</b>, <b>M</b> — the same two rules with <c>rank="10"</c> stated explicitly. They
    /// are the controls, and they are load-bearing twice over: they are what a substitution would
    /// make J and K byte-identical to, and 2 and 10 are small counts that a misread column could
    /// otherwise produce by accident.</item>
    /// </list>
    /// </remarks>
    private static byte[] BuildTop10PercentRounding()
    {
        // Both blocks read 10 × (row − 1), so a value's rank within its block is its row and no
        // read-out has to sort anything. The narrow block stops at row 8; the wide one runs on.
        const int Narrow = 7;
        const int Wide = 20;

        static ProbeCell[] WideCells(int offset) =>
            [.. Enumerable.Range(10, 4).Select(column => Number(column, 10 * (offset + 1)))];

        ProbeRow[] rows =
        [
            .. Enumerable.Range(0, Narrow).Select(offset => Row(
                2 + offset,
                [.. Copies(9, column => Number(column, 10 * (offset + 1))), .. WideCells(offset)])),
            .. Enumerable.Range(Narrow, Wide - Narrow).Select(offset => Row(
                2 + offset,
                WideCells(offset))),
        ];

        ProbeBlock[] blocks =
        [
            new("A2:A8", Top10(0, 1, rank: 10, percent: true)),
            new("B2:B8", Top10(1, 2, rank: 30, percent: true)),
            new("C2:C8", Top10(2, 3, rank: 50, percent: true)),
            new("D2:D8", Top10(3, 4, rank: 3, percent: false)),
            new("E2:E8", Top10(4, 5, rank: 80, percent: true)),
            new("F2:F8", Top10(5, 6, rank: 1, percent: true)),
            new("G2:G8", Top10(6, 7, rank: 100, percent: true)),
            new("H2:H8", Top10(7, 8, rank: 0, percent: true)),

            // §5.5 computes k from @rank on BOTH branches, and its "k ≤ 0 → no matches" clause is
            // written once for both. H reaches that clause through the percent branch; this column
            // is the only way to reach it through the other one.
            new("I2:I8", Top10(8, 9, rank: 0, percent: false)),

            // The wide block: the same two zero-rank rules over twenty values, each beside the
            // explicit rank-10 rule a substitution would make it identical to.
            new("J2:J21", Top10(9, 10, rank: 0, percent: true)),
            new("K2:K21", Top10(10, 11, rank: 0, percent: false)),
            new("L2:L21", Top10(11, 12, rank: 10, percent: true)),
            new("M2:M21", Top10(12, 13, rank: 10, percent: false)),
        ];

        return Package(
            Sheet("A2:M21", 1, 13, rows, blocks),
            Styles(dxfFills:
            [
                Red, Green, Blue, Amber, Purple, Teal, Pink, Olive, Maroon,
                Navy, Lime, Orange, Slate,
            ]));
    }

    // ---------------------------------------------------------------------------------------
    // Open 6 — the automatic data-bar axis.
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// FS-04 §5.9's <c>automatic</c> bullet, asked over the Open 6 row's asymmetric
    /// <c>barMin = −1000, barMax = 10</c>, with two calibration blocks beside it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// §5.9's <c>automatic</c> branch puts the axis at <c>p(0)</c>, which on this data is
    /// <c>1000/1010 = 99.0 %</c> of the usable width — pure proportionality. A capped axis would
    /// sit anywhere short of that, and the two calibration blocks are what turn "short of that"
    /// into a number rather than an impression:
    /// </para>
    /// <list type="bullet">
    /// <item><b>B</b> — the same rule over symmetric <c>−10…10</c> data, whose axis must land at
    /// 50 % under every candidate rule. It calibrates the measurement itself: if B's axis is not at
    /// half the usable width, the reading of A is measuring the wrong thing.</item>
    /// <item><b>C</b> — the same asymmetric data under <c>axisPosition="middle"</c>, whose axis
    /// §5.9 fixes at <c>0.5 × usable</c> independently of the data. Together with B it separates
    /// "Excel caps the automatic axis" from "Excel treats automatic as middle".</item>
    /// </list>
    /// <para>
    /// <c>gradient="0"</c> throughout: a solid bar is one <c>re f</c> in the exported PDF, where a
    /// gradient is an axial shading whose extent has to be recovered from a pattern matrix. The
    /// question is the axis position, not the fill style, so the fill style is chosen to be
    /// readable. <c>minLength</c>/<c>maxLength</c> are stated as 0/100 for the same reason: it makes
    /// <c>p(v)</c> equal to <c>u(v)</c>, so a measured x is directly a proportion.
    /// </para>
    /// <para>
    /// Row 8's three grey cells are the <b>ruler</b>. A cell fill is painted whatever the cell
    /// holds, so those three rectangles give the exported page the exact left edge and width of
    /// each measured column — the frame every bar and axis x is then a fraction of. Without them a
    /// measured x is a number in PDF user space and nothing else.
    /// </para>
    /// </remarks>
    private static byte[] BuildDataBarAutomaticAxis()
    {
        double[] asymmetric = [-1000, -500, 0, 5, 10];
        double[] symmetric = [-10, -5, 0, 5, 10];

        ProbeRow[] rows =
        [
            .. Enumerable.Range(0, 5).Select(offset => Row(
                2 + offset,
                [
                    Number(1, asymmetric[offset]),
                    Number(2, symmetric[offset]),
                    Number(3, asymmetric[offset]),
                ])),
            Row(8, [Styled(1, 1), Styled(2, 1), Styled(3, 1)]),
        ];

        ProbeBlock[] blocks =
        [
            new("A2:A6", ClassicBar(1, BarFill, AxisTwinA)),
            new("B2:B6", ClassicBar(2, BarFill, AxisTwinB)),
            new("C2:C6", ClassicBar(3, BarFill, AxisTwinC)),
        ];

        string extLst = X14DataBars(
            (AxisTwinA, "A2:A6", X14Bar("automatic", border: false, negativeBorderStated: null)),
            (AxisTwinB, "B2:B6", X14Bar("automatic", border: false, negativeBorderStated: null)),
            (AxisTwinC, "C2:C6", X14Bar("middle", border: false, negativeBorderStated: null)));

        return Package(
            Sheet("A2:C8", 1, 3, rows, blocks, extLst),
            Styles(cellFills: [RulerGrey], cellFormats: [new(null, 2)]));
    }

    // ---------------------------------------------------------------------------------------
    // Open 7 — icon glyph size and placement.
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// FS-04 §5.10's "icon square side = min(12 pt, cellHeight − 1.5 pt), vertically centred,
    /// leading inset 1.5 pt", asked at <see cref="IconRowHeights"/>' four row heights.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Column A carries four blocks at four row heights — 9, 12, 15 and 60 pt — so the only thing
    /// that varies between them is the clamp's input. §5.10 predicts sides of 7.5, 10.5, 12 and
    /// 12 pt: the two short blocks are where the clamp is active and where the constant subtracted
    /// from the row height is identifiable, and the two tall ones must agree with each other if the
    /// 12 pt ceiling is real.
    /// </para>
    /// <para>
    /// Row 14–16's four columns are the <b>placement</b> half of the row's question, which the
    /// heights alone cannot answer. "Vertically centred" is only distinguishable from any other
    /// anchoring in a tall row, and only attributable to §5.10 rather than to the cell if the cell's
    /// own vertical alignment is varied against it: A states none, B <c>top</c>, C <c>center</c>,
    /// D <c>bottom</c>. If all four glyphs land at the same offset, §5.10 owns the placement; if
    /// they track the alignment, it does not, and the section has to say so.
    /// </para>
    /// <para>
    /// Every icon cell carries a grey fill, which is the measurement frame: a cell fill is one
    /// <c>re</c> in the exported page whose rectangle is the cell box, so the glyph's own bounding
    /// box is read against its own cell rather than against PDF user space. That is what makes
    /// "vertically centred" and "leading inset" measurable at all, and it is why the fill is on the
    /// icon cells themselves rather than on a neighbour.
    /// </para>
    /// <para>
    /// <c>showValue="0"</c> everywhere: with the number suppressed the only ink inside the cell box
    /// is the glyph, so no reading has to separate a digit's outline from a circle's.
    /// <c>3TrafficLights1</c> is chosen for the same reason — three filled discs of three strongly
    /// different colours, the least ambiguous of the seventeen built-in sets to find in a page.
    /// </para>
    /// </remarks>
    private static byte[] BuildIconGlyphMetrics()
    {
        // 10 / 50 / 90 against percent cfvos of 0 / 33 / 67 put one value in each of the three
        // bands, so every block draws all three glyphs and a size reading is never taken from a
        // single icon.
        double[] values = [10, 50, 90];

        // Three rows per size band, so the bands start at rows 2, 6 and 10 — and they ARE
        // `IconRowHeights` minus its last entry, which is the placement band below. Deriving them
        // here is what keeps that member from becoming a second, drifting statement of the same
        // four numbers.
        (int First, double Height)[] sizeBands =
        [
            .. IconRowHeights
                .SkipLast(1)
                .Select(static (height, band) => (First: 2 + (4 * band), Height: height)),
        ];

        // Three rows and a blank one per size band, so the placement band starts below the last of
        // them wherever that is. Stating 14 here instead would put a fourth size band's rows on top
        // of the placement band's, and a workbook with two `<row r="14">` elements is a probe input
        // whose reading is nobody's answer.
        int placementFirst = 2 + (4 * sizeBands.Length);

        ProbeRow[] rows =
        [
            .. sizeBands.SelectMany(band => Enumerable.Range(0, 3).Select(offset => Row(
                band.First + offset,
                [Number(1, values[offset], 1)],
                band.Height))),

            // The placement band: one row height, four vertical alignments, cellXf 1 through 4.
            .. Enumerable.Range(0, 3).Select(offset => Row(
                placementFirst + offset,
                [.. Copies(4, column => Number(column, values[offset], column))],
                IconRowHeights[^1])),
        ];

        // One icon rule over each band's three rows: the size bands down column A, then the
        // placement band once per alignment column. Priorities run 1..7 in that order.
        ProbeBlock[] blocks =
        [
            .. sizeBands.Select(static (band, index) => IconBand(1, band.First, index + 1)),
            .. Enumerable.Range(1, 4).Select(column =>
                IconBand(column, placementFirst, sizeBands.Length + column)),
        ];

        return Package(
            Sheet(
                string.Create(CultureInfo.InvariantCulture, $"A2:D{placementFirst + 2}"),
                1,
                4,
                rows,
                blocks),
            Styles(
                cellFills: [RulerGrey],
                cellFormats:
                [
                    new(null, 2),
                    new(null, 2, "top"),
                    new(null, 2, "center"),
                    new(null, 2, "bottom"),
                ]));
    }

    // ---------------------------------------------------------------------------------------
    // Open 8 — a degenerate colorScale.
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// FS-04 §5.8's degenerate case, asked as the Open 8 row words it: a constant column under a
    /// 3-colour scale, with the same scale over spread data beside it as the control, and the
    /// 2-colour form of both after them.
    /// </summary>
    /// <remarks>
    /// §5.8's clamp collapses all three thresholds onto one value when the data is constant, and
    /// step 1 then answers <c>v ≤ t0</c> first — so the FS's documented colour is the <b>minimum</b>
    /// colour, red. The candidates a reading has to separate are that, the mid colour, the maximum
    /// colour, and no fill at all; the four are far apart in sRGB on purpose. The 2-colour columns
    /// are here because §5.8's step 1 is the same sentence for both scale lengths while its step 2
    /// is not, so a rule that only holds for three colours would be a different answer.
    /// </remarks>
    private static byte[] BuildColorScaleDegenerate()
    {
        double[] spread = [0, 25, 50, 75, 100];

        ProbeRow[] rows =
        [
            .. Enumerable.Range(0, 5).Select(offset => Row(
                2 + offset,
                [
                    Number(1, 50), Number(2, spread[offset]),
                    Number(3, 50), Number(4, spread[offset]),
                ])),
        ];

        ProbeBlock[] blocks =
        [
            new("A2:A6", ThreeColorScale(1)),
            new("B2:B6", ThreeColorScale(2)),
            new("C2:C6", TwoColorScale(3)),
            new("D2:D6", TwoColorScale(4)),
        ];

        return Package(Sheet("A2:D6", 1, 4, rows, blocks), Styles());
    }

    // ---------------------------------------------------------------------------------------
    // Open 11 — an absent x14:negativeBorderColor.
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// FS-04 Open 11's stated probe input, verbatim: an x14 <c>dataBar</c> over data spanning zero
    /// with <c>border="1"</c>, <c>negativeBarBorderColorSameAsPositive="0"</c>, a positive
    /// <c>x14:borderColor</c> and <b>no</b> <c>x14:negativeBorderColor</c>.
    /// </summary>
    /// <remarks>
    /// Column B states the colour column A omits, and is the control: the answer to A is a colour,
    /// and a colour reading is only admissible if the same read-out path reproduces a colour the
    /// file actually states. The four candidates are four distinct sRGB triples — the negative
    /// bar's own fill (magenta), the positive border (green), the
    /// positive fill (blue), and sRGB(255,0,0) — so no two can be confused in a page's
    /// operands.
    /// </remarks>
    private static byte[] BuildNegativeBorderColorAbsent()
    {
        double[] values = [-100, -50, 0, 50, 100];

        ProbeRow[] rows =
        [
            .. Enumerable.Range(0, 5).Select(offset => Row(
                2 + offset,
                [Number(1, values[offset]), Number(2, values[offset])])),
        ];

        ProbeBlock[] blocks =
        [
            new("A2:A6", ClassicBar(1, BarFill, BorderTwinA)),
            new("B2:B6", ClassicBar(2, BarFill, BorderTwinB)),
        ];

        string extLst = X14DataBars(
            (BorderTwinA, "A2:A6", X14Bar("automatic", border: true, negativeBorderStated: null)),
            (BorderTwinB, "B2:B6", X14Bar("automatic", border: true, negativeBorderStated: StatedNegativeBorder)));

        return Package(Sheet("A2:B6", 1, 2, rows, blocks, extLst), Styles());
    }

    // ---------------------------------------------------------------------------------------
    // Open 13 — does a twin's x14:cfvo pair replace the classic pair?
    // ---------------------------------------------------------------------------------------

    /// <summary>The twin ids of the three <c>autoMin</c>/<c>autoMax</c> bars, in column order.</summary>
    private const string AutoTwinA = "{0D5C8A71-4E62-4F09-B1A7-3C6E2F90D301}";

    private const string AutoTwinB = "{0D5C8A71-4E62-4F09-B1A7-3C6E2F90D302}";

    private const string AutoTwinC = "{0D5C8A71-4E62-4F09-B1A7-3C6E2F90D303}";

    /// <summary>The twin id of the <c>xm:f</c> bar on the second sheet.</summary>
    private const string FormulaTwin = "{0D5C8A71-4E62-4F09-B1A7-3C6E2F90D304}";

    /// <summary>The cell the <c>xm:f</c> sheet's threshold formulas are stated in terms of.</summary>
    private const double FormulaTwinSource = 30d;

    /// <summary>
    /// FS-04 Open 13's probe input: a classic <c>dataBar</c> with <c>cfvo type="min"/"max"</c>
    /// twinned to an <c>x14:dataBar</c> stating <c>autoMin</c>/<c>autoMax</c>, and a second sheet
    /// carrying the same row's <c>xm:f</c> shape.
    /// </summary>
    /// <remarks>
    /// <para><b>The row's discovery task names data "spanning zero", and its own next sentence says
    /// the two readings differ only when <c>min(V) &gt; 0</c> or <c>max(V) &lt; 0</c>.</b> Those do
    /// not agree: over data spanning zero, <c>autoMin = min(0, min(V)) = min(V)</c> and
    /// <c>autoMax = max(0, max(V)) = max(V)</c>, so the classic pair and the twin's resolve to the
    /// same two numbers and a bar drawn from either is the same bar. This workbook therefore carries
    /// <b>both</b>, and the README says which is which rather than leaving a rig operator to notice:
    /// A is <c>min(V) &gt; 0</c> and C is <c>max(V) &lt; 0</c> — the two arms the row's own condition
    /// names, where the readings separate — and B is the row's own words kept as the <b>control</b>,
    /// where they coincide. The control is what the Open 2 and Open 4 probes each needed for the same
    /// reason: a column whose answer is not in doubt is what separates "the reading is X" from "the
    /// export did not reproduce the rule at all".</para>
    /// <para><b>Every bar is <c>axisPosition="automatic"</c>.</b> §5.9's <c>automatic</c> bullet is
    /// the only one whose geometry is a function of where zero falls between barMin and barMax, so it
    /// is the branch on which the two candidate resolutions are visible in the content stream at all:
    /// under <c>none</c> both readings draw <c>[0, p(v)]</c> from the leading edge and differ only in
    /// length, while under <c>automatic</c> the <c>min(V) &gt; 0</c> arm either anchors at
    /// <c>p(barMin)</c> or draws an axis line at <c>p(0)</c>. Solid, not gradient, for the reason the
    /// Open 6 and Open 11 bars are: a solid bar is one rectangle in the page where a gradient is an
    /// axial shading.</para>
    /// <para><b>The second sheet's two carriers deliberately disagree.</b> Desktop Excel writes the
    /// classic pair and the <c>xm:f</c> pair stating the <em>same</em> two thresholds — measured, and
    /// that shape is <c>CF/cfvo-formula</c>'s block C — which is a file no reading of this row can be
    /// taken from, because both answers draw the same bar. Here the classic pair is
    /// <c>min</c>/<c>max</c> (20 and 100 over the column) and the twin's <c>xm:f</c> pair resolves to
    /// 30 and 60, so the bar's length says which pair was read.</para>
    /// </remarks>
    private static byte[] BuildX14CfvoTwin()
    {
        double[] positive = [20, 40, 60, 80, 100];
        double[] spansZero = [-100, -50, 0, 50, 100];
        double[] negative = [-100, -80, -60, -40, -20];

        ProbeRow[] rows =
        [
            .. Enumerable.Range(0, 5).Select(offset => Row(
                2 + offset,
                [Number(1, positive[offset]), Number(2, spansZero[offset]), Number(3, negative[offset])])),
        ];

        ProbeBlock[] blocks =
        [
            new("A2:A6", ClassicBar(1, BarFill, AutoTwinA)),
            new("B2:B6", ClassicBar(2, BarFill, AutoTwinB)),
            new("C2:C6", ClassicBar(3, BarFill, AutoTwinC)),
        ];

        string autoExtLst = X14DataBars(
            (AutoTwinA, "A2:A6", X14Bar("automatic", border: false, negativeBorderStated: null)),
            (AutoTwinB, "B2:B6", X14Bar("automatic", border: false, negativeBorderStated: null)),
            (AutoTwinC, "C2:C6", X14Bar("automatic", border: false, negativeBorderStated: null)));

        ProbeRow[] formulaRows =
        [
            Row(1, [Number(2, FormulaTwinSource)]),
            .. Enumerable.Range(0, 5).Select(offset => Row(2 + offset, [Number(1, positive[offset])])),
        ];

        string formulaExtLst = X14DataBars(
            (FormulaTwin, "A2:A6", X14FormulaBar("$B$1", "$B$1*2")));

        return TwoSheetPackage(
            Sheet("A2:C6", 1, 3, rows, blocks, autoExtLst),
            Sheet("A1:B6", 1, 2, formulaRows, [new("A2:A6", ClassicBar(1, BarFill, FormulaTwin))], formulaExtLst),
            Styles());
    }

    /// <summary>
    /// An x14 <c>dataBar</c> whose two cfvos state their thresholds through <c>xm:f</c> — the shape
    /// desktop Excel writes for a formula threshold, measured on Excel 16.0 build 20326 and quoted
    /// in <c>spec/fixtures/CF/open-13-x14-cfvo-twin/README.md</c>.
    /// </summary>
    /// <param name="minFormula">The lower threshold's formula, spelt as <c>xm:f</c> carries it.</param>
    /// <param name="maxFormula">The upper threshold's formula.</param>
    private static string X14FormulaBar(string minFormula, string maxFormula) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<x14:dataBar minLength="0" maxLength="100" gradient="0" negativeBarColorSameAsPositive="0" axisPosition="automatic"><x14:cfvo type="formula"><xm:f>{minFormula}</xm:f></x14:cfvo><x14:cfvo type="formula"><xm:f>{maxFormula}</xm:f></x14:cfvo><x14:negativeFillColor rgb="{NegativeFill}"/><x14:axisColor rgb="{AxisBlack}"/></x14:dataBar>""");

    // ---------------------------------------------------------------------------------------
    // Rule fragments.
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// A <c>cellIs</c> rule. <c>@operator</c> is never optional here:
    /// <c>cf-blocks-parse-refusal.md</c> §4.3 measured desktop Excel refusing to open a package
    /// over a <c>cellIs</c> that omits it, and these workbooks exist to be opened.
    /// </summary>
    private static string CellIs(int dxfId, int priority, string comparison, params string[] operands)
    {
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="cellIs" dxfId="{dxfId}" priority="{priority}" operator="{comparison}">""");
        foreach (string operand in operands)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<formula>{operand}</formula>");
        }

        xml.Append("</cfRule>");
        return xml.ToString();
    }

    /// <summary>
    /// A text rule, with the derived <c>&lt;formula&gt;</c> Excel's own writer emits beside it.
    /// FS-04 §5 ignores that formula — semantics come from <c>@text</c> — but a text rule Excel
    /// authored always carries one, and see <see cref="BuildTextRuleNumericSerialization"/> for why
    /// its presence is part of the question rather than noise.
    /// </summary>
    private static string ContainsText(int dxfId, int priority, string needle, string firstCell) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="containsText" dxfId="{dxfId}" priority="{priority}" operator="containsText" text="{needle}"><formula>NOT(ISERROR(SEARCH("{needle}",{firstCell})))</formula></cfRule>""");

    /// <summary>A rule whose whole content is its type — <c>duplicateValues</c>, <c>uniqueValues</c>.</summary>
    private static string Simple(string type, int dxfId, int priority) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="{type}" dxfId="{dxfId}" priority="{priority}"/>""");

    /// <summary>A <c>top10</c> rule, by rank or by percent.</summary>
    private static string Top10(int dxfId, int priority, int rank, bool percent) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="top10" dxfId="{dxfId}" priority="{priority}"{(percent ? " percent=\"1\"" : string.Empty)} rank="{rank}"/>""");

    /// <summary>The three-colour scale both of Open 8's 3-colour columns state.</summary>
    private static string ThreeColorScale(int priority) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="colorScale" priority="{priority}"><colorScale><cfvo type="min"/><cfvo type="percentile" val="50"/><cfvo type="max"/><color rgb="{Red}"/><color rgb="{Amber}"/><color rgb="{Green}"/></colorScale></cfRule>""");

    /// <summary>The two-colour scale both of Open 8's 2-colour columns state.</summary>
    private static string TwoColorScale(int priority) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="colorScale" priority="{priority}"><colorScale><cfvo type="min"/><cfvo type="max"/><color rgb="{Red}"/><color rgb="{Blue}"/></colorScale></cfRule>""");

    /// <summary>Open 7's icon rule — one set, three percent bands, the cell's own number suppressed.</summary>
    private static string IconSet(int priority) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="iconSet" priority="{priority}"><iconSet iconSet="3TrafficLights1" showValue="0"><cfvo type="percent" val="0"/><cfvo type="percent" val="33"/><cfvo type="percent" val="67"/></iconSet></cfRule>""");

    /// <summary>
    /// One Open 7 band: an <see cref="IconSet"/> rule over the three rows of one column, written as
    /// the <c>sqref</c> that names them. Both bands are three rows tall — a size band because its
    /// three cells put one value in each of the rule's three percent bands, a placement band for
    /// the same reason — so a band is a column and a first row.
    /// </summary>
    private static ProbeBlock IconBand(int column, int first, int priority) => new(
        string.Create(
            CultureInfo.InvariantCulture,
            $"{ColumnName(column)}{first}:{ColumnName(column)}{first + 2}"),
        IconSet(priority));

    /// <summary>
    /// The classic half of a twinned data bar: <c>minLength</c>/<c>maxLength</c> stated as 0/100 so
    /// a measured x is directly a proportion of the usable width, and the
    /// <c>{B025F937-…}</c> ext carrying FS-04 §1's twin key.
    /// </summary>
    private static string ClassicBar(int priority, string fill, string twinId) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="dataBar" priority="{priority}"><dataBar minLength="0" maxLength="100"><cfvo type="min"/><cfvo type="max"/><color rgb="{fill}"/></dataBar><extLst><ext uri="{ConditionalFormattingReader.ClassicTwinIdUri}" xmlns:x14="{OoxmlNamespaces.SpreadsheetMlX14}"><x14:id>{twinId}</x14:id></ext></extLst></cfRule>""");

    /// <summary>
    /// The x14 half. <c>gradient="0"</c> throughout these two probes: the questions are geometric,
    /// and a solid bar is one rectangle in the exported page where a gradient is an axial shading.
    /// </summary>
    /// <param name="axisPosition">The <c>@axisPosition</c> to state.</param>
    /// <param name="border">Whether to state <c>border="1"</c> and a positive
    /// <c>x14:borderColor</c>.</param>
    /// <param name="negativeBorderStated">The <c>x14:negativeBorderColor</c> to state, or
    /// <see langword="null"/> to omit the element — which is Open 11's whole question.</param>
    private static string X14Bar(string axisPosition, bool border, string? negativeBorderStated)
    {
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<x14:dataBar minLength="0" maxLength="100" gradient="0"{(border ? " border=\"1\" negativeBarBorderColorSameAsPositive=\"0\"" : string.Empty)} negativeBarColorSameAsPositive="0" axisPosition="{axisPosition}">""");
        xml.Append("""<x14:cfvo type="autoMin"/><x14:cfvo type="autoMax"/>""");

        // CT_DataBar's own sequence: the colours follow the two cfvos in fill, border, negative
        // fill, negative border, axis order. Writing them out of it is a construct Excel may
        // refuse, and a probe input Excel refuses answers nothing.
        if (border)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<x14:borderColor rgb="{BarBorder}"/>""");
        }

        xml.Append(CultureInfo.InvariantCulture, $"""<x14:negativeFillColor rgb="{NegativeFill}"/>""");
        if (negativeBorderStated is string negative)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<x14:negativeBorderColor rgb="{negative}"/>""");
        }

        xml.Append(CultureInfo.InvariantCulture, $"""<x14:axisColor rgb="{AxisBlack}"/>""");
        xml.Append("</x14:dataBar>");
        return xml.ToString();
    }

    /// <summary>The sheet <c>extLst</c> carrying FS-04 §1's x14 conditional-formatting twins.</summary>
    private static string X14DataBars(params (string TwinId, string Sqref, string Bar)[] twins)
    {
        var xml = new StringBuilder();
        xml.Append("<extLst>");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<ext uri="{ConditionalFormattingReader.X14ConditionalFormattingUri}" xmlns:x14="{OoxmlNamespaces.SpreadsheetMlX14}">""");
        xml.Append("<x14:conditionalFormattings>");
        foreach ((string twinId, string sqref, string bar) in twins)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<x14:conditionalFormatting xmlns:xm="{OoxmlNamespaces.ExcelMonikers}"><x14:cfRule type="dataBar" id="{twinId}">{bar}</x14:cfRule><xm:sqref>{sqref}</xm:sqref></x14:conditionalFormatting>""");
        }

        xml.Append("</x14:conditionalFormattings></ext></extLst>");
        return xml.ToString();
    }

    // ---------------------------------------------------------------------------------------
    // Package assembly.
    // ---------------------------------------------------------------------------------------

    /// <summary>
    /// The five-part probe package. <b>Stored, not deflated</b> — see
    /// <see cref="ZipBuilder.BuildStored(IReadOnlyList{ZipEntrySpec})"/>: these ten workbooks'
    /// SHA-256s are quoted as evidence in three places each, and a deflated container's bytes
    /// depend on which runtime packed it.
    /// </summary>
    private static byte[] Package(string sheet, string styles) =>
        TestPackage.Of(
        [
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType),
                ("/xl/styles.xml", StylesContentType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", Workbook()),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels(
                Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
                Rel.Office("rId2", "styles", "styles.xml"))),
            ("xl/worksheets/sheet1.xml", sheet),
            ("xl/styles.xml", styles),
        ]);

    private static string Workbook() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{OfficeDocumentRelationships}"><sheets><sheet name="{ProbeSheet}" sheetId="1" r:id="rId1"/></sheets></workbook>""");

    /// <summary>
    /// The same package declaring <b>two</b> sheets. <see cref="X14CfvoTwin"/> is the only probe
    /// input that needs one, for the reason <see cref="X14CfvoTwinFormulaSheet"/> gives.
    /// </summary>
    /// <param name="first">The first worksheet part, on <see cref="ProbeSheet"/>.</param>
    /// <param name="second">The second worksheet part, on <see cref="X14CfvoTwinFormulaSheet"/>.</param>
    /// <param name="styles">The styles part.</param>
    private static byte[] TwoSheetPackage(string first, string second, string styles) =>
        TestPackage.Of(
        [
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType),
                ("/xl/worksheets/sheet2.xml", TestPackage.WorksheetType),
                ("/xl/styles.xml", StylesContentType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", string.Create(
                CultureInfo.InvariantCulture,
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{OfficeDocumentRelationships}"><sheets><sheet name="{ProbeSheet}" sheetId="1" r:id="rId1"/><sheet name="{X14CfvoTwinFormulaSheet}" sheetId="2" r:id="rId2"/></sheets></workbook>""")),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels(
                Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
                Rel.Office("rId2", "worksheet", "worksheets/sheet2.xml"),
                Rel.Office("rId3", "styles", "styles.xml"))),
            ("xl/worksheets/sheet1.xml", first),
            ("xl/worksheets/sheet2.xml", second),
            ("xl/styles.xml", styles),
        ]);

    /// <summary>
    /// A worksheet part. <c>CT_Worksheet</c>'s sequence is fixed and desktop Excel enforces it, so
    /// the order below — dimension, sheetViews, sheetFormatPr, cols, sheetData,
    /// conditionalFormatting, extLst — is a correctness requirement rather than a convention.
    /// </summary>
    private static string Sheet(
        string dimension,
        int firstColumn,
        int lastColumn,
        IReadOnlyList<ProbeRow> rows,
        IReadOnlyList<ProbeBlock> blocks,
        string? sheetExtLst = null)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<worksheet xmlns="{Main}" xmlns:r="{OfficeDocumentRelationships}">""");
        xml.Append(CultureInfo.InvariantCulture, $"""<dimension ref="{dimension}"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");
        xml.Append("""<sheetFormatPr defaultRowHeight="15"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<cols><col min="{firstColumn}" max="{lastColumn}" width="{ProbeColumnWidth}" customWidth="1"/></cols>""");

        xml.Append("<sheetData>");
        foreach (ProbeRow row in rows)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row.Row}"{Height(row.Height)}>""");
            foreach (ProbeCell cell in row.Cells)
            {
                Append(xml, cell, row.Row);
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");

        foreach (ProbeBlock block in blocks)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<conditionalFormatting sqref="{block.Sqref}">{block.Rules}</conditionalFormatting>""");
        }

        xml.Append(sheetExtLst ?? string.Empty);
        xml.Append("</worksheet>");
        return xml.ToString();
    }

    private static void Append(StringBuilder xml, ProbeCell cell, int row)
    {
        string reference = ColumnName(cell.Column) + row.ToString(CultureInfo.InvariantCulture);
        string style = cell.Style == 0
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $" s=\"{cell.Style}\"");

        switch (cell.Kind)
        {
            case ProbeCellKind.Number:
                xml.Append(CultureInfo.InvariantCulture, $"""<c r="{reference}"{style}><v>{cell.Value}</v></c>""");
                break;
            case ProbeCellKind.Text:
                // Inline rather than shared: a probe input with no `sharedStrings.xml` has one
                // fewer part whose absence or presence could be a confound.
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<c r="{reference}"{style} t="inlineStr"><is><t>{cell.Value}</t></is></c>""");
                break;
            case ProbeCellKind.Boolean:
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<c r="{reference}"{style} t="b"><v>{cell.Value}</v></c>""");
                break;
            case ProbeCellKind.Empty:
                // A styled cell with no value: the fill is still painted, which is the whole point
                // of Open 6's ruler row.
                xml.Append(CultureInfo.InvariantCulture, $"""<c r="{reference}"{style}/>""");
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(cell), cell.Kind, "Unknown probe cell kind.");
        }
    }

    private static string Height(double? points) => points is double value
        ? string.Create(CultureInfo.InvariantCulture, $" ht=\"{value}\" customHeight=\"1\"")
        : string.Empty;

    /// <summary>
    /// A <c>styles.xml</c>. <c>CT_Stylesheet</c>'s sequence is fixed the same way the worksheet's
    /// is: numFmts, fonts, fills, borders, cellStyleXfs, cellXfs, cellStyles, dxfs.
    /// </summary>
    /// <param name="numberFormats">Custom format codes, taking ids from 164 upward in order.</param>
    /// <param name="cellFills">Solid fills a <c>cellXf</c> may reference, appended after the two
    /// Excel's own writer always emits (<c>none</c> then <c>gray125</c>) — so the first one given
    /// is fill index 2.</param>
    /// <param name="cellFormats">The <c>cellXf</c> entries after index 0, which is always the plain
    /// one.</param>
    /// <param name="dxfFills">One solid <c>dxf</c> fill per entry, in <c>@dxfId</c> order. Every
    /// <c>@dxfId</c> any rule states must land inside this list — a dangling one is a cause
    /// <c>cf-blocks-parse-refusal.md</c> §4.2 measured Excel refusing the package over.</param>
    private static string Styles(
        IReadOnlyList<string>? numberFormats = null,
        IReadOnlyList<string>? cellFills = null,
        IReadOnlyList<CellFormat>? cellFormats = null,
        IReadOnlyList<string>? dxfFills = null)
    {
        IReadOnlyList<string> formats = numberFormats ?? [];
        IReadOnlyList<string> fills = cellFills ?? [];
        IReadOnlyList<CellFormat> xfs = cellFormats ?? [];
        IReadOnlyList<string> dxfs = dxfFills ?? [];

        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<styleSheet xmlns="{Main}">""");

        if (formats.Count > 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<numFmts count="{formats.Count}">""");
            for (int index = 0; index < formats.Count; index++)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<numFmt numFmtId="{164 + index}" formatCode="{formats[index]}"/>""");
            }

            xml.Append("</numFmts>");
        }

        xml.Append("""<fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts>""");

        xml.Append(CultureInfo.InvariantCulture, $"""<fills count="{2 + fills.Count}">""");
        xml.Append("""<fill><patternFill patternType="none"/></fill>""");
        xml.Append("""<fill><patternFill patternType="gray125"/></fill>""");
        foreach (string fill in fills)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<fill><patternFill patternType="solid"><fgColor rgb="{fill}"/><bgColor indexed="64"/></patternFill></fill>""");
        }

        xml.Append("</fills>");
        xml.Append("""<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""");
        xml.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");

        xml.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{1 + xfs.Count}">""");
        xml.Append("""<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>""");
        foreach (CellFormat format in xfs)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xf numFmtId="{format.NumberFormatId ?? 0}" fontId="0" fillId="{format.FillId ?? 0}" borderId="0" xfId="0"{(format.NumberFormatId is null ? string.Empty : " applyNumberFormat=\"1\"")}{(format.FillId is null ? string.Empty : " applyFill=\"1\"")}{(format.Vertical is null ? "/>" : " applyAlignment=\"1\">")}""");
            if (format.Vertical is string vertical)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<alignment vertical="{vertical}"/></xf>""");
            }
        }

        xml.Append("</cellXfs>");
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");

        if (dxfs.Count > 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<dxfs count="{dxfs.Count}">""");
            foreach (string fill in dxfs)
            {
                // A CF fill is stated as the pattern's BACKGROUND colour — the shape Excel's own
                // writer emits for "Fill with a solid colour" in a conditional format.
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<dxf><fill><patternFill><bgColor rgb="{fill}"/></patternFill></fill></dxf>""");
            }

            xml.Append("</dxfs>");
        }

        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    private static string ColumnName(int column)
    {
        var name = new StringBuilder();
        for (int remaining = column; remaining > 0; remaining = (remaining - 1) / 26)
        {
            name.Insert(0, (char)('A' + ((remaining - 1) % 26)));
        }

        return name.ToString();
    }

    private static ProbeRow Row(int row, ProbeCell[] cells, double? height = null) => new(row, height, cells);

    private static ProbeCell Number(int column, double value, int style = 0) =>
        new(column, ProbeCellKind.Number, value.ToString("R", CultureInfo.InvariantCulture), style);

    /// <summary>
    /// A numeric cell whose cached value is given as text. Used where the literal matters more than
    /// the <see cref="double"/> — Open 4's <c>0.30000000000000004</c> has to reach the file as the
    /// seventeen digits a round-tripping producer writes, not as whatever <c>"R"</c> chooses today.
    /// </summary>
    private static ProbeCell Number(int column, string value, int style = 0) =>
        new(column, ProbeCellKind.Number, value, style);

    private static ProbeCell Text(int column, string value, int style = 0) =>
        new(column, ProbeCellKind.Text, value, style);

    private static ProbeCell Bool(int column, bool value, int style = 0) =>
        new(column, ProbeCellKind.Boolean, value ? "1" : "0", style);

    private static ProbeCell Styled(int column, int style) =>
        new(column, ProbeCellKind.Empty, string.Empty, style);

    /// <summary>
    /// The same cell repeated across the first <paramref name="columns"/> columns. Every
    /// matching-semantics probe here puts one rule per column over identical data, so this is what
    /// makes "the columns differ only in their rule" a property of the generator rather than of
    /// whoever last edited a row literal.
    /// </summary>
    private static IEnumerable<ProbeCell> Copies(int columns, Func<int, ProbeCell> cell) =>
        Enumerable.Range(1, columns).Select(cell);

    /// <summary>What a probe cell carries — the four <c>c/@t</c> shapes these workbooks need.</summary>
    private enum ProbeCellKind
    {
        /// <summary>A numeric cached value, <c>c</c> with no <c>@t</c>.</summary>
        Number,

        /// <summary>An inline string, <c>t="inlineStr"</c>.</summary>
        Text,

        /// <summary>A boolean, <c>t="b"</c>.</summary>
        Boolean,

        /// <summary>No value at all — a cell that exists only to carry a style.</summary>
        Empty,
    }

    private readonly record struct ProbeCell(int Column, ProbeCellKind Kind, string Value, int Style);

    private readonly record struct ProbeRow(int Row, double? Height, ProbeCell[] Cells);

    /// <summary>One <c>conditionalFormatting</c> block: its <c>@sqref</c> and its rules' markup.</summary>
    private readonly record struct ProbeBlock(string Sqref, string Rules);

    /// <summary>
    /// A <c>cellXf</c> beyond index 0: an optional custom number format, an optional fill, and an
    /// optional <c>@vertical</c> alignment — which Open 7 varies against the icon's own placement.
    /// </summary>
    private readonly record struct CellFormat(int? NumberFormatId, int? FillId, string? Vertical = null);
}
