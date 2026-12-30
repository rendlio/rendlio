using System.Globalization;
using System.Text;
using Rendlio.Harness;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The generator behind the two FS-03 §8.8–§8.10 fixtures under <c>spec/fixtures/LAY/</c>, and the
/// model each of them declares.
/// </summary>
/// <remarks>
/// <para>
/// <b>One declaration, two spellings</b> — the arrangement <see cref="LayoutFixtures"/> set and
/// <see cref="AlignmentFixtures"/> followed: each fixture is stated as <c>Rendlio.Model</c> records
/// and the <c>input.xlsx</c> is written from those records, so a declaration nobody regenerated
/// fails <see cref="MergeSpillFixtureRegeneration"/> rather than passing quietly.
/// </para>
/// <para>
/// <b>A fourth generator file rather than more arms in <see cref="AlignmentFixtures"/>.</b> The
/// §8.1–§8.4 file is edited by every alignment fixture and its styles part is shared by four
/// workbooks, so the two fixtures here would have to add a border table, a <c>printOptions</c>
/// element and hidden columns to a table three other goldens read. That is the merge collision the
/// sibling's own remarks name; a file of its own costs one more <c>StylesPart</c> and no shared
/// edit.
/// </para>
/// <para>
/// <b>Both workbooks are A4 portrait with the Normal margins</b> and
/// <c>sheetFormatPr/@defaultRowHeight="15"</c>, as every other LAY fixture is, so the printable body
/// is 494.4756 × 733.8898 pt. Every column is written as §2.2's reverse formula spells a character
/// count at MDW 7: <see cref="TenChars"/> is ten characters — 75 px, 56.25 pt — which makes eight
/// columns 450 pt and nine of them 506.25 pt, so a nine-column sheet is exactly two strips with the
/// boundary between H and I. That is what gives both fixtures a strip edge to probe.
/// </para>
/// <para>
/// <b>What is deliberately absent.</b> No fills, no header/footer, no theme part
/// (<c>spec/fixtures/README.md</c> §3) and no rotation. <c>merged-layout</c>'s first sheet states
/// printed gridlines and one box of <c>thin</c> borders, because §8.9's border sentence covers
/// both layers ("interior edges have no borders <b>and no gridlines</b>") and a workbook declaring
/// neither could not tell whether either half held. <c>spill</c> declares neither, so its golden is
/// §12's layer 6 and its clips alone.
/// </para>
/// </remarks>
internal static class MergeSpillFixtures
{
    /// <summary>FS-03 §8.8 — the spill directions, the admission rules, and the cells that never spill.</summary>
    internal const string Spill = "LAY/spill";

    /// <summary>FS-03 §8.9 — the union rect, anchor-only content, and a range crossing a strip boundary.</summary>
    internal const string MergedLayout = "LAY/merged-layout";

    /// <summary>Every fixture this generator produces, in ordinal id order.</summary>
    internal static IReadOnlyList<string> All => [MergedLayout, Spill];

    /// <summary>A ten-character column as §2.2's reverse formula stores it: 75 px, 56.25 pt at MDW 7.</summary>
    internal const double TenChars = 10.7109375;

    /// <summary>What <see cref="TenChars"/> resolves to in points.</summary>
    internal const double TenCharsPt = OnPaper.TenCharsPt;

    /// <summary>The <c>@defaultRowHeight</c> every sheet states, in points.</summary>
    internal const double DefaultRowHeightPt = 15.0;

    /// <summary>
    /// How many 56.25 pt columns §6.3 step 3 fits in one strip: eight of them are 450 pt against the
    /// 494.4756 pt body and nine are 506.25 pt, which does not fit.
    /// </summary>
    internal const int ColumnsPerStrip = 8;

    /// <summary>
    /// The text a §8.8 row spills. Wider than one 56.25 pt column and narrower than three, so a cell
    /// that admits two neighbours holds it whole and one that admits none does not.
    /// </summary>
    internal const string SpillText = "spills into its neighbours";

    /// <summary>
    /// The text the rows that must still be clipped carry — wider than the own box plus every
    /// neighbour §8.8 admits them, so the allowed rect is <em>wider</em> and the wrapper is still owed.
    /// </summary>
    internal const string WideText = "far too wide for even the neighbours this cell was allowed";

    /// <summary>The number <see cref="Spill"/>'s hash-rule row carries — §8.1's "numbers never spill".</summary>
    internal const double HashNumber = 123456789012345.0;

    /// <summary>The text a merged anchor centres across its union.</summary>
    internal const string AnchorText = "merged anchor";

    /// <summary>The value a non-anchor member holds, which §8.9 ignores.</summary>
    internal const string IgnoredText = "ignored";

    /// <summary>
    /// The text the wrapped merged anchor divides. Wider than one column and narrower than the
    /// three-column union, so the division at the union's inner width is a different line count from
    /// the division at the anchor's own.
    /// </summary>
    internal const string WrappedAnchorText = "wrapped across the union of three columns not one";

    /// <summary>The <c>cellXfs</c> index that states <c>horizontal="left"</c>.</summary>
    internal const int LeftXf = 1;

    /// <summary>The <c>cellXfs</c> index that states <c>horizontal="right"</c>.</summary>
    internal const int RightXf = 2;

    /// <summary>The <c>cellXfs</c> index that states <c>horizontal="center"</c>.</summary>
    internal const int CenterXf = 3;

    /// <summary>The <c>cellXfs</c> index that states <c>wrapText="1"</c> and nothing else.</summary>
    internal const int WrapXf = 4;

    /// <summary>
    /// The <c>cellXfs</c> index of a boxed range's first cell: centred both ways, the left and the top side.
    /// </summary>
    internal const int MergeBorderedXf = 5;

    /// <summary>The <c>cellXfs</c> index a merged anchor takes when the range carries no border.</summary>
    internal const int MergeXf = 6;

    /// <summary>The <c>cellXfs</c> index the wrapped merged anchor takes: centred, wrapped, no border.</summary>
    internal const int MergeWrapXf = 7;

    /// <summary>The <c>cellXfs</c> indices of the other three corners of the box, each with its own two sides.</summary>
    internal const int BoxTopRightXf = 8;

    /// <inheritdoc cref="BoxTopRightXf"/>
    internal const int BoxBottomLeftXf = 9;

    /// <inheritdoc cref="BoxTopRightXf"/>
    internal const int BoxBottomRightXf = 10;

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string Relationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>The <c>color/@rgb</c> the bordered range's four sides carry.</summary>
    private static readonly Rgba BorderColor = new(0x1F_1F_1F_FFu);

    /// <summary>
    /// The workbook's <c>cellXfs</c>, record beside markup — the sibling's arrangement, so an index a
    /// sheet writes and the format FS-01 §6.2 resolves for it cannot drift apart.
    /// </summary>
    private static readonly (CellFormat Record, string Xml)[] CellFormats =
    [
        (CellFormat.Default with { StyleXfId = 0 }, """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>"""),
        Aligned(HorizontalAlignment.Left),
        Aligned(HorizontalAlignment.Right),
        Aligned(HorizontalAlignment.Center),
        Aligned(HorizontalAlignment.General, wrap: true),
        Aligned(HorizontalAlignment.Center, vertical: VerticalAlignment.Center, borderId: 1),
        Aligned(HorizontalAlignment.Center, vertical: VerticalAlignment.Center),
        Aligned(HorizontalAlignment.Center, wrap: true),
        Aligned(HorizontalAlignment.Left, borderId: 2),
        Aligned(HorizontalAlignment.Left, borderId: 3),
        Aligned(HorizontalAlignment.Left, borderId: 4),
    ];

    /// <summary>The sides each record of the <c>borders</c> table states, after the empty one.</summary>
    private static readonly string[][] BoxCorners =
        [["left", "top"], ["right", "top"], ["left", "bottom"], ["right", "bottom"]];

    /// <summary>The sheets of each fixture, in workbook order.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The names.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<string> SheetNames(string fixture) => fixture switch
    {
        Spill => ["Directions", "Admission", "Edges"],
        MergedLayout => ["Union", "Break", "Hidden"],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY §8.8/§8.9 fixture."),
    };

    /// <summary>The sheets a fixture declares, in workbook order, as FS-01 would build them.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The sheets.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<Sheet> Worksheets(string fixture) => fixture switch
    {
        Spill =>
        [
            // §8.8 step 1's direction table, one row each, with the fourth row the class the section
            // excludes outright. Every anchor is the same width of column, so the allowed rect a row
            // ends with names the neighbours it admitted and nothing else.
            Worksheet(
                "Directions",
                index: 0,
                columns: [Span(1, 9, TenChars)],
                rows:
                [
                    // Row 1 — left-aligned spills RIGHT. B and C admit, D holds a value and stops it.
                    // The text fits the widened rect, so §8.10 owes no wrapper: the economy is the
                    // rule, not an accident, and this row is where the golden shows it.
                    PlainRow(
                        1,
                        Text("A1", SpillText, LeftXf),
                        Text("D1", "stop", LeftXf)),

                    // Row 3 — right-aligned spills LEFT. D and C admit, B holds a value. The text is
                    // wider than the three columns together, so the wrapper is still owed and its
                    // rect is the widened one.
                    PlainRow(
                        3,
                        Text("B3", "stop", LeftXf),
                        Text("E3", WideText, RightXf)),

                    // Row 5 — centred spills BOTH, half the overhang each side. D and F admit, C and
                    // G hold values, and the text overhangs both admitted columns.
                    PlainRow(
                        5,
                        Text("C5", "stop", LeftXf),
                        Text("E5", WideText, CenterXf),
                        Text("G5", "stop", LeftXf)),

                    // Row 7 — a number, which §8.8's first precondition excludes and §8.1's hash rule
                    // claims instead: the display becomes `#` repeats that fit the box, and B and C
                    // stay empty although they would have admitted.
                    PlainRow(7, Number("A7", HashNumber)),
                ]),

            // §8.8 step 2's admission clauses, one row each, and step 5's mutual stop. Every row
            // carries WideText, which no admitted set here holds — so each row's clip rect names
            // exactly the columns its clause admitted, and a clause that stopped one column early or
            // late shows as a different width rather than as nothing at all.
            Worksheet(
                "Admission",
                index: 1,
                columns: [Span(1, 9, TenChars)],
                rows:
                [
                    // Row 1 — "style-only cells admit spill": B states an alignment and holds no
                    // value, so it admits; C holds one and stops. One column admitted.
                    PlainRow(
                        1,
                        Text("A1", WideText, LeftXf),
                        Blank("B1", CenterXf),
                        Text("C1", "stop", LeftXf)),

                    // Row 3 — "is not part of a merged range": B and C admit, D is a member of D3:E3
                    // and stops it. Two columns admitted, so this clause's answer is not row 1's. The
                    // range holds no value of its own, so nothing but the range stops the walk.
                    PlainRow(3, Text("A3", WideText, LeftXf)),

                    // Row 5 — step 5: two spilling cells cannot collide. A and D both spill right; A
                    // stops at D because D has a value, and D runs on into E and F and stops at G.
                    PlainRow(
                        5,
                        Text("A5", WideText, LeftXf),
                        Text("D5", WideText, LeftXf),
                        Text("G5", "stop", LeftXf)),
                ],
                merges: [Range("D3:E3")]),

            // The two edges of step 2's walk — a column of no width, and the page strip — and §8.5
            // step 4's control. Ten columns with C hidden is nine of extent, 506.25 pt against the
            // 494.4756 pt body, so §6.3 cuts this sheet into two strips with the boundary between I
            // and J: the strip edge probed below is a page break and not the used range's end.
            Worksheet(
                "Edges",
                index: 2,
                columns: [Span(1, 2, TenChars), Span(3, 3, TenChars, hidden: true), Span(4, 10, TenChars)],
                rows:
                [
                    // Row 1 — "width 0 blocks nothing — skip over it, it contributes 0 width": B
                    // admits, C is hidden and is passed over, D admits, E stops. The allowed rect is
                    // therefore two columns wide; a hidden column that blocked would make it one.
                    PlainRow(
                        1,
                        Text("A1", WideText, LeftXf),
                        Text("E1", "stop", LeftXf)),

                    // Row 3 — "or the edge of the page strip": I is the last column of strip 1, so
                    // the walk admits I and stops, although J holds no value and would have admitted.
                    PlainRow(3, Text("H3", WideText, LeftXf)),

                    // Row 5 — the cell that puts column J inside the §4.2 used range, on a row of its
                    // own so it can neither admit nor stop anything above it. It is the last column of
                    // strip 2, so its own text has nowhere to spill and is clipped to its own box —
                    // and it is the last column of the used range too, which is what makes it the
                    // row FS-03 OPEN-46 is measured on: the clip is at an edge §4.2 derived rather
                    // than at anything this workbook drew. Row 3's strip edge is the control.
                    PlainRow(5, Text("J5", "widens the used range to J", LeftXf)),

                    // Row 7 — §8.5 step 4's control: the same text, wrapped. A wrapped cell never
                    // spills, so it is divided at the inner width and clipped to its own box.
                    PlainRow(7, Text("A7", WideText, WrapXf)),
                ]),
        ],

        MergedLayout =>
        [
            // §8.9's union rect, the anchor-only rule, and the border sentence's two halves.
            Worksheet(
                "Union",
                index: 0,
                columns: [Span(1, 4, TenChars)],
                rows:
                [
                    // Rows 2–3 — B2:C3, a two-by-two range in a thin box, written as Excel writes one:
                    // each cell states the two sides that are its own. C2 and C3 hold values §8.9 ignores;
                    // the anchor's text is centred in the union both ways, which is a different place from
                    // its own cell rect.
                    PlainRow(
                        2,
                        Text("B2", AnchorText, MergeBorderedXf),
                        Text("C2", IgnoredText, BoxTopRightXf)),
                    PlainRow(3, Blank("B3", BoxBottomLeftXf), Number("C3", 42.0, BoxBottomRightXf)),

                    // Row 5 — B5:D5, three columns wide and one row high, anchor wrapped. The union's
                    // inner width is what §8.5 fills to, and the row does not grow for it (§3.2).
                    PlainRow(5, Text("B5", WrappedAnchorText, MergeWrapXf)),

                    // Row 7 — an ordinary cell outside every range, so the gridline layer has edges
                    // that are not a range's interior to draw.
                    PlainRow(7, Text("A7", "plain", LeftXf)),
                ],
                merges: [Range("B2:C3"), Range("B5:D5")],
                gridlines: true),

            // A range that crosses §6.3's strip boundary, and one that does not.
            Worksheet(
                "Break",
                index: 1,
                columns: [Span(1, 9, TenChars)],
                rows:
                [
                    // Row 1 — G1:I1 spans the H|I boundary: the first page draws G and H of it, the
                    // second draws I, and W3013 says so once.
                    PlainRow(1, Text("G1", WideText, MergeXf)),

                    // Row 3 — A3:B3 is inside strip 1 whole. The control: no W3013 for this one.
                    PlainRow(3, Text("A3", AnchorText, MergeXf)),
                ],
                merges: [Range("A3:B3"), Range("G1:I1")]),

            // "including hidden members' zero sizes".
            Worksheet(
                "Hidden",
                index: 2,
                columns: [Span(1, 2, TenChars), Span(3, 3, TenChars, hidden: true), Span(4, 4, TenChars)],
                rows: [PlainRow(1, Text("B1", AnchorText, MergeXf))],
                merges: [Range("B1:D1")]),
        ],

        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY §8.8/§8.9 fixture."),
    };

    /// <summary>The committed <c>input.xlsx</c> bytes of one fixture.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The OPC package, packed stored (<c>spec/fixtures/README.md</c> §4).</returns>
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

    /// <summary>The <c>cellXfs</c> a fixture's cells address, as FS-01 §6.2 resolves them.</summary>
    /// <returns>The formats, by index.</returns>
    internal static IReadOnlyList<CellFormat> Formats() => [.. CellFormats.Select(static entry => entry.Record)];

    private static (CellFormat Record, string Xml) Aligned(
        HorizontalAlignment horizontal,
        VerticalAlignment vertical = VerticalAlignment.Bottom,
        bool wrap = false,
        int borderId = 0)
    {
        var alignment = new CellAlignment(
            horizontal,
            vertical,
            wrap,
            ShrinkToFit: false,
            Indent: 0,
            TextReadingOrder.Context,
            TextRotation: 0);
        var record = new CellFormat(
            NumberFormatId: 0,
            FontId: 0,
            FillId: 0,
            borderId,
            alignment,
            CellProtection.Default,
            StyleXfId: 0);

        var xml = new StringBuilder();
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<xf numFmtId="0" fontId="0" fillId="0" borderId="{borderId}" xfId="0" applyAlignment="1"{(borderId == 0 ? string.Empty : " applyBorder=\"1\"")}>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<alignment horizontal="{Token(horizontal)}" """);

        // §8.3's default is `bottom`, and FS-01 §6.8 stores the schema default for an `alignment`
        // that states no `vertical` — so a row that wants the default states nothing.
        if (vertical != VerticalAlignment.Bottom)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""vertical="{Token(vertical)}" """);
        }

        if (wrap)
        {
            xml.Append("""wrapText="1" """);
        }

        xml.Length--;
        xml.Append("/></xf>");
        return (record, xml.ToString());
    }

    private static string Token(HorizontalAlignment alignment) => alignment switch
    {
        HorizontalAlignment.General => "general",
        HorizontalAlignment.Left => "left",
        HorizontalAlignment.Center => "center",
        HorizontalAlignment.Right => "right",
        _ => throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "These fixtures state four."),
    };

    private static string Token(VerticalAlignment alignment) => alignment switch
    {
        VerticalAlignment.Top => "top",
        VerticalAlignment.Center => "center",
        VerticalAlignment.Bottom => "bottom",
        _ => throw new ArgumentOutOfRangeException(nameof(alignment), alignment, "These fixtures state three."),
    };

    private static Sheet Worksheet(
        string name,
        int index,
        IReadOnlyList<ColumnSpan> columns,
        IReadOnlyList<Row> rows,
        IReadOnlyList<CellRange>? merges = null,
        bool gridlines = false) => new(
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
        merges ?? [],
        Hyperlinks: [],
        ConditionalFormatting: [],
        ConditionalFormattingExtensions: [],
        SparklineGroups: [],
        A4Portrait(gridlines),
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

    private static Row PlainRow(int index1, params Cell[] cells) => new(
        index1,
        HeightPt: null,
        Hidden: false,
        CustomHeight: false,
        StyleXf: 0,
        CustomFormat: false,
        OutlineLevel: 0,
        cells);

    private static Cell Text(string a1, string text, int? style = null) =>
        new(TestSheets.Ref(a1), new CellValue.Text(RichText.Plain(text)), style, Formula: null);

    private static Cell Number(string a1, double value, int? style = null) =>
        new(TestSheets.Ref(a1), new CellValue.Number(value), style, Formula: null);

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

    private static PrintSettings A4Portrait(bool gridlines) => new(
        FitToPage: null,
        A4PageSetup,
        gridlines
            ? new PrintOptions(HorizontalCentered: null, VerticalCentered: null, Gridlines: true, Headings: null)
            : null,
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

    /// <summary>
    /// One worksheet part in <c>CT_Worksheet</c>'s sequence: <c>dimension</c>, <c>sheetViews</c>,
    /// <c>sheetFormatPr</c>, <c>cols</c>, <c>sheetData</c>, <c>mergeCells</c>, <c>printOptions</c>,
    /// <c>pageMargins</c>, <c>pageSetup</c> — the order desktop Excel checks.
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

        if (sheet.Columns.Count > 0)
        {
            xml.Append("<cols>");
            foreach (ColumnSpan span in sheet.Columns)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<col min="{span.Min}" max="{span.Max}" width="{Number(span.WidthChars!.Value)}" customWidth="1"{(span.Hidden ? " hidden=\"1\"" : string.Empty)}/>""");
            }

            xml.Append("</cols>");
        }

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

        if (sheet.Merges.Count > 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<mergeCells count="{sheet.Merges.Count}">""");
            foreach (CellRange merge in sheet.Merges)
            {
                xml.Append(CultureInfo.InvariantCulture, $"""<mergeCell ref="{merge.From.ToA1()}:{merge.To.ToA1()}"/>""");
            }

            xml.Append("</mergeCells>");
        }

        if (sheet.Print!.PrintOptions is { Gridlines: true })
        {
            xml.Append("""<printOptions gridLines="1"/>""");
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
            CellValue.Number number =>
                $"<c r=\"{reference}\"{style}><v>{Number(number.Value)}</v></c>",
            _ => $"<c r=\"{reference}\"{style}/>",
        };
    }

    /// <summary>
    /// Calibri 11 as the Normal font, the two fills Excel always writes, the empty border record and
    /// the four corners of <c>merged-layout</c>'s <c>thin</c> box, and one <c>cellXfs</c> entry per
    /// combination the sheets use.
    /// </summary>
    /// <remarks>
    /// Each <c>border</c> states its children in <c>CT_Border</c>'s own sequence — <c>left</c>,
    /// <c>right</c>, <c>top</c>, <c>bottom</c>, <c>diagonal</c>. Excel refuses a package that states
    /// them out of order, which is one of the two accidents <c>spec/fixtures/README.md</c> §3 names.
    /// </remarks>
    private static string StylesPart()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<styleSheet xmlns="{Main}">""");
        xml.Append("""<fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts>""");
        xml.Append("""<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>""");

        xml.Append(CultureInfo.InvariantCulture, $"""<borders count="{BoxCorners.Length + 1}">""");
        xml.Append("""<border><left/><right/><top/><bottom/><diagonal/></border>""");
        foreach (string[] corner in BoxCorners)
        {
            xml.Append("<border>");
            foreach (string side in (string[])["left", "right", "top", "bottom"])
            {
                xml.Append(corner.Contains(side)
                    ? $"""<{side} style="thin"><color rgb="{Argb(BorderColor)}"/></{side}>"""
                    : $"<{side}/>");
            }

            xml.Append("<diagonal/></border>");
        }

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

    /// <summary>
    /// The rectangle the sheet's own cells address — <c>dimension/@ref</c>. A merged range is not
    /// read for it: §4.2(c) widens the <em>printed</em> range from the anchor's value and
    /// <c>dimension</c> is the addressed one, which is what Excel writes.
    /// </summary>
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
