using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The generator behind <c>spec/fixtures/CF/*/input.xlsx</c>. Same contract as
/// <see cref="ParseFixtures"/> and <see cref="StyleFixtures"/>: the committed bytes are what the
/// tests read, and this type exists so they can be rebuilt and inspected rather than excavated.
/// </summary>
/// <remarks>
/// <see cref="DataBarClassicDefaults"/> is an <b>oracle-probe input</b>, not a render fixture: its
/// job is to be opened by licensed desktop Excel and printed, so the five FS-04 §1 attributes that
/// only ever get a default on the <c>x14:dataBar</c> element can be observed on a classic
/// <c>dataBar</c> that has no x14 twin. See
/// <c>docs/internal/oracle-probes/FS-04-open-9.md</c> for the run and the readings.
/// </remarks>
internal static class CfFixtures
{
    /// <summary>
    /// FS-04 Open 9 — four classic-only <c>dataBar</c> rules and <b>no <c>extLst</c> anywhere in
    /// the package</b>, which is the whole point: Excel writes the x14 twin by default, so the
    /// case where the five x14-only attributes have no stated classic value can only be reached
    /// by authoring the bytes.
    /// </summary>
    internal const string DataBarClassicDefaults = "CF/data-bar-classic-defaults";

    /// <summary>The sheet name <see cref="DataBarClassicDefaults"/> declares.</summary>
    internal const string DataBarSheet = "Bars";

    /// <summary>
    /// The fill every one of the four rules states, as an ARGB <c>@rgb</c>. Pure blue is picked so
    /// the three colours the probe has to tell apart are unmistakable in a PDF content stream:
    /// the fill is <c>0 0 1 rg</c>, FS-04 §5.9's negative-bar fallback sRGB(255,0,0) is
    /// <c>1 0 0 rg</c>, and its axis-line default sRGB(0,0,0) is <c>0 G</c>.
    /// </summary>
    internal const string BarFillArgb = "FF0000FF";

    /// <summary>Column width, in Excel character units, of the four probed columns.</summary>
    /// <remarks>
    /// Wide on purpose. Every reading the probe takes is a fraction of the cell's usable width, so
    /// a wide cell turns FS-04 §5.9's <c>MinLength</c>/<c>MaxLength</c> percentages into tens of
    /// points rather than single digits, and the 10/90-versus-0/100 tripwire (§3 of the write-up)
    /// stops depending on sub-point measurement.
    /// </remarks>
    internal const double ProbeColumnWidth = 24d;

    /// <summary>Row height, in points, of the <c>tall</c> block's rows.</summary>
    internal const double TallRowHeight = 60d;

    /// <summary>Row height, in points, of the <c>short</c> block's rows.</summary>
    internal const double ShortRowHeight = 9d;

    private const string StylesContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";

    private const string OfficeDocumentRelationships =
        "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>
    /// The four blocks, in document order: <c>@sqref</c>, the first row of the block, the cached
    /// values down that column, and the row height the block's rows state (null = the sheet
    /// default).
    /// </summary>
    /// <remarks>
    /// The four cover the WI's list twice over. <c>positive-only</c> and <c>spans-zero</c> settle
    /// the axis and the negative colour at one shared geometry — they sit on the same rows, so a
    /// difference between them cannot be a row-height artefact. <c>tall</c> and <c>short</c> then
    /// vary the one dimension that can plausibly change a gradient's band count or suppress a
    /// border stroke. They are also the short columns (2 cells) against the first two's 5, so
    /// "one long column, one short" in the FS-04 Open 9 discovery task is covered on either
    /// reading of "long".
    /// </remarks>
    private static readonly (string Label, string Sqref, int FirstRow, int Column, double[] Values, double? Height)[]
        Blocks =
        [
            ("positive-only", "A2:A6", 2, 1, [0, 25, 50, 75, 100], null),
            ("spans-zero", "B2:B6", 2, 2, [-100, -50, 0, 50, 100], null),
            ("tall", "C9:C10", 9, 3, [20, 100], TallRowHeight),
            ("short", "D13:D14", 13, 4, [20, 100], ShortRowHeight),
        ];

    /// <summary>Every fixture this generator can produce.</summary>
    internal static IReadOnlyList<string> All => [DataBarClassicDefaults];

    /// <summary>The four blocks' labels, in document order — what the write-up's tables key on.</summary>
    internal static IReadOnlyList<string> BlockLabels => [.. Blocks.Select(static block => block.Label)];

    /// <summary>Builds a fixture's <c>input.xlsx</c>.</summary>
    /// <param name="fixture">The <c>AREA/name</c> id of one of <see cref="All"/>.</param>
    /// <returns>The container bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The id is not one this generator knows.</exception>
    internal static byte[] Build(string fixture) => fixture switch
    {
        DataBarClassicDefaults => BuildDataBarClassicDefaults(),
        _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "Unknown CF fixture."),
    };

    private static byte[] BuildDataBarClassicDefaults() =>
        TestPackage.Of(
        [
            ("[Content_Types].xml", TestPackage.ContentTypes(
                ("/xl/workbook.xml", TestPackage.WorkbookType),
                ("/xl/worksheets/sheet1.xml", TestPackage.WorksheetType),
                ("/xl/styles.xml", StylesContentType))),
            ("_rels/.rels", TestPackage.Rels(Rel.Office("rId1", "officeDocument", "xl/workbook.xml"))),
            ("xl/workbook.xml", Workbook()),
            ("xl/_rels/workbook.xml.rels", TestPackage.Rels(
                Rel.Office("rId1", "worksheet", "worksheets/sheet1.xml"),
                Rel.Office("rId2", "styles", "styles.xml"))),
            ("xl/worksheets/sheet1.xml", DataBarSheetXml()),
            ("xl/styles.xml", MinimalStyles()),
        ]);

    // TestPackage.Workbook() hard-codes the sheet name, and this workbook is opened by hand in
    // Excel — a named sheet is what the probe's screenshots and its `oracle.json` refer to.
    private static string Workbook() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{Main}" xmlns:r="{OfficeDocumentRelationships}"><sheets><sheet name="{DataBarSheet}" sheetId="1" r:id="rId1"/></sheets></workbook>""");

    private static string DataBarSheetXml()
    {
        var xml = new StringBuilder();
        xml.Append("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""");
        xml.Append(CultureInfo.InvariantCulture, $"""<worksheet xmlns="{Main}">""");

        // CT_Worksheet's sequence is fixed, and this file has to satisfy desktop Excel's schema
        // check rather than only Rendlio's forward read: dimension, sheetViews, sheetFormatPr,
        // cols, sheetData, then conditionalFormatting.
        xml.Append("""<dimension ref="A2:D14"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");
        xml.Append("""<sheetFormatPr defaultRowHeight="15"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<cols><col min="1" max="4" width="{ProbeColumnWidth}" customWidth="1"/></cols>""");

        xml.Append("<sheetData>");
        foreach ((int row, double? height, (int Column, double Value)[] cells) in Rows())
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row}"{RowHeight(height)}>""");
            foreach ((int column, double value) in cells)
            {
                xml.Append(
                    CultureInfo.InvariantCulture,
                    $"""<c r="{ColumnName(column)}{row}"><v>{value.ToString("R", CultureInfo.InvariantCulture)}</v></c>""");
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");

        // One block per probed column. Every attribute FS-04 §1 gives the classic `dataBar` a
        // default for — @minLength, @maxLength, @showValue — is omitted, so 10/90/1 have to be
        // produced; and there is no `extLst` on the rule, the block or the sheet, so the five
        // attributes §1 only defaults on the x14 element have no stated value at all. That
        // absence is the fixture.
        int priority = 1;
        foreach ((string _, string sqref, int _, int _, double[] _, double? _) in Blocks)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<conditionalFormatting sqref="{sqref}">""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<cfRule type="dataBar" priority="{priority}"><dataBar><cfvo type="min"/><cfvo type="max"/><color rgb="{BarFillArgb}"/></dataBar></cfRule>""");
            xml.Append("</conditionalFormatting>");
            priority++;
        }

        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// A row's stated height as attribute text, or empty for the sheet default. Escaped rather
    /// than a raw string: the fragment ends on a quote character, which a single-line raw string
    /// cannot carry as content.
    /// </summary>
    private static string RowHeight(double? height) => height is double points
        ? string.Create(CultureInfo.InvariantCulture, $" ht=\"{points}\" customHeight=\"1\"")
        : string.Empty;

    /// <summary>
    /// The sheet's rows in ascending order, each with its stated height and its cells in ascending
    /// column order — which is what <c>sheetData</c> has to be for Excel to open the file at all
    /// (<c>PARSE/sheetdata-unordered</c> pins that it refuses otherwise).
    /// </summary>
    private static IEnumerable<(int Row, double? Height, (int Column, double Value)[] Cells)> Rows() =>
        Blocks
            .SelectMany(static block => block.Values.Select((value, index) => (
                Row: block.FirstRow + index,
                block.Height,
                Cell: (block.Column, value))))
            .GroupBy(static entry => entry.Row)
            .OrderBy(static group => group.Key)
            .Select(static group => (
                Row: group.Key,
                Height: SharedHeight(group.Key, group.Select(static entry => entry.Height)),
                Cells: group
                    .Select(static entry => entry.Cell)
                    .OrderBy(static cell => cell.Column)
                    .ToArray()));

    /// <summary>
    /// The one height a shared row may state. Throws rather than picking a winner: <c>ht</c> is a
    /// row attribute, so two blocks meeting on one row can only agree, and the probe's readings are
    /// keyed to specific row heights (15/60/9 pt). Silently taking the first would let a later
    /// fixture edit move a bar's band without any test noticing.
    /// </summary>
    /// <exception cref="InvalidOperationException">Two blocks state different heights for the row.</exception>
    private static double? SharedHeight(int row, IEnumerable<double?> heights)
    {
        double[] stated = [.. heights.OfType<double>().Distinct()];
        return stated.Length switch
        {
            0 => null,
            1 => stated[0],
            _ => throw new InvalidOperationException(
                $"Row {row} is shared by blocks stating different heights: {string.Join(", ", stated)}."),
        };
    }

    private static string ColumnName(int column)
    {
        var name = new StringBuilder();
        for (int remaining = column; remaining > 0; remaining = (remaining - 1) / 26)
        {
            name.Insert(0, (char)('A' + ((remaining - 1) % 26)));
        }

        return name.ToString();
    }

    /// <summary>
    /// The smallest <c>styles.xml</c> desktop Excel accepts without repairing: one font, the two
    /// fills its writer always emits (<c>none</c> then <c>gray125</c>), one border, and the
    /// <c>Normal</c> style at <c>xfId</c> 0. No colour here is referenced by anything — the bars'
    /// fill is stated on the rules as <c>@rgb</c>, so the package needs no theme part and the
    /// readings cannot depend on theme resolution.
    /// </summary>
    private static string MinimalStyles() => string.Create(
        CultureInfo.InvariantCulture,
        $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{Main}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>""");
}
