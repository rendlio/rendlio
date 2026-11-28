using System.Globalization;
using System.Text;
using Rendlio.Harness;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/LAY/gridlines-print</c> and
/// <c>spec/fixtures/LAY/grid-color</c>, and the model they declare.
/// </summary>
/// <remarks>
/// <para>
/// <b>One declaration, two spellings</b> — the arrangement <see cref="LayoutFixtures"/> set and
/// <see cref="PaginationFixtures"/> and <see cref="BorderFixtures"/> repeated: each fixture is stated
/// as <c>Rendlio.Model</c> records (the sheets, their rows and cells, the style table's
/// <c>fills</c>, <c>borders</c> and <c>cellXfs</c> entries) and the <c>input.xlsx</c> is written from
/// those records, so a change to the declaration that nobody regenerated fails
/// <see cref="GridlineFixtureRegeneration"/> rather than passing quietly.
/// </para>
/// <para>
/// <b>A fourth generator file rather than more arms in the three that exist</b>, for the reason
/// <see cref="BorderFixtures"/>' remarks give: each of the others is edited by its own front's
/// fixtures, and a §7 fixture — whose subject is <c>printOptions</c>, a fill table and a border table
/// on one sheet — shares nothing with any of them.
/// </para>
/// <para>
/// <b>The block is B2:E5 on every sheet, and it is the used range.</b> §7 draws on "the page slice of
/// the trimmed used range (auto) or of the full explicit print area", and no sheet here states a
/// print area — so the region is §4.2's trim, and the leading empty row and column are what make
/// "never outside that region" an assertion rather than a tautology. Four columns by four rows gives
/// both interior and boundary edges on both axes, and one page.
/// </para>
/// <para>
/// <b>Six sheets, one clause each.</b> <c>Plain</c> is the unsuppressed grid; <c>Borders</c> and
/// <c>Fills</c> take the same four edges away by §7's two different exceptions, so their gridline
/// sets are equal and only layer 5 differs; <c>Hidden</c> is FS-03 <b>OPEN-32</b>'s reading in both
/// directions — a zero-extent entry's own edges are gone and the two edges that now coincide are
/// both drawn, although the hidden row and column are filled; <c>Off</c> states no
/// <c>printOptions</c> at all and is the control arm; <c>Headings</c> states
/// <c>@headings</c> and no <c>@gridLines</c>, which is §7's other half and no gridline.
/// </para>
/// <para>
/// <b>Calibri 11, A4 portrait, Normal margins, default widths</b> — the terms every LAY fixture is
/// stated under. MDW 7 makes every column 48 pt and every row 15 pt, so the block is 192 × 60 pt at
/// the body origin (50.4, 54) and no sheet paginates: the arithmetic in the assertions is a prefix
/// sum a reader can do by hand.
/// </para>
/// <para><b>No theme part</b>, for the reason the sibling generators give
/// (<c>spec/fixtures/README.md</c> §3): no colour here is a theme colour.</para>
/// </remarks>
internal static class GridlineFixtures
{
    /// <summary>FS-03 §7 — printed gridlines, their two suppression rules, and the headings flag.</summary>
    internal const string GridlinesPrint = "LAY/gridlines-print";

    /// <summary>FS-03 §7, <b>OPEN-5</b>'s discovery vehicle — a minimal gridlines-on sheet to print.</summary>
    internal const string GridColor = "LAY/grid-color";

    /// <summary>Every fixture this generator produces.</summary>
    internal static IReadOnlyList<string> All => [GridColor, GridlinesPrint];

    /// <summary>The sheet of <see cref="GridlinesPrint"/> whose grid nothing suppresses.</summary>
    internal const string Plain = "Plain";

    /// <summary>The sheet whose one bordered cell takes four edges out by §7's rule (a).</summary>
    internal const string Borders = "Borders";

    /// <summary>The sheet whose one filled cell takes the same four out by rule (b).</summary>
    internal const string Fills = "Fills";

    /// <summary>The sheet whose hidden — and filled — row and column are §7's zero-extent clause.</summary>
    internal const string Hidden = "Hidden";

    /// <summary>The sheet that states no <c>printOptions</c>: the control arm.</summary>
    internal const string Off = "Off";

    /// <summary>The sheet that asks for the M4 headings band.</summary>
    internal const string Headings = "Headings";

    /// <summary>The one sheet of <see cref="GridColor"/>.</summary>
    internal const string GridColorSheet = "Grid";

    /// <summary>The <c>@defaultRowHeight</c> every sheet states, in points.</summary>
    internal const double DefaultRowHeightPt = 15.0;

    /// <summary>The width of every column that is not hidden, in points: §2.3's absence path at MDW 7.</summary>
    internal const double ColumnWidthPt = 48.0;

    /// <summary>The first row of the block, 1-based.</summary>
    internal const int FirstRow = 2;

    /// <summary>The last row of the block.</summary>
    internal const int LastRow = 5;

    /// <summary>The first column of the block, 1-based — B.</summary>
    internal const int FirstColumn = 2;

    /// <summary>The last column of the block — E.</summary>
    internal const int LastColumn = 5;

    /// <summary>The row <see cref="Hidden"/> hides, and fills.</summary>
    internal const int HiddenRow = 4;

    /// <summary>The column <see cref="Hidden"/> hides, and fills — D.</summary>
    internal const int HiddenColumn = 4;

    /// <summary>The row of the cell <see cref="Borders"/> borders and <see cref="Fills"/> fills — C3.</summary>
    internal const int MarkedRow = 3;

    /// <summary>The column of that cell.</summary>
    internal const int MarkedColumn = 3;

    /// <summary>The last row of <see cref="GridColor"/>'s block — a 3 × 3 at A1.</summary>
    internal const int GridColorLastRow = 3;

    /// <summary>The last column of <see cref="GridColor"/>'s block.</summary>
    internal const int GridColorLastColumn = 3;

    /// <summary>The A4 body origin every sheet places its block at: the Normal left margin, in points.</summary>
    internal const double OriginXPt = 50.4;

    /// <summary>The Normal top margin, in points.</summary>
    internal const double OriginYPt = 54.0;

    /// <summary>The <c>cellXfs</c> index of a cell that states neither a fill nor a border.</summary>
    internal const int PlainXf = 0;

    /// <summary>The <c>cellXfs</c> index of a cell that states <c>thin</c> on all four sides.</summary>
    internal const int BorderedXf = 1;

    /// <summary>The <c>cellXfs</c> index of a cell that states a solid fill.</summary>
    internal const int FilledXf = 2;

    /// <summary>The colour <see cref="FilledXf"/> paints: an opaque pale amber, no theme colour.</summary>
    internal static Rgba FillColor { get; } = Rgba.FromRgb(0xFF, 0xF2, 0xCC);

    /// <summary>The style <see cref="BorderedXf"/> declares on each of its four sides.</summary>
    internal const BorderStyle BorderedStyle = BorderStyle.Thin;

    /// <summary>The colour those four sides declare.</summary>
    internal static Rgba BorderColor { get; } = Rgba.FromRgb(0xC0, 0x00, 0x00);

    /// <summary>The <c>fills</c> table both fixtures declare, in index order.</summary>
    /// <remarks>
    /// Indices 0 and 1 are the two entries Excel always writes and FS-01 §6.5 reads as "no fill" and
    /// the <c>gray125</c> pattern; index 2 is the fixture's own solid. <c>gray125</c> is left
    /// unreferenced deliberately — it <em>paints</em> under §6.5, so a cell that used it would
    /// suppress a gridline for a reason the fixture is not about.
    /// </remarks>
    internal static IReadOnlyList<Fill> FillRecords { get; } =
    [
        new Fill.Pattern(PatternType.None, Rgba.Black, Rgba.White),
        new Fill.Pattern(PatternType.Gray125, Rgba.Black, Rgba.White),
        new Fill.Pattern(PatternType.Solid, FillColor, Rgba.White),
    ];

    /// <summary>The <c>borders</c> table both fixtures declare, in index order.</summary>
    internal static IReadOnlyList<BorderRecord> BorderRecords { get; } =
    [
        BorderRecord.None,
        BorderRecord.None with
        {
            Left = new BorderEdge(BorderedStyle, BorderColor),
            Right = new BorderEdge(BorderedStyle, BorderColor),
            Top = new BorderEdge(BorderedStyle, BorderColor),
            Bottom = new BorderEdge(BorderedStyle, BorderColor),
        },
    ];

    /// <summary>The sheets of a fixture, in workbook order.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The names.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<string> SheetNames(string fixture) => fixture switch
    {
        GridlinesPrint => [Plain, Borders, Fills, Hidden, Off, Headings],
        GridColor => [GridColorSheet],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY gridline fixture."),
    };

    /// <summary>The sheets the fixture declares, as FS-01 would build them.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The sheets.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<Sheet> Worksheets(string fixture) => fixture switch
    {
        GridlinesPrint =>
        [
            Block(0, Plain, Options(gridLines: true)),
            Block(1, Borders, Options(gridLines: true)),
            Block(2, Fills, Options(gridLines: true)),
            Block(3, Hidden, Options(gridLines: true)),
            Block(4, Off, options: null),
            Block(5, Headings, Options(headings: true)),
        ],
        GridColor => [GridColorBlock()],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY gridline fixture."),
    };

    /// <summary>The committed <c>input.xlsx</c> bytes of a fixture.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The package, packed stored (<c>spec/fixtures/README.md</c> §4).</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static byte[] Workbook(string fixture)
    {
        IReadOnlyList<Sheet> sheets = Worksheets(fixture);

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

    /// <summary>The <c>cellXfs</c> index the block's cell at a position carries on a sheet.</summary>
    /// <param name="sheet">The sheet's name.</param>
    /// <param name="row">The 1-based row.</param>
    /// <param name="column">The 1-based column.</param>
    /// <returns>One of <see cref="PlainXf"/>, <see cref="BorderedXf"/>, <see cref="FilledXf"/>.</returns>
    internal static int XfAt(string sheet, int row, int column) => sheet switch
    {
        Borders when row == MarkedRow && column == MarkedColumn => BorderedXf,
        Fills when row == MarkedRow && column == MarkedColumn => FilledXf,
        Hidden when row == HiddenRow || column == HiddenColumn => FilledXf,
        _ => PlainXf,
    };

    private static PrintOptions Options(bool gridLines = false, bool headings = false) => new(
        HorizontalCentered: null,
        VerticalCentered: null,
        gridLines ? true : null,
        headings ? true : null);

    /// <summary>One <c>gridlines-print</c> sheet: the B2:E5 block, with this sheet's own styling.</summary>
    private static Sheet Block(int index, string name, PrintOptions? options)
    {
        List<Row> rows = new(LastRow - FirstRow + 1);
        for (int row = FirstRow; row <= LastRow; row++)
        {
            List<Cell> cells = new(LastColumn - FirstColumn + 1);
            for (int column = FirstColumn; column <= LastColumn; column++)
            {
                cells.Add(Content(row, column, XfAt(name, row, column)));
            }

            rows.Add(new Row(
                row,
                HeightPt: null,
                Hidden: string.Equals(name, Hidden, StringComparison.Ordinal) && row == HiddenRow,
                CustomHeight: false,
                StyleXf: 0,
                CustomFormat: false,
                OutlineLevel: 0,
                cells));
        }

        // Only the sheet that hides one states a `cols` span: everywhere else §2.3's absence path is
        // the whole of the column model, which is what makes 48 pt the same number on every sheet.
        IReadOnlyList<ColumnSpan> columns = string.Equals(name, Hidden, StringComparison.Ordinal)
            ? [new ColumnSpan(HiddenColumn, HiddenColumn, WidthChars: null, Hidden: true, CustomWidth: false, StyleXf: null, OutlineLevel: 0)]
            : [];

        return Worksheet(index, name, columns, rows, options);
    }

    /// <summary>The <c>grid-color</c> sheet: a 3 × 3 block at A1, gridlines on, nothing else.</summary>
    private static Sheet GridColorBlock()
    {
        List<Row> rows = new(GridColorLastRow);
        for (int row = 1; row <= GridColorLastRow; row++)
        {
            List<Cell> cells = new(GridColorLastColumn);
            for (int column = 1; column <= GridColorLastColumn; column++)
            {
                cells.Add(Content(row, column, PlainXf));
            }

            rows.Add(new Row(
                row,
                HeightPt: null,
                Hidden: false,
                CustomHeight: false,
                StyleXf: 0,
                CustomFormat: false,
                OutlineLevel: 0,
                cells));
        }

        return Worksheet(0, GridColorSheet, [], rows, Options(gridLines: true));
    }

    /// <summary>
    /// One cell of a block: a one-character inline string, so §4.2(a) makes it significant and the
    /// used range is the block.
    /// </summary>
    private static Cell Content(int row, int column, int xf) => new(
        new CellRef(row, column),
        new CellValue.Text(RichText.Plain("x")),
        xf,
        Formula: null);

    private static Sheet Worksheet(
        int index,
        string name,
        IReadOnlyList<ColumnSpan> columns,
        IReadOnlyList<Row> rows,
        PrintOptions? options) => new(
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
        A4Portrait(options),
        SheetDetections.None,
        Drawings: []);

    /// <summary>A4 portrait with the Normal margins stated in full, no breaks.</summary>
    private static PrintSettings A4Portrait(PrintOptions? options) => new(
        FitToPage: null,
        new PageSetup(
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
            CellComments: null),
        options,
        new PageMargins(0.7, 0.7, 0.75, 0.75, 0.3, 0.3),
        HeaderFooter: null,
        RowBreaks: [],
        ColumnBreaks: []);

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

    private static string WorkbookPart(IReadOnlyList<Sheet> sheets)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<workbook xmlns="{Main}" xmlns:r="{Relationships}">""");
        xml.Append("<sheets>");
        for (int index = 0; index < sheets.Count; index++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<sheet name="{sheets[index].Name}" sheetId="{index + 1}" r:id="rId{index + 1}"/>""");
        }

        xml.Append("</sheets></workbook>");
        return xml.ToString();
    }

    /// <summary>
    /// One worksheet part in <c>CT_Worksheet</c>'s sequence: <c>dimension</c>, <c>sheetViews</c>,
    /// <c>sheetFormatPr</c>, <c>cols</c>, <c>sheetData</c>, <c>printOptions</c>, <c>pageMargins</c>,
    /// <c>pageSetup</c> — the order desktop Excel checks.
    /// </summary>
    private static string WorksheetPart(Sheet sheet)
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}">""");
        xml.Append(CultureInfo.InvariantCulture, $"""<dimension ref="{Extent(sheet)}"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<sheetFormatPr defaultRowHeight="{Number(sheet.Format.DefaultRowHeightPt!.Value)}"/>""");

        if (sheet.Columns.Count > 0)
        {
            xml.Append("<cols>");
            foreach (ColumnSpan span in sheet.Columns)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<col min="{span.Min}" max="{span.Max}" hidden="1"/>""");
            }

            xml.Append("</cols>");
        }

        xml.Append("<sheetData>");
        foreach (Row row in sheet.Rows)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row.Index1}" """);
            if (row.Hidden)
            {
                xml.Append("""hidden="1" """);
            }

            // Drop the trailing space before closing the start tag.
            xml.Length--;
            xml.Append('>');
            foreach (Cell cell in row.Cells)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<c r="{cell.Ref.ToA1()}" s="{cell.XfIndex!.Value}" t="inlineStr"><is><t>{Characters(cell)}</t></is></c>""");
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");

        if (sheet.Print!.PrintOptions is { } options)
        {
            xml.Append("<printOptions");
            if (options.Gridlines == true)
            {
                xml.Append(""" gridLines="1" """.TrimEnd());
            }

            if (options.Headings == true)
            {
                xml.Append(""" headings="1" """.TrimEnd());
            }

            xml.Append("/>");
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

    /// <summary>
    /// The <c>styles.xml</c> both fixtures declare: Calibri 11 as the Normal font, the two fills
    /// Excel always writes plus the fixture's solid, the empty border record plus its four-sided
    /// <c>thin</c>, and one <c>cellXfs</c> entry per combination the sheets use.
    /// </summary>
    /// <remarks>
    /// Each <c>border</c> states its children in <c>CT_Border</c>'s own sequence — <c>left</c>,
    /// <c>right</c>, <c>top</c>, <c>bottom</c>, <c>diagonal</c> — and each <c>patternFill</c> states
    /// <c>fgColor</c> before <c>bgColor</c>, which is <c>CT_PatternFill</c>'s. Both matter: a
    /// <c>border</c> stating its children out of sequence is one of the two accidents that made
    /// <c>STY/borders-all-styles</c> land on <c>refuses-undeclared</c> (<c>spec/fixtures/README.md</c>
    /// §3), and Excel refuses such a package outright.
    /// </remarks>
    private static string StylesPart()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<styleSheet xmlns="{Main}">""");
        xml.Append("""<fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts>""");

        xml.Append(CultureInfo.InvariantCulture, $"""<fills count="{FillRecords.Count}">""");
        xml.Append("""<fill><patternFill patternType="none"/></fill>""");
        xml.Append("""<fill><patternFill patternType="gray125"/></fill>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<fill><patternFill patternType="solid"><fgColor rgb="{Argb(FillColor)}"/><bgColor rgb="{Argb(Rgba.White)}"/></patternFill></fill>""");
        xml.Append("</fills>");

        xml.Append(CultureInfo.InvariantCulture, $"""<borders count="{BorderRecords.Count}">""");
        foreach (BorderRecord record in BorderRecords)
        {
            xml.Append("<border>");
            Side(xml, "left", record.Left);
            Side(xml, "right", record.Right);
            Side(xml, "top", record.Top);
            Side(xml, "bottom", record.Bottom);
            xml.Append("<diagonal/></border>");
        }

        xml.Append("</borders>");

        xml.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");
        xml.Append("""<cellXfs count="3">""");
        xml.Append("""<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>""");
        xml.Append("""<xf numFmtId="0" fontId="0" fillId="0" borderId="1" xfId="0" applyBorder="1"/>""");
        xml.Append("""<xf numFmtId="0" fontId="0" fillId="2" borderId="0" xfId="0" applyFill="1"/>""");
        xml.Append("</cellXfs>");
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    /// <summary>One side element: empty when the side draws nothing, else its style and colour.</summary>
    private static void Side(StringBuilder xml, string name, BorderEdge edge)
    {
        if (!edge.IsDrawn)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<{name}/>");
            return;
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<{name} style="thin"><color rgb="{Argb(edge.Color!.Value)}"/></{name}>""");
    }

    /// <summary>
    /// A colour as the format's <b>ARGB</b>, from <see cref="Rgba.Value"/>'s <c>0xRRGGBBAA</c>
    /// (FS-00 §6) — the byte-order trap <see cref="Rgba"/>'s own remarks exist to name.
    /// </summary>
    private static string Argb(Rgba color) =>
        string.Create(CultureInfo.InvariantCulture, $"FF{color.Value >> 8:X6}");

    private static string Characters(Cell cell) =>
        string.Concat(((CellValue.Text)cell.Value).Value.Runs.Select(static run => run.Text));

    /// <summary>The rectangle the sheet's cells address — <c>dimension/@ref</c>.</summary>
    private static string Extent(Sheet sheet) =>
        sheet.Rows[0].Cells[0].Ref.ToA1()
        + ":"
        + sheet.Rows[^1].Cells[^1].Ref.ToA1();

    private static string Number(double value) => value.ToString("0.##########", CultureInfo.InvariantCulture);
}
