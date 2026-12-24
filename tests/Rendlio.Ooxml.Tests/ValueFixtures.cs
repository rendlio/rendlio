using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The committed workbooks behind FS-01 §4.3–§4.5 and FS-11 §2.2–§2.3: every <c>c/@t</c>, both
/// date systems around their anomalies, the four formula kinds, and the two staleness triggers.
/// </summary>
/// <remarks>
/// <para>Hand-authored OPC packages rather than Excel output, for the reason every generated
/// fixture in this repo is: the bytes have to be reproducible and reviewable. Zip timestamps are
/// pinned to 1980-01-01 by <see cref="ZipBuilder"/>, and the markup is written here so a reviewer
/// can read what each cell is <em>for</em> beside the assertion that reads it back.</para>
/// <para>Regenerated only under <c>RENDLIO_WRITE_FIXTURES=1</c> — see
/// <see cref="FixtureRegeneration"/>. An ordinary test run reads the committed bytes and never
/// writes them, because a fixture that rewrites itself proves nothing.</para>
/// </remarks>
internal static class ValueFixtures
{
    /// <summary>Every <c>c/@t</c> §4.3 names, the fourteen error literals, and one outside them.</summary>
    internal const string CellTypesAll = "PARSE/cell-types-all";

    /// <summary>The 1900 system around serials 0, 59, 60 and 61 (§4.4).</summary>
    internal const string Date1900Serial60 = "PARSE/date-1900-serial60";

    /// <summary>The same serials under <c>date1904="1"</c>, and the 1 462-day offset (§4.4).</summary>
    internal const string Date1904 = "PARSE/date-1904";

    /// <summary>Shared, array and data-table formulas, and one cell with no cached value (§4.5).</summary>
    internal const string FormulaCached = "PARSE/formula-cached";

    /// <summary><c>calcPr/@fullCalcOnLoad="1"</c> — FS-11 §2.3 condition 1.</summary>
    internal const string StaleFullCalc = "REC/stale-fullcalc";

    /// <summary>A calc chain that omits one formula cell — FS-11 §2.3 condition 2.</summary>
    internal const string StaleCalcChain = "REC/stale-calcchain";

    /// <summary>The sheet name of <see cref="CellTypesAll"/>.</summary>
    internal const string TypesSheet = "Types";

    /// <summary>The sheet name of <see cref="Date1900Serial60"/>.</summary>
    internal const string Dates1900Sheet = "Dates1900";

    /// <summary>The sheet name of <see cref="Date1904"/>.</summary>
    internal const string Dates1904Sheet = "Dates1904";

    /// <summary>The sheet name of <see cref="FormulaCached"/>.</summary>
    internal const string FormulasSheet = "Formulas";

    /// <summary>The sheet name of both staleness fixtures.</summary>
    internal const string StaleSheet = "Chain";

    /// <summary>The one shared string of <see cref="CellTypesAll"/>, at index 0.</summary>
    internal const string SharedText = "shared-zero";

    /// <summary>The <c>t="str"</c> cached string of <see cref="CellTypesAll"/>.</summary>
    internal const string CachedText = "cached-string";

    /// <summary>The <c>t="inlineStr"</c> text of <see cref="CellTypesAll"/>.</summary>
    internal const string InlineText = "inline-text";

    /// <summary>The <c>t="s"</c> index <see cref="CellTypesAll"/> puts out of range (W1017).</summary>
    internal const string OutOfRangeIndex = "99";

    /// <summary>The unparseable numeric value of <see cref="CellTypesAll"/> (W1019).</summary>
    internal const string UnparseableNumber = "not-a-number";

    /// <summary>The error literal <see cref="CellTypesAll"/> puts outside the fourteen (W1018).</summary>
    internal const string UnknownErrorLiteral = "#WHAT!";

    /// <summary>The <c>@t</c> <see cref="CellTypesAll"/> puts outside ST_CellType (W2010).</summary>
    internal const string UnknownCellType = "zzz";

    /// <summary>The value that cell carries, kept as text because its type means nothing.</summary>
    internal const string UnknownTypeValue = "7";

    /// <summary>The <c>t="d"</c> value <see cref="CellTypesAll"/> converts through §4.4's inverse.</summary>
    internal const string IsoDateInRange = "2026-03-05T06:00:00";

    /// <summary>
    /// The serial <see cref="IsoDateInRange"/> maps to under the 1900 system: 2026-10-05 is
    /// 46 086 (1899-12-30 + 46 086 days) and 06:00 is a quarter of a day.
    /// </summary>
    internal const double IsoDateSerial = 46_086.25;

    /// <summary>The <c>t="d"</c> value that precedes the 1900 epoch (W1022).</summary>
    internal const string IsoDateBeforeEpoch = "1899-12-31";

    /// <summary>
    /// A calendar date used by both date fixtures to pin the 1 462-day offset: its 1900 serial.
    /// </summary>
    internal const double OffsetProbe1900 = 46_086;

    /// <summary>The same date's 1904 serial — exactly <c>DateSerial.EpochOffsetDays</c> lower.</summary>
    internal const double OffsetProbe1904 = 44_624;

    /// <summary>The part name of the calc chain both staleness fixtures address.</summary>
    internal const string CalcChainPart = "xl/calcChain.xml";

    /// <summary>The <c>@sheetId</c> both staleness fixtures declare, and their chain's <c>@i</c>.</summary>
    internal const int StaleSheetId = 7;

    /// <summary>
    /// The variant of <see cref="StaleCalcChain"/> whose chain names every formula cell, so the
    /// check runs and finds nothing.
    /// </summary>
    internal const string ConsistentChainFile = "input-consistent.xlsx";

    /// <summary>
    /// The variant of <see cref="StaleCalcChain"/> with no calc chain at all — §2.3's "if
    /// calcChain.xml is absent the check is skipped".
    /// </summary>
    internal const string AbsentChainFile = "input-absent.xlsx";

    /// <summary>
    /// Every formula cell named, but under a <c>@i</c> the workbook does not declare — §2.3's "any
    /// member of A that names a nonexistent sheet". The variant that makes the <c>sheetId</c> half
    /// of the key load-bearing: drop it and this chain reads as consistent.
    /// </summary>
    internal const string ForeignSheetChainFile = "input-foreign-sheet.xlsx";

    /// <summary>
    /// Every formula cell named, plus one entry for a cell that carries no formula — §2.3's "or a
    /// cell that is not a formula cell", reached with B∖A <em>empty</em>.
    /// </summary>
    internal const string ExtraCellChainFile = "input-extra-cell.xlsx";

    /// <summary>A chain entry with no <c>@r</c> at all: it names no cell, so it names no formula cell.</summary>
    internal const string NoReferenceChainFile = "input-no-ref.xlsx";

    /// <summary>
    /// A chain whose first entry carries an unreadable <c>@i</c>. FS-01 OPEN-19's reading applies:
    /// the value is reported (W2010) and names no sheet, rather than inheriting the previous
    /// entry's id.
    /// </summary>
    internal const string BadSheetIdChainFile = "input-bad-sheet-id.xlsx";

    /// <summary>The <c>@i</c> <see cref="ForeignSheetChainFile"/> writes — no sheet declares it.</summary>
    internal const int ForeignSheetId = 1;

    /// <summary>The unreadable <c>@i</c> <see cref="BadSheetIdChainFile"/> writes.</summary>
    internal const string MalformedSheetId = "seven";

    /// <summary>The non-formula cell <see cref="ExtraCellChainFile"/>'s chain names.</summary>
    internal const string ExtraChainCell = "B9";

    private const string TransitionalMain = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string PackageRelationshipsNamespace =
        "http://schemas.openxmlformats.org/package/2006/relationships";

    private const string ContentTypesNamespace =
        "http://schemas.openxmlformats.org/package/2006/content-types";

    private const string OfficeDocumentRelationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string WorkbookContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    private const string WorksheetContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    private const string SharedStringsContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml";

    private const string CalcChainContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.calcChain+xml";

    /// <summary>Every fixture this generator produces.</summary>
    internal static IReadOnlyList<string> All =>
    [
        CellTypesAll,
        Date1900Serial60,
        Date1904,
        FormulaCached,
        StaleFullCalc,
        StaleCalcChain,
    ];

    /// <summary>
    /// FS-01 §4.3's fourteen error literals, in the order §4.3's table spells them. The fixture
    /// writes one cell per entry and the assertions walk the same list, so a literal added to
    /// §4.3 shows up as a missing cell rather than as a silently untested row.
    /// </summary>
    internal static IReadOnlyList<string> ErrorLiterals { get; } =
    [
        "#NULL!",
        "#DIV/0!",
        "#VALUE!",
        "#REF!",
        "#NAME?",
        "#NUM!",
        "#N/A",
        "#GETTING_DATA",
        "#SPILL!",
        "#CALC!",
        "#FIELD!",
        "#CONNECT!",
        "#BLOCKED!",
        "#PYTHON!",
    ];

    /// <summary>
    /// The whole-number serials both date fixtures carry, in cells <c>A1</c>…<c>A4</c>. The
    /// 1900 system's four §4.4 branches: day zero, the pre-leap run, the fictitious leap day, and
    /// the first real Gregorian day.
    /// </summary>
    internal static IReadOnlyList<int> DateSerials { get; } = [0, 59, 60, 61];

    /// <summary>The files one fixture directory holds, in the order they are written.</summary>
    /// <param name="fixture">One of the constants on this type.</param>
    /// <returns>File name and bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No fixture carries that name.</exception>
    internal static IEnumerable<(string FileName, byte[] Bytes)> Files(string fixture)
    {
        yield return ("input.xlsx", Build(fixture));

        if (!string.Equals(fixture, StaleCalcChain, StringComparison.Ordinal))
        {
            yield break;
        }

        // The two controls. Without them "calcChain present" and "calc chain disagrees" cannot be
        // told apart by any assertion, and §2.3's "absence alone is not an inconsistency" would be
        // an untested sentence.
        yield return (ConsistentChainFile, StaleChain(Chain(1, 2, 3)));
        yield return (AbsentChainFile, StaleChain(chain: null));

        // §2.3 gives "inconsistent" three clauses and `input.xlsx` reaches only the first (B∖A
        // non-empty). These reach the other two, and the first of them is what makes the
        // `(sheetId, ref)` key load-bearing: with the sheet-id half deleted, its chain and the
        // sheet agree cell for cell and the fixture would fall silent.
        yield return (ForeignSheetChainFile, StaleChain(Entries(
            Entry("A1", ForeignSheetId),
            Entry("A2", ForeignSheetId),
            Entry("A3", ForeignSheetId))));

        yield return (ExtraCellChainFile, StaleChain(Entries(
            Entry("A1", StaleSheetId),
            Entry("A2", StaleSheetId),
            Entry("A3", StaleSheetId),
            Entry(ExtraChainCell, StaleSheetId))));

        yield return (NoReferenceChainFile, StaleChain(Entries(
            Entry("A1", StaleSheetId),
            NoReferenceEntry(),
            Entry("A2", StaleSheetId),
            Entry("A3", StaleSheetId))));

        yield return (BadSheetIdChainFile, StaleChain(Entries(
            MalformedSheetIdEntry(),
            Entry("A2", StaleSheetId),
            Entry("A3", StaleSheetId))));
    }

    /// <summary>The bytes of one fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">One of the constants on this type.</param>
    /// <returns>The file's bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">No fixture carries that name.</exception>
    internal static byte[] Build(string fixture) => fixture switch
    {
        CellTypesAll => BuildCellTypes(),
        Date1900Serial60 => BuildDates(Dates1900Sheet, date1904: false, OffsetProbe1900, "1900-03-01", "1900-02-28"),
        Date1904 => BuildDates(Dates1904Sheet, date1904: true, OffsetProbe1904, "1904-01-01", "1904-01-02"),
        FormulaCached => BuildFormulas(),
        StaleFullCalc => BuildStaleFullCalc(),

        // Three formula cells, a chain naming only the first two: §2.3's "any member of B absent
        // from A".
        StaleCalcChain => StaleChain(Chain(1, 2)),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown value fixture."),
    };

    /// <summary>
    /// One sheet holding every <c>c/@t</c> §4.3's table names, each in its own column so an
    /// assertion can address it by reference rather than by ordinal.
    /// </summary>
    /// <remarks>
    /// Row 1 walks the table top to bottom; row 2 is the error literals, the fourteen followed by
    /// one outside them. Every failing case sits beside a succeeding one of the same type —
    /// <c>t="s"</c> in range and out of it, <c>t="d"</c> convertible and not — so an
    /// implementation that reported the failure by failing everything would not pass.
    /// </remarks>
    private static byte[] BuildCellTypes()
    {
        var sheet = new StringBuilder();
        sheet.Append("<sheetData>");
        sheet.Append("<row r=\"1\">");
        sheet.Append("""<c r="A1" t="s"><v>0</v></c>""");
        sheet.Append(CultureInfo.InvariantCulture, $"""<c r="B1" t="s"><v>{OutOfRangeIndex}</v></c>""");
        sheet.Append(CultureInfo.InvariantCulture, $"""<c r="C1" t="str"><v>{CachedText}</v></c>""");
        sheet.Append(CultureInfo.InvariantCulture, $"""<c r="D1" t="inlineStr"><is><t>{InlineText}</t></is></c>""");
        sheet.Append("""<c r="E1" t="b"><v>1</v></c>""");
        sheet.Append("""<c r="F1" t="b"><v>0</v></c>""");

        // No @t at all, then the explicit spelling of the same row: §4.3's "absent or n".
        sheet.Append("""<c r="G1"><v>42.5</v></c>""");
        sheet.Append("""<c r="H1" t="n"><v>-1.25E+2</v></c>""");
        sheet.Append(CultureInfo.InvariantCulture, $"""<c r="I1"><v>{UnparseableNumber}</v></c>""");
        sheet.Append(CultureInfo.InvariantCulture, $"""<c r="J1" t="d"><v>{IsoDateInRange}</v></c>""");
        sheet.Append(CultureInfo.InvariantCulture, $"""<c r="K1" t="d"><v>{IsoDateBeforeEpoch}</v></c>""");
        sheet.Append(
            CultureInfo.InvariantCulture,
            $"""<c r="L1" t="{UnknownCellType}"><v>{UnknownTypeValue}</v></c>""");
        sheet.Append("</row>");

        sheet.Append("<row r=\"2\">");
        for (int index = 0; index < ErrorLiterals.Count; index++)
        {
            sheet.Append(
                CultureInfo.InvariantCulture,
                $"""<c r="{Column(index + 1)}2" t="e"><v>{Escape(ErrorLiterals[index])}</v></c>""");
        }

        sheet.Append(
            CultureInfo.InvariantCulture,
            $"""<c r="{Column(ErrorLiterals.Count + 1)}2" t="e"><v>{UnknownErrorLiteral}</v></c>""");
        sheet.Append("</row>");

        // No `c/@ph` here, deliberately. §4.3 routes it to §4.9's detect-only channel, where the
        // flag on a rendered cell is "displayed" — W1025 at warn, F-PARSE-phonetic `unsupported`,
        // exit 2. FS-01's own test plan keeps that construct out of fixtures whose subject is
        // something else, and `DetectOnlyContentTests` already pins it; one `@ph` cell here would
        // flip this fixture's whole verdict to unsupported and say nothing about §4.3.
        sheet.Append("</sheetData>");

        return Package(
            TypesSheet,
            sheet.ToString(),
            sharedStrings: $"<si><t>{SharedText}</t></si>");
    }

    /// <summary>
    /// One sheet of bare serials plus two <c>t="d"</c> cells, under one date system.
    /// </summary>
    /// <param name="sheetName">The sheet's name.</param>
    /// <param name="date1904">Whether to write <c>workbookPr/@date1904="1"</c>.</param>
    /// <param name="offsetProbe">The serial of the shared probe date under this system.</param>
    /// <param name="firstIso">A <c>t="d"</c> value the inverse maps.</param>
    /// <param name="secondIso">A second one, chosen for what it proves about the system.</param>
    private static byte[] BuildDates(
        string sheetName,
        bool date1904,
        double offsetProbe,
        string firstIso,
        string secondIso)
    {
        var sheet = new StringBuilder("<sheetData><row r=\"1\">");
        for (int index = 0; index < DateSerials.Count; index++)
        {
            sheet.Append(
                CultureInfo.InvariantCulture,
                $"""<c r="{Column(index + 1)}1"><v>{DateSerials[index]}</v></c>""");
        }

        // The offset probe: the same calendar day in both fixtures, 1 462 serials apart.
        sheet.Append(
            CultureInfo.InvariantCulture,
            $"""<c r="{Column(DateSerials.Count + 1)}1"><v>{offsetProbe.ToString(CultureInfo.InvariantCulture)}</v></c>""");
        sheet.Append("</row>");
        sheet.Append(
            CultureInfo.InvariantCulture,
            $"""<row r="2"><c r="A2" t="d"><v>{firstIso}</v></c><c r="B2" t="d"><v>{secondIso}</v></c></row>""");
        sheet.Append("</sheetData>");

        return Package(
            sheetName,
            sheet.ToString(),
            workbookProperties: date1904 ? """<workbookPr date1904="1"/>""" : string.Empty);
    }

    /// <summary>
    /// One sheet holding all four <c>f/@t</c> kinds, a member cell that carries only its own
    /// <c>v</c>, and one formula cell with no cached value at all.
    /// </summary>
    private static byte[] BuildFormulas()
    {
        var sheet = new StringBuilder("<sheetData>");

        // §4.5 rule 1: @t="shared" → Shared, with @si and the master @ref discarded. Rule 2: each
        // member carries its own v, so the group structure is never needed.
        sheet.Append("<row r=\"1\">");
        sheet.Append("""<c r="A1"><f t="shared" ref="A1:A2" si="0">1+10</f><v>11</v></c>""");

        // @t="array" on the anchor of a two-cell range. B2 below is inside @ref and carries no
        // `f` of its own — rule 2's "the cell's own v is the only value source".
        sheet.Append("""<c r="B1"><f t="array" ref="B1:B2">TRANSPOSE(A1:A2)</f><v>21</v></c>""");
        sheet.Append("""<c r="C1"><f t="dataTable" ref="C1:C2" dt2D="0" dtr="0" r1="A1"/><v>31</v></c>""");

        // §4.5 rule 3: no `v` and no `is`. FS-11 §2.2 reports it; the cell renders empty.
        sheet.Append("""<c r="D1"><f>SUM(A1:A2)</f></c>""");

        // A formula whose cached result is a string, so the §4.3 t="str" row is exercised through
        // a formula rather than only as a literal.
        sheet.Append("""<c r="E1" t="str"><f>CONCAT("ca","ched")</f><v>cached</v></c>""");

        // @t outside ST_CellFormulaType: §4.5 rule 1's "otherwise Normal".
        sheet.Append("""<c r="F1"><f t="whatever">1+1</f><v>2</v></c>""");
        sheet.Append("</row>");

        sheet.Append("<row r=\"2\">");
        sheet.Append("""<c r="A2"><f t="shared" si="0"/><v>12</v></c>""");
        sheet.Append("""<c r="B2"><v>22</v></c>""");
        sheet.Append("</row>");
        sheet.Append("</sheetData>");

        return Package(FormulasSheet, sheet.ToString());
    }

    /// <summary>
    /// The formula cells openpyxl writes: an <c>f</c> and an empty <c>v</c>, in both spellings XML
    /// has for it, beside the cells the rule must leave alone.
    /// </summary>
    /// <remarks>
    /// Built by the test and not committed under <c>spec/fixtures</c>: a committed workbook needs a
    /// row in <c>spec/excel-verdicts.json</c> observed in desktop Excel, and nothing here claims
    /// anything about Excel. <c>B1</c> is the cell openpyxl 3.1.5 saves for a <c>SUM</c>, verbatim.
    /// </remarks>
    internal static byte[] BuildFormulasWithEmptyValues() => Package(
        FormulasSheet,
        "<sheetData><row r=\"1\">"
            + """<c r="A1"><v>10</v></c>"""
            + """<c r="B1"><f>SUM(A1:A1)</f><v></v></c>"""
            + """<c r="C1"><f>SUM(A1:A1)</f><v/></c>"""
            + """<c r="D1" t="b"><f>TRUE()</f><v></v></c>"""
            + """<c r="E1" t="str"><f>""</f><v></v></c>"""
            + """<c r="F1"><f>1+1</f><v>2</v></c>"""
            + """<c r="G1"><f>1+1</f><v>two</v></c>"""
            + "</row></sheetData>");

    /// <summary>FS-11 §2.3 condition 1: the workbook asks for a full recalculation on load.</summary>
    /// <remarks>
    /// No calc chain at all, and every formula cell carries its cached value — so the flag is the
    /// only thing that can produce W6002, and nothing can produce W6001.
    /// </remarks>
    private static byte[] BuildStaleFullCalc() => Package(
        StaleSheet,
        """<sheetData><row r="1"><c r="A1"><f>1+1</f><v>2</v></c></row></sheetData>""",
        calcProperties: """<calcPr calcId="191029" fullCalcOnLoad="1"/>""");

    /// <summary>
    /// FS-11 §2.3 condition 2: three formula cells, and a calc chain that may or may not name
    /// them all.
    /// </summary>
    /// <param name="chain">
    /// The chain's <c>c</c> elements, or <see langword="null"/> to omit the part entirely.
    /// </param>
    /// <remarks>
    /// <c>calcPr</c> deliberately carries no <c>@fullCalcOnLoad</c>: condition 1 must not be able
    /// to supply the W6002 this fixture attributes to condition 2.
    /// </remarks>
    private static byte[] StaleChain(string? chain) => Package(
        StaleSheet,

        // One cell per row. A `c/@r` names only the column — its row comes from the `row` element
        // it sits in (FS-01 OPEN-23 (c)) — so three cells inside one `<row r="1">` would be three
        // declarations of A1 and the sheet would hold one formula cell, not three.
        """<sheetData><row r="1"><c r="A1"><f>1+1</f><v>2</v></c></row>"""
            + """<row r="2"><c r="A2"><f>2+2</f><v>4</v></c></row>"""
            + """<row r="3"><c r="A3"><f>3+3</f><v>6</v></c></row></sheetData>""",
        calcProperties: """<calcPr calcId="191029"/>""",
        calcChain: chain);

    /// <summary>
    /// The calc-chain fixture's package with a caller-supplied chain part, for the FS-11 §2.3
    /// cases no committed fixture can carry. A fixture directory is an oracle for a file a
    /// producer could write; markup that is not XML at all is not that, so it is synthesized at
    /// the point of use instead — but through this builder, so the sheet, the three formula cells
    /// and the <c>@sheetId</c> the check keys on are the same ones the committed variants use.
    /// </summary>
    /// <param name="chain">
    /// The chain part's children, verbatim and unescaped, or <see langword="null"/> to omit the
    /// part. Passing markup that does not close leaves the part malformed, which is the point.
    /// </param>
    /// <returns>The container bytes.</returns>
    internal static byte[] ChainPackage(string? chain) => StaleChain(chain);

    /// <summary>The chain entries naming <c>A{row}</c> on the fixture's one sheet.</summary>
    private static string Chain(params int[] rows) => Entries(
        [.. rows.Select(static row => Entry(
            string.Create(CultureInfo.InvariantCulture, $"A{row}"),
            StaleSheetId))]);

    /// <summary>One well-formed chain entry.</summary>
    /// <remarks>
    /// <c>@i</c> is written on every entry rather than only the first: §2.3 admits both the
    /// explicit and the inherited form, and spelling it makes each fixture's intent legible —
    /// which matters most for the variants whose whole point is which sheet an entry names.
    /// </remarks>
    private static string Entry(string reference, int sheetId) => string.Create(
        CultureInfo.InvariantCulture,
        $"""<c r="{reference}" i="{sheetId}"/>""");

    /// <summary>An entry that names no cell — <c>@r</c> is absent, not empty.</summary>
    private static string NoReferenceEntry() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<c i="{StaleSheetId}"/>""");

    /// <summary>An entry whose <c>@i</c> is present and outside the lexical space of an integer.</summary>
    private static string MalformedSheetIdEntry() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<c r="A1" i="{MalformedSheetId}"/>""");

    /// <summary>The <c>c</c> elements of one chain, concatenated in document order.</summary>
    private static string Entries(params string[] entries) => string.Concat(entries);

    /// <summary>
    /// A five- to seven-part package: content types, package rels, workbook, workbook rels, one
    /// worksheet, and the optional shared-string and calc-chain parts.
    /// </summary>
    private static byte[] Package(
        string sheetName,
        string sheetBody,
        string workbookProperties = "",
        string calcProperties = "",
        string? sharedStrings = null,
        string? calcChain = null)
    {
        var types = new StringBuilder();
        types.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        types.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{ContentTypesNamespace}">""");
        types.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        types.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        types.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/xl/workbook.xml" ContentType="{WorkbookContentType}"/>""");
        types.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/xl/worksheets/sheet1.xml" ContentType="{WorksheetContentType}"/>""");

        var rels = new StringBuilder();
        rels.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        rels.Append(CultureInfo.InvariantCulture, $"""<Relationships xmlns="{PackageRelationshipsNamespace}">""");
        rels.Append(
            CultureInfo.InvariantCulture,
            $"""<Relationship Id="rId1" Type="{OfficeDocumentRelationships}/worksheet" Target="worksheets/sheet1.xml"/>""");

        var entries = new List<ZipEntrySpec>();

        if (sharedStrings is not null)
        {
            types.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/xl/sharedStrings.xml" ContentType="{SharedStringsContentType}"/>""");
            rels.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="rId2" Type="{OfficeDocumentRelationships}/sharedStrings" Target="sharedStrings.xml"/>""");
            entries.Add(ZipEntrySpec.Text(
                "xl/sharedStrings.xml",
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><sst xmlns="{TransitionalMain}">{sharedStrings}</sst>"""));
        }

        if (calcChain is not null)
        {
            types.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/{CalcChainPart}" ContentType="{CalcChainContentType}"/>""");
            rels.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="rId3" Type="{OfficeDocumentRelationships}/calcChain" Target="calcChain.xml"/>""");
            entries.Add(ZipEntrySpec.Text(
                CalcChainPart,
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><calcChain xmlns="{TransitionalMain}">{calcChain}</calcChain>"""));
        }

        types.Append("</Types>");
        rels.Append("</Relationships>");

        string workbook = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{TransitionalMain}" xmlns:r="{OfficeDocumentRelationships}">{workbookProperties}<sheets><sheet name="{sheetName}" sheetId="{StaleSheetId}" r:id="rId1"/></sheets>{calcProperties}</workbook>""");

        string worksheet = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{TransitionalMain}" xmlns:r="{OfficeDocumentRelationships}">{sheetBody}</worksheet>""");

        return ZipBuilder.BuildStored(
        [
            ZipEntrySpec.Text("[Content_Types].xml", types.ToString()),
            ZipEntrySpec.Text(
                "_rels/.rels",
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationshipsNamespace}"><Relationship Id="rId1" Type="{OfficeDocumentRelationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>"""),
            ZipEntrySpec.Text("xl/workbook.xml", workbook),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", rels.ToString()),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", worksheet),
            .. entries,
        ]);
    }

    /// <summary>The A1 column letters for a 1-based index — the fixture writes at most 15.</summary>
    private static string Column(int index) => ((char)('A' + index - 1)).ToString();

    /// <summary>
    /// XML-escapes an error literal. Only <c>&amp;</c> and <c>&lt;</c> can appear in the fourteen,
    /// and neither does today — the call is here so a literal added to §4.3 cannot quietly produce
    /// malformed markup.
    /// </summary>
    private static string Escape(string literal) =>
        literal.Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal);
}
