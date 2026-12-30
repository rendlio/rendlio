using System.Globalization;
using System.Text;
using Rendlio.Harness;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The generator behind the two FS-03 §8.6 fixtures under <c>spec/fixtures/LAY/</c>, and the model
/// each of them declares.
/// </summary>
/// <remarks>
/// <para>
/// <b>One declaration, two spellings</b> — the arrangement <see cref="LayoutFixtures"/> set and
/// <see cref="AlignmentFixtures"/> and <see cref="WrapShrinkFixtures"/> followed: each fixture is
/// stated as <c>Rendlio.Model</c> records and the <c>input.xlsx</c> is written from those records,
/// so a declaration nobody regenerated fails <see cref="RotationFixtureRegeneration"/> rather than
/// passing quietly.
/// </para>
/// <para>
/// <b>A generator file of its own rather than more arms in a sibling's</b>, for the reason
/// <see cref="WrapShrinkFixtures"/> gives from the same position: the §4 file is edited by every §4
/// fixture, the §6 file by every §6 one and the §8.1–§8.4 and §8.5/§8.7 files by their fronts, and a
/// further front adding arms to a switch in one of them is a merge collision on a file several
/// children already share.
/// </para>
/// <para>
/// <b>What is deliberately absent.</b> No borders, no fills, no gridlines, no header/footer and no
/// theme part (<c>spec/fixtures/README.md</c> §3) — the goldens here are of §12's layer 6 and its
/// clip alone. One font, Calibri 11, because §8.6's rules are about an angle and a bounding box and
/// not about a face; a second family would only add a W5003 to two reports. Every workbook states
/// A4 portrait with the Normal margins and <c>sheetFormatPr/@defaultRowHeight="15"</c>, as the §6,
/// §8.1–§8.4 and §8.5 fixtures do, so each sheet here is one page.
/// </para>
/// <para>
/// <b>Every row states <c>customHeight="1"</c>.</b> §3.2's auto row height is a sibling's and has
/// not landed; a row that could grow would make these workbooks change shape underneath §8.6 when
/// it does. A fixed height is also what OPEN-11's own discovery task asks for on
/// <see cref="RotationWrap"/> — "rotation 45 with wrapText=1, long text, fixed row height" — so the
/// two fixtures are stated the same way for one reason each.
/// </para>
/// <para>
/// <b>What §8.6 step 5 makes of these workbooks.</b> Every angled cell here is drawn <em>turned</em>:
/// each of its runs is one <c>fillPath</c> of that run's glyph outlines through step 3's transform
/// (<see cref="Rendlio.Text.GlyphOutlineSource"/> produces the outlines, RE-1003; RE-1007 consumes
/// them), it records <c>F-LAY-rotation</c> <c>rendered</c>, and its sheet raises <b>W3017</b> once
/// with the count of the runs it outlined. Both goldens are therefore of the flattened page — the
/// two largest in <c>LAY/</c>, which is the size half of FS-03's OPEN-12 measured rather than
/// argued.
/// </para>
/// <para>
/// <b>What that costs a reader of these fixtures, and what each keeps.</b> A golden of path
/// coordinates says less on its face than a golden of <c>text</c> ops did: it can no longer be read
/// for the word drawn or the baseline it sat on. So the claims that were legible in the golden are
/// held by assertions beside it instead — <see cref="RotationFixtureTests"/> reads the ink's bounds
/// back out of the paths and checks them against <c>w′</c>/<c>h′</c>, and every unrotated
/// <em>control</em> in both workbooks is still a <c>text</c> op precisely so that the turned cell
/// has something on its own page to be compared with. That is why <c>A1</c> here and <c>B1</c> in
/// <see cref="RotationWrap"/> state no rotation: they are the fixtures' own oracle, not padding.
/// </para>
/// </remarks>
internal static class RotationFixtures
{
    /// <summary>FS-03 §8.6 steps 1–5 — the signed angle mapping, the rotated bounding box, and the turn.</summary>
    internal const string Rotation45 = "LAY/rotation-45";

    /// <summary>FS-03 OPEN-11's probe — rotation with <c>wrapText</c>, and the control beside it.</summary>
    internal const string RotationWrap = "LAY/rotation-wrap";

    /// <summary>Every fixture this generator produces, in ordinal id order.</summary>
    internal static IReadOnlyList<string> All => [Rotation45, RotationWrap];

    /// <summary>A 20-character column as §2.2's reverse formula stores it: 145 px, 108.75 pt at MDW 7.</summary>
    /// <remarks>
    /// The same width <see cref="WrapShrinkFixtures.TwentyChars"/> states, and deliberately: a
    /// column these fixtures share with the §8.5 ones is one fewer number for a reader to check.
    /// </remarks>
    internal const double TwentyChars = 20.7109375;

    /// <summary>What <see cref="TwentyChars"/> resolves to in points.</summary>
    internal const double TwentyCharsPt = OnPaper.TwentyCharsPt;

    /// <summary>
    /// The width of a column no <c>cols</c> span covers, in points — §2.3's absence path, 64 px.
    /// </summary>
    /// <remarks>
    /// <see cref="Rotation45"/> states no <c>cols</c> at all and takes it, because that sheet needs
    /// <b>five</b> columns on one page: five 20-character columns are 543.75 pt and an A4 portrait
    /// body is 494.48 pt, so the fifth angle would land on page 2 and the sheet would stop being a
    /// comparison. Five default columns are 240 pt. The number is not asserted from here — FS-03's
    /// own <c>col-default-base</c> fixture is where §2.3's absence path is pinned; this is that
    /// fixture's result reused, and <c>RotationFixtureTests</c> reads it back off the page.
    /// </remarks>
    internal const double DefaultColumnWidthPt = OnPaper.DefaultColumnPt;

    /// <summary>The <c>@defaultRowHeight</c> every sheet states.</summary>
    internal const double DefaultRowHeightPt = 15.0;

    /// <summary>
    /// The row height every row here states, fixed: four default rows, so an upright two-line block
    /// at 11 pt sits inside its cell with room to spare and only the line that overflows its column
    /// carries §8.10's wrapper.
    /// </summary>
    internal const double FixedRowHeightPt = 60.0;

    /// <summary>
    /// The four angled <c>@textRotation</c> values <see cref="Rotation45"/> states, in the order its
    /// row writes them — §8.6's two halves and the boundary between them.
    /// </summary>
    /// <remarks>
    /// <b>45, 90, 91 and 180 are not four points on one arc.</b> §8.6 maps 1–90 to <c>θ = +v</c> and
    /// 91–180 to <c>θ = −(v − 90)</c>, so 90 and 91 are adjacent attribute values a whole
    /// <em>quarter turn</em> apart in angle — <c>+90</c> and <c>−1</c> — and 180 is <c>−90</c>, the
    /// mirror of 90 rather than a continuation past it. That discontinuity is the thing worth a
    /// fixture: a mapping written as <c>90 − v</c> for the wrong half, or one that let the two
    /// halves meet at 180 instead of at 0, agrees with the FS at 45 and disagrees at every other
    /// value here.
    /// </remarks>
    internal static IReadOnlyList<int> AngledRotations => [45, 90, 91, 180];

    /// <summary>The signed angles <see cref="AngledRotations"/> maps to, in the same order.</summary>
    /// <remarks>
    /// Spelled out rather than computed, so this file states §8.6's mapping as a claim rather than
    /// as a re-run of the code under test. <c>RotationFixtureTests</c> holds
    /// <see cref="CellAlignment.AngleDegrees"/> against it.
    /// </remarks>
    internal static IReadOnlyList<int> SignedAngles => [45, 90, -1, -90];

    /// <summary>The text each single-line cell of <see cref="Rotation45"/> carries.</summary>
    /// <remarks>
    /// Short enough that every angled cell's upright drawing fits its column and the page carries no
    /// clip at all — which makes "rotation changed nothing about what is emitted" a sentence a
    /// golden can hold — and long enough that its advance is several times the line height, so
    /// <c>wB</c> and <c>hB</c> are far apart and a <c>w′</c>/<c>h′</c> that confused them is visible.
    /// Identical in all five cells, so the only thing that differs between them is the angle.
    /// </remarks>
    internal const string ShortWord = "rotated";

    /// <summary>The two-line subject: one hard break, so <c>hB</c> is two line heights and not one.</summary>
    internal const string TwoLines = "one\ntwo";

    /// <summary>
    /// Wider than the column here, and with break opportunities §8.5 step 2's fill uses — so the
    /// unrotated control is divided into three and the angled cell, excluded by §8.6 step 1, is not.
    /// </summary>
    internal const string LongLine = "a single line far wider than any column in this workbook";

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string Relationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>
    /// The workbook's <c>cellXfs</c>, record beside markup — the siblings' arrangement, so an index
    /// a sheet writes and the format FS-01 §6.2 resolves for it cannot drift apart.
    /// </summary>
    private static readonly (CellFormat Record, string Xml)[] CellFormats =
    [
        (CellFormat.Default with { StyleXfId = 0 }, """<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>"""),
        Aligned(rotation: 0),
        Aligned(rotation: 45),
        Aligned(rotation: 90),
        Aligned(rotation: 91),
        Aligned(rotation: 180),
        Aligned(rotation: 45, wrapText: true),
        Aligned(rotation: 0, wrapText: true),
    ];

    /// <summary>The index that states <c>vertical="top"</c> and no rotation — the unrotated control.</summary>
    internal const int UprightXf = 1;

    /// <summary>The index that states <c>textRotation="45"</c> — <c>θ = +45</c>.</summary>
    internal const int Rotate45Xf = 2;

    /// <summary>The index that states <c>textRotation="90"</c> — <c>θ = +90</c>.</summary>
    internal const int Rotate90Xf = 3;

    /// <summary>The index that states <c>textRotation="91"</c> — <c>θ = −1</c>.</summary>
    internal const int Rotate91Xf = 4;

    /// <summary>The index that states <c>textRotation="180"</c> — <c>θ = −90</c>.</summary>
    internal const int Rotate180Xf = 5;

    /// <summary>The index that states <c>textRotation="45"</c> and <c>wrapText="1"</c> — OPEN-11's cell.</summary>
    internal const int Rotate45WrapXf = 6;

    /// <summary>The index that states <c>wrapText="1"</c> and no rotation — OPEN-11's control.</summary>
    internal const int WrapXf = 7;

    /// <summary>The <c>cellXfs</c> indices <see cref="AngledRotations"/> is written with, in order.</summary>
    internal static IReadOnlyList<int> AngledXfs => [Rotate45Xf, Rotate90Xf, Rotate91Xf, Rotate180Xf];

    /// <summary>The sheets of each fixture, in workbook order.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The names.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<string> SheetNames(string fixture) => fixture switch
    {
        Rotation45 => ["Angles"],
        RotationWrap => ["Wrap"],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY rotation fixture."),
    };

    /// <summary>The sheets a fixture declares, in workbook order, as FS-01 would build them.</summary>
    /// <param name="fixture">One of <see cref="All"/>.</param>
    /// <returns>The sheets.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static IReadOnlyList<Sheet> Worksheets(string fixture) => fixture switch
    {
        Rotation45 =>
        [
            // No `cols` span: five default-width columns fit an A4 portrait body and five
            // 20-character ones do not — see DefaultColumnWidthPt.
            Worksheet(
                "Angles",
                index: 0,
                columns: [],
                rows:
                [
                    // Row 1 — one word, five angles. A1 is the unrotated control; the other four are
                    // AngledRotations in order, so §8.6's mapping is exercised on both sides of the
                    // 90/91 boundary and at both ends of the range.
                    Row(
                        1,
                        Text("A1", ShortWord, UprightXf),
                        Text("B1", ShortWord, Rotate45Xf),
                        Text("C1", ShortWord, Rotate90Xf),
                        Text("D1", ShortWord, Rotate91Xf),
                        Text("E1", ShortWord, Rotate180Xf)),

                    // Row 2 — the same angle as B1 over a hard-LF pair, so `hB` is two line heights
                    // rather than one and the two terms of §8.6 step 2 are told apart: a formula that
                    // dropped `hB·|sin θ|` from `w′` agrees with B1 and disagrees here.
                    Row(2, Text("A2", TwoLines, Rotate45Xf)),
                ]),
        ],
        RotationWrap =>
        [
            // FS-03 OPEN-11's own discovery geometry: "rotation 45 with wrapText=1, long text, fixed
            // row height", and the unrotated cell beside it that isolates what the rotation changed.
            Worksheet(
                "Wrap",
                index: 0,
                columns: [Span(1, 2, TwentyChars)],
                rows:
                [
                    Row(
                        1,
                        Text("A1", LongLine, Rotate45WrapXf),
                        Text("B1", LongLine, WrapXf)),
                ]),
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown LAY rotation fixture."),
    };

    /// <summary>The committed <c>input.xlsx</c> of one fixture, written from its declaration.</summary>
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

    /// <summary>The <c>cellXfs</c> a fixture's cells address, as FS-01 §6.2 resolves them.</summary>
    /// <returns>The formats, by index.</returns>
    internal static IReadOnlyList<CellFormat> Formats() => [.. CellFormats.Select(static entry => entry.Record)];

    /// <summary>
    /// One <c>xf</c> that states an <c>alignment</c> and nothing else, as markup and as the record
    /// FS-01 §6.2 resolves it to.
    /// </summary>
    /// <remarks>
    /// Every row states <c>vertical="top"</c>, so a block grows downwards from a fixed edge: under
    /// §8.3's default <c>bottom</c> the block's <em>last</em> line is pinned and adding a line moves
    /// the first, which makes "the second line is one line height below the first" — the sentence
    /// these tests read <c>hB</c> off — harder to state than it needs to be. The index each of these
    /// lands at is <see cref="CellFormats"/>' own order, and the <c>…Xf</c> constants name it;
    /// <see cref="RotationFixtureRegeneration"/> checks that each constant addresses the record it
    /// claims, so a row inserted above one cannot silently renumber the cells that address it.
    /// </remarks>
    private static (CellFormat Record, string Xml) Aligned(int rotation, bool wrapText = false)
    {
        var xml = new StringBuilder();
        xml.Append("<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyAlignment=\"1\"><alignment vertical=\"top\"");

        if (wrapText)
        {
            xml.Append(" wrapText=\"1\"");
        }

        // FS-01 §6.8 stores the schema default for an absent attribute, so the unrotated rows state
        // no `textRotation` at all rather than `textRotation="0"`.
        if (rotation != 0)
        {
            xml.Append(CultureInfo.InvariantCulture, $" textRotation=\"{rotation}\"");
        }

        xml.Append("/></xf>");

        return (
            new CellFormat(
                0,
                0,
                0,
                0,
                CellAlignment.Default with
                {
                    Vertical = VerticalAlignment.Top,
                    WrapText = wrapText,
                    TextRotation = rotation,
                },
                CellProtection.Default,
                StyleXfId: 0),
            xml.ToString());
    }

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

    /// <summary>The one font these fixtures use, and the smallest <c>styles.xml</c> Excel accepts.</summary>
    private static string StylesPart()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<styleSheet xmlns="{Main}">""");
        xml.Append("""<fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts>""");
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

    /// <summary>
    /// XML-escapes a string, and writes the hard break as the numeric character reference
    /// <c>&amp;#10;</c>.
    /// </summary>
    /// <remarks>
    /// A literal U+000A inside an element is subject to XML's own line-ending normalization, so what
    /// a parser hands back for it depends on what preceded it in the byte stream. A character
    /// reference is not: <c>&amp;#10;</c> is U+000A after normalization has already run, on every
    /// conforming parser. §8.6 step 1's division is on that one character, so the fixture states it
    /// in the one spelling that cannot be re-folded.
    /// </remarks>
    private static string Escape(string text) => text
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal)
        .Replace("\n", "&#10;", StringComparison.Ordinal);
}
