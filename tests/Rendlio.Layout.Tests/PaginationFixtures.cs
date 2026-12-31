using System.Globalization;
using System.Text;
using Rendlio.Harness;
using Rendlio.Model;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The generator behind the seven FS-03 §5.3 and §6 fixtures under <c>spec/fixtures/LAY/</c>, and the model each
/// of them declares.
/// </summary>
/// <remarks>
/// <para>
/// <b>One declaration, two spellings</b> — the arrangement <see cref="LayoutFixtures"/> set for this
/// project: each fixture is stated as <c>Rendlio.Model</c> records (sheets, their column spans and rows,
/// their print carrier, the workbook's defined names) and the <c>input.xlsx</c> is written from those
/// records. The pagination assertions run over the parsed workbook, so a change to the declaration
/// that nobody regenerated fails <c>PaginationFixtureRegeneration</c> rather than passing quietly.
/// </para>
/// <para>
/// <b>A second generator file rather than more arms in <see cref="LayoutFixtures"/>.</b> That file
/// is edited by every §4 fixture and this one by every §6 fixture; two fronts adding arms to one
/// switch is the merge collision the §4 fixtures have already paid for several times over. The
/// package helpers are duplicated here in the same shape rather than widened to
/// <c>internal</c> in the sibling's file, for the same reason.
/// </para>
/// <para>
/// <b>Every workbook declares Calibri 11 as its Normal font</b> — the row FS-03 §2.1 step 2's
/// calibration table reads at MDW 7 px — and states <c>sheetFormatPr/@defaultRowHeight="15"</c>, so
/// every default column is 48 pt and every default row 15 pt and each expected page boundary below
/// is FS-03's own arithmetic.
/// A stated column width is written the way §2.2's reverse formula spells a character count:
/// 20 characters is <c>20.7109375</c>, which is 145 px and <b>108.75 pt</b>.
/// </para>
/// <para>
/// <b>A4 portrait with the Normal margins on every sheet</b>, stated in full (all six margins, since
/// each is individually required): the printable body is 595.28 − 100.8 = <b>494.48 pt</b> wide and
/// 841.89 − 108 = <b>733.89 pt</b> tall, which are the budgets every strip and band below is cut
/// against at 100 %.
/// </para>
/// <para>
/// <b>No theme part</b>, for the reason the sibling generators give (<c>spec/fixtures/README.md</c> §3).
/// </para>
/// </remarks>
internal static class PaginationFixtures
{
    /// <summary>FS-03 §6.1 — title rows repeated on pages 2 and 3 of one sheet, title columns on strips 2 and 3 of another.</summary>
    internal const string TitlesRepeat = "LAY/titles-repeat";

    /// <summary>FS-03 §6.2 — a manual row break honoured, a cached one ignored, an edge and an outside one no-ops, and a manual column break.</summary>
    internal const string ManualBreaks = "LAY/manual-breaks";

    /// <summary>FS-03 §6.3 — the strip closes before the column that overflows the budget, and a hidden column adds nothing.</summary>
    internal const string PaginationBasic = "LAY/pagination-basic";

    /// <summary>FS-03 §6.3 step 4 and §6.6 — a column wider than A4's printable width, on three row bands, warned once.</summary>
    internal const string OversizeColumn = "LAY/oversize-column";

    /// <summary>FS-03 §6.4 — the same 2 × 2 grid on two sheets, one per page order.</summary>
    internal const string PageOrder = "LAY/page-order";

    /// <summary>FS-03 §6.5 — the same block on four sheets: horizontally centered, vertically, both, neither.</summary>
    internal const string Centering = "LAY/centering";

    /// <summary>
    /// FS-03 §5.3 steps 2–7 — the fit search on two sheets: one whose target the search reaches at an
    /// exact integer with its column break dropped (W3005) and its row break kept, one whose target 10 % cannot reach (W3014).
    /// </summary>
    internal const string FitToWidth = "LAY/fit-to-width";

    /// <summary>Every fixture this generator produces, in ordinal id order.</summary>
    internal static IReadOnlyList<string> All =>
        [Centering, FitToWidth, ManualBreaks, OversizeColumn, PageOrder, PaginationBasic, TitlesRepeat];

    /// <summary>A 20-character column as §2.2's reverse formula stores it: 116.76 pt on paper.</summary>
    internal const double TwentyChars = 20.7109375;

    /// <summary>A 10-character column — FS-03 §2.2's own worked example: 60.36 pt on paper.</summary>
    internal const double TenChars = 10.7109375;

    /// <summary>
    /// The stored width of <see cref="OversizeColumn"/>'s column B: <c>px(152.4) = 1067</c>, which is
    /// <b>800.25 pt</b> — the nearest whole-pixel width above the 800 pt FS-03's fixture table names,
    /// and well past A4 portrait's 494.48 pt of printable width.
    /// </summary>
    internal const double OversizeChars = 152.4;

    /// <summary>What <see cref="OversizeChars"/> is on paper.</summary>
    internal const double OversizeWidthPt = 859.44;

    /// <summary>What <see cref="TwentyChars"/> is on paper.</summary>
    internal const double TwentyCharsPt = OnPaper.TwentyCharsPt;

    /// <summary>The <c>@defaultRowHeight</c> every sheet states.</summary>
    internal const double DefaultRowHeightPt = 15.0;

    /// <summary>The height <see cref="TitlesRepeat"/>'s two title rows state.</summary>
    internal const double TitleRowHeightPt = 30.0;

    /// <summary>The A4 printable width every sheet paginates against: 595.28 − 2 × 50.4.</summary>
    internal const double PrintableWidthPt = 595.2755905511811 - 100.8;

    /// <summary>What is left of a column wider than that: the whole printer pixels in it, 4,120 (§6.6).</summary>
    internal const double WidestColumnPt = 494.4;

    /// <summary>The A4 printable height every sheet paginates against: 841.89 − 2 × 54.</summary>
    internal const double PrintableHeightPt = 841.8897637795276 - 108.0;

    /// <summary>The sheets of each fixture, in workbook order.</summary>
    internal static IReadOnlyList<string> SheetNames(string fixture) => fixture switch
    {
        TitlesRepeat => ["Rows", "Cols"],
        ManualBreaks => ["Breaks"],
        PaginationBasic => ["Strips"],
        OversizeColumn => ["Wide"],
        PageOrder => ["DownThenOver", "OverThenDown"],
        Centering => ["HCentered", "VCentered", "Both", "Neither"],
        FitToWidth => ["Reached", "Unreachable"],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY fixture."),
    };

    /// <summary>The scale FS-03 §5.3 step 5 settles on for <see cref="FitToWidth"/>'s first sheet.</summary>
    /// <remarks>
    /// Six 116.76 pt columns are 700.56 pt. At <b>70</b> the budget is (494.476 − 0.84) / 0.70 =
    /// 705.19 pt and they are one strip; at 71 it is 695.26 pt and column F opens a second. So 70 is
    /// the largest integer in [10, 100] with <c>CountColStrips(s) ≤ 1</c>, and there is no other.
    /// </remarks>
    internal const int ReachedScalePercent = 70;

    /// <summary>The sheets a fixture declares, in workbook order, as FS-01 would build them.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The sheets.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<Sheet> Worksheets(string fixture) => fixture switch
    {
        TitlesRepeat =>
        [
            // Rows 1–2 are the titles at 30 pt each (60 pt); the body is rows 3–120 at 15 pt. Band 1
            // starts at row 1, inside the titles, so it pays no deduction and holds 60 + 44 × 15 =
            // 720 ≤ 733.89 → rows 1–46. Band 2 starts at 47 > 2, pays 60, and holds 44 × 15 = 660 ≤
            // 673.89 while 45 rows would be 675 → rows 47–90. Band 3 is rows 91–120. Without titles
            // band 2 would have reached row 94 — the difference is §6.1's budget rule.
            Worksheet(
                "Rows",
                index: 0,
                columns: [],
                rows:
                [
                    Row(1, TitleRowHeightPt, TestSheets.Text("A1", "Title row 1 (30 pt)"), TestSheets.Text("D1", "repeats on pages 2 and 3")),
                    Row(2, TitleRowHeightPt, TestSheets.Text("A2", "Title row 2 (30 pt)")),
                    PlainRow(3, TestSheets.Text("A3", "first body row")),
                    PlainRow(47, TestSheets.Text("A47", "first row of page 2")),
                    PlainRow(91, TestSheets.Text("A91", "first row of page 3")),
                    PlainRow(120, TestSheets.Text("A120", "last body row")),
                ],
                A4Portrait()),

            // Column A is the title column at 108.75 pt; B–J are 108.75 pt each. Strip 1 starts at A,
            // inside the titles, so it pays no deduction: A–D is 435 ≤ 494.48 and E would make it
            // 543.75. Strip 2 starts at E > A, pays 108.75, and holds E–G (326.25 ≤ 385.73) while H
            // would make it 435 > 385.73 — where without titles it would have reached H. Strip 3 is
            // H–J (326.25). One band: three rows at 15 pt.
            Worksheet(
                "Cols",
                index: 1,
                columns: [Span(1, 10, TwentyChars)],
                rows:
                [
                    PlainRow(1, TestSheets.Text("A1", "Title col"), TestSheets.Text("E1", "first col of strip 2"), TestSheets.Text("H1", "first col of strip 3")),
                    PlainRow(2, TestSheets.Text("A2", "repeats on strips 2 and 3")),
                    PlainRow(3, TestSheets.Text("J3", "last body col")),
                ],
                A4Portrait()),
        ],

        ManualBreaks =>
        [
            // Six default columns (288 pt) and forty default rows (600 pt) fit one page naturally;
            // every page boundary here is a manual break's. Row 10 is hidden, so the break after it
            // is one "referencing a hidden row", honoured positionally (§6.2).
            Worksheet(
                "Breaks",
                index: 0,
                columns: [],
                rows:
                [
                    PlainRow(1, TestSheets.Text("A1", "page 1 is rows 1-10 (brk id=10 man=1)"), TestSheets.Text("D1", "strip 2 is D-F (colBreaks brk id=3 man=1)")),
                    HiddenRow(10, TestSheets.Text("A10", "hidden row 10, break after it still honoured")),
                    PlainRow(11, TestSheets.Text("A11", "first row of page 2")),
                    PlainRow(20, TestSheets.Text("A20", "brk id=20 is not manual: no break here")),
                    PlainRow(40, TestSheets.Text("A40", "last row; brk id=40 is at the edge, brk id=60 outside")),
                ],
                A4Portrait() with
                {
                    RowBreaks =
                    [
                        new PageBreak(Id: 10, Min: 0, Max: 16383, Manual: true),
                        new PageBreak(Id: 20, Min: 0, Max: 16383, Manual: null),
                        new PageBreak(Id: 40, Min: 0, Max: 16383, Manual: true),
                        new PageBreak(Id: 60, Min: 0, Max: 16383, Manual: true),
                    ],
                    ColumnBreaks = [new PageBreak(Id: 3, Min: 0, Max: 1048575, Manual: true)],
                }),
        ],

        PaginationBasic =>
        [
            // A–C and E–G are 108.75 pt; D is hidden (0). Strip 1: A + B + C + D + E = 435 ≤ 494.48,
            // and F would make it 543.75 → the strip closes BEFORE F, the overflowing column. Strip 2:
            // F–G. Thirty default rows (450 pt) are one band.
            Worksheet(
                "Strips",
                index: 0,
                columns: [Span(1, 3, TwentyChars), Span(4, 4, TwentyChars, hidden: true), Span(5, 7, TwentyChars)],
                rows:
                [
                    PlainRow(1, TestSheets.Text("A1", "A-E on page 1 (D hidden adds 0)"), TestSheets.Text("F1", "F overflows: page 2 starts here")),
                    PlainRow(30, TestSheets.Text("G30", "last cell")),
                ],
                A4Portrait()),
        ],

        OversizeColumn =>
        [
            // A is 56.25 pt, B is 800.25 pt, C is 56.25 pt. B alone exceeds 494.48, so §6.3 step 4
            // gives it a strip of its own: strips are A, B, C. One hundred default rows are three bands
            // (48 rows = 720 pt each, then 4) — so B is on three pages and W3003 must still be raised
            // once (§6.6).
            Worksheet(
                "Wide",
                index: 0,
                columns: [Span(1, 1, TenChars), Span(2, 2, OversizeChars), Span(3, 3, TenChars)],
                rows:
                [
                    PlainRow(1, TestSheets.Text("A1", "56.25 pt"), TestSheets.Text("B1", "800.25 pt: own strip, clipped, W3003 once"), TestSheets.Text("C1", "56.25 pt")),
                    PlainRow(100, TestSheets.Text("C100", "row 100: third band")),
                ],
                A4Portrait()),
        ],

        PageOrder =>
        [
            // A–H at 108.75 pt: strips A–D (435) and E–H. Sixty default rows: bands 1–48 (720) and
            // 49–60. Two sheets, one grid, two attribute values; only the sequence of the four pages
            // differs.
            Worksheet("DownThenOver", index: 0, columns: [Span(1, 8, TwentyChars)], rows: PageOrderRows(), A4Portrait()),
            Worksheet(
                "OverThenDown",
                index: 1,
                columns: [Span(1, 8, TwentyChars)],
                rows: PageOrderRows(),
                A4Portrait() with { PageSetup = A4PageSetup with { PageOrder = "overThenDown" } }),
        ],

        Centering =>
        [
            // Three 116.76 pt columns and ten default rows (145.2 pt): one page per sheet,
            // and the block's offset is the only thing that differs between the four.
            CenteringSheet("HCentered", 0, horizontal: true, vertical: false),
            CenteringSheet("VCentered", 1, horizontal: false, vertical: true),
            CenteringSheet("Both", 2, horizontal: true, vertical: true),
            CenteringSheet("Neither", 3, horizontal: false, vertical: false),
        ],

        FitToWidth =>
        [
            // Six 116.76 pt columns (700.56 pt) and a hundred default rows (1452 pt), fitToWidth=1 and
            // fitToHeight=0. Step 5 searches the width alone: 70 is the largest integer whose budget
            // (705.19 pt) holds all six, and 71's (695.26) does not — one strip. Step 6 leaves the
            // height unconstrained, so the 1047.21 pt budget at 70 has
            // room for 71 rows, and the row break after row 50 comes first: two bands, two pages. The
            // cells' own texts tell of an older reading and stay, because the file is the input. The
            // column break is dropped (step 3, W3005), because the width has a target.
            Worksheet(
                "Reached",
                index: 0,
                columns: [Span(1, 6, TwentyChars)],
                rows:
                [
                    PlainRow(1, TestSheets.Text("A1", "fitToWidth=1: A-F on one strip at s=75"), TestSheets.Text("D1", "colBreaks brk id=3 man=1 is ignored")),
                    PlainRow(50, TestSheets.Text("A50", "rowBreaks brk id=50 man=1 is ignored: no band boundary here")),
                    PlainRow(66, TestSheets.Text("A66", "first row of band 2")),
                    PlainRow(100, TestSheets.Text("F100", "last cell")),
                ],
                A4Portrait() with
                {
                    FitToPage = true,
                    PageSetup = A4PageSetup with { FitToWidth = 1, FitToHeight = 0 },
                    RowBreaks = [new PageBreak(Id: 50, Min: 0, Max: 16383, Manual: true)],
                    ColumnBreaks = [new PageBreak(Id: 3, Min: 0, Max: 1048575, Manual: true)],
                }),

            // 46 columns (5370.96 pt) by 490 rows (7114.8 pt), fitToWidth=1 and fitToHeight=1. At the
            // 10 % floor the budgets are their largest — 4936.36 × 7330.5 pt — and the columns are
            // still too many: A-AP, then the last four. So step 7 emits W3014 and proceeds at 10 on
            // two pages.
            Worksheet(
                "Unreachable",
                index: 1,
                columns: [Span(1, 46, TwentyChars)],
                rows:
                [
                    PlainRow(1, TestSheets.Text("A1", "fitToWidth=1 fitToHeight=1 over 5002.5 x 7350 pt"), TestSheets.Text("AT1", "column 46 opens strip 2 even at 10%")),
                    PlainRow(489, TestSheets.Text("A489", "last row of band 1 at 10%")),
                    PlainRow(490, TestSheets.Text("AT490", "row 490 opens band 2: W3014, emitting 2x2 pages")),
                ],
                A4Portrait() with
                {
                    FitToPage = true,
                    PageSetup = A4PageSetup with { FitToWidth = 1, FitToHeight = 1 },
                }),
        ],

        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY fixture."),
    };

    /// <summary>The workbook's defined names for a fixture, in document order.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The names; empty for a fixture that declares none.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<DefinedName> DefinedNames(string fixture) => fixture switch
    {
        TitlesRepeat =>
        [
            PrintArea("Rows", 0, Range("A1", "D120")),
            PrintTitles("Rows", 0, rows: new PageBand(1, 2)),
            PrintArea("Cols", 1, Range("A1", "J3")),
            PrintTitles("Cols", 1, columns: new PageBand(1, 1)),
        ],
        ManualBreaks => [PrintArea("Breaks", 0, Range("A1", "F40"))],
        PaginationBasic => [PrintArea("Strips", 0, Range("A1", "G30"))],
        OversizeColumn => [],
        PageOrder =>
        [
            PrintArea("DownThenOver", 0, Range("A1", "H60")),
            PrintArea("OverThenDown", 1, Range("A1", "H60")),
        ],
        Centering =>
        [
            PrintArea("HCentered", 0, Range("A1", "C10")),
            PrintArea("VCentered", 1, Range("A1", "C10")),
            PrintArea("Both", 2, Range("A1", "C10")),
            PrintArea("Neither", 3, Range("A1", "C10")),
        ],
        FitToWidth =>
        [
            PrintArea("Reached", 0, Range("A1", "F100")),
            PrintArea("Unreachable", 1, Range("A1", "AT490")),
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY fixture."),
    };

    /// <summary>A fixture's <c>input.xlsx</c>, written from the records above.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The container bytes, packed stored (<c>spec/fixtures/README.md</c> §4).</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static byte[] Workbook(string fixture)
    {
        IReadOnlyList<Sheet> sheets = Worksheets(fixture);
        IReadOnlyList<DefinedName> names = DefinedNames(fixture);

        List<ZipEntrySpec> entries =
        [
            ZipEntrySpec.Text("[Content_Types].xml", ContentTypes(sheets.Count)),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", WorkbookPart(sheets, names)),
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

    /// <summary>The `pageSetup` every sheet states: A4, portrait by default.</summary>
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

    /// <summary>A4 portrait with the Normal margins stated in full, no options, no breaks.</summary>
    private static PrintSettings A4Portrait() => new(
        FitToPage: null,
        A4PageSetup,
        PrintOptions: null,
        new PageMargins(0.7, 0.7, 0.75, 0.75, 0.3, 0.3),
        HeaderFooter: null,
        RowBreaks: [],
        ColumnBreaks: []);

    private static IReadOnlyList<Row> PageOrderRows() =>
    [
        PlainRow(1, TestSheets.Text("A1", "band 1 / strip 1"), TestSheets.Text("E1", "band 1 / strip 2")),
        PlainRow(49, TestSheets.Text("A49", "band 2 / strip 1"), TestSheets.Text("E49", "band 2 / strip 2")),
        PlainRow(60, TestSheets.Text("H60", "last cell")),
    ];

    private static Sheet CenteringSheet(string name, int index, bool horizontal, bool vertical) => Worksheet(
        name,
        index,
        columns: [Span(1, 3, TwentyChars)],
        rows:
        [
            PlainRow(1, TestSheets.Text("A1", horizontal ? "horizontalCentered" : "not horizontally centered")),
            PlainRow(2, TestSheets.Text("A2", vertical ? "verticalCentered" : "not vertically centered")),
            PlainRow(10, TestSheets.Text("C10", "block: 326.25 x 150 pt")),
        ],
        A4Portrait() with
        {
            PrintOptions = horizontal || vertical
                ? new PrintOptions(
                    HorizontalCentered: horizontal ? true : null,
                    VerticalCentered: vertical ? true : null,
                    Gridlines: null,
                    Headings: null)
                : null,
        });

    /// <summary>A worksheet stating <c>defaultRowHeight="15"</c> and the given print carrier.</summary>
    private static Sheet Worksheet(
        string name,
        int index,
        IReadOnlyList<ColumnSpan> columns,
        IReadOnlyList<Row> rows,
        PrintSettings print) => new(
        index,
        SheetId: index + 1,
        name,
        SheetKind.Worksheet,
        SheetVisibility.Visible,
        RightToLeft: false,
        new SheetFormat(
            DefaultRowHeightPt: DefaultRowHeightPt,
            CustomHeight: false,
            BaseColumnWidth: null,
            DefaultColumnWidthChars: null,
            ZeroHeight: false),
        columns,
        rows,
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        print,
        SheetDetections.None,
        Drawings: []);

    private static ColumnSpan Span(int min, int max, double widthChars, bool hidden = false) => new(
        min,
        max,
        widthChars,
        hidden,
        CustomWidth: true,
        StyleXf: null,
        OutlineLevel: 0);

    /// <summary>A row with a stated, user-fixed height.</summary>
    private static Row Row(int index1, double heightPt, params Cell[] cells) => new(
        index1,
        heightPt,
        Hidden: false,
        CustomHeight: true,
        StyleXf: 0,
        CustomFormat: false,
        OutlineLevel: 0,
        cells);

    private static Row HiddenRow(int index1, params Cell[] cells) => new(
        index1,
        HeightPt: null,
        Hidden: true,
        CustomHeight: false,
        StyleXf: 0,
        CustomFormat: false,
        OutlineLevel: 0,
        cells);

    /// <summary>A sheet-scoped <c>_xlnm.Print_Area</c> over one rectangle, text and areas agreeing.</summary>
    private static DefinedName PrintArea(string sheet, int localSheetId, CellRange range) => new(
        DefinedName.PrintArea,
        localSheetId,
        sheet + "!" + Absolute(range.From) + ":" + Absolute(range.To),
        [new NameArea(sheet, NameAreaKind.Rectangle, range)]);

    /// <summary>A sheet-scoped <c>_xlnm.Print_Titles</c>: a row range, a column range, or both.</summary>
    private static DefinedName PrintTitles(string sheet, int localSheetId, PageBand? rows = null, PageBand? columns = null)
    {
        List<string> texts = [];
        List<NameArea> areas = [];
        if (rows is { } rowBand)
        {
            texts.Add(string.Create(CultureInfo.InvariantCulture, $"{sheet}!${rowBand.First}:${rowBand.Last}"));
            areas.Add(new NameArea(
                sheet,
                NameAreaKind.RowRange,
                new CellRange(new CellRef(rowBand.First, 1), new CellRef(rowBand.Last, CellRef.MaxColumn))));
        }

        if (columns is { } columnBand)
        {
            texts.Add(sheet + "!$" + Letters(columnBand.First) + ":$" + Letters(columnBand.Last));
            areas.Add(new NameArea(
                sheet,
                NameAreaKind.ColumnRange,
                new CellRange(new CellRef(1, columnBand.First), new CellRef(CellRef.MaxRow, columnBand.Last))));
        }

        return new DefinedName(DefinedName.PrintTitles, localSheetId, string.Join(',', texts), areas);
    }

    /// <summary>An address as a defined name spells it: <c>$A$1</c>.</summary>
    private static string Absolute(CellRef cell) =>
        "$" + Letters(cell.Col1) + "$" + cell.Row1.ToString(CultureInfo.InvariantCulture);

    /// <summary>A column's letters, without a row.</summary>
    private static string Letters(int column1)
    {
        string a1 = new CellRef(1, column1).ToA1();
        return a1[..^1];
    }

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string Relationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private const string PackageRelationships =
        "http://schemas.openxmlformats.org/package/2006/relationships";

    private const string ContentTypesNamespace =
        "http://schemas.openxmlformats.org/package/2006/content-types";

    private const string WorkbookType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml";

    private const string WorksheetType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml";

    private const string StylesType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    private static string ContentTypes(int sheetCount)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{ContentTypesNamespace}">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Override PartName="/xl/workbook.xml" ContentType="{WorkbookType}"/>""");
        for (int index = 1; index <= sheetCount; index++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/xl/worksheets/sheet{index}.xml" ContentType="{WorksheetType}"/>""");
        }

        xml.Append(CultureInfo.InvariantCulture, $"""<Override PartName="/xl/styles.xml" ContentType="{StylesType}"/>""");
        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string PackageRels() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{PackageRelationships}"><Relationship Id="rId1" Type="{Relationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>""";

    /// <summary>The workbook relationships: one per sheet, then the styles, in the order Excel writes them.</summary>
    private static string WorkbookRels(int sheetCount)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<Relationships xmlns="{PackageRelationships}">""");
        for (int index = 1; index <= sheetCount; index++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="rId{index}" Type="{Relationships}/worksheet" Target="worksheets/sheet{index}.xml"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Relationship Id="rId{sheetCount + 1}" Type="{Relationships}/styles" Target="styles.xml"/>""");
        xml.Append("</Relationships>");
        return xml.ToString();
    }

    private static string WorkbookPart(IReadOnlyList<Sheet> sheets, IReadOnlyList<DefinedName> names)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<workbook xmlns="{Main}" xmlns:r="{Relationships}">""");
        xml.Append("<sheets>");
        for (int index = 0; index < sheets.Count; index++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<sheet name="{Escape(sheets[index].Name)}" sheetId="{index + 1}" r:id="rId{index + 1}"/>""");
        }

        xml.Append("</sheets>");

        // CT_Workbook's sequence puts definedNames after sheets; a name written before them is a
        // package Excel repairs rather than opens.
        if (names.Count > 0)
        {
            xml.Append("<definedNames>");
            foreach (DefinedName name in names)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<definedName name="{Escape(name.Name)}" localSheetId="{name.LocalSheetId}">{Escape(name.Text)}</definedName>""");
            }

            xml.Append("</definedNames>");
        }

        xml.Append("</workbook>");
        return xml.ToString();
    }

    /// <summary>
    /// One worksheet part in <c>CT_Worksheet</c>'s sequence: <c>sheetPr</c>, <c>dimension</c>,
    /// <c>sheetViews</c>, <c>sheetFormatPr</c>, <c>cols</c>, <c>sheetData</c>, <c>printOptions</c>,
    /// <c>pageMargins</c>, <c>pageSetup</c>, <c>rowBreaks</c>, <c>colBreaks</c> — the order desktop
    /// Excel checks.
    /// </summary>
    private static string WorksheetPart(Sheet sheet)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}">""");

        // FS-03 §5.3's fit flag is a grandchild of the sheet's own properties, not of pageSetup, and
        // sheetPr is CT_Worksheet's first child — a file that writes it later is one Excel repairs.
        if (sheet.Print!.FitToPage == true)
        {
            xml.Append("""<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr>""");
        }

        xml.Append(CultureInfo.InvariantCulture, $"""<dimension ref="{AddressedExtent(sheet)}"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<sheetFormatPr defaultRowHeight="{Number(sheet.Format.DefaultRowHeightPt!.Value)}"/>""");

        if (sheet.Columns.Count > 0)
        {
            xml.Append("<cols>");
            foreach (ColumnSpan span in sheet.Columns)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<col min="{span.Min}" max="{span.Max}" width="{Number(span.WidthChars!.Value)}" """);
                if (span.Hidden)
                {
                    xml.Append("""hidden="1" """);
                }

                xml.Append("""customWidth="1"/>""");
            }

            xml.Append("</cols>");
        }

        xml.Append("<sheetData>");
        foreach (Row row in sheet.Rows)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row.Index1}" """);
            if (row.HeightPt is double height)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""ht="{Number(height)}" """);
            }

            if (row.Hidden)
            {
                xml.Append("""hidden="1" """);
            }

            if (row.CustomHeight)
            {
                xml.Append("""customHeight="1" """);
            }

            // Drop the trailing space before closing the start tag.
            xml.Length--;
            xml.Append('>');
            foreach (Cell cell in row.Cells)
            {
                xml.Append(CellXml(cell));
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");

        PrintSettings print = sheet.Print!;
        if (print.PrintOptions is { } options)
        {
            xml.Append("<printOptions");
            if (options.HorizontalCentered == true)
            {
                xml.Append(""" horizontalCentered="1" """.TrimEnd());
            }

            if (options.VerticalCentered == true)
            {
                xml.Append(""" verticalCentered="1" """.TrimEnd());
            }

            xml.Append("/>");
        }

        PageMargins margins = print.PageMargins!;
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<pageMargins left="{Number(margins.Left!.Value)}" right="{Number(margins.Right!.Value)}" top="{Number(margins.Top!.Value)}" bottom="{Number(margins.Bottom!.Value)}" header="{Number(margins.Header!.Value)}" footer="{Number(margins.Footer!.Value)}"/>""");

        PageSetup setup = print.PageSetup!;
        xml.Append(CultureInfo.InvariantCulture, $"""<pageSetup paperSize="{setup.PaperSize!.Value}" """);
        if (setup.FitToWidth is int fitToWidth)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""fitToWidth="{fitToWidth}" """);
        }

        if (setup.FitToHeight is int fitToHeight)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""fitToHeight="{fitToHeight}" """);
        }

        if (setup.PageOrder is { } order)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""pageOrder="{order}" """);
        }

        xml.Length--;
        xml.Append("/>");

        Breaks(xml, "rowBreaks", print.RowBreaks);
        Breaks(xml, "colBreaks", print.ColumnBreaks);

        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>A <c>rowBreaks</c>/<c>colBreaks</c> element, with the counts Excel writes on it.</summary>
    private static void Breaks(StringBuilder xml, string element, IReadOnlyList<PageBreak> breaks)
    {
        if (breaks.Count == 0)
        {
            return;
        }

        int manual = breaks.Count(static brk => brk.Manual == true);
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<{element} count="{breaks.Count}" manualBreakCount="{manual}">""");
        foreach (PageBreak brk in breaks)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<brk id="{brk.Id!.Value}" """);
            if (brk.Min is int min)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""min="{min}" """);
            }

            if (brk.Max is int max)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""max="{max}" """);
            }

            if (brk.Manual == true)
            {
                xml.Append("""man="1" """);
            }

            xml.Length--;
            xml.Append("/>");
        }

        xml.Append(CultureInfo.InvariantCulture, $"</{element}>");
    }

    private static string CellXml(Cell cell)
    {
        string reference = cell.Ref.ToA1();
        return cell.Value switch
        {
            CellValue.Text text =>
                $"<c r=\"{reference}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{Escape(Concatenated(text.Value))}</t></is></c>",
            _ => throw new NotSupportedException("PaginationFixtures writes inline strings only; add the arm with the fixture."),
        };
    }

    /// <summary>
    /// The smallest <c>styles.xml</c> desktop Excel accepts without repairing, with the Normal
    /// style's font stated: Calibri 11, which FS-03 §2.1 step 2's calibration table reads at MDW
    /// 7 px. The shape <c>tests/Rendlio.Ooxml.Tests/LayoutFixtures.cs</c> already knows Excel opens.
    /// </summary>
    private static string StylesPart() =>
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{Main}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""";

    /// <summary>The rectangle a sheet's cells address — <c>dimension/@ref</c>, which is not §4.2's used range.</summary>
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

        return new CellRef(top, left).ToA1() + ":" + new CellRef(bottom, right).ToA1();
    }

    private static string Number(double value) => value.ToString("0.##########", CultureInfo.InvariantCulture);

    private static string Concatenated(RichText text) =>
        string.Concat(text.Runs.Select(static run => run.Text));

    private static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal);
}
