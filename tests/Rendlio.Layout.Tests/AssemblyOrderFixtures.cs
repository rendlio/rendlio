using System.Globalization;
using System.Text;
using Rendlio.Harness;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/LAY/assembly-order</c> — FS-03 §12's fixture — and the
/// model it declares.
/// </summary>
/// <remarks>
/// <para>
/// <b>One declaration, two spellings</b>, the arrangement every LAY generator uses
/// (<see cref="MergeSpillFixtures"/>): the fixture is stated as <c>Rendlio.Model</c> records and the
/// <c>input.xlsx</c> is written from those records, so the workbook a reader opens and the model the
/// assertions run over cannot come apart.
/// </para>
/// <para>
/// <b>One sheet, one page, and every M1 layer of §12 on it.</b> The fixture's whole subject is the
/// <em>order</em> of the op stream, so the workbook is authored to make each layer non-empty at once
/// rather than to probe any one of them: printed gridlines (layer 2), three kinds of effective fill
/// including a merged union (layer 3), a four-sided border on that union's anchor (layer 5), plain
/// text — fitting and overflowing — and an angled run (layer 6), and an odd header and footer
/// (layer 8). Layers 4 and 7 have no workbook spelling at all — FS-04's geometry is still its own
/// child's, and layer 7 draws only through a painter no run composes at this milestone — so
/// <c>LayoutEngineTests</c> is where their <em>slots</em> are pinned.
/// </para>
/// <para>
/// <b>Three fills, because layer 3's resolution is FS-01 §6.2's ladder and not the cell's <c>@s</c>
/// alone.</b> <c>B1</c> carries a fill on its own <c>@s</c> and no value; <c>A2</c> carries one as
/// the anchor of a merged range, which §8.9 paints over the whole union; and column <b>D</b> carries
/// one on <c>cols/col/@style</c> and states no <c>c</c> element anywhere — so every drawn row of it
/// is filled, including row 4, which the sheet does not state at all. A layer that walked the stated
/// cells the way §8's content pass does would paint the first two and miss the third entirely.
/// </para>
/// <para>
/// <b>Every content row states <c>customHeight="1"</c> with an explicit <c>@ht</c>.</b> §3.2's auto
/// row height applies only "when <c>customHeight</c> is false" and §3.1 makes a stated <c>@ht</c>
/// "user-fixed: use it exactly", so no row here is measured by §3.2 — whose step 4 is provisional
/// under FS-03 <b>OPEN-3</b> and would re-baseline this golden when that row closes, for a reason
/// that has nothing to do with page assembly. Each height is chosen at or above what its row lays
/// out (<see cref="AngledRowHeightPt"/> is the one that matters: §8.6's <c>h′</c> for the angled
/// cell), so fixing the height clips nothing layer 6 is here to pin. Row 4 states no cell and takes
/// §3.1's default; a row with no cell has nothing for §3.2 to measure.
/// </para>
/// <para>
/// <b>No theme part</b> (<c>spec/fixtures/README.md</c> §3), no <c>sharedStrings</c>, and one sheet:
/// the golden is read by a human against §12's nine numbered lines, and every page past the first
/// would be another copy of the same order.
/// </para>
/// </remarks>
internal static class AssemblyOrderFixtures
{
    /// <summary>FS-03 §12 — the per-page op order, layers 1–9.</summary>
    internal const string AssemblyOrder = "LAY/assembly-order";

    /// <summary>Every fixture this generator produces.</summary>
    internal static IReadOnlyList<string> All => [AssemblyOrder];

    /// <summary>The fixture's one sheet.</summary>
    internal const string SheetName = "Layers";

    /// <summary>A ten-character column as §2.2's reverse formula stores it: 75 px, 56.25 pt at MDW 7.</summary>
    internal const double TenChars = 10.7109375;

    /// <summary>What <see cref="TenChars"/> resolves to in points.</summary>
    internal const double TenCharsPt = 56.25;

    /// <summary>
    /// A four-character column, 33 px and 24.75 pt at MDW 7 — narrower than the angled cell's
    /// rotated bounding box, which is what obliges §8.10's wrapper around a <c>fillPath</c>.
    /// </summary>
    internal const double FourChars = 4.7109375;

    /// <summary>What <see cref="FourChars"/> resolves to in points.</summary>
    internal const double FourCharsPt = 24.75;

    /// <summary>The <c>@defaultRowHeight</c> the sheet states, in points.</summary>
    internal const double DefaultRowHeightPt = 15.0;

    /// <summary>The <c>@ht</c> every unangled content row states — above one Carlito 11 line.</summary>
    internal const double ContentRowHeightPt = 20.0;

    /// <summary>
    /// The <c>@ht</c> the angled row states. §8.6 step 2 gives the 45° box
    /// <c>h′ = (wB + hB)·sin45</c>, which for this cell's one short line is well under 60 pt, so the
    /// fixed height does not clip the turned ink — <see cref="AssemblyOrderFixtureTests"/> measures
    /// that rather than trusting it.
    /// </summary>
    internal const double AngledRowHeightPt = 60.0;

    /// <summary>The plain cell that fits its own box, so §8.10 owes it no wrapper.</summary>
    internal const string FittingText = "plain";

    /// <summary>
    /// The text that overflows even the neighbours §8.8 admits it — <c>B3</c> holds a value, so the
    /// allowed rect is <c>A3</c>'s own inner box and §8.10's wrapper is owed.
    /// </summary>
    internal const string OverflowingText = "far too wide for its own column";

    /// <summary>The value in <c>B3</c> that stops <c>A3</c>'s spill.</summary>
    internal const string StopText = "stop";

    /// <summary>The merged anchor's text, centred across the union.</summary>
    internal const string MergedText = "merged";

    /// <summary>The angled cell's text — §8.6 step 5 flattens it to one <c>fillPath</c>.</summary>
    internal const string AngledText = "turned";

    /// <summary>The cell in the styled column that puts column E inside §4.2's rectangle.</summary>
    internal const string EdgeText = "edge";

    /// <summary>§11's odd header, exercising the three sections and one field code.</summary>
    internal const string OddHeader = "&LAssembly&Corder";

    /// <summary>§11's odd footer.</summary>
    internal const string OddFooter = "&Cpage &P";

    /// <summary>The merged range the anchor's fill paints across (§8.9).</summary>
    internal const string MergedRange = "A2:B2";

    /// <summary>The 1-based column carrying a fill through <c>cols/col/@style</c> and no cell of its own.</summary>
    internal const int StyledColumn = 4;

    /// <summary>The row the sheet states no cell for, and which the styled column fills all the same.</summary>
    internal const int UnstatedRow = 4;

    /// <summary>The <c>cellXfs</c> index of the unstyled default.</summary>
    internal const int PlainXf = 0;

    /// <summary>The <c>cellXfs</c> index that states a solid fill and nothing else.</summary>
    internal const int FillXf = 1;

    /// <summary>The <c>cellXfs</c> index the merged anchor takes: the same fill, four thin sides, centred.</summary>
    internal const int MergeXf = 2;

    /// <summary>The <c>cellXfs</c> index that states <c>textRotation="45"</c>.</summary>
    internal const int AngledXf = 3;

    /// <summary>§8.6's signed angle the angled cell states.</summary>
    internal const int AngledRotation = 45;

    /// <summary>The single opaque sRGB colour every fill in this workbook paints (FS-01 §6.5's <c>solid</c>).</summary>
    internal static Rgba FillColor { get; } = Rgba.FromRgb(0xFF, 0xF2, 0xCC);

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string Relationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>The <c>color/@rgb</c> the merged anchor's four sides carry.</summary>
    private static readonly Rgba BorderColor = new(0x1F_1F_1F_FFu);

    /// <summary>The workbook's <c>fills</c>, record beside markup.</summary>
    /// <remarks>
    /// Slots 0 and 1 are the pair every Excel writer emits first. Slot 2 is the one every filled cell
    /// here names, and its <c>patternFill</c> states only a <c>fgColor</c>: FS-01 §6.5's
    /// omitted-<c>bgColor</c> default is <c>FFFFFFFF</c>, so leaving the element out is the one
    /// spelling whose model value needs no palette lookup to state here.
    /// </remarks>
    private static readonly (Fill Record, string Xml)[] Fills =
    [
        (Fill.None, """<fill><patternFill patternType="none"/></fill>"""),
        (
            new Fill.Pattern(PatternType.Gray125, Rgba.Black, Rgba.White),
            """<fill><patternFill patternType="gray125"/></fill>"""),
        (
            new Fill.Pattern(PatternType.Solid, FillColor, Rgba.White),
            """<fill><patternFill patternType="solid"><fgColor rgb="FFFFF2CC"/></patternFill></fill>"""),
    ];

    /// <summary>The workbook's <c>cellXfs</c>, record beside markup.</summary>
    private static readonly (CellFormat Record, string Xml)[] CellFormats =
    [
        (CellFormat.Default with { StyleXfId = 0 }, """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>"""),
        (
            Format(fillId: 2),
            """<xf numFmtId="0" fontId="0" fillId="2" borderId="0" xfId="0" applyFill="1"/>"""),
        (
            Format(fillId: 2, borderId: 1, horizontal: HorizontalAlignment.Center, vertical: VerticalAlignment.Center),
            """<xf numFmtId="0" fontId="0" fillId="2" borderId="1" xfId="0" applyFill="1" applyBorder="1" applyAlignment="1"><alignment horizontal="center" vertical="center"/></xf>"""),
        (
            Format(rotation: AngledRotation),
            """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment textRotation="45"/></xf>"""),
    ];

    /// <summary>The sheets the fixture declares, in workbook order, as FS-01 would build them.</summary>
    /// <returns>The one sheet.</returns>
    internal static IReadOnlyList<Sheet> Worksheets() =>
    [
        new(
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
            [
                Span(1, 3, TenChars),

                // FS-01 §6.2's third rung: a fill this column declares and no cell of it states.
                Span(StyledColumn, StyledColumn, TenChars, styleXf: FillXf),

                // Narrow, so §8.6's 45° box is wider than the cell and §8.10's wrapper is owed
                // around a `fillPath` as well as around a `text` op.
                Span(5, 5, FourChars),
            ],
            [
                // Row 1 — a cell that fits (no wrapper), a filled blank (layer 3 with no layer 6),
                // and the cell that puts column E, and therefore column D, inside §4.2's rectangle.
                Row(1, ContentRowHeightPt, Text("A1", FittingText), Blank("B1", FillXf), Text("E1", EdgeText)),

                // Row 2 — §8.9's union: the anchor's fill paints the whole of A2:B2 as one rect, its
                // four thin sides are mapped onto the union's perimeter by §9, and its text is
                // centred in the union rather than in its own cell.
                Row(2, ContentRowHeightPt, Text("A2", MergedText, MergeXf)),

                // Row 3 — §8.10's wrapper: B3 holds a value, so §8.8 admits nothing and the text is
                // wider than the allowed rect.
                Row(3, ContentRowHeightPt, Text("A3", OverflowingText), Text("B3", StopText)),

                // Row 4 is deliberately absent — see the class remarks.

                // Row 5 — §8.6's angled run, in the narrow column.
                Row(5, AngledRowHeightPt, Text("A5", FittingText), Text("E5", AngledText, AngledXf)),
            ],
            [Range(MergedRange)],
            Hyperlinks: [],
            ConditionalFormatting: [],
            ConditionalFormattingExtensions: [],
            SparklineGroups: [],
            A4Portrait(),
            SheetDetections.None,
            Drawings: []),
    ];

    /// <summary>The committed <c>input.xlsx</c> bytes.</summary>
    /// <param name="fixture">The fixture id — one of <see cref="All"/>.</param>
    /// <returns>The OPC package, packed stored (<c>spec/fixtures/README.md</c> §4).</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not this generator's.</exception>
    internal static byte[] Workbook(string fixture)
    {
        if (!string.Equals(fixture, AssemblyOrder, StringComparison.Ordinal))
        {
            throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY §12 fixture.");
        }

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

    /// <summary>The <c>cellXfs</c> the sheet's cells and its styled column address, as FS-01 §6.2 resolves them.</summary>
    /// <returns>The formats, by index.</returns>
    internal static IReadOnlyList<CellFormat> Formats() => [.. CellFormats.Select(static entry => entry.Record)];

    /// <summary>The <c>fills</c> table the workbook declares, as FS-01 §6.5 resolves it.</summary>
    /// <returns>The fills, by index.</returns>
    internal static IReadOnlyList<Fill> FillTable() => [.. Fills.Select(static entry => entry.Record)];

    private static CellFormat Format(
        int fillId = 0,
        int borderId = 0,
        HorizontalAlignment horizontal = HorizontalAlignment.General,
        VerticalAlignment vertical = VerticalAlignment.Bottom,
        int rotation = 0) => new(
        NumberFormatId: 0,
        FontId: 0,
        fillId,
        borderId,
        new CellAlignment(
            horizontal,
            vertical,
            WrapText: false,
            ShrinkToFit: false,
            Indent: 0,
            TextReadingOrder.Context,
            rotation),
        CellProtection.Default,
        StyleXfId: 0);

    private static ColumnSpan Span(int min, int max, double widthChars, int? styleXf = null) => new(
        min,
        max,
        widthChars,
        Hidden: false,
        CustomWidth: true,
        styleXf,
        OutlineLevel: 0);

    private static Row Row(int index1, double heightPt, params Cell[] cells) => new(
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

    private static Cell Blank(string a1, int? style) =>
        new(TestSheets.Ref(a1), CellValue.Blank.Instance, style, Formula: null);

    /// <summary>An <c>A1:B2</c> range, through the one reference parser the test project has.</summary>
    private static CellRange Range(string a1)
    {
        string[] ends = a1.Split(':');
        return new CellRange(TestSheets.Ref(ends[0]), TestSheets.Ref(ends[1]));
    }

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
        new PrintOptions(HorizontalCentered: null, VerticalCentered: null, Gridlines: true, Headings: null),
        new PageMargins(0.7, 0.7, 0.75, 0.75, 0.3, 0.3),
        new HeaderFooter(
            DifferentFirst: null,
            DifferentOddEven: null,
            ScaleWithDoc: null,
            AlignWithMargins: null,
            OddHeader,
            OddFooter,
            EvenHeader: null,
            EvenFooter: null,
            FirstHeader: null,
            FirstFooter: null),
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

    /// <summary>
    /// The worksheet part in <c>CT_Worksheet</c>'s sequence: <c>dimension</c>, <c>sheetViews</c>,
    /// <c>sheetFormatPr</c>, <c>cols</c>, <c>sheetData</c>, <c>mergeCells</c>, <c>printOptions</c>,
    /// <c>pageMargins</c>, <c>pageSetup</c>, <c>headerFooter</c> — the order desktop Excel checks.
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

        xml.Append("<cols>");
        foreach (ColumnSpan span in sheet.Columns)
        {
            string style = span.StyleXf is int xf
                ? string.Create(CultureInfo.InvariantCulture, $" style=\"{xf}\"")
                : string.Empty;
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<col min="{span.Min}" max="{span.Max}" width="{Number(span.WidthChars!.Value)}" customWidth="1"{style}/>""");
        }

        xml.Append("</cols>");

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

        xml.Append(CultureInfo.InvariantCulture, $"""<mergeCells count="{sheet.Merges.Count}">""");
        foreach (CellRange merge in sheet.Merges)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<mergeCell ref="{merge.From.ToA1()}:{merge.To.ToA1()}"/>""");
        }

        xml.Append("</mergeCells>");
        xml.Append("""<printOptions gridLines="1"/>""");

        PageMargins margins = sheet.Print!.PageMargins!;
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<pageMargins left="{Number(margins.Left!.Value)}" right="{Number(margins.Right!.Value)}" top="{Number(margins.Top!.Value)}" bottom="{Number(margins.Bottom!.Value)}" header="{Number(margins.Header!.Value)}" footer="{Number(margins.Footer!.Value)}"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<pageSetup paperSize="{sheet.Print!.PageSetup!.PaperSize!.Value}"/>""");

        HeaderFooter headerFooter = sheet.Print!.HeaderFooter!;
        xml.Append("<headerFooter>");
        xml.Append(CultureInfo.InvariantCulture, $"<oddHeader>{Escape(headerFooter.OddHeader!)}</oddHeader>");
        xml.Append(CultureInfo.InvariantCulture, $"<oddFooter>{Escape(headerFooter.OddFooter!)}</oddFooter>");
        xml.Append("</headerFooter>");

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
    /// Calibri 11 as the Normal font, the two fills Excel always writes plus the solid this workbook
    /// paints, the empty border record and the four-sided <c>thin</c> one the merged anchor carries,
    /// and one <c>cellXfs</c> entry per combination the sheet uses.
    /// </summary>
    /// <remarks>
    /// Each <c>border</c> states its children in <c>CT_Border</c>'s own sequence — <c>left</c>,
    /// <c>right</c>, <c>top</c>, <c>bottom</c>, <c>diagonal</c>. Excel refuses a package that states
    /// them out of order (<c>spec/fixtures/README.md</c> §3).
    /// </remarks>
    private static string StylesPart()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<styleSheet xmlns="{Main}">""");
        xml.Append("""<fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts>""");

        xml.Append(CultureInfo.InvariantCulture, $"""<fills count="{Fills.Length}">""");
        foreach ((_, string fill) in Fills)
        {
            xml.Append(fill);
        }

        xml.Append("</fills>");

        xml.Append("""<borders count="2">""");
        xml.Append("""<border><left/><right/><top/><bottom/><diagonal/></border>""");
        xml.Append("<border>");
        foreach (string side in (string[])["left", "right", "top", "bottom"])
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<{side} style="thin"><color rgb="{Argb(BorderColor)}"/></{side}>""");
        }

        xml.Append("<diagonal/></border>");
        xml.Append("</borders>");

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
    /// A colour as the format's <b>ARGB</b>, from <see cref="Rgba.Value"/>'s <c>0xRRGGBBAA</c>
    /// (FS-00 §6) — the byte-order trap <see cref="Rgba"/>'s own remarks exist to name.
    /// </summary>
    private static string Argb(Rgba color) =>
        string.Create(CultureInfo.InvariantCulture, $"FF{color.Value >> 8:X6}");

    /// <summary>The rectangle the sheet's own cells address — <c>dimension/@ref</c>.</summary>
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

    private static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal);
}
