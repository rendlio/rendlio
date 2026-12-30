using System.Globalization;
using System.Text;
using Rendlio.Harness;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/LAY/row-auto-metrics</c> — FS-03 §3.2's fixture and
/// <b>OPEN-3's probe</b> — and the model it declares.
/// </summary>
/// <remarks>
/// <para>
/// <b>One declaration, two spellings</b> — the arrangement <see cref="LayoutFixtures"/> set and
/// <see cref="AlignmentFixtures"/> and <see cref="WrapShrinkFixtures"/> followed: the workbook is
/// stated as <c>Rendlio.Model</c> records and the <c>input.xlsx</c> is written from those records,
/// so a declaration nobody regenerated fails <see cref="RowAutoFixtureRegeneration"/> rather than
/// passing quietly.
/// </para>
/// <para>
/// <b>A generator file of its own</b>, for the reason <see cref="WrapShrinkFixtures"/> gives from
/// the same position: the §4 file is edited by every §4 fixture and the §8 files by that front, and
/// a new front adding arms to a switch in one of them is a merge collision on a file several
/// children already share.
/// </para>
/// <para>
/// <b>Three sheets, because the fixture has three jobs.</b> <see cref="ProbeSheet"/> is FS-03
/// OPEN-3's discovery grid — families × sizes × 1–4 lines, one cell per row, to be Excel-printed and
/// its row extents measured against §3.2; <see cref="CasesSheet"/> carries the targeted assertions
/// the section owes today, among them the wrapped three-line cell, the merged cell that does not
/// trigger, and the two non-effects §3.2's closing sentences state; and <see cref="PagesSheet"/> is
/// the page-count A/B that shows §6.3 charged the grown heights.
/// </para>
/// <para>
/// <b>What is deliberately absent.</b> No borders, no fills, no gridlines, no header/footer and no
/// theme part (<c>spec/fixtures/README.md</c> §3): the expectations here are row heights and the
/// layers §7 and §9 own contribute nothing to them.
/// </para>
/// <para>
/// <b>There is no golden.</b> §3.2 step 4 is provisional under OPEN-3 and the FS states the
/// expectation as a tolerance — "within ±0.75 pt" — which a byte-for-byte <c>expected.ir.json</c>
/// cannot carry. The expectations are <see cref="RowAutoMetricsFixtureTests"/>' targeted assertions
/// over the <see cref="SheetGrid"/> §3.2 produces, which is also the artefact the section is about.
/// </para>
/// </remarks>
internal static class RowAutoFixtures
{
    /// <summary>FS-03 §3.2 and OPEN-3 — the auto-row-height fixture.</summary>
    internal const string RowAutoMetrics = "LAY/row-auto-metrics";

    /// <summary>OPEN-3's discovery grid: families × sizes × 1–4 lines, one cell to a row.</summary>
    internal const string ProbeSheet = "Probe";

    /// <summary>
    /// §3.2's targeted assertions: the four trigger arms, step 5's maximum, the two non-effects
    /// §3.2's closing sentences state, and §3.1's <c>@customHeight</c> row that the section leaves
    /// alone.
    /// </summary>
    internal const string CasesSheet = "Cases";

    /// <summary>
    /// The sheet that shows §6.3 is charged the grown heights: twenty identical wrapped rows, which
    /// fit one page at §3.1's base and take two at §3.2's.
    /// </summary>
    internal const string PagesSheet = "Pages";

    /// <summary>How many wrapped rows <see cref="PagesSheet"/> states.</summary>
    /// <remarks>
    /// Twenty, because the A/B has to be unambiguous in both directions: at the 15 pt default they
    /// are 300 pt against an A4 body of 733.89 and cannot reach a second page for any other reason,
    /// and at three lines each they are past 800 pt and cannot stay on one. The count is asserted
    /// from both sides — <c>RowAutoMetricsFixtureTests</c> paginates the same sheet with §3.2's
    /// measurement and without it.
    /// </remarks>
    internal const int PagesRows = 20;

    /// <summary>
    /// The <c>@defaultRowHeight</c> the probe sheet states, in points.
    /// </summary>
    /// <remarks>
    /// <b>Deliberately shorter than any need the grid produces</b>, so every one of its sixteen rows
    /// is grown by §3.2 and its height is the section's own output rather than a floor. The smallest
    /// need in the grid is Calibri 8 at one line, which is 12 pt; 6 is below it, and §3.1 admits any
    /// stored <c>@defaultRowHeight</c> — the number is "used as stored". A probe whose rows sat at a
    /// 15 pt default would publish 15 for every combination whose need is smaller and measure
    /// nothing.
    /// </remarks>
    internal const double ProbeDefaultRowHeightPt = 6.0;

    /// <summary>
    /// The <c>@defaultRowHeight</c> the cases sheet states — the familiar 15, so that §3.2's own
    /// sanity anchor is the base a row has to beat.
    /// </summary>
    /// <remarks>
    /// §3.1 is careful that 15 is not a constant Excel always writes; here it is this generator's
    /// round number and the point of it is that Calibri 11 at one line needs <em>exactly</em> it
    /// (§3.2's anchor: "need ≈ 14.9 → 15 pt"), which is what makes a row that stays 15 a control and
    /// a row that grows a result.
    /// </remarks>
    internal const double CasesDefaultRowHeightPt = 15.0;

    /// <summary>A 20-character column as §2.2's reverse formula stores it: 145 px, 108.75 pt at MDW 7.</summary>
    internal const double TwentyChars = 20.7109375;

    /// <summary>What <see cref="TwentyChars"/> resolves to in points.</summary>
    internal const double TwentyCharsPt = OnPaper.TwentyCharsPt;

    /// <summary>A 40-character column: wide enough that no probe cell wraps at any size in the grid.</summary>
    /// <remarks>
    /// The probe measures line <em>counts</em> the file states, so every division in it must be a
    /// hard LF and none may be the fill's — otherwise a row's height would depend on a shaped
    /// advance and the rig would be comparing Excel's line breaking rather than its row heights.
    /// </remarks>
    internal const double FortyChars = 40.7109375;

    /// <summary>
    /// The families and sizes OPEN-3's grid crosses with its line counts.
    /// </summary>
    /// <remarks>
    /// <para>
    /// FS-03 OPEN-1's own list of Normal fonts is "Arial 10, Times 12, Aptos 11, Calibri 11", and
    /// FS-06 OPEN-2's probe record found that Excel gives <b>Arial and Times New Roman different
    /// heights</b> although FS-06 §5 derives one line height for both — which is the finding OPEN-3
    /// exists to be measured against. Calibri appears twice so the grid crosses a size as well as a
    /// family, and 8 pt is the smallest need in the sheet.
    /// </para>
    /// <para>
    /// <b>Only Calibri resolves to a metric-compatible face in this engine</b> (Carlito, FS-06 §3);
    /// Arial and Times New Roman are step-5 fallbacks to Carlito and Caladea and earn a W5003 each.
    /// That is the honest state of the tree and it is what the README records — the rig's box has
    /// the real families installed, and the numbers this fixture asserts are the engine's own.
    /// </para>
    /// </remarks>
    internal static IReadOnlyList<(string Family, double SizePt)> ProbeFonts =>
        [("Calibri", 8.0), ("Calibri", 11.0), ("Arial", 10.0), ("Times New Roman", 12.0)];

    /// <summary>How many lines the grid crosses each of <see cref="ProbeFonts"/> with: 1, 2, 3 and 4.</summary>
    internal const int ProbeLines = 4;

    /// <summary>The large size <see cref="CasesSheet"/>'s shrink-to-fit row states, in points.</summary>
    /// <remarks>
    /// Large on purpose: §3.2 measures the <em>natural</em> line height, so an 18 pt cell needs a row
    /// far taller than the 15 pt default even though §8.7 will draw it small. A pass that measured
    /// the shrunk size instead would leave the row at 15, which is the only way that assertion can
    /// tell the two readings apart.
    /// </remarks>
    internal const double ShrinkSizePt = 18.0;

    /// <summary>The row <see cref="CasesSheet"/> states <c>@customHeight="1"</c> on, and its height.</summary>
    internal const double CustomHeightPt = 20.0;

    /// <summary>
    /// The prose the wrapped rows divide: no hard break, spaces throughout, and wider than a
    /// twenty-character column at 11 pt.
    /// </summary>
    /// <remarks>
    /// Short words on purpose, so the fill's division is the rule's rather than one long word's —
    /// the reason <see cref="WrapShrinkFixtures.GreedyProse"/> gives. The assertions read the line
    /// count out of the engine rather than assuming three, so a font update that re-divides this
    /// text reddens with the count it found instead of quietly changing what is measured.
    /// </remarks>
    internal const string WrappedProse = "wrap this line of text over as many lines as it takes";

    /// <summary>Three lines stated as two hard breaks — the division no width can change.</summary>
    /// <remarks>
    /// The A/B pair the merged rule is asserted with: the same string, the same font and the same
    /// three lines, once inside a merged range and once outside it. §8.5 step 1's LF is
    /// unconditional, so the count does not depend on the union width either.
    /// </remarks>
    internal const string ThreeHardLines = "m1\nm2\nm3";

    /// <summary>A single line far wider than a twenty-character column — the shrink and spill subject.</summary>
    internal const string OverWideText = "a single line far wider than any column in this workbook";

    /// <summary>Four grapheme clusters for the stacked row — §8.6's <c>clusters × lineHeight</c>.</summary>
    internal const string StackedText = "abcd";

    /// <summary>Text for the rotated row: one line, long enough that 45° gives a tall bounding box.</summary>
    internal const string RotatedText = "rotated forty five";

    /// <summary>The short text the control row carries — one line at the Normal font.</summary>
    internal const string PlainText = "plain";

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string Relationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>
    /// The workbook's <c>cellXfs</c>, record beside markup — the sibling generators' arrangement, so
    /// an index a sheet writes and the format FS-01 §6.2 resolves for it cannot drift apart.
    /// </summary>
    private static readonly (CellFormat Record, string Xml)[] CellFormats =
    [
        (CellFormat.Default with { StyleXfId = 0 }, """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>"""),
        Styled(fontId: 1),
        Styled(fontId: 2),
        Styled(fontId: 3),
        Styled(wrapText: true),
        Styled(fontId: 4, shrinkToFit: true),
        Styled(textRotation: 45),
        Styled(textRotation: CellAlignment.StackedRotation),
    ];

    /// <summary>The <c>cellXfs</c> index for <see cref="ProbeFonts"/>[0] — Calibri 8.</summary>
    /// <remarks>
    /// The four probe indices run in <see cref="ProbeFonts"/>' order, and index 0 is the Normal
    /// <c>xf</c>, which is <see cref="ProbeFonts"/>[1]'s font — Calibri 11 — so the second row of
    /// the table needs no <c>xf</c> of its own. <see cref="ProbeXf"/> is the one place that
    /// arithmetic is written, and <c>RowAutoFixtureRegeneration</c> checks each index against the
    /// record it claims.
    /// </remarks>
    internal const int CalibriEightXf = 1;

    /// <summary>The index that states <c>wrapText="1"</c> at the Normal font.</summary>
    internal const int WrapXf = 4;

    /// <summary>The index that states <c>shrinkToFit="1"</c> at <see cref="ShrinkSizePt"/>.</summary>
    internal const int ShrinkXf = 5;

    /// <summary>The index that states <c>@textRotation="45"</c>.</summary>
    internal const int RotatedXf = 6;

    /// <summary>The index that states <c>@textRotation="255"</c> — §8.6's stacked value.</summary>
    internal const int StackedXf = 7;

    /// <summary>The <c>cellXfs</c> index a probe row's cell addresses.</summary>
    /// <param name="font">The index into <see cref="ProbeFonts"/>.</param>
    /// <returns>The index.</returns>
    /// <remarks>
    /// <see cref="ProbeFonts"/>[1] is the Normal font itself, so it takes <c>xf</c> 0; the other
    /// three take the three <c>xf</c>s that name a font and nothing else, in the table's own order.
    /// </remarks>
    internal static int ProbeXf(int font) => font switch
    {
        0 => CalibriEightXf,
        1 => 0,
        2 => 2,
        3 => 3,
        _ => throw new ArgumentOutOfRangeException(nameof(font), font, "The probe crosses four fonts."),
    };

    /// <summary>The 1-based row a probe combination lands on.</summary>
    /// <param name="font">The index into <see cref="ProbeFonts"/>.</param>
    /// <param name="lines">How many lines the cell states, from 1 to <see cref="ProbeLines"/>.</param>
    /// <returns>The row index.</returns>
    /// <remarks>
    /// Font-major, so the four line counts of one family sit together and a printed page reads as
    /// four blocks of four. The arithmetic is written once, here, and both the generator and the
    /// assertions go through it.
    /// </remarks>
    internal static int ProbeRow(int font, int lines) => (font * ProbeLines) + lines;

    /// <summary>The text a probe cell carries: its own description, over the lines it is counting.</summary>
    /// <param name="font">The index into <see cref="ProbeFonts"/>.</param>
    /// <param name="lines">How many lines the cell states.</param>
    /// <returns>The string, with <see cref="ProbeLines"/> − 1 hard breaks at most.</returns>
    /// <remarks>
    /// The description is in the cell rather than beside it: a label in a second cell would be in a
    /// second font and §3.2 step 5's maximum would then be over two fonts, which is precisely what
    /// the grid is trying to hold apart. So the printed page is self-describing and every row still
    /// has exactly one font in it.
    /// </remarks>
    internal static string ProbeText(int font, int lines)
    {
        (string family, double sizePt) = ProbeFonts[font];
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{family} {Number(sizePt)} x{lines}");
        for (int line = 2; line <= lines; line++)
        {
            text.Append(CultureInfo.InvariantCulture, $"\nline {line}");
        }

        return text.ToString();
    }

    /// <summary>The sheets of the fixture, in workbook order.</summary>
    internal static IReadOnlyList<string> SheetNames => [ProbeSheet, CasesSheet, PagesSheet];

    /// <summary>The sheets the fixture declares, in workbook order, as FS-01 would build them.</summary>
    /// <returns>The sheets.</returns>
    internal static IReadOnlyList<Sheet> Worksheets() => [Probe(), Cases(), Pages()];

    /// <summary>The <c>cellXfs</c> the fixture's cells address, as FS-01 §6.2 resolves them.</summary>
    /// <returns>The formats, by index.</returns>
    internal static IReadOnlyList<CellFormat> Formats() => [.. CellFormats.Select(static entry => entry.Record)];

    /// <summary>The committed package's bytes, built from the declaration above.</summary>
    /// <returns>The <c>.xlsx</c> bytes.</returns>
    internal static byte[] Workbook()
    {
        IReadOnlyList<Sheet> sheets = Worksheets();

        List<ZipEntrySpec> entries =
        [
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes(sheets.Count)),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", WorkbookPart(sheets)),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", WorkbookRels(sheets.Count)),
        ];

        for (int index = 0; index < sheets.Count; index++)
        {
            entries.Add(ZipEntrySpec.Text(
                string.Create(CultureInfo.InvariantCulture, $"xl/worksheets/sheet{index + 1}.xml"),
                WorksheetPart(sheets[index])));
        }

        entries.Add(ZipEntrySpec.Text("xl/styles.xml", StylesPart()));
        return ZipBuilder.BuildStored([.. entries]);
    }

    /// <summary>
    /// OPEN-3's grid — one cell to a row, so each row's height is one (family, size, lines)
    /// combination and nothing else.
    /// </summary>
    private static Sheet Probe() => Worksheet(
        ProbeSheet,
        index: 0,
        defaultRowHeightPt: ProbeDefaultRowHeightPt,
        columns: [Span(1, 1, FortyChars)],
        rows:
        [
            .. Enumerable.Range(0, ProbeFonts.Count).SelectMany(font =>
                Enumerable.Range(1, ProbeLines).Select(lines => PlainRow(
                    ProbeRow(font, lines),
                    Text(
                        new CellRef(ProbeRow(font, lines), 1).ToA1(),
                        ProbeText(font, lines),
                        ProbeXf(font))))),
        ],
        merges: []);

    /// <summary>§3.2's targeted cases, one to a row, in the order the README tabulates them.</summary>
    private static Sheet Cases() => Worksheet(
        CasesSheet,
        index: 1,
        defaultRowHeightPt: CasesDefaultRowHeightPt,
        columns: [Span(1, 3, TwentyChars)],
        rows:
        [
            // Row 1 — the headline: a wrapped cell §8.5 step 2 divides at the inner width, whose row
            // states no height at all. §3.1's "generator-written files omit @ht, so wrapped content
            // must be able to grow the row", which is the half of the trust rule OPEN-3 validates.
            PlainRow(1, Text("A1", WrappedProse, WrapXf)),

            // Row 2 — merged A2:C2, and the whole of what the row is for: §3.2 step 1's "merged
            // cells never trigger auto-height". The anchor states three lines, so a pass that let a
            // merged member in would grow this row exactly as it grows row 3.
            PlainRow(2, Text("A2", ThreeHardLines)),

            // Row 3 — row 2's control: the same string, the same font, no merge. §8.5 step 1's hard
            // LF is unconditional, so this row grows to three lines with `wrapText` cleared.
            PlainRow(3, Text("A3", ThreeHardLines)),

            // Row 4 — §3.2's "Shrink-to-fit never affects row height", in the direction that can
            // tell the two readings apart: an 18 pt cell §8.7 will draw small still needs an 18 pt
            // row, because step 2 measures the cell font's own size.
            PlainRow(4, Text("A4", OverWideText, ShrinkXf)),

            // Row 5 — §3.2's "Spill never affects row height": one line, far wider than its column,
            // let into B and C by §8.8. One line is one line however many columns it crosses.
            PlainRow(5, Text("A5", OverWideText)),

            // Row 6 — §3.1's "@customHeight="1" → use it exactly, never auto-grow or shrink", with
            // row 1's own wrapped text in it so that the flag is the only difference between them.
            CustomRow(6, CustomHeightPt, Text("A6", WrappedProse, WrapXf)),

            // Row 7 — §3.2's third trigger arm, and §8.6 steps 1–4's h′ as step 3's contentH.
            PlainRow(7, Text("A7", RotatedText, RotatedXf)),

            // Row 8 — §8.6's stacked branch, whose own sentence states the need as
            // `clusters × lineHeight`. Four clusters, so the row is four lines tall.
            PlainRow(8, Text("A8", StackedText, StackedXf)),

            // Row 9 — the control that gives every row above it its meaning: one short line at the
            // Normal font, whose need is exactly the 15 pt default, so nothing triggers and nothing
            // grows. §3.2's own sanity anchor, as a row.
            PlainRow(9, Text("A9", PlainText)),
        ],
        merges: [new CellRange(new CellRef(2, 1), new CellRef(2, 3))]);

    /// <summary>
    /// §6.3's charge, as an A/B: twenty rows of the same wrapped prose, in one twenty-character
    /// column, on a sheet whose <c>@defaultRowHeight</c> is the familiar 15.
    /// </summary>
    /// <remarks>
    /// Identical rows on purpose. What the page count is being asked about is the <em>height</em>
    /// §6.3 was charged for each of them, and twenty copies of one row make the two answers a
    /// multiplication rather than a coincidence of where a break happened to fall.
    /// </remarks>
    private static Sheet Pages() => Worksheet(
        PagesSheet,
        index: 2,
        defaultRowHeightPt: CasesDefaultRowHeightPt,
        columns: [Span(1, 1, TwentyChars)],
        rows:
        [
            .. Enumerable.Range(1, PagesRows).Select(row => PlainRow(
                row,
                Text(new CellRef(row, 1).ToA1(), WrappedProse, WrapXf))),
        ],
        merges: []);

    private static (CellFormat Record, string Xml) Styled(
        int fontId = 0,
        bool wrapText = false,
        bool shrinkToFit = false,
        int textRotation = 0)
    {
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"<xf numFmtId=\"0\" fontId=\"{fontId}\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"");

        if (!wrapText && !shrinkToFit && textRotation == 0)
        {
            xml.Append("/>");
        }
        else
        {
            xml.Append(" applyAlignment=\"1\"><alignment");
            if (wrapText)
            {
                xml.Append(" wrapText=\"1\"");
            }

            if (shrinkToFit)
            {
                xml.Append(" shrinkToFit=\"1\"");
            }

            if (textRotation != 0)
            {
                xml.Append(CultureInfo.InvariantCulture, $" textRotation=\"{textRotation}\"");
            }

            xml.Append("/></xf>");
        }

        return (
            new CellFormat(
                0,
                fontId,
                0,
                0,
                CellAlignment.Default with
                {
                    WrapText = wrapText,
                    ShrinkToFit = shrinkToFit,
                    TextRotation = textRotation,
                },
                CellProtection.Default,
                StyleXfId: 0),
            xml.ToString());
    }

    private static Sheet Worksheet(
        string name,
        int index,
        double defaultRowHeightPt,
        IReadOnlyList<ColumnSpan> columns,
        IReadOnlyList<Row> rows,
        IReadOnlyList<CellRange> merges) => new(
        index,
        SheetId: index + 1,
        name,
        SheetKind.Worksheet,
        SheetVisibility.Visible,
        RightToLeft: false,
        new SheetFormat(
            DefaultRowHeightPt: defaultRowHeightPt,
            CustomHeight: false,
            BaseColumnWidth: null,
            DefaultColumnWidthChars: null,
            ZeroHeight: false),
        columns,
        rows,
        merges,
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        A4Portrait(),
        SheetDetections.None,
        Drawings: []);

    private static ColumnSpan Span(int min, int max, double widthChars) => new(
        min,
        max,
        widthChars,
        Hidden: false,
        CustomWidth: true,
        StyleXf: null,
        OutlineLevel: 0);

    /// <summary>A row stating neither <c>@ht</c> nor <c>@customHeight</c> — §3.2's own subject.</summary>
    private static Row PlainRow(int index1, params Cell[] cells) => new(
        index1,
        HeightPt: null,
        Hidden: false,
        CustomHeight: false,
        StyleXf: 0,
        CustomFormat: false,
        OutlineLevel: 0,
        cells);

    /// <summary>A row stating <c>@ht</c> and <c>@customHeight="1"</c> — the one §3.2 never touches.</summary>
    private static Row CustomRow(int index1, double heightPt, params Cell[] cells) => new(
        index1,
        heightPt,
        Hidden: false,
        CustomHeight: true,
        StyleXf: 0,
        CustomFormat: false,
        OutlineLevel: 0,
        cells);

    private static Cell Text(string a1, string text, int? style = null) =>
        new(TestSheets.Ref(a1), new CellValue.Text(RichText.Plain(text)), style, Formula: null);

    private static PageSetup A4PageSetup { get; } = new(
        PaperSize: 9,
        PaperWidth: null,
        PaperHeight: null,
        Orientation: null,
        Scale: null,
        FitToWidth: null,
        FitToHeight: null,
        FirstPageNumber: null,
        UseFirstPageNumber: null,
        PageOrder: null,
        Errors: null,
        BlackAndWhite: null,
        Draft: null,
        CellComments: null);

    private static PrintSettings A4Portrait() => new(
        FitToPage: null,
        A4PageSetup,
        PrintOptions: null,
        new PageMargins(0.7, 0.7, 0.75, 0.75, 0.3, 0.3),
        HeaderFooter: null,
        RowBreaks: [],
        ColumnBreaks: []);

    private static string ContentTypes(int sheets)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">""");
        xml.Append("""<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        xml.Append("""<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>""");
        for (int index = 1; index <= sheets; index++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/xl/worksheets/sheet{index}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
        }

        xml.Append("""<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>""");
        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string PackageRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="{Relationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    private static string WorkbookRels(int sheets)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append("""<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
        for (int index = 1; index <= sheets; index++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="rId{index}" Type="{Relationships}/worksheet" Target="worksheets/sheet{index}.xml"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Relationship Id="rId{sheets + 1}" Type="{Relationships}/styles" Target="styles.xml"/>""");
        xml.Append("</Relationships>");
        return xml.ToString();
    }

    private static string WorkbookPart(IReadOnlyList<Sheet> sheets)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<workbook xmlns="{Main}" xmlns:r="{Relationships}"><sheets>""");
        for (int index = 0; index < sheets.Count; index++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<sheet name="{Escape(sheets[index].Name)}" sheetId="{index + 1}" r:id="rId{index + 1}"/>""");
        }

        xml.Append("</sheets></workbook>");
        return xml.ToString();
    }

    /// <summary><c>CT_Worksheet</c>'s required element order, with <c>mergeCells</c> in its place.</summary>
    private static string WorksheetPart(Sheet sheet)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}">""");
        xml.Append(CultureInfo.InvariantCulture, $"""<dimension ref="{AddressedExtent(sheet)}"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<sheetFormatPr defaultRowHeight="{Number(sheet.Format.DefaultRowHeightPt!.Value)}"/>""");

        xml.Append("<cols>");
        foreach (ColumnSpan span in sheet.Columns)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<col min="{span.Min}" max="{span.Max}" width="{Number(span.WidthChars!.Value)}" customWidth="1"/>""");
        }

        xml.Append("</cols>");

        xml.Append("<sheetData>");
        foreach (Row row in sheet.Rows)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<row r=\"{row.Index1}\"");
            if (row.HeightPt is double height)
            {
                xml.Append(CultureInfo.InvariantCulture, $" ht=\"{Number(height)}\"");
            }

            if (row.CustomHeight)
            {
                xml.Append(" customHeight=\"1\"");
            }

            xml.Append('>');
            foreach (Cell cell in row.Cells)
            {
                xml.Append(CellXml(cell));
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");

        if (sheet.Merges.Count > 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<mergeCells count="{sheet.Merges.Count}">""");
            foreach (CellRange merge in sheet.Merges)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<mergeCell ref="{merge.From.ToA1()}:{merge.To.ToA1()}"/>""");
            }

            xml.Append("</mergeCells>");
        }

        PageMargins margins = sheet.Print!.PageMargins!;
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<pageMargins left="{Number(margins.Left!.Value)}" right="{Number(margins.Right!.Value)}" top="{Number(margins.Top!.Value)}" bottom="{Number(margins.Bottom!.Value)}" header="{Number(margins.Header!.Value)}" footer="{Number(margins.Footer!.Value)}"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<pageSetup paperSize="{sheet.Print!.PageSetup!.PaperSize!.Value}"/>""");
        xml.Append("</worksheet>");
        return xml.ToString();
    }

    private static string CellXml(Cell cell)
    {
        string reference = cell.Ref.ToA1();
        string style = cell.XfIndex is int index
            ? string.Create(CultureInfo.InvariantCulture, $" s=\"{index}\"")
            : string.Empty;

        return cell.Value switch
        {
            CellValue.Text text =>
                $"<c r=\"{reference}\"{style} t=\"inlineStr\"><is><t xml:space=\"preserve\">{Escape(Concatenated(text.Value))}</t></is></c>",
            _ => $"<c r=\"{reference}\"{style}/>",
        };
    }

    /// <summary>
    /// The five fonts this fixture declares and the smallest <c>styles.xml</c> Excel accepts around
    /// them. Font 0 is the Normal style's — Calibri 11, which FS-03 §2.1 step 2's calibration table
    /// reads at MDW 7 px.
    /// </summary>
    private static string StylesPart()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<styleSheet xmlns="{Main}">""");

        xml.Append(CultureInfo.InvariantCulture, $"""<fonts count="{Fonts.Count}">""");
        foreach ((string family, double sizePt) in Fonts)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<font><sz val="{Number(sizePt)}"/><name val="{family}"/><family val="2"/></font>""");
        }

        xml.Append("</fonts>");
        xml.Append("""<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>""");
        xml.Append("""<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>""");
        xml.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");

        xml.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{CellFormats.Length}">""");
        foreach ((_, string entry) in CellFormats)
        {
            xml.Append(entry);
        }

        xml.Append("</cellXfs>");
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    /// <summary>
    /// The workbook's <c>fonts</c>, in <c>@fontId</c> order: <see cref="ProbeFonts"/>[1] first
    /// because FS-01 §6.1 makes font 0 the Normal one, then the other three of the grid, then the
    /// large size the shrink-to-fit row states.
    /// </summary>
    internal static IReadOnlyList<(string Family, double SizePt)> Fonts =>
        [ProbeFonts[1], ProbeFonts[0], ProbeFonts[2], ProbeFonts[3], ("Calibri", ShrinkSizePt)];

    private static string AddressedExtent(Sheet sheet)
    {
        int top = int.MaxValue;
        int left = int.MaxValue;
        int bottom = 0;
        int right = 0;

        foreach (Row row in sheet.Rows)
        {
            foreach (Cell cell in row.Cells)
            {
                top = Math.Min(top, cell.Ref.Row1);
                left = Math.Min(left, cell.Ref.Col1);
                bottom = Math.Max(bottom, cell.Ref.Row1);
                right = Math.Max(right, cell.Ref.Col1);
            }
        }

        foreach (CellRange merge in sheet.Merges)
        {
            right = Math.Max(right, merge.To.Col1);
            bottom = Math.Max(bottom, merge.To.Row1);
        }

        return bottom == 0
            ? "A1"
            : $"{new CellRef(top, left).ToA1()}:{new CellRef(bottom, right).ToA1()}";
    }

    private static string Number(double value) => value.ToString("0.##########", CultureInfo.InvariantCulture);

    private static string Concatenated(RichText text) =>
        string.Concat(text.Runs.Select(static run => run.Text));

    /// <summary>
    /// XML-escapes a string, and writes the hard break as the numeric character reference
    /// <c>&amp;#10;</c>.
    /// </summary>
    /// <remarks>
    /// A literal U+000A inside an element is subject to XML's own line-ending normalization, so what
    /// a parser hands back for it depends on what preceded it in the byte stream. A character
    /// reference is not: <c>&amp;#10;</c> is U+000A after normalization has already run, on every
    /// conforming parser. §8.5 step 1's whole subject is that character, and §3.2's second trigger
    /// arm is it, so the fixture states it in the one spelling that cannot be re-folded.
    /// </remarks>
    private static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\n", "&#10;", StringComparison.Ordinal);
}
