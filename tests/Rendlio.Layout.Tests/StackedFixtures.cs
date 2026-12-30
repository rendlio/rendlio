using System.Globalization;
using System.Text;
using Rendlio.Harness;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/LAY/rotation-stacked</c> — FS-03 §8.6's stacked paragraph
/// (<c>@textRotation="255"</c>) and FS-06 §8's decorations through FS-03's own cell geometry.
/// </summary>
/// <remarks>
/// <para>
/// <b>A generator file of its own rather than more arms in <see cref="RotationFixtures"/>'.</b> The
/// two §8.6 angled fixtures share one <c>styles.xml</c>, written from one positional
/// <c>CellFormats</c> array, and this fixture needs four <c>font</c> records where those need one —
/// so appending to that array would move both committed workbooks' bytes, both their goldens and
/// both their <c>spec/excel-verdicts.json</c> rows for a change neither has anything to do with.
/// It is also the arrangement <see cref="WrapShrinkFixtures"/> and <see cref="RotationFixtures"/>
/// each give their own reason for: a file several children edit is a file several children collide
/// on.
/// </para>
/// <para>
/// <b>What is deliberately absent.</b> No borders, no fills, no gridlines, no header/footer and no
/// theme part (<c>spec/fixtures/README.md</c> §3) — the golden is of §12's layer 6, its clip frame
/// and layer 1. One family, Calibri 11, in four styles that differ only in <c>u</c> and
/// <c>strike</c>: §8.6 is about a column of clusters and FS-06 §8 about a rectangle beside a run,
/// and a second family would add a W5003 to the report without moving either.
/// </para>
/// <para>
/// <b>Every row states <c>customHeight="1"</c>, as the sibling fixtures do.</b> §3.2's auto row
/// height is a sibling child that has not landed, and a row free to grow would make this workbook
/// change shape underneath §8.6 when it does — which matters more here than anywhere else, because
/// a stacked cell's height need is <c>clusters × lineHeight</c> and this fixture is where that
/// number is read.
/// </para>
/// </remarks>
internal static class StackedFixtures
{
    /// <summary>FS-03 §8.6's stacked paragraph, and FS-06 §8 over the cells it draws.</summary>
    internal const string RotationStacked = "LAY/rotation-stacked";

    /// <summary>Every fixture this generator produces.</summary>
    internal static IReadOnlyList<string> All => [RotationStacked];

    /// <summary>The <c>@defaultRowHeight</c> both sheets state.</summary>
    internal const double DefaultRowHeightPt = 15.0;

    /// <summary>
    /// The row height every row states, fixed: four default rows, so a four-cluster stack at 11 pt
    /// sits inside <c>hIn</c> with room to spare and §8.10's wrapper is owed by nothing.
    /// </summary>
    internal const double FixedRowHeightPt = 60.0;

    /// <summary>
    /// A 20-character column as §2.2's reverse formula stores it: 145 px, 108.75 pt at MDW 7 — the
    /// width <see cref="RotationFixtures.TwentyChars"/> and <see cref="WrapShrinkFixtures"/> state.
    /// </summary>
    internal const double TwentyChars = 20.7109375;

    /// <summary>What <see cref="TwentyChars"/> resolves to in points.</summary>
    internal const double TwentyCharsPt = OnPaper.TwentyCharsPt;

    /// <summary>The width of a column no <c>cols</c> span covers, in points — §2.3's absence path, 64 px.</summary>
    /// <remarks>
    /// The <c>Stacked</c> sheet states no <c>cols</c> at all: a column of clusters is one cluster
    /// wide, so a narrow column is what makes §8.2's three edges visibly different, and four default
    /// columns are 192 pt against an A4 portrait body of 494.48 pt.
    /// </remarks>
    internal const double DefaultColumnWidthPt = OnPaper.DefaultColumnPt;

    /// <summary>
    /// The stacked subject: four grapheme clusters, one code unit each, so the op count and the
    /// pitch can be read without the segmentation being in question.
    /// </summary>
    /// <remarks>
    /// Four rather than two because §8.6's pitch is <c>k × lineHeight</c> and FS-06 §9 computes it
    /// as a multiplication rather than an accumulation: the two agree at <c>k = 0</c> and
    /// <c>k = 1</c> and can part company after, so a two-cluster subject would pin nothing about
    /// which of the two a change had left behind. Four clusters at 11 pt are 53.7 pt inside a
    /// 58.5 pt <c>hIn</c>, which is what keeps the cell unclipped.
    /// </remarks>
    internal const string Stack = "Text";

    /// <summary>
    /// The UAX #29 subject: <c>e</c> + U+0301 COMBINING ACUTE ACCENT + <c>x</c> — three code units
    /// and <b>two</b> grapheme clusters.
    /// </summary>
    /// <remarks>
    /// §8.6 says "split into grapheme clusters (UAX #29)", and every other cell here would be
    /// divided identically by a split on code units, on code points or on characters. This one would
    /// not: a stack of three would mean the combining mark took a pitch of its own and was drawn on
    /// its own baseline, detached from the letter it belongs to. It is the only cell in the workbook
    /// whose op count is a claim about <em>which</em> segmentation ran.
    /// </remarks>
    internal const string Combining = "e\u0301x";

    /// <summary>
    /// The wrapped subject: wider than a 20-character column, with break opportunities §8.5 step 2
    /// uses, and short enough that the lines it divides into fit a 60 pt row.
    /// </summary>
    internal const string WrappedLine = "one two three four five six";

    /// <summary>The <c>alignment/@indent</c> the two indented cells state (§8.4).</summary>
    internal const int IndentUnits = 2;

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string Relationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>
    /// The workbook's <c>fonts</c>, record beside markup: one family in four decorations, so that a
    /// cell's <c>u</c> and <c>strike</c> and the <see cref="FontRecord"/> FS-01 §6.4 resolves for it
    /// cannot drift apart.
    /// </summary>
    private static readonly (FontRecord Record, string Xml)[] Fonts =
    [
        (Font(UnderlineKind.None, strike: false), """<font><sz val="11"/><name val="Calibri"/><family val="2"/></font>"""),
        (Font(UnderlineKind.Single, strike: false), """<font><u/><sz val="11"/><name val="Calibri"/><family val="2"/></font>"""),
        (Font(UnderlineKind.SingleAccounting, strike: false), """<font><u val="singleAccounting"/><sz val="11"/><name val="Calibri"/><family val="2"/></font>"""),
        (Font(UnderlineKind.None, strike: true), """<font><strike/><sz val="11"/><name val="Calibri"/><family val="2"/></font>"""),
    ];

    /// <summary>The plain family every undecorated cell draws in.</summary>
    internal const int PlainFont = 0;

    /// <summary>FS-01 §6.4's <c>u</c> with no <c>val</c> — <c>ST_UnderlineValues</c>' own default.</summary>
    internal const int SingleFont = 1;

    /// <summary>FS-06 §8's <c>singleAccounting</c>, the kind whose span is FS-03's to compute.</summary>
    internal const int AccountingFont = 2;

    /// <summary>FS-06 §8's strikethrough.</summary>
    internal const int StrikeFont = 3;

    /// <summary>
    /// The workbook's <c>cellXfs</c>, record beside markup — the sibling generators' arrangement,
    /// positional, so a row inserted above another would renumber every cell that addresses it.
    /// <see cref="StackedFixtureRegeneration"/> checks each named index against what it claims.
    /// </summary>
    private static readonly (CellFormat Record, string Xml)[] CellFormats =
    [
        (CellFormat.Default with { StyleXfId = 0 }, """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>"""),
        Aligned(PlainFont, CellAlignment.StackedRotation),
        Aligned(PlainFont, CellAlignment.StackedRotation, horizontal: HorizontalAlignment.Center),
        Aligned(PlainFont, CellAlignment.StackedRotation, horizontal: HorizontalAlignment.Right),
        Aligned(PlainFont, CellAlignment.StackedRotation, vertical: VerticalAlignment.Center),
        Aligned(PlainFont, CellAlignment.StackedRotation, vertical: VerticalAlignment.Bottom),
        Aligned(PlainFont, CellAlignment.StackedRotation, horizontal: HorizontalAlignment.Left, indent: IndentUnits),
        Aligned(SingleFont, rotation: 0),
        Aligned(AccountingFont, rotation: 0, horizontal: HorizontalAlignment.Left, indent: IndentUnits),
        Aligned(StrikeFont, rotation: 0),
        Aligned(SingleFont, CellAlignment.StackedRotation),
        Aligned(SingleFont, rotation: 0, wrapText: true),
    ];

    /// <summary>Stacked, top, <c>general</c> — the plain column, whose text classifies to left.</summary>
    internal const int StackedXf = 1;

    /// <summary>Stacked, top, <c>center</c> — §8.2's centre applied to the column, not to a line.</summary>
    internal const int StackedCenterXf = 2;

    /// <summary>Stacked, top, <c>right</c>.</summary>
    internal const int StackedRightXf = 3;

    /// <summary>Stacked, <c>vertical="center"</c> — §8.3 over a block of clusters.</summary>
    internal const int StackedMiddleXf = 4;

    /// <summary>Stacked, <c>vertical="bottom"</c>.</summary>
    internal const int StackedBottomXf = 5;

    /// <summary>Stacked, <c>left</c> with <c>indent="2"</c> — §8.4 moving the column.</summary>
    internal const int StackedIndentXf = 6;

    /// <summary>Upright, single underline — FS-06 §8's ordinary span, <c>wRun</c>.</summary>
    internal const int UnderlineXf = 7;

    /// <summary>Upright, <c>singleAccounting</c> with <c>indent="2"</c> — the span FS-03 computes.</summary>
    internal const int AccountingIndentXf = 8;

    /// <summary>Upright, strikethrough.</summary>
    internal const int StrikeXf = 9;

    /// <summary>Stacked and underlined — FS-06 §8 over §9's one <c>TextRun</c> per cluster.</summary>
    internal const int StackedUnderlineXf = 10;

    /// <summary>Upright, <c>wrapText="1"</c> and underlined — one rule per line §8.5 divided.</summary>
    internal const int WrappedUnderlineXf = 11;

    /// <summary>The sheets of the fixture, in workbook order.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The names.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not this generator's.</exception>
    internal static IReadOnlyList<string> SheetNames(string fixture) => fixture switch
    {
        RotationStacked => ["Stacked", "Decorated"],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY stacked fixture."),
    };

    /// <summary>The sheets the fixture declares, as FS-01 would build them.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The sheets.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not this generator's.</exception>
    internal static IReadOnlyList<Sheet> Worksheets(string fixture) => fixture switch
    {
        RotationStacked =>
        [
            // §8.6's stacked paragraph. Row 1 varies §8.2 across the three edges and adds the
            // segmentation cell; row 2 varies §8.3 and §8.4. No `cols` span: four default columns
            // fit an A4 portrait body and a narrow column is what makes the three edges differ.
            Worksheet(
                "Stacked",
                index: 0,
                columns: [],
                rows:
                [
                    Row(
                        1,
                        Text("A1", Stack, StackedXf),
                        Text("B1", Stack, StackedCenterXf),
                        Text("C1", Stack, StackedRightXf),
                        Text("D1", Combining, StackedXf)),
                    Row(
                        2,
                        Text("A2", Stack, StackedMiddleXf),
                        Text("B2", Stack, StackedBottomXf),
                        Text("C2", Stack, StackedIndentXf)),
                ]),

            // FS-06 §8 through the geometry §8.1–§8.5 computes. Twenty-character columns, because
            // A2 has to divide into more than one line and B1's accounting span has to be visibly
            // wider than the run it is not measured from.
            Worksheet(
                "Decorated",
                index: 1,
                columns: [Span(1, 4, TwentyChars)],
                rows:
                [
                    Row(
                        1,
                        Text("A1", Stack, UnderlineXf),
                        Text("B1", Stack, AccountingIndentXf),
                        Text("C1", Stack, StrikeXf),
                        Text("D1", Stack, StackedUnderlineXf)),
                    Row(2, Text("A2", WrappedLine, WrappedUnderlineXf)),
                ]),
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY stacked fixture."),
    };

    /// <summary>The committed <c>input.xlsx</c>, written from the declaration above.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The container bytes.</returns>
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

    /// <summary>The <c>cellXfs</c> the cells address, as FS-01 §6.2 resolves them.</summary>
    /// <returns>The formats, by index.</returns>
    internal static IReadOnlyList<CellFormat> Formats() => [.. CellFormats.Select(static entry => entry.Record)];

    /// <summary>The <c>fonts</c> the formats address, as FS-01 §6.4 resolves them.</summary>
    /// <returns>The records, by index.</returns>
    internal static IReadOnlyList<FontRecord> FontRecords() => [.. Fonts.Select(static entry => entry.Record)];

    /// <summary>One <c>font</c> that differs from the Normal one only in what FS-06 §8 reads.</summary>
    private static FontRecord Font(UnderlineKind underline, bool strike) => FontRecord.Default with
    {
        Name = "Calibri",
        SizePt = 11.0,
        Family = 2,
        Underline = underline,
        Strike = strike,
    };

    /// <summary>
    /// One <c>xf</c> that states a font and an <c>alignment</c>, as markup and as the record FS-01
    /// §6.2 resolves it to.
    /// </summary>
    /// <remarks>
    /// Every row states <c>vertical="top"</c> unless it is one of the two whose subject is §8.3, so
    /// a block grows downwards from a fixed edge: under §8.3's default <c>bottom</c> the block's
    /// <em>last</em> cluster would be pinned and adding one would move the first, which makes "the
    /// second cluster's baseline is one pitch below the first" harder to state than it needs to be.
    /// </remarks>
    private static (CellFormat Record, string Xml) Aligned(
        int fontId,
        int rotation,
        HorizontalAlignment horizontal = HorizontalAlignment.General,
        VerticalAlignment vertical = VerticalAlignment.Top,
        int indent = 0,
        bool wrapText = false)
    {
        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"<xf numFmtId=\"0\" fontId=\"{fontId}\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\" applyAlignment=\"1\"><alignment");

        if (horizontal != HorizontalAlignment.General)
        {
            xml.Append(CultureInfo.InvariantCulture, $" horizontal=\"{Token(horizontal)}\"");
        }

        xml.Append(CultureInfo.InvariantCulture, $" vertical=\"{Token(vertical)}\"");

        if (wrapText)
        {
            xml.Append(" wrapText=\"1\"");
        }

        // FS-01 §6.8 stores the schema default for an absent attribute, so an unrotated row states
        // no `textRotation` at all rather than `textRotation="0"`, and an unindented one no `indent`.
        if (rotation != 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $" textRotation=\"{rotation}\"");
        }

        if (indent != 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $" indent=\"{indent}\"");
        }

        xml.Append("/></xf>");

        return (
            new CellFormat(
                0,
                fontId,
                0,
                0,
                CellAlignment.Default with
                {
                    Horizontal = horizontal,
                    Vertical = vertical,
                    WrapText = wrapText,
                    TextRotation = rotation,
                    Indent = indent,
                },
                CellProtection.Default,
                StyleXfId: 0),
            xml.ToString());
    }

    /// <summary>The <c>ST_HorizontalAlignment</c> token FS-01 §6.8 reads.</summary>
    private static string Token(HorizontalAlignment alignment) => alignment switch
    {
        HorizontalAlignment.Left => "left",
        HorizontalAlignment.Center => "center",
        HorizontalAlignment.Right => "right",
        _ => throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "This fixture states three horizontal values."),
    };

    /// <summary>The <c>ST_VerticalAlignment</c> token FS-01 §6.8 reads.</summary>
    private static string Token(VerticalAlignment alignment) => alignment switch
    {
        VerticalAlignment.Top => "top",
        VerticalAlignment.Center => "center",
        VerticalAlignment.Bottom => "bottom",
        _ => throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "This fixture states three vertical values."),
    };

    private static Sheet Worksheet(
        string name,
        int index,
        IReadOnlyList<ColumnSpan> columns,
        IReadOnlyList<Row> rows) => new(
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

    private static Row Row(int index1, params Cell[] cells) => new(
        index1,
        FixedRowHeightPt,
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

        if (sheet.Columns.Count > 0)
        {
            xml.Append("<cols>");
            foreach (ColumnSpan span in sheet.Columns)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<col min="{span.Min}" max="{span.Max}" width="{Number(span.WidthChars!.Value)}" customWidth="1"/>""");
            }

            xml.Append("</cols>");
        }

        xml.Append("<sheetData>");
        foreach (Row row in sheet.Rows)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<row r="{row.Index1}" ht="{Number(row.HeightPt!.Value)}" customHeight="1">""");
            foreach (Cell cell in row.Cells)
            {
                xml.Append(CellXml(cell));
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

    /// <summary>The four fonts these cells use, and the smallest <c>styles.xml</c> Excel accepts.</summary>
    private static string StylesPart()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<styleSheet xmlns="{Main}">""");

        xml.Append(CultureInfo.InvariantCulture, $"""<fonts count="{Fonts.Length}">""");
        foreach ((_, string entry) in Fonts)
        {
            xml.Append(entry);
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

        return bottom == 0
            ? "A1"
            : $"{new CellRef(top, left).ToA1()}:{new CellRef(bottom, right).ToA1()}";
    }

    private static string Number(double value) => value.ToString("0.##########", CultureInfo.InvariantCulture);

    private static string Concatenated(RichText text) =>
        string.Concat(text.Runs.Select(static run => run.Text));

    /// <summary>XML-escapes a string; no cell here carries a hard break.</summary>
    private static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal);
}
