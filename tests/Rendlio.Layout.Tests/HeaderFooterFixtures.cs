using System.Globalization;
using System.Text;
using Rendlio.Harness;
using Rendlio.Model;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The generator behind the three FS-03 §11 fixtures under <c>spec/fixtures/LAY/</c>, and the model each
/// of them declares.
/// </summary>
/// <remarks>
/// <para>
/// <b>One declaration, two spellings</b> — the arrangement <see cref="LayoutFixtures"/> set and
/// <see cref="PaginationFixtures"/> kept: each fixture is stated as <c>Rendlio.Model</c> records
/// (sheets, their print carrier with its <c>headerFooter</c>, the workbook's defined names) and the
/// <c>input.xlsx</c> is written from those records, so the header a reader sees in Excel and the
/// string the assertions tokenise cannot come apart. <c>HeaderFooterFixtureRegeneration</c> holds
/// the committed bytes to this declaration.
/// </para>
/// <para>
/// <b>A third generator file rather than more arms in the second.</b> The reason
/// <see cref="PaginationFixtures"/> gives for not being arms of <see cref="LayoutFixtures"/> holds
/// again: two fronts adding arms to one switch is the merge collision the §4 and §6 fixtures have
/// already paid for. The package helpers are duplicated here in the same shape, for the same reason,
/// and extended only where §11's inputs need it — the <c>headerFooter</c> element, the two
/// <c>pageSetup</c> numbering attributes, and margins stated per sheet.
/// </para>
/// <para>
/// <b>Every workbook declares Calibri 11 as its Normal font</b> and states
/// <c>sheetFormatPr/@defaultRowHeight="15"</c>, so every default row is 15 pt: on A4 portrait with the
/// Normal margins the printable height is 733.89 pt and a band holds <b>48</b> rows (720 ≤ 733.89,
/// 735 does not), which is what makes a 100-row print area three pages and a 60-row one two. Every
/// sheet is one column wide, so there is one strip and the page order is immaterial.
/// </para>
/// <para>
/// <b>Cambria is the one non-default family any string asks for</b>, because FS-06 §3 maps it onto
/// bundled Caladea (metric-substitute) — a face the IR's <c>fonts[]</c> can carry deterministically
/// on every machine. A family outside FS-06 §2 and §3 would fall to the last resort and put a
/// <c>fonts.missing[]</c> row into every report, which is not what these fixtures are about.
/// </para>
/// <para>
/// <b>No theme part</b>, for the reason the sibling generators give (<c>spec/fixtures/README.md</c> §3).
/// </para>
/// </remarks>
internal static class HeaderFooterFixtures
{
    /// <summary>FS-03 §11.1–§11.2 — every M1 field code, <c>&amp;&amp;</c>, sizes, fonts, colours, the toggles, a line break, and what is reported.</summary>
    internal const string FieldCodes = "LAY/hf-field-codes";

    /// <summary>FS-03 §11.3 — <c>differentFirst</c> and <c>differentOddEven</c> selected by the paper's place in a three-sheet job with a restart.</summary>
    internal const string Variants = "LAY/hf-variants";

    /// <summary>FS-03 §11.4 — asymmetric margins and <c>alignWithMargins</c> toggled.</summary>
    internal const string AlignMargins = "LAY/hf-align-margins";

    /// <summary>Every fixture this generator produces, in ordinal id order.</summary>
    internal static IReadOnlyList<string> All => [AlignMargins, FieldCodes, Variants];

    /// <summary>The <c>@defaultRowHeight</c> every sheet states.</summary>
    internal const double DefaultRowHeightPt = 15.0;

    /// <summary>The odd header of <see cref="FieldCodes"/>' first sheet: a font change, a size, two toggles, the three page fields, the date and the time.</summary>
    internal const string FieldCodesHeader =
        "&L&\"Cambria,Bold\"&14Serif 14&\"-,Regular\"&11 &BB&B&II&I&C&P of &N (&P+1/&P-10)&R&D &T";

    /// <summary>
    /// The odd footer of <see cref="FieldCodes"/>' first sheet: doubled ampersands and a line break on
    /// the left; the seven toggles in the center; a colour, a theme colour of a workbook without a theme, a
    /// lenient <c>&amp;Q</c>, the file and sheet names, <c>&amp;Z</c> (W3020) and a <c>&amp;G</c> without a
    /// picture on the right.
    /// </summary>
    internal const string FieldCodesFooter =
        "&L&&&&literal\nsecond line&C&UU&U &EE&E &SS&S &X2&X&Y2&Y&R&KFF0000red&K000000 &K01+000 &Qq &F &A&Z&G";

    /// <summary>The odd header of <see cref="FieldCodes"/>' second sheet: the sheet name and the page fields, and nothing else.</summary>
    internal const string SecondSheetHeader = "&CSheet &A page &P of &N";

    /// <summary>The header every <see cref="AlignMargins"/> sheet states, and its footer too.</summary>
    internal const string AlignMarginsText = "&LLeft&CCenter&RRight";

    /// <summary><see cref="AlignMargins"/>' left margin, in inches: 0.3″, 21.6 pt.</summary>
    internal const double AlignMarginsLeftIn = 0.3;

    /// <summary><see cref="AlignMargins"/>' right margin, in inches: 1.5″, 108 pt.</summary>
    internal const double AlignMarginsRightIn = 1.5;

    /// <summary>The <c>firstPageNumber</c> <see cref="Variants"/>' second sheet restarts at.</summary>
    internal const int RestartAt = 10;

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

    /// <summary>The sheets of each fixture, in workbook order.</summary>
    internal static IReadOnlyList<string> SheetNames(string fixture) => fixture switch
    {
        FieldCodes => ["Codes", "Second"],
        Variants => ["Variants", "Restart", "Continue"],
        AlignMargins => ["Aligned", "NotAligned"],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY fixture."),
    };

    /// <summary>The sheets a fixture declares, in workbook order, as FS-01 would build them.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The sheets.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<Sheet> Worksheets(string fixture) => fixture switch
    {
        FieldCodes =>
        [
            // Rows 1–100 at 15 pt: three pages (48, 48, 4). Every M1 code is on every page, so the
            // page fields can be read against three different logical numbers and one total of four.
            Worksheet(
                "Codes",
                index: 0,
                rows:
                [
                    PlainRow(1, TestSheets.Text("A1", "page 1 of this sheet: every M1 field code is in the header and footer")),
                    PlainRow(49, TestSheets.Text("A49", "page 2")),
                    PlainRow(97, TestSheets.Text("A97", "page 3")),
                    PlainRow(100, TestSheets.Text("A100", "last row")),
                ],
                A4Portrait(Header(FieldCodesHeader, FieldCodesFooter))),

            // One page, so &N (four) and &P (four) can be told apart from the sheet's own page count.
            Worksheet(
                "Second",
                index: 1,
                rows: [PlainRow(1, TestSheets.Text("A1", "one page: &N is the document's four, &A is this tab"))],
                A4Portrait(Header(SecondSheetHeader, footer: null))),
        ],

        Variants =>
        [
            // Three pages under both attributes: page 1 takes the first header and — its firstFooter
            // being absent — no footer; the pages after it take even and odd by their places.
            Worksheet(
                "Variants",
                index: 0,
                rows:
                [
                    PlainRow(1, TestSheets.Text("A1", "page 1: first header, no first footer")),
                    PlainRow(49, TestSheets.Text("A49", "page 2: even")),
                    PlainRow(97, TestSheets.Text("A97", "page 3: odd")),
                    PlainRow(100, TestSheets.Text("A100", "last row")),
                ],
                A4Portrait(new HeaderFooter(
                    DifferentFirst: true,
                    DifferentOddEven: true,
                    ScaleWithDoc: null,
                    AlignWithMargins: null,
                    OddHeader: "&COdd &P",
                    OddFooter: "&Codd foot &P",
                    EvenHeader: "&CEven &P",
                    EvenFooter: "&Ceven foot &P",
                    FirstHeader: "&CFirst &P",
                    FirstFooter: null))),

            // Two pages restarted at 10. The cells say what the number is; the header goes by the place of
            // the paper in the print, so the page numbered 10 takes the odd one (§11.3).
            Worksheet(
                "Restart",
                index: 1,
                rows:
                [
                    PlainRow(1, TestSheets.Text("A1", "page 1 of this sheet is logical page 10: even")),
                    PlainRow(60, TestSheets.Text("A60", "page 2 is logical page 11: odd")),
                ],
                A4Portrait(new HeaderFooter(
                    DifferentFirst: null,
                    DifferentOddEven: true,
                    ScaleWithDoc: null,
                    AlignWithMargins: null,
                    OddHeader: "&COdd &P",
                    OddFooter: null,
                    EvenHeader: "&CEven &P",
                    EvenFooter: null,
                    FirstHeader: null,
                    FirstFooter: null)) with
                {
                    PageSetup = A4PageSetup with { FirstPageNumber = RestartAt, UseFirstPageNumber = true },
                }),

            // Two pages that continue from wherever the counter is — 12 and 13 — under a plain odd
            // header that also prints the physical total, seven.
            Worksheet(
                "Continue",
                index: 2,
                rows:
                [
                    PlainRow(1, TestSheets.Text("A1", "continues at logical page 12; &N is the physical 7")),
                    PlainRow(60, TestSheets.Text("A60", "logical page 13")),
                ],
                A4Portrait(Header("&CPlain &P of &N", footer: null))),
        ],

        AlignMargins =>
        [
            AlignMarginsSheet("Aligned", 0, alignWithMargins: true),
            AlignMarginsSheet("NotAligned", 1, alignWithMargins: false),
        ],

        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY fixture."),
    };

    /// <summary>The workbook's defined names for a fixture, in document order.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The names.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<DefinedName> DefinedNames(string fixture) => fixture switch
    {
        FieldCodes =>
        [
            PrintArea("Codes", 0, Range("A1", "A100")),
            PrintArea("Second", 1, Range("A1", "A5")),
        ],
        Variants =>
        [
            PrintArea("Variants", 0, Range("A1", "A100")),
            PrintArea("Restart", 1, Range("A1", "A60")),
            PrintArea("Continue", 2, Range("A1", "A60")),
        ],
        AlignMargins =>
        [
            PrintArea("Aligned", 0, Range("A1", "A5")),
            PrintArea("NotAligned", 1, Range("A1", "A5")),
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

    /// <summary>The <c>pageSetup</c> every sheet starts from: A4, portrait by default.</summary>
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

    /// <summary>A4 portrait with the Normal margins stated in full, no options, no breaks, and the given header/footer.</summary>
    private static PrintSettings A4Portrait(HeaderFooter headerFooter) => new(
        FitToPage: null,
        A4PageSetup,
        PrintOptions: null,
        new PageMargins(0.7, 0.7, 0.75, 0.75, 0.3, 0.3),
        headerFooter,
        RowBreaks: [],
        ColumnBreaks: []);

    /// <summary>A <c>headerFooter</c> stating an odd header and, optionally, an odd footer, and no attribute.</summary>
    private static HeaderFooter Header(string header, string? footer) => new(
        DifferentFirst: null,
        DifferentOddEven: null,
        ScaleWithDoc: null,
        AlignWithMargins: null,
        OddHeader: header,
        OddFooter: footer,
        EvenHeader: null,
        EvenFooter: null,
        FirstHeader: null,
        FirstFooter: null);

    /// <summary>One <see cref="AlignMargins"/> sheet: asymmetric margins, the attribute stated explicitly either way.</summary>
    private static Sheet AlignMarginsSheet(string name, int index, bool alignWithMargins) => Worksheet(
        name,
        index,
        rows:
        [
            PlainRow(1, TestSheets.Text("A1", alignWithMargins ? "alignWithMargins=1" : "alignWithMargins=0")),
            PlainRow(2, TestSheets.Text("A2", "left margin 0.3 in, right margin 1.5 in")),
        ],
        A4Portrait(Header(AlignMarginsText, AlignMarginsText) with { AlignWithMargins = alignWithMargins }) with
        {
            PageMargins = new PageMargins(AlignMarginsLeftIn, AlignMarginsRightIn, 0.75, 0.75, 0.3, 0.3),
        });

    /// <summary>A one-column worksheet stating <c>defaultRowHeight="15"</c> and the given print carrier.</summary>
    private static Sheet Worksheet(string name, int index, IReadOnlyList<Row> rows, PrintSettings print) => new(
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
        Columns: [],
        rows,
        Merges: [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        print,
        SheetDetections.None,
        Drawings: []);

    /// <summary>A sheet-scoped <c>_xlnm.Print_Area</c> over one rectangle, text and areas agreeing.</summary>
    private static DefinedName PrintArea(string sheet, int localSheetId, CellRange range) => new(
        DefinedName.PrintArea,
        localSheetId,
        sheet + "!" + Absolute(range.From) + ":" + Absolute(range.To),
        [new NameArea(sheet, NameAreaKind.Rectangle, range)]);

    /// <summary>An address as a defined name spells it: <c>$A$1</c>.</summary>
    private static string Absolute(CellRef cell) =>
        "$" + Letters(cell.Col1) + "$" + cell.Row1.ToString(CultureInfo.InvariantCulture);

    /// <summary>A column's letters, without a row.</summary>
    private static string Letters(int column1)
    {
        string a1 = new CellRef(1, column1).ToA1();
        return a1[..^1];
    }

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
    /// One worksheet part in <c>CT_Worksheet</c>'s sequence: <c>dimension</c>, <c>sheetViews</c>,
    /// <c>sheetFormatPr</c>, <c>sheetData</c>, <c>pageMargins</c>, <c>pageSetup</c>,
    /// <c>headerFooter</c> — the order desktop Excel checks.
    /// </summary>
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

        xml.Append("<sheetData>");
        foreach (Row row in sheet.Rows)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row.Index1}">""");
            foreach (Cell cell in row.Cells)
            {
                xml.Append(CellXml(cell));
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");

        PrintSettings print = sheet.Print!;
        PageMargins margins = print.PageMargins!;
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<pageMargins left="{Number(margins.Left!.Value)}" right="{Number(margins.Right!.Value)}" top="{Number(margins.Top!.Value)}" bottom="{Number(margins.Bottom!.Value)}" header="{Number(margins.Header!.Value)}" footer="{Number(margins.Footer!.Value)}"/>""");

        PageSetup setup = print.PageSetup!;
        xml.Append(CultureInfo.InvariantCulture, $"""<pageSetup paperSize="{setup.PaperSize!.Value}" """);
        if (setup.FirstPageNumber is int first)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""firstPageNumber="{first}" """);
        }

        if (setup.UseFirstPageNumber == true)
        {
            xml.Append("""useFirstPageNumber="1" """);
        }

        xml.Length--;
        xml.Append("/>");

        HeaderFooterElement(xml, print.HeaderFooter!);
        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// The <c>headerFooter</c> element: its four attributes where stated, then its six children in
    /// <c>CT_HeaderFooter</c>'s sequence, each present exactly when the record states a string.
    /// </summary>
    private static void HeaderFooterElement(StringBuilder xml, HeaderFooter headerFooter)
    {
        xml.Append("<headerFooter");
        Flag(xml, "differentOddEven", headerFooter.DifferentOddEven);
        Flag(xml, "differentFirst", headerFooter.DifferentFirst);
        Flag(xml, "scaleWithDoc", headerFooter.ScaleWithDoc);
        Flag(xml, "alignWithMargins", headerFooter.AlignWithMargins);
        xml.Append('>');
        Section(xml, "oddHeader", headerFooter.OddHeader);
        Section(xml, "oddFooter", headerFooter.OddFooter);
        Section(xml, "evenHeader", headerFooter.EvenHeader);
        Section(xml, "evenFooter", headerFooter.EvenFooter);
        Section(xml, "firstHeader", headerFooter.FirstHeader);
        Section(xml, "firstFooter", headerFooter.FirstFooter);
        xml.Append("</headerFooter>");
    }

    private static void Flag(StringBuilder xml, string attribute, bool? value)
    {
        if (value is bool stated)
        {
            xml.Append(CultureInfo.InvariantCulture, $" {attribute}=\"{(stated ? '1' : '0')}\"");
        }
    }

    /// <summary>One section string, escaped, with §11.1 rule 9's line break written as a character reference so it survives every reader.</summary>
    private static void Section(StringBuilder xml, string element, string? text)
    {
        if (text is null)
        {
            return;
        }

        xml.Append(CultureInfo.InvariantCulture, $"<{element}>{Escape(text).Replace("\n", "&#10;", StringComparison.Ordinal)}</{element}>");
    }

    private static string CellXml(Cell cell)
    {
        string reference = cell.Ref.ToA1();
        return cell.Value switch
        {
            CellValue.Text text =>
                $"<c r=\"{reference}\" t=\"inlineStr\"><is><t xml:space=\"preserve\">{Escape(Concatenated(text.Value))}</t></is></c>",
            _ => throw new NotSupportedException("HeaderFooterFixtures writes inline strings only; add the arm with the fixture."),
        };
    }

    /// <summary>
    /// The smallest <c>styles.xml</c> desktop Excel accepts without repairing, with the Normal
    /// style's font stated: Calibri 11 — the shape every sibling generator writes.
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
