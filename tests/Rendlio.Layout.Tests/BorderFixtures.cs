using System.Globalization;
using System.Text;
using Rendlio.Harness;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/LAY/border-conflict</c>, and the model it declares.
/// </summary>
/// <remarks>
/// <para>
/// <b>One declaration, two spellings</b> — the arrangement <see cref="LayoutFixtures"/> set and
/// <see cref="PaginationFixtures"/> repeated: the fixture is stated as <c>Rendlio.Model</c> records
/// (the sheet, its rows and cells, the style table's <c>borders</c> and <c>cellXfs</c> entries) and
/// the <c>input.xlsx</c> is written from those records, so a change to the declaration that nobody
/// regenerated fails <see cref="BorderFixtureRegeneration"/> rather than passing quietly.
/// </para>
/// <para>
/// <b>A third generator file rather than more arms in the two that exist.</b>
/// <see cref="LayoutFixtures"/> is edited by every §4 fixture and <see cref="PaginationFixtures"/>
/// by every §6 one; the second file's own remarks give the reason ("two fronts adding arms to one
/// switch is the merge collision the §4 fixtures have already paid for several times over"), and a
/// §9 fixture whose <c>styles.xml</c> carries a 211-row border table shares nothing with either.
/// The package helpers are duplicated in the same shape for the same reason.
/// </para>
/// <para>
/// <b>The grid, and why it is 14 × 15.</b> FS-03's fixture table asks for a "14×14 conflict grid"
/// — every ordered pair of the fourteen <c>ST_BorderStyle</c> values meeting on one shared edge.
/// Fourteen rows give fourteen values on one side of the conflict and fifteen columns give fourteen
/// interior vertical boundaries, so the 196 pairs are exactly the (row, boundary) cells of the
/// grid: cell <c>(i, k)</c> declares <b>right</b> = the row's style in a red, and <b>left</b> = the
/// <em>previous</em> column's style in a blue, which makes the boundary between columns <c>j</c>
/// and <c>j+1</c> in row <c>i</c> the meeting of style <c>i</c> (from the left cell) and style
/// <c>j</c> (from the right cell). No cell declares a top or a bottom, so the horizontal edge grid
/// is empty and every op the fixture produces is a vertical edge — which keeps the golden readable
/// and the subject singular.
/// </para>
/// <para>
/// <b>Red is the left cell and blue is the right one, and that is the OPEN-9 instrument.</b> Every
/// style gets a distinct red for its left-cell declaration and a distinct blue for its right-cell
/// one, so a printed edge's <em>hue</em> says which of the two cells won it and its <em>shade</em>
/// says which style did. §9.1's tie-break ("for a vertical edge the left cell wins") is therefore
/// visible as a red edge at the one boundary per row where the two styles are equal, and a zoomed
/// Excel print of this sheet answers both halves of OPEN-9 by eye.
/// </para>
/// <para>
/// <b>The rows are ordered by ascending §9.1 rank</b>, so the winner at boundary <c>j</c> is blue
/// for every row above <c>j</c>, red at row <c>j</c> and red below it — which makes §9.3 step 3's
/// coalescing do real work (the blue rows share a style <em>and</em> a colour and collapse into one
/// op whose length is exactly <c>j−1</c> rows) and makes the golden's shape an encoding of the rank
/// order itself. A reordered table moves the collapse and the golden fails.
/// </para>
/// <para>
/// <b>Calibri 11, A4 portrait, Normal margins, default widths</b> — the terms every LAY fixture is
/// stated under (<see cref="PaginationFixtures"/>' remarks). MDW 7 makes every column 48 pt and the
/// printable width 494.48 pt, so ten columns fit a strip (480) and eleven do not (528): the fifteen
/// columns are two strips, A–J and K–O, and the boundary between J and K is a strip boundary that
/// §9.3 step 5 draws on <em>both</em> pages. Fourteen rows at 15 pt are 210 pt and one band.
/// </para>
/// <para><b>No theme part</b>, for the reason the sibling generators give
/// (<c>spec/fixtures/README.md</c> §3): no colour here is a theme colour.</para>
/// </remarks>
internal static class BorderFixtures
{
    /// <summary>FS-03 §9.1 and §9.3 — the 14 × 14 adjacent-conflict grid, and OPEN-9's discovery vehicle.</summary>
    internal const string BorderConflict = "LAY/border-conflict";

    /// <summary>Every fixture this generator produces.</summary>
    internal static IReadOnlyList<string> All => [BorderConflict];

    /// <summary>The sheet's name.</summary>
    internal const string SheetName = "Conflict";

    /// <summary>How many rows the grid has — one per <c>ST_BorderStyle</c> value.</summary>
    internal const int Rows = 14;

    /// <summary>
    /// How many columns the grid has: one more than <see cref="Rows"/>, so that the interior
    /// vertical boundaries number <see cref="Rows"/> and the 196 pairs fit the grid exactly.
    /// </summary>
    internal const int Columns = 15;

    /// <summary>The <c>@defaultRowHeight</c> the sheet states, in points.</summary>
    internal const double DefaultRowHeightPt = 15.0;

    /// <summary>The width of every column, in points: §2.3's absence path at MDW 7 (64 px).</summary>
    internal const double ColumnWidthPt = 48.0;

    /// <summary>The A4 printable width the sheet paginates against: 595.28 − 2 × 50.4.</summary>
    internal const double PrintableWidthPt = 595.2755905511811 - 100.8;

    /// <summary>The last column of the first strip: ten columns are 480 pt and eleven would be 528.</summary>
    internal const int FirstStripLastColumn = 10;

    /// <summary>
    /// The fourteen <c>ST_BorderStyle</c> tokens in the order the grid's rows carry them —
    /// <b>ascending §9.1 rank</b>, <c>none</c> first and <c>double</c> last.
    /// </summary>
    /// <remarks>
    /// A layout choice of this fixture and not an oracle: which rank each token holds is FS-03
    /// §9.1's, and the assertions read that out of the document rather than out of this list
    /// (<see cref="BorderPrecedenceTests"/>), so the two cannot prop each other up.
    /// </remarks>
    internal static IReadOnlyList<string> RowStyles =>
    [
        "none",
        "hair",
        "dotted",
        "dashDotDot",
        "dashDot",
        "dashed",
        "thin",
        "mediumDashDotDot",
        "mediumDashDot",
        "mediumDashed",
        "slantDashDot",
        "medium",
        "thick",
        "double",
    ];

    /// <summary>The model value of one of <see cref="RowStyles"/>' tokens.</summary>
    /// <param name="token">The token.</param>
    /// <returns>The <see cref="BorderStyle"/> FS-01 §6.6 maps it to.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The token is not one of the fourteen.</exception>
    internal static BorderStyle Style(string token) => token switch
    {
        "none" => BorderStyle.None,
        "hair" => BorderStyle.Hair,
        "thin" => BorderStyle.Thin,
        "medium" => BorderStyle.Medium,
        "thick" => BorderStyle.Thick,
        "double" => BorderStyle.Double,
        "dotted" => BorderStyle.Dotted,
        "dashed" => BorderStyle.Dashed,
        "dashDot" => BorderStyle.DashDot,
        "dashDotDot" => BorderStyle.DashDotDot,
        "mediumDashed" => BorderStyle.MediumDashed,
        "mediumDashDot" => BorderStyle.MediumDashDot,
        "mediumDashDotDot" => BorderStyle.MediumDashDotDot,
        "slantDashDot" => BorderStyle.SlantDashDot,
        _ => throw new ArgumentOutOfRangeException(nameof(token), token, "Not an ST_BorderStyle token."),
    };

    /// <summary>
    /// The colour the <b>left</b> cell of a conflict declares for style number
    /// <paramref name="index"/> — a red, so a printed edge's hue says the left cell won it.
    /// </summary>
    /// <param name="index">The style's 1-based position in <see cref="RowStyles"/>.</param>
    /// <returns>The colour.</returns>
    internal static Rgba Red(int index) => Rgba.FromRgb(0xC0, (byte)(8 * index), 0x00);

    /// <summary>
    /// The colour the <b>right</b> cell declares for style number <paramref name="index"/> — a
    /// blue.
    /// </summary>
    /// <param name="index">The style's 1-based position in <see cref="RowStyles"/>.</param>
    /// <returns>The colour.</returns>
    internal static Rgba Blue(int index) => Rgba.FromRgb(0x00, (byte)(8 * index), 0xC0);

    /// <summary>
    /// The <c>cellXfs</c> / <c>borders</c> index of the grid cell at <paramref name="row"/>,
    /// <paramref name="column"/>. Index 0 is the Normal entry, which draws nothing.
    /// </summary>
    /// <param name="row">The 1-based row.</param>
    /// <param name="column">The 1-based column.</param>
    /// <returns>The index.</returns>
    internal static int StyleIndex(int row, int column) => 1 + ((row - 1) * Columns) + (column - 1);

    /// <summary>
    /// The <c>borders</c> table the fixture declares, in index order: the empty record, then one per
    /// grid cell.
    /// </summary>
    internal static IReadOnlyList<BorderRecord> BorderRecords { get; } = BuildBorderRecords();

    /// <summary>The sheets of the fixture, in workbook order.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The names.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<string> SheetNames(string fixture) => fixture switch
    {
        BorderConflict => [SheetName],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY border fixture."),
    };

    /// <summary>The sheets the fixture declares, as FS-01 would build them.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The sheets.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<Sheet> Worksheets(string fixture) => fixture switch
    {
        BorderConflict => [ConflictSheet()],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY border fixture."),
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

    private static List<BorderRecord> BuildBorderRecords()
    {
        List<BorderRecord> records = [BorderRecord.None];

        for (int row = 1; row <= Rows; row++)
        {
            for (int column = 1; column <= Columns; column++)
            {
                // right = the row's style, in a red; left = the previous column's style, in a blue.
                // Column 1 has no previous column, so its left declares nothing.
                records.Add(BorderRecord.None with
                {
                    Right = Edge(row, Red(row)),
                    Left = column >= 2 ? Edge(column - 1, Blue(column - 1)) : BorderEdge.None,
                });
            }
        }

        return records;
    }

    /// <summary>
    /// One side: the style at a 1-based position in <see cref="RowStyles"/>, in a colour.
    /// </summary>
    /// <remarks>
    /// Position 1 is <c>none</c> and the record for it is <see cref="BorderEdge.None"/> rather than
    /// <c>(None, colour)</c>: the markup writes an empty side element for a style that draws
    /// nothing, and FS-01 §6.6 reads that back as the edge that states nothing at all. Keeping the
    /// colour in the declaration would put a value in it the file never carries.
    /// </remarks>
    private static BorderEdge Edge(int index, Rgba color)
    {
        BorderStyle style = Style(RowStyles[index - 1]);
        return style == BorderStyle.None ? BorderEdge.None : new BorderEdge(style, color);
    }

    private static Sheet ConflictSheet()
    {
        List<Row> rows = new(Rows);
        for (int row = 1; row <= Rows; row++)
        {
            List<Cell> cells = new(Columns);
            for (int column = 1; column <= Columns; column++)
            {
                cells.Add(new Cell(
                    new CellRef(row, column),
                    CellValue.Blank.Instance,
                    StyleIndex(row, column),
                    Formula: null));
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

        return new Sheet(
            Index: 0,
            SheetId: 1,
            SheetName,
            SheetKind.Worksheet,
            SheetVisibility.Visible,
            RightToLeft: false,
            new SheetFormat(
                DefaultRowHeightPt: DefaultRowHeightPt,
                CustomHeight: false,
                BaseColumnWidth: null,
                DefaultColumnWidthChars: null,
                ZeroHeight: false),
            Columns: [],
            rows,
            Merges: [],
            Hyperlinks: [],
            ConditionalFormatting: [],
            ConditionalFormattingExtensions: [],
            SparklineGroups: [],
            A4Portrait(),
            SheetDetections.None,
            Drawings: []);
    }

    /// <summary>A4 portrait with the Normal margins stated in full, no options, no breaks.</summary>
    private static PrintSettings A4Portrait() => new(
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
        PrintOptions: null,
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
    /// <c>sheetFormatPr</c>, <c>sheetData</c>, <c>pageMargins</c>, <c>pageSetup</c> — the order
    /// desktop Excel checks.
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

        xml.Append("<sheetData>");
        foreach (Row row in sheet.Rows)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row.Index1}">""");
            foreach (Cell cell in row.Cells)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<c r="{cell.Ref.ToA1()}" s="{cell.XfIndex!.Value}"/>""");
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");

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
    /// The <c>styles.xml</c> the fixture declares: Calibri 11 as the Normal font, the two fills
    /// Excel always writes, and one <c>borders</c> plus one <c>cellXfs</c> entry per grid cell.
    /// </summary>
    /// <remarks>
    /// Each <c>border</c> states its children in <c>CT_Border</c>'s own sequence — <c>left</c>,
    /// <c>right</c>, <c>top</c>, <c>bottom</c>, <c>diagonal</c>. That is not cosmetic: one of the
    /// two accidents that made <c>STY/borders-all-styles</c> land on <c>refuses-undeclared</c> was
    /// "one <c>border</c> stating its children out of <c>CT_Border</c>'s sequence"
    /// (<c>spec/fixtures/README.md</c> §3), and Excel refuses such a package outright.
    /// </remarks>
    private static string StylesPart()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<styleSheet xmlns="{Main}">""");
        xml.Append("""<fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts>""");
        xml.Append(
            """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>""");

        xml.Append(CultureInfo.InvariantCulture, $"""<borders count="{BorderRecords.Count}">""");
        foreach (BorderRecord record in BorderRecords)
        {
            xml.Append("<border>");
            Side(xml, "left", record.Left);
            Side(xml, "right", record.Right);
            xml.Append("<top/><bottom/><diagonal/></border>");
        }

        xml.Append("</borders>");

        xml.Append("""<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<cellXfs count="{BorderRecords.Count}">""");
        for (int index = 0; index < BorderRecords.Count; index++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xf numFmtId="0" fontId="0" fillId="0" borderId="{index}" xfId="0" applyBorder="1"/>""");
        }

        xml.Append("</cellXfs>");
        xml.Append("""<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
        xml.Append("</styleSheet>");
        return xml.ToString();
    }

    /// <summary>One side element: empty when the side draws nothing, else its style and colour.</summary>
    /// <remarks>
    /// <c>@rgb</c> is <b>ARGB</b> while <see cref="Rgba.Value"/> is <c>0xRRGGBBAA</c> (FS-00 §6),
    /// so the packed value is shifted down by its alpha byte and an opaque <c>FF</c> written in
    /// front — the byte-order trap <see cref="Rgba"/>'s own remarks exist to name.
    /// </remarks>
    private static void Side(StringBuilder xml, string name, BorderEdge edge)
    {
        if (!edge.IsDrawn)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<{name}/>");
            return;
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<{name} style="{Token(edge.Style)}"><color rgb="FF{edge.Color!.Value.Value >> 8:X6}"/></{name}>""");
    }

    private static string Token(BorderStyle style) =>
        RowStyles.Single(token => Style(token) == style);

    /// <summary>The rectangle the sheet's cells address — <c>dimension/@ref</c>.</summary>
    private static string Extent(Sheet sheet) =>
        new CellRef(1, 1).ToA1() + ":" + new CellRef(sheet.Rows.Count, sheet.Rows[0].Cells.Count).ToA1();

    private static string Number(double value) => value.ToString("0.##########", CultureInfo.InvariantCulture);
}
