using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The half of <see cref="CfFixtures"/> that builds FS-04's two <b>formula</b> fixtures:
/// <c>CF/cellis-computed</c> (§5.1's computed operands) and <c>CF/cfvo-formula</c> (§4's
/// <c>formula</c> cfvos).
/// </summary>
/// <remarks>
/// <para><b>Every shape here was read off desktop Excel before it was written.</b> Excel 16.0 build
/// 20326 was driven through the object model — a data bar's <c>MinPoint.Modify</c> at
/// <c>xlConditionValueFormula</c>, a <c>ColorScaleCriterion</c> and an <c>IconCriterion</c> at the
/// same type — and the saved package unpacked. The three readings that decide this file's markup,
/// each quoted in the fixtures' own READMEs:</para>
/// <list type="number">
/// <item>a formula threshold on a data bar is written <b>twice</b> — classic
/// <c>&lt;cfvo type="formula" val="$B$1"/&gt;</c> and, in the x14 twin,
/// <c>&lt;x14:cfvo type="formula"&gt;&lt;xm:f&gt;$B$1&lt;/xm:f&gt;&lt;/x14:cfvo&gt;</c> — with no
/// leading <c>=</c> in either carrier;</item>
/// <item>a <c>colorScale</c> and an <c>iconSet</c> get the classic carrier and <b>no</b> x14 twin at
/// all, so those two rules are the twinless controls this fixture needs;</item>
/// <item>Excel <b>refuses to author</b> a relative reference in a formula cfvo — <c>Modify(4, "=D2")</c>
/// fails <c>0x800A03EC</c> and the threshold falls back to <c>val="0"</c> — so Open 44's shape is
/// hand-authored here, exactly as <c>CF/data-bar-classic-defaults</c>' twinless bar is and for the
/// same reason.</item>
/// </list>
/// <para><b>The helper blocks are Excel's arithmetic, not this file's.</b> Every value written to a
/// helper cell's <c>&lt;v&gt;</c> was computed by desktop Excel over these same sources and read back
/// through the object model; none of them is evaluated here, and nothing in the engine evaluates one
/// either. They are what makes the three milestones of FS-04 §5.1/§4 honest against one another —
/// the fixtures' READMEs state which front reads them when.</para>
/// <para><b>A separate file rather than more methods on <see cref="CfFixtures"/></b>, the same split
/// and the same reason as <c>CfFixtures.Sparklines.cs</c>: these two workbooks are the only ones in
/// the set whose cells carry formulas, and keeping their cached values in one place is what lets a
/// reader check the whole helper block against one Excel session.</para>
/// </remarks>
internal static partial class CfFixtures
{
    /// <summary>FS-04 §5.1 — <c>cellIs</c> rules whose operands are computed (external engine).</summary>
    internal const string CellIsComputed = "CF/cellis-computed";

    /// <summary>The sheet <see cref="CellIsComputed"/>'s rules live on.</summary>
    internal const string CellIsComputedSheet = "Computed";

    /// <summary>
    /// The second sheet <see cref="CellIsComputed"/> declares, so §5.1's sheet-qualified operand has
    /// a sheet to qualify.
    /// </summary>
    internal const string CellIsComputedSecondSheet = "Sheet2";

    /// <summary>FS-04 §4 — <c>formula</c> cfvos on a data bar, a colour scale and an icon set.</summary>
    internal const string CfvoFormula = "CF/cfvo-formula";

    /// <summary>The sheet <see cref="CfvoFormula"/>'s rules live on.</summary>
    internal const string CfvoFormulaSheet = "Thresholds";

    /// <summary>
    /// The reference date <see cref="CellIsComputed"/>'s <c>TODAY()+7</c> operand is pinned to:
    /// <b>2026-09-11</b>, whose 1900-system serial is 46276.
    /// </summary>
    /// <remarks>
    /// It is not in the workbook — §5.7 and FS-11 §2.7 resolve the clock from the run's options — so
    /// every test that reads this fixture passes it in. What <em>is</em> in the workbook is the
    /// helper block's <c>DATE(2026,9,18)</c>, whose value is the same 46283 whenever the file is
    /// saved; a helper stating <c>TODAY()+7</c> would have recorded the day the author sat down.
    /// </remarks>
    internal static DateOnly CellIsComputedReference { get; } = new(2026, 9, 11);

    /// <summary>Excel's 1900-system serial for <c>DATE(2026,9,18)</c> — the reference date plus seven.</summary>
    internal const int CellIsComputedTodayPlusSeven = 46283;

    /// <summary>The twin id <see cref="CfvoFormula"/>'s data bar and its x14 half share.</summary>
    /// <remarks>
    /// A GUID of this file's own rather than the one Excel minted for the measurement workbook: the
    /// id is the twin <em>key</em> (FS-04 §1, Open 10 (c)) and nothing about it is a reading of
    /// Excel, so carrying a session-specific value would suggest it was.
    /// </remarks>
    internal const string CfvoFormulaTwinId = "{6C2F19A4-3D70-4B58-9E11-7A4C5D8B3301}";

    /// <summary>
    /// The colour Excel gives a default data bar's fill, <c>sRGB(99, 142, 198)</c> — read off the
    /// measurement workbook, so a reader comparing the two files is not distracted by a colour.
    /// </summary>
    private const string CfvoFormulaBarArgb = "FF638EC6";

    /// <summary>The three colours Excel gives a default 3-colour scale, lowest first.</summary>
    private static readonly string[] CfvoFormulaScaleArgb = ["FFF8696B", "FFFFEB84", "FF63BE7B"];

    // -----------------------------------------------------------------------------------------
    // CF/cellis-computed — FS-04 §5.1's computed operands.
    // -----------------------------------------------------------------------------------------

    /// <summary>The first subject row of <see cref="CellIsComputed"/>'s block.</summary>
    internal const int CellIsComputedFirstRow = 2;

    /// <summary>The last subject row of <see cref="CellIsComputed"/>'s block.</summary>
    internal const int CellIsComputedLastRow = 7;

    /// <summary>
    /// How far below its subject cell a helper cell sits. <b>Ten rows</b>, so
    /// <c>helper = subject + 10</c> is a rule a reader can apply without a table.
    /// </summary>
    internal const int CellIsComputedHelperOffset = 10;

    /// <summary>The value <c>Sheet2!$A$1</c> holds, and therefore what that operand resolves to.</summary>
    internal const double CellIsComputedCrossSheetValue = 30d;

    /// <summary>The value <c>A1</c> holds, and therefore what <c>INDIRECT("A1")</c> resolves to.</summary>
    internal const double CellIsComputedIndirectTarget = 7d;

    /// <summary>
    /// One cell of <see cref="CellIsComputed"/>'s subject block, or its helper.
    /// </summary>
    /// <param name="Type">
    /// The <c>@t</c> the cell carries — <c>""</c> for a number, <c>b</c>, <c>e</c> or
    /// <c>inlineStr</c>. A <see langword="null"/> cell is Blank, which is <em>no</em> element at all:
    /// an empty <c>&lt;c/&gt;</c> is a different construct and not what §5.1's blank rows are about.
    /// </param>
    /// <param name="Value">The cell's cached value, spelt as the part carries it.</param>
    private sealed record ComputedCell(string Type, string Value);

    /// <summary>
    /// One <c>cellIs</c> rule of <see cref="CellIsComputed"/>: the column it covers, the operand it
    /// states, and the value Excel gives that operand at each of the six subject rows.
    /// </summary>
    /// <param name="Column">The 1-based column, which is also the rule's whole <c>@sqref</c>.</param>
    /// <param name="Operator"><c>@operator</c>, in its XML spelling.</param>
    /// <param name="Literal">
    /// The literal operand stated <em>before</em> the computed one, or <see langword="null"/> when
    /// the rule states only a computed operand. Exactly one rule states one: §5.1's <c>between</c>
    /// reads two operands whatever each one is, and a rule mixing the two is the only place the
    /// section's "both are resolved before either is compared" is visible.
    /// </param>
    /// <param name="Operand">The computed operand's <c>&lt;formula&gt;</c> text, verbatim.</param>
    /// <param name="Cells">The six subject cells, top row first.</param>
    /// <param name="HelperType">
    /// The <c>@t</c> every helper cell of this rule carries — <c>""</c> for a number, <c>b</c> for
    /// the Boolean-valued operand. The engine's typed result enters <c>cmp</c> as a literal of its
    /// class (§5.1), so the helper has to record the class as well as the value.
    /// </param>
    /// <param name="Helpers">
    /// The six <c>(formula, value)</c> pairs Excel saved, top row first. The formula is what the
    /// operand becomes at that row under §5.1's Δ rule; the value is what Excel computed for it.
    /// </param>
    private sealed record ComputedRule(
        int Column,
        string Operator,
        string? Literal,
        string Operand,
        IReadOnlyList<ComputedCell?> Cells,
        string HelperType,
        IReadOnlyList<(string Formula, string Value)> Helpers);

    /// <summary>A number cell.</summary>
    private static ComputedCell Num(string value) => new(string.Empty, value);

    /// <summary>A text cell, carried inline so the package needs no shared-string table.</summary>
    private static ComputedCell Str(string value) => new("inlineStr", value);

    /// <summary>A Boolean cell.</summary>
    private static ComputedCell Bool(bool value) => new("b", value ? "1" : "0");

    /// <summary>An error cell, holding one of FS-01's nine literals.</summary>
    private static ComputedCell Err(string literal) => new("e", literal);

    /// <summary>
    /// The seven rules, in document order — which is also <c>@priority</c> order and
    /// <c>@dxfId</c> order, so a resolved fill names the rule that painted it.
    /// </summary>
    /// <remarks>
    /// <para>Each rule's <c>@sqref</c> is its own column, one rule per column, for the reason
    /// <c>CF/open-1-mixed-type-ordering</c> gives: overlapping matches would compose by §6 and
    /// priority, and a cell's resolved fill would stop saying which rule matched it.</para>
    /// <para>Every column holds all five of §5.1's value classes at the same six rows — Number,
    /// Number, Text, Boolean, Error, Blank in columns C through E and G through I; column F trades
    /// its second Number for a second Boolean because its operand is the Boolean-valued one and
    /// <c>equal</c> is class-strict, so a Boolean cell on each side of the operand's own answer is
    /// what makes that rule falsifiable. The classes are at fixed rows across the block, so a
    /// coercion row that moved would move in every column at once.</para>
    /// <para><b>The Δ story is columns C and D read together.</b> They state the same operator over
    /// the same six cells and differ only in one <c>$</c>: <c>$B$1*2</c> is 12 at every row, and
    /// <c>B1*2</c> walks <c>B1…B6</c> and is 12, 2, 18, 4, 16, 6. The <c>B</c> column's values are
    /// deliberately not monotone, so a front that shifted by the wrong Δ lands on a different
    /// number rather than on a neighbouring one.</para>
    /// </remarks>
    private static readonly ComputedRule[] CellIsComputedRules =
    [
        // C — absolute arithmetic. One operand value for all six cells.
        new(
            3,
            "greaterThan",
            null,
            "$B$1*2",
            [Num("20"), Num("5"), Str("hello"), Bool(true), Err("#DIV/0!"), null],
            string.Empty,
            [("$B$1*2", "12"), ("$B$1*2", "12"), ("$B$1*2", "12"), ("$B$1*2", "12"), ("$B$1*2", "12"), ("$B$1*2", "12")]),

        // D — the same rule with one `$` dropped: §5.1's Δ shift, one operand value per cell.
        new(
            4,
            "greaterThan",
            null,
            "B1*2",
            [Num("20"), Num("5"), Str("hello"), Bool(true), Err("#DIV/0!"), null],
            string.Empty,
            [("B1*2", "12"), ("B2*2", "2"), ("B3*2", "18"), ("B4*2", "4"), ("B5*2", "16"), ("B6*2", "6")]),

        // E — the clock binding. The subject cells are date serials either side of the operand's
        // own 46283, so the rule's answer moves if the reference date does.
        new(
            5,
            "lessThan",
            null,
            "TODAY()+7",
            [Num("46266"), Num("46296"), Str("hello"), Bool(true), Err("#N/A"), null],
            string.Empty,
            [
                ("DATE(2026,9,18)", "46283"), ("DATE(2026,9,18)", "46283"), ("DATE(2026,9,18)", "46283"),
                ("DATE(2026,9,18)", "46283"), ("DATE(2026,9,18)", "46283"), ("DATE(2026,9,18)", "46283"),
            ]),

        // F — a Boolean-valued operand into `cmp`, against Boolean cells on both sides of it.
        new(
            6,
            "equal",
            null,
            "LEN(A2)>3",
            [Bool(false), Bool(true), Str("abc"), Num("1"), Err("#VALUE!"), null],
            "b",
            [
                ("LEN(A2)&gt;3", "0"), ("LEN(A3)&gt;3", "1"), ("LEN(A4)&gt;3", "0"),
                ("LEN(A5)&gt;3", "1"), ("LEN(A6)&gt;3", "0"), ("LEN(A7)&gt;3", "1"),
            ]),

        // G — sheet-qualified: FS-04 Open 10 (b) superseded for an `Expression`-kind operand.
        new(
            7,
            "greaterThan",
            null,
            "Sheet2!$A$1",
            [Num("50"), Num("10"), Str("hi"), Bool(false), Err("#REF!"), null],
            string.Empty,
            [
                ("Sheet2!$A$1", "30"), ("Sheet2!$A$1", "30"), ("Sheet2!$A$1", "30"),
                ("Sheet2!$A$1", "30"), ("Sheet2!$A$1", "30"), ("Sheet2!$A$1", "30"),
            ]),

        // H — `between` with one literal and one computed operand: 10 and 24.
        new(
            8,
            "between",
            "10",
            "$B$1*4",
            [Num("15"), Num("40"), Str("hi"), Bool(true), Err("#NUM!"), null],
            string.Empty,
            [("$B$1*4", "24"), ("$B$1*4", "24"), ("$B$1*4", "24"), ("$B$1*4", "24"), ("$B$1*4", "24"), ("$B$1*4", "24")]),

        // I — the one operand the formatting profile refuses. Its helper records what Excel
        // computes for it all the same: the refusal is the profile's (FS-11 §3.4), not Excel's,
        // and a helper that recorded nothing would suggest the value was unknowable.
        new(
            9,
            "greaterThan",
            null,
            "INDIRECT(\"A1\")",
            [Num("5"), Num("50"), Str("hi"), Bool(true), Err("#NULL!"), null],
            string.Empty,
            [
                ("INDIRECT(\"A1\")", "7"), ("INDIRECT(\"A1\")", "7"), ("INDIRECT(\"A1\")", "7"),
                ("INDIRECT(\"A1\")", "7"), ("INDIRECT(\"A1\")", "7"), ("INDIRECT(\"A1\")", "7"),
            ]),
    ];

    /// <summary>
    /// <c>A2:A7</c> — the strings <c>LEN()</c> measures, whose lengths straddle 3 in an alternating
    /// pattern so the Boolean operand's answer changes at every row.
    /// </summary>
    private static readonly string[] CellIsComputedLengthSources = ["ab", "abcd", "xyz", "wxyz!", "q", "abcdef"];

    /// <summary>
    /// <c>B1:B6</c> — the operand sources. <c>B1</c> is what <c>$B$1</c> names at every row and what
    /// <c>B1</c> names at the first; the other five are what the Δ shift walks onto.
    /// </summary>
    private static readonly double[] CellIsComputedOperandSources = [6, 1, 9, 2, 8, 3];

    /// <summary>
    /// Seven differential formats, one per rule, each a solid fill of its own — so a resolved fill
    /// names the rule that claimed it and two rules cannot be confused for one.
    /// </summary>
    private static readonly string[] ComputedDxfs =
    [
        """<dxf><fill><patternFill patternType="solid"><bgColor rgb="FFFFC7CE"/></patternFill></fill></dxf>""",
        """<dxf><fill><patternFill patternType="solid"><bgColor rgb="FFC6EFCE"/></patternFill></fill></dxf>""",
        """<dxf><fill><patternFill patternType="solid"><bgColor rgb="FFFFEB9C"/></patternFill></fill></dxf>""",
        """<dxf><fill><patternFill patternType="solid"><bgColor rgb="FFBDD7EE"/></patternFill></fill></dxf>""",
        """<dxf><fill><patternFill patternType="solid"><bgColor rgb="FFE4DFEC"/></patternFill></fill></dxf>""",
        """<dxf><fill><patternFill patternType="solid"><bgColor rgb="FFD9D9D9"/></patternFill></fill></dxf>""",
        """<dxf><fill><patternFill patternType="solid"><bgColor rgb="FFFCE4D6"/></patternFill></fill></dxf>""",
    ];

    /// <summary>
    /// <see cref="CellIsComputed"/> — FS-04 §5.1's computed operands, seven rules over one block.
    /// </summary>
    private static byte[] BuildCellIsComputed()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpen("A1:I17"));
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<cols><col min="1" max="9" width="{ProbeColumnWidth}" customWidth="1"/></cols>""");

        xml.Append("<sheetData>");

        // Row 1 — the two operand sources an absolute reference names. A1 is INDIRECT("A1")'s
        // target and B1 is `$B$1`; both are outside every rule's @sqref, so neither takes part in
        // any rule's statistics or matching.
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<row r="1"><c r="A1"><v>{CellIsComputedIndirectTarget.ToString("R", CultureInfo.InvariantCulture)}</v></c><c r="B1"><v>{CellIsComputedOperandSources[0].ToString("R", CultureInfo.InvariantCulture)}</v></c></row>""");

        for (int row = CellIsComputedFirstRow; row <= CellIsComputedLastRow; row++)
        {
            int offset = row - CellIsComputedFirstRow;
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row}">""");

            // Ascending column order, which sheetData has to be for Excel to open the file at all
            // (PARSE/sheetdata-unordered pins that it refuses otherwise).
            AppendComputedCell(xml, 1, row, Str(CellIsComputedLengthSources[offset]));

            if (offset + 1 < CellIsComputedOperandSources.Length)
            {
                AppendComputedCell(
                    xml,
                    2,
                    row,
                    Num(CellIsComputedOperandSources[offset + 1].ToString("R", CultureInfo.InvariantCulture)));
            }

            foreach (ComputedRule rule in CellIsComputedRules)
            {
                AppendComputedCell(xml, rule.Column, row, rule.Cells[offset]);
            }

            xml.Append("</row>");
        }

        for (int row = CellIsComputedFirstRow; row <= CellIsComputedLastRow; row++)
        {
            int offset = row - CellIsComputedFirstRow;
            int helperRow = row + CellIsComputedHelperOffset;
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{helperRow}">""");

            foreach (ComputedRule rule in CellIsComputedRules)
            {
                (string formula, string value) = rule.Helpers[offset];
                string type = rule.HelperType.Length == 0
                    ? string.Empty
                    : string.Create(CultureInfo.InvariantCulture, $""" t="{rule.HelperType}" """).TrimEnd();

                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<c r="{ColumnName(rule.Column)}{helperRow}"{type}><f>{formula}</f><v>{value}</v></c>""");
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");

        for (int index = 0; index < CellIsComputedRules.Length; index++)
        {
            ComputedRule rule = CellIsComputedRules[index];
            string column = ColumnName(rule.Column);
            string literal = rule.Literal is null
                ? string.Empty
                : string.Create(CultureInfo.InvariantCulture, $"<formula>{rule.Literal}</formula>");

            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<conditionalFormatting sqref="{column}{CellIsComputedFirstRow}:{column}{CellIsComputedLastRow}">""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<cfRule type="cellIs" dxfId="{index}" priority="{index + 1}" operator="{rule.Operator}">{literal}<formula>{rule.Operand}</formula></cfRule>""");
            xml.Append("</conditionalFormatting>");
        }

        xml.Append("</worksheet>");

        var second = new StringBuilder();
        second.Append(SheetOpen("A1:A1"));
        second.Append(
            CultureInfo.InvariantCulture,
            $"""<sheetData><row r="1"><c r="A1"><v>{CellIsComputedCrossSheetValue.ToString("R", CultureInfo.InvariantCulture)}</v></c></row></sheetData>""");
        second.Append("</worksheet>");

        return TwoSheetPackage(
            CellIsComputedSheet,
            xml.ToString(),
            CellIsComputedSecondSheet,
            second.ToString(),
            MinimalStyles(ComputedDxfs));
    }

    /// <summary>Writes one subject or source cell, or nothing at all when the cell is Blank.</summary>
    private static void AppendComputedCell(StringBuilder xml, int column, int row, ComputedCell? cell)
    {
        if (cell is null)
        {
            return;
        }

        string reference = string.Create(CultureInfo.InvariantCulture, $"{ColumnName(column)}{row}");

        if (cell.Type == "inlineStr")
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c r="{reference}" t="inlineStr"><is><t>{cell.Value}</t></is></c>""");
            return;
        }

        string type = cell.Type.Length == 0
            ? string.Empty
            : string.Create(CultureInfo.InvariantCulture, $""" t="{cell.Type}" """).TrimEnd();

        xml.Append(CultureInfo.InvariantCulture, $"""<c r="{reference}"{type}><v>{cell.Value}</v></c>""");
    }

    // -----------------------------------------------------------------------------------------
    // CF/cfvo-formula — FS-04 §4's `formula` cfvos.
    // -----------------------------------------------------------------------------------------

    /// <summary>The <c>$B$1</c> every absolute threshold formula here is stated in terms of.</summary>
    internal const double CfvoFormulaOperandSource = 4d;

    /// <summary>
    /// The values <c>A2:A20</c> holds — <c>1…19</c>, so <c>MAX($A$2:$A$20)/2</c> is <b>9.5</b>: a
    /// threshold that is not an integer, and not a value any cell in any rule's own range holds.
    /// </summary>
    internal const int CfvoFormulaMaxSourceLast = 19;

    /// <summary>Excel's value for <c>MAX($A$2:$A$20)/2</c> over those sources.</summary>
    internal const double CfvoFormulaMaxHalf = 9.5d;

    /// <summary>Excel's value for the colour scale's midpoint formula <c>$B$1*3</c>.</summary>
    internal const double CfvoFormulaScaleMid = 12d;

    /// <summary>Excel's value for the icon set's upper threshold formula <c>$B$1*2</c>.</summary>
    internal const double CfvoFormulaIconUpper = 8d;

    /// <summary>
    /// Excel's value for the relative threshold <c>A2</c> at §5.11's origin — the reading FS-04
    /// Open 44's probe has to separate from one threshold per cell.
    /// </summary>
    internal const double CfvoFormulaRelativeAtOrigin = 1d;

    /// <summary>The first row of every block in <see cref="CfvoFormula"/>, and every rule's anchor row.</summary>
    internal const int CfvoFormulaFirstRow = 2;

    /// <summary>The last row of every block in <see cref="CfvoFormula"/>.</summary>
    internal const int CfvoFormulaLastRow = 10;

    /// <summary>The row the helper block starts on.</summary>
    internal const int CfvoFormulaHelperRow = 12;

    /// <summary>
    /// <see cref="CfvoFormula"/> — FS-04 §4's <c>formula</c> cfvo on each of the three rule types
    /// that reads a threshold, plus Open 44's relative reference.
    /// </summary>
    /// <remarks>
    /// <para><b>C</b> is the twinned case, written exactly as Excel writes one: classic
    /// <c>formula</c> cfvos <em>and</em> an <c>x14:dataBar</c> whose own pair states <c>xm:f</c>.
    /// FS-04 Open 13's interim reading is that the bar renders from the classic pair and the rule
    /// counts one <c>approximated</c> occurrence naming that row, so this block is where the two
    /// carriers state the same two thresholds and the reading is about which one is read.</para>
    /// <para><b>D</b> and <b>E</b> are the twinless controls, and they are twinless because Excel
    /// writes no x14 twin for a <c>colorScale</c> or an <c>iconSet</c> — measured, not assumed. They
    /// are what carries §4's "evaluated, once per rule" without Open 13 in the way.</para>
    /// <para><b>F</b> is Open 44: a <c>formula</c> cfvo carrying a relative reference, refused
    /// before the engine is asked. It is hand-authored because Excel will not author one — its own
    /// object model rejects <c>Modify(xlConditionValueFormula, "=D2")</c> with
    /// <c>0x800A03EC</c> — which is the same reason <c>CF/data-bar-classic-defaults</c> is
    /// hand-authored, and is recorded in the fixture's README rather than inferred here.</para>
    /// </remarks>
    private static byte[] BuildCfvoFormula()
    {
        var xml = new StringBuilder();
        xml.Append(SheetOpenX14("A1:F20"));
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<cols><col min="1" max="6" width="{ProbeColumnWidth}" customWidth="1"/></cols>""");

        xml.Append("<sheetData>");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<row r="1"><c r="B1"><v>{CfvoFormulaOperandSource.ToString("R", CultureInfo.InvariantCulture)}</v></c></row>""");

        for (int row = CfvoFormulaFirstRow; row <= 20; row++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row}">""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<c r="A{row}"><v>{(row - 1).ToString(CultureInfo.InvariantCulture)}</v></c>""");

            if (row <= CfvoFormulaLastRow)
            {
                int offset = row - CfvoFormulaFirstRow;
                foreach ((int column, int step) in CfvoFormulaColumns)
                {
                    xml.Append(
                        CultureInfo.InvariantCulture,
                        $"""<c r="{ColumnName(column)}{row}"><v>{(offset * step).ToString(CultureInfo.InvariantCulture)}</v></c>""");
                }
            }

            // The helper cells belong to rows 12 and 13 and are written there, ascending by column
            // behind that row's own A cell. sheetData has to be in row order for Excel to open the
            // file at all — PARSE/sheetdata-unordered pins that it refuses otherwise — so a helper
            // block appended after the last data row would have made this workbook unopenable.
            AppendCfvoHelpers(xml, row);

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");

        // C — the twinned data bar. Its classic pair is what FS-04 §4 resolves today; its twin
        // states the same two formulas through `xm:f`, which is Open 13's shape.
        xml.Append("""<conditionalFormatting sqref="C2:C10">""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="dataBar" priority="1"><dataBar><cfvo type="formula" val="$B$1"/><cfvo type="formula" val="MAX($A$2:$A$20)/2"/><color rgb="{CfvoFormulaBarArgb}"/></dataBar><extLst><ext uri="{ConditionalFormattingReader.ClassicTwinIdUri}" xmlns:x14="{X14Namespace}"><x14:id>{CfvoFormulaTwinId}</x14:id></ext></extLst></cfRule>""");
        xml.Append("</conditionalFormatting>");

        // D — the 3-colour scale, formula midpoint. No twin: Excel writes none for a colorScale.
        xml.Append("""<conditionalFormatting sqref="D2:D10">""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="colorScale" priority="2"><colorScale><cfvo type="min"/><cfvo type="formula" val="$B$1*3"/><cfvo type="max"/><color rgb="{CfvoFormulaScaleArgb[0]}"/><color rgb="{CfvoFormulaScaleArgb[1]}"/><color rgb="{CfvoFormulaScaleArgb[2]}"/></colorScale></cfRule>""");
        xml.Append("</conditionalFormatting>");

        // E — the icon set, formula thresholds. The first cfvo is §5.10's `percent 0` convention,
        // which the walk never reads and which Excel writes on every icon rule.
        xml.Append("""<conditionalFormatting sqref="E2:E10">""");
        xml.Append(
            """<cfRule type="iconSet" priority="3"><iconSet><cfvo type="percent" val="0"/><cfvo type="formula" val="$B$1"/><cfvo type="formula" val="$B$1*2"/></iconSet></cfRule>""");
        xml.Append("</conditionalFormatting>");

        // F — Open 44. A relative reference in a threshold resolved once per rule.
        xml.Append("""<conditionalFormatting sqref="F2:F10">""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<cfRule type="dataBar" priority="4"><dataBar><cfvo type="formula" val="A2"/><cfvo type="max"/><color rgb="{CfvoFormulaBarArgb}"/></dataBar></cfRule>""");
        xml.Append("</conditionalFormatting>");

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<extLst><ext uri="{ConditionalFormattingReader.X14ConditionalFormattingUri}" xmlns:x14="{X14Namespace}"><x14:conditionalFormattings><x14:conditionalFormatting xmlns:xm="{XmNamespace}"><x14:cfRule type="dataBar" id="{CfvoFormulaTwinId}"><x14:dataBar minLength="0" maxLength="100" negativeBarColorSameAsPositive="1" axisPosition="none"><x14:cfvo type="formula"><xm:f>$B$1</xm:f></x14:cfvo><x14:cfvo type="formula"><xm:f>MAX($A$2:$A$20)/2</xm:f></x14:cfvo></x14:dataBar></x14:cfRule><xm:sqref>C2:C10</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings></ext></extLst>""");

        xml.Append("</worksheet>");
        return Package(CfvoFormulaSheet, xml.ToString(), MinimalStyles());
    }

    /// <summary>
    /// The helper block: every absolute threshold formula this fixture states, with the value
    /// desktop Excel computed for it over these same sources.
    /// </summary>
    /// <remarks>
    /// Two rows, in the same column as the rule whose threshold each one records, so the mapping
    /// needs no key: <c>C12</c>/<c>C13</c> are the bar's two thresholds, <c>D12</c> the scale's
    /// midpoint, <c>E12</c>/<c>E13</c> the icon set's two, and <c>F12</c> the value Open 44's
    /// relative reference takes at §5.11's origin. Both rows are outside every rule's
    /// <c>@sqref</c>, so no helper value takes part in any rule's own statistics.
    /// </remarks>
    /// <param name="xml">The part under construction, positioned inside a <c>row</c> element.</param>
    /// <param name="row">The row being written; nothing is appended for any other.</param>
    private static void AppendCfvoHelpers(StringBuilder xml, int row)
    {
        if (row == CfvoFormulaHelperRow)
        {
            xml.Append("""<c r="C12"><f>$B$1</f><v>4</v></c>""");
            xml.Append("""<c r="D12"><f>$B$1*3</f><v>12</v></c>""");
            xml.Append("""<c r="E12"><f>$B$1</f><v>4</v></c>""");
            xml.Append("""<c r="F12"><f>A2</f><v>1</v></c>""");
        }
        else if (row == CfvoFormulaHelperRow + 1)
        {
            xml.Append("""<c r="C13"><f>MAX($A$2:$A$20)/2</f><v>9.5</v></c>""");
            xml.Append("""<c r="E13"><f>$B$1*2</f><v>8</v></c>""");
        }
    }

    /// <summary>
    /// The four subject columns and the step each one's values climb by, ascending by column — the
    /// order <c>sheetData</c> has to be in.
    /// </summary>
    /// <remarks>
    /// A field rather than an array written at the call site because CA1861 is on. The colour
    /// scale's step is 3 and the other three are 2, so its own domain spans 0–24 where the bar's
    /// and the icon set's span 0–16: a threshold read against the wrong rule's domain lands on a
    /// different number rather than on a neighbouring one.
    /// </remarks>
    private static readonly (int Column, int Step)[] CfvoFormulaColumns = [(3, 2), (4, 3), (5, 2), (6, 2)];

    // -----------------------------------------------------------------------------------------
    // Package assembly.
    // -----------------------------------------------------------------------------------------

    /// <summary>
    /// A package declaring <b>two</b> sheets. <see cref="CellIsComputed"/> is the only fixture this
    /// generator builds that needs one: §5.1's sheet-qualified operand names a sheet, and a workbook
    /// stating one sheet gives it nothing to name. It is not the only CF fixture with a second sheet
    /// — <c>CF/defined-name-today</c>, authored in desktop Excel rather than written here, declares
    /// two for the analogous reason that a sheet-scoped defined name needs a sheet to scope it to.
    /// </summary>
    /// <param name="firstName">The first sheet's name.</param>
    /// <param name="firstXml">The first worksheet part.</param>
    /// <param name="secondName">The second sheet's name.</param>
    /// <param name="secondXml">The second worksheet part.</param>
    /// <param name="stylesXml">The styles part.</param>
    /// <returns>The container bytes, a function of the content alone.</returns>
    private static byte[] TwoSheetPackage(
        string firstName,
        string firstXml,
        string secondName,
        string secondXml,
        string stylesXml) =>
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
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{OfficeDocumentRelationships}"><sheets><sheet name="{firstName}" sheetId="1" r:id="rId1"/><sheet name="{secondName}" sheetId="2" r:id="rId2"/></sheets></workbook>""")),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels(
                Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
                Rel.Office("rId2", "worksheet", "worksheets/sheet2.xml"),
                Rel.Office("rId3", "styles", "styles.xml"))),
            ("xl/worksheets/sheet1.xml", firstXml),
            ("xl/worksheets/sheet2.xml", secondXml),
            ("xl/styles.xml", stylesXml),
        ]);
}
