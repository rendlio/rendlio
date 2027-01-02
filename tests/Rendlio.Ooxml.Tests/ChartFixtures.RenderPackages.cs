using System.Globalization;
using System.Text;

namespace Rendlio.Ooxml.Tests;

/// <summary>One sheet of a render fixture: its data grid and the charts anchored below it.</summary>
/// <param name="Name">The sheet's name.</param>
/// <param name="Rows">The grid, one entry per row, each a list of cells in column order.</param>
/// <param name="Charts">The charts, each anchored under the grid in declaration order.</param>
/// <param name="FrameRows">
/// How many default rows tall each chart frame is. Every fixture but one takes the shared
/// <see cref="ChartFixtures.FrameRows"/>; <c>CHT/series-color-cycle</c> takes a shorter frame,
/// because FS-05 §9's extra-column-then-clip arm needs a column shorter than its eighteen entries.
/// </param>
/// <param name="FrameColumn">
/// The 0-based column every frame's left edge is anchored at. Column A for every fixture but one:
/// <c>CHT/category-label-skip</c>'s grid is sixty-one rows tall, which is more than a Letter page
/// holds, so its frames sit beside the grid rather than below it and stay on the first page.
/// </param>
/// <param name="FrameTopRow">
/// The 0-based row the first frame's top edge is anchored at, or <see langword="null"/> for the row
/// after the grid and its <see cref="ChartFixtures.FrameGapRows"/> — where every other fixture puts
/// it.
/// </param>
internal sealed record RenderSheet(
    string Name,
    IReadOnlyList<IReadOnlyList<RenderCell>> Rows,
    IReadOnlyList<ChartSpec> Charts,
    int FrameRows = ChartFixtures.FrameRows,
    int FrameColumn = 0,
    int? FrameTopRow = null);

/// <summary>One cell of a render fixture's grid — a label, a number, an error, a formula nobody calculated, or nothing.</summary>
/// <param name="Text">The inline string, or <see langword="null"/> for a numeric or error cell.</param>
/// <param name="Number">The number, or <see langword="null"/> for a string or error cell.</param>
/// <param name="Error">
/// The error value (<c>#N/A</c>), or <see langword="null"/> for every other cell — what a series
/// cache quoting the cell writes as a <c>c:v</c> that is not a number.
/// </param>
/// <param name="Format">
/// The number format, or <see langword="null"/> for <c>General</c>. A chart takes the formats of its axes and its names
/// from the cells (FS-05 §2), so a cache that states one stands over cells that have it.
/// </param>
/// <param name="Formula">A formula without a result, as a program writes it that does not calculate, or <see langword="null"/>.</param>
internal readonly record struct RenderCell(
    string? Text, double? Number, string? Error = null, string? Format = null, string? Formula = null)
{
    /// <summary>
    /// A cell the sheet does not write. Not a label without letters: desktop Excel plots a text as zero,
    /// so a gap of the cache would be a zero on Excel's page.
    /// </summary>
    internal static RenderCell Blank => default;

    /// <summary>A label cell.</summary>
    /// <param name="text">Its text.</param>
    /// <returns>The cell.</returns>
    internal static RenderCell Label(string text) => new(text, null);

    /// <summary>A numeric cell.</summary>
    /// <param name="number">Its value.</param>
    /// <param name="format">Its number format, of which <c>General</c> is none.</param>
    /// <returns>The cell.</returns>
    internal static RenderCell Value(double number, string? format = null) =>
        new(null, number, Format: format == "General" ? null : format);

    /// <summary>A cell whose formula was not calculated.</summary>
    /// <param name="formula">The formula.</param>
    /// <returns>The cell.</returns>
    internal static RenderCell Uncalculated(string formula) => new(null, null, Formula: formula);

    /// <summary>An error cell.</summary>
    /// <param name="error">Its error value, e.g. <c>#N/A</c>.</param>
    /// <returns>The cell.</returns>
    internal static RenderCell ErrorValue(string error) => new(null, null, error);
}

/// <summary>
/// The package shape FS-05 §3's render fixtures share: a theme, a style table, one sheet per chart,
/// and a frame anchored below each sheet's own grid.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why these packages carry a theme and <c>CHT/detect-families</c> does not.</b> §7's series
/// colours come out of the theme's accent slots, so a render fixture with no theme would exercise
/// FS-05 <c>OPEN-32</c>'s grey fallback instead of the cycle the fixture is for. The theme written
/// here is <c>STY/theme-sysclr-no-lastclr</c>'s in shape — a complete <c>a:clrScheme</c> +
/// <c>a:fontScheme</c> (with <c>a:ea</c> and <c>a:cs</c> beside every <c>a:latin</c>) +
/// <c>a:fmtScheme</c> whose four style lists each hold <c>CT_StyleMatrix</c>'s minimum of three
/// entries — which <c>spec/fixtures/README.md</c> §3 measured to be what desktop Excel requires of a
/// hand-written one. Its six accents are <c>a:srgbClr</c> rather than that theme's mixture of system
/// colours: completeness is what §3 found to be load-bearing, and six distinct colours are what make
/// §7's cycle observable in a golden.
/// </para>
/// <para>
/// <b>One chart per sheet, anchored below the data.</b> A frame that straddles a page break is
/// painted once per page (FS-03 §14) — correct, and pinned by
/// <c>CHT/detect-families</c>, whose frames do straddle. These fixtures are about §3.1's geometry
/// rather than about pagination, so each frame is placed where a Letter page holds all of it and the
/// golden carries one copy of each chart.
/// </para>
/// </remarks>
internal static partial class ChartFixtures
{
    /// <summary>FS-05 §3.1 steps 1–4 with explicit <c>gapWidth</c>/<c>overlap</c>.</summary>
    internal const string ColumnClusteredBasic = "CHT/column-clustered-basic";

    /// <summary>§3.1's transposed half, with negatives and a <c>maxMin</c> value axis.</summary>
    internal const string BarClusteredNegative = "CHT/bar-clustered-negative";

    /// <summary>§5 steps 1–8, one chart per case.</summary>
    internal const string AxisAutoscaleMatrix = "CHT/axis-autoscale-matrix";

    /// <summary>§2's no-data series and its chart without a series.</summary>
    internal const string NoCacheDetect = "CHT/no-cache-detect";

    /// <summary>§3.2's line family over §6's three blank rules, with §8's markers.</summary>
    internal const string LineMarkersGaps = "CHT/line-markers-gaps";

    /// <summary>§7's eighteen-series cycle, and §9's legend past one column.</summary>
    internal const string SeriesColorCycle = "CHT/series-color-cycle";

    /// <summary>§3.4's area family, and an area plot beside a line plot on one axis pair.</summary>
    internal const string AreaBasic = "CHT/area-basic";

    /// <summary>How many columns wide every render fixture's chart frame is.</summary>
    internal const int FrameColumns = 6;

    /// <summary>How many rows tall every render fixture's chart frame is.</summary>
    internal const int FrameRows = 16;

    /// <summary>The gap, in rows, between a sheet's last data row and its first frame.</summary>
    internal const int FrameGapRows = 1;

    private const string ThemeContentType =
        "application/vnd.openxmlformats-officedocument.theme+xml";

    private const string StylesContentType =
        "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml";

    /// <summary>How the bar and pie series markup names the sheet its references read.</summary>
    private const string SheetPlaceholder = "<c:f>Data!";

    /// <summary>One render fixture's <c>input.xlsx</c>.</summary>
    /// <param name="sheets">The sheets, in workbook order.</param>
    /// <param name="date1904">
    /// Whether the workbook is on the 1904 date system — <c>workbookPr/@date1904</c>, which FS-02
    /// formats every date serial through, chart labels included.
    /// </param>
    /// <returns>The container bytes, packed stored (<c>spec/fixtures/README.md</c> §4).</returns>
    private static byte[] BuildRenderPackage(IReadOnlyList<RenderSheet> sheets, bool date1904 = false)
    {
        IReadOnlyList<string> formats =
        [
            .. sheets.SelectMany(static sheet => sheet.Rows).SelectMany(static row => row)
                .Select(static cell => cell.Format).OfType<string>().Distinct(StringComparer.Ordinal),
        ];
        var entries = new List<ZipEntrySpec>
        {
            ZipEntrySpec.Text("[Content_Types].xml", RenderContentTypes(sheets)),
            ZipEntrySpec.Text("_rels/.rels", PackageRels()),
            ZipEntrySpec.Text("xl/workbook.xml", RenderWorkbook(sheets, date1904)),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", RenderWorkbookRels(sheets.Count)),
        };

        for (int at = 0; at < sheets.Count; at++)
        {
            string index = (at + 1).ToString(CultureInfo.InvariantCulture);
            entries.Add(ZipEntrySpec.Text($"xl/worksheets/sheet{index}.xml", RenderWorksheet(sheets[at], formats: formats)));
            entries.Add(ZipEntrySpec.Text(
                $"xl/worksheets/_rels/sheet{index}.xml.rels",
                RenderWorksheetRels(index)));
            entries.Add(ZipEntrySpec.Text(
                $"xl/drawings/drawing{index}.xml",
                RenderDrawing(sheets[at])));
            entries.Add(ZipEntrySpec.Text(
                $"xl/drawings/_rels/drawing{index}.xml.rels",
                DrawingRels(sheets[at].Charts)));
        }

        // The series markup names the sheet it reads by placeholder, and this is where the sheet is
        // known. A chart whose references name no sheet of its workbook opens with #REF! data, and
        // desktop Excel ends itself while it exports one (measured at build 16.0.20625.20254).
        foreach (RenderSheet sheet in sheets)
        {
            foreach (ChartSpec chart in sheet.Charts)
            {
                string body = chart.Body.Replace(SheetPlaceholder, $"<c:f>{sheet.Name}!", StringComparison.Ordinal);
                entries.Add(ZipEntrySpec.Text(chart.PartName, Prologue + body));
            }
        }

        entries.Add(ZipEntrySpec.Text("xl/theme/theme1.xml", RenderTheme()));
        entries.Add(ZipEntrySpec.Text("xl/styles.xml", RenderStyles(formats)));
        return ZipBuilder.BuildStored(entries);
    }

    private static string RenderContentTypes(IReadOnlyList<RenderSheet> sheets)
    {
        var xml = new StringBuilder();
        xml.Append(Prologue);
        xml.Append(CultureInfo.InvariantCulture, $"""<Types xmlns="{OoxmlNamespaces.ContentTypes}">""");
        xml.Append(
            """<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>""");
        xml.Append("""<Default Extension="xml" ContentType="application/xml"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/xl/workbook.xml" ContentType="{MainPartContentTypes.Workbook}"/>""");

        for (int at = 1; at <= sheets.Count; at++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/xl/worksheets/sheet{at}.xml" ContentType="{SheetPartContentTypes.Worksheet}"/>""");
        }

        for (int at = 1; at <= sheets.Count; at++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/xl/drawings/drawing{at}.xml" ContentType="{DrawingContentType}"/>""");
        }

        foreach (ChartSpec chart in sheets.SelectMany(static sheet => sheet.Charts))
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Override PartName="/{chart.PartName}" ContentType="{ChartContentType}"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/xl/theme/theme1.xml" ContentType="{ThemeContentType}"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Override PartName="/xl/styles.xml" ContentType="{StylesContentType}"/>""");
        xml.Append("</Types>");
        return xml.ToString();
    }

    private static string RenderWorkbook(IReadOnlyList<RenderSheet> sheets, bool date1904)
    {
        var xml = new StringBuilder();
        xml.Append(Prologue);
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<workbook xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}">""");

        // CT_Workbook puts workbookPr ahead of sheets.
        if (date1904)
        {
            xml.Append("""<workbookPr date1904="1"/>""");
        }

        xml.Append("<sheets>");

        for (int at = 0; at < sheets.Count; at++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<sheet name="{sheets[at].Name}" sheetId="{at + 1}" r:id="rId{at + 1}"/>""");
        }

        xml.Append("</sheets></workbook>");
        return xml.ToString();
    }

    /// <summary>
    /// One relationship per worksheet in sheet order, then the theme, then the style table — the
    /// order Excel writes them, and the order <see cref="RenderWorkbook"/>'s <c>@r:id</c> names.
    /// </summary>
    private static string RenderWorkbookRels(int sheets)
    {
        var xml = new StringBuilder();
        xml.Append(Prologue);
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Relationships xmlns="{OoxmlNamespaces.PackageRelationships}">""");

        for (int at = 1; at <= sheets; at++)
        {
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<Relationship Id="rId{at}" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/worksheet" Target="worksheets/sheet{at}.xml"/>""");
        }

        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Relationship Id="rId{sheets + 1}" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/theme" Target="theme/theme1.xml"/>""");
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<Relationship Id="rId{sheets + 2}" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/styles" Target="styles.xml"/>""");
        xml.Append("</Relationships>");
        return xml.ToString();
    }

    private static string RenderWorksheetRels(string index) => string.Create(
        CultureInfo.InvariantCulture,
        $"""{Prologue}<Relationships xmlns="{OoxmlNamespaces.PackageRelationships}"><Relationship Id="rId1" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/drawing" Target="../drawings/drawing{index}.xml"/></Relationships>""");

    /// <summary>
    /// One worksheet: its grid, then the <c>drawing</c> relationship last — <c>CT_Worksheet</c>'s own
    /// sequence, which desktop Excel checks and this engine's forward reader does not.
    /// </summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="drawing">
    /// Whether the sheet states its <c>drawing</c>. Every worksheet here does but one: the data sheet
    /// of <c>CHT/chartsheet-chart</c>, whose chart lives on the chartsheet beside it and which
    /// therefore has no drawing part and no <c>.rels</c> to name one.
    /// </param>
    /// <param name="formats">The number formats of the workbook, as <see cref="RenderStyles"/> wrote them.</param>
    private static string RenderWorksheet(RenderSheet sheet, bool drawing = true, IReadOnlyList<string>? formats = null)
    {
        var xml = new StringBuilder();
        xml.Append(Prologue);
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<worksheet xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}">""");

        int columns = sheet.Rows.Count == 0 ? 1 : sheet.Rows.Max(static row => row.Count);
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<dimension ref="A1:{ColumnName(Math.Max(columns, 1))}{Math.Max(sheet.Rows.Count, 1)}"/>""");
        xml.Append("""<sheetViews><sheetView workbookViewId="0"/></sheetViews>""");
        xml.Append("<sheetData>");

        for (int row = 0; row < sheet.Rows.Count; row++)
        {
            xml.Append(CultureInfo.InvariantCulture, $"""<row r="{row + 1}">""");
            for (int column = 0; column < sheet.Rows[row].Count; column++)
            {
                string reference = ColumnName(column + 1) + (row + 1).ToString(CultureInfo.InvariantCulture);
                RenderCell cell = sheet.Rows[row][column];
                string style = cell.Format is { } format ? $" s=\"{(formats ?? []).TakeWhile(one => one != format).Count() + 1}\"" : string.Empty;
                if (cell.Formula is { } formula)
                {
                    xml.Append(
                        CultureInfo.InvariantCulture,
                        $"""<c r="{reference}"><f>{formula}</f></c>""");
                }
                else if (cell.Text is { } text)
                {
                    xml.Append(
                        CultureInfo.InvariantCulture,
                        $"""<c r="{reference}" t="inlineStr"><is><t>{text}</t></is></c>""");
                }
                else if (cell.Number is { } number)
                {
                    xml.Append(
                        CultureInfo.InvariantCulture,
                        $"""<c r="{reference}"{style}><v>{Number(number)}</v></c>""");
                }
                else if (cell.Error is { } error)
                {
                    xml.Append(
                        CultureInfo.InvariantCulture,
                        $"""<c r="{reference}" t="e"><v>{error}</v></c>""");
                }
            }

            xml.Append("</row>");
        }

        xml.Append("</sheetData>");
        if (drawing)
        {
            xml.Append("""<drawing r:id="rId1"/>""");
        }

        xml.Append("</worksheet>");
        return xml.ToString();
    }

    /// <summary>
    /// One <c>twoCellAnchor</c> per chart, stacked below the sheet's grid so that a Letter page holds
    /// each frame whole.
    /// </summary>
    private static string RenderDrawing(RenderSheet sheet)
    {
        var xml = new StringBuilder();
        xml.Append(Prologue);
        xml.Append(
            CultureInfo.InvariantCulture,
            $"""<xdr:wsDr xmlns:xdr="{SpreadsheetDrawingNamespace}" xmlns:a="{OoxmlNamespaces.DrawingMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}">""");

        int first = sheet.FrameTopRow ?? sheet.Rows.Count + FrameGapRows;
        for (int index = 0; index < sheet.Charts.Count; index++)
        {
            int top = first + (index * (sheet.FrameRows + FrameGapRows));
            xml.Append("<xdr:twoCellAnchor>");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:from><xdr:col>{sheet.FrameColumn}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{top}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:to><xdr:col>{sheet.FrameColumn + FrameColumns}</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{top + sheet.FrameRows}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>""");
            xml.Append("""<xdr:graphicFrame macro="">""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<xdr:nvGraphicFramePr><xdr:cNvPr id="{index + 2}" name="{sheet.Charts[index].FrameName}"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>""");
            xml.Append("""<xdr:xfrm><a:off x="0" y="0"/><a:ext cx="0" cy="0"/></xdr:xfrm>""");
            xml.Append(
                CultureInfo.InvariantCulture,
                $"""<a:graphic><a:graphicData uri="{ChartNamespace}"><c:chart xmlns:c="{ChartNamespace}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}" r:id="{ChartRelationshipId(index)}"/></a:graphicData></a:graphic>""");
            xml.Append("</xdr:graphicFrame><xdr:clientData/></xdr:twoCellAnchor>");
        }

        xml.Append("</xdr:wsDr>");
        return xml.ToString();
    }

    /// <summary>
    /// The style table, deliberately minimal: a number format is all that a cell of a render fixture may have.
    /// Calibri 11 so the Normal face is the one every other fixture resolves (FS-06 §3).
    /// </summary>
    /// <param name="formats">The number formats of the cells, each a style of its own after the first.</param>
    private static string RenderStyles(IReadOnlyList<string>? formats = null) =>
        Prologue
        + $"""<styleSheet xmlns="{OoxmlNamespaces.SpreadsheetMl}">"""
        + (formats is { Count: > 0 }
            ? $"<numFmts count=\"{formats.Count}\">"
                + string.Concat(formats.Select(static (code, at) => $"""<numFmt numFmtId="{164 + at}" formatCode="{System.Security.SecurityElement.Escape(code)}"/>"""))
                + "</numFmts>"
            : string.Empty)
        + """<fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/><scheme val="minor"/></font></fonts>"""
        + """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>"""
        + """<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>"""
        + """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>"""
        + $"""<cellXfs count="{(formats?.Count ?? 0) + 1}"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>"""
        + string.Concat((formats ?? []).Select(static (_, at) => $"""<xf numFmtId="{164 + at}" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>"""))
        + "</cellXfs>"
        + """<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>"""
        + """<dxfs count="0"/><tableStyles count="0"/>"""
        + "</styleSheet>";

    /// <summary>
    /// <c>xl/theme/theme1.xml</c> — <c>STY/theme-sysclr-no-lastclr</c>'s shape with six explicit
    /// accents. See this file's type remarks for why the shape is copied and the colours are not.
    /// </summary>
    internal static string RenderTheme() =>
        Prologue
        + $"""<a:theme xmlns:a="{OoxmlNamespaces.DrawingMl}" name="ChartTheme"><a:themeElements>"""
        + """<a:clrScheme name="ChartScheme"><a:dk1><a:sysClr val="windowText"/></a:dk1>"""
        + """<a:lt1><a:sysClr val="window"/></a:lt1><a:dk2><a:srgbClr val="44546A"/></a:dk2>"""
        + """<a:lt2><a:srgbClr val="E7E6E6"/></a:lt2>"""
        + """<a:accent1><a:srgbClr val="4472C4"/></a:accent1>"""
        + """<a:accent2><a:srgbClr val="ED7D31"/></a:accent2>"""
        + """<a:accent3><a:srgbClr val="A5A5A5"/></a:accent3>"""
        + """<a:accent4><a:srgbClr val="FFC000"/></a:accent4>"""
        + """<a:accent5><a:srgbClr val="5B9BD5"/></a:accent5>"""
        + """<a:accent6><a:srgbClr val="70AD47"/></a:accent6>"""
        + """<a:hlink><a:srgbClr val="0563C1"/></a:hlink>"""
        + """<a:folHlink><a:srgbClr val="954F72"/></a:folHlink></a:clrScheme>"""
        + """<a:fontScheme name="ChartFonts"><a:majorFont><a:latin typeface="Calibri Light"/>"""
        + """<a:ea typeface=""/><a:cs typeface=""/></a:majorFont>"""
        + """<a:minorFont><a:latin typeface="Calibri"/><a:ea typeface=""/><a:cs typeface=""/></a:minorFont>"""
        + """</a:fontScheme><a:fmtScheme name="ChartFmt"><a:fillStyleLst>"""
        + """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>"""
        + """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>"""
        + """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:fillStyleLst><a:lnStyleLst>"""
        + """<a:ln w="6350" cap="flat" cmpd="sng" algn="ctr"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:prstDash val="solid"/></a:ln>"""
        + """<a:ln w="6350" cap="flat" cmpd="sng" algn="ctr"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:prstDash val="solid"/></a:ln>"""
        + """<a:ln w="6350" cap="flat" cmpd="sng" algn="ctr"><a:solidFill><a:schemeClr val="phClr"/></a:solidFill><a:prstDash val="solid"/></a:ln>"""
        + """</a:lnStyleLst><a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle>"""
        + """<a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle>"""
        + """</a:effectStyleLst><a:bgFillStyleLst>"""
        + """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>"""
        + """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill>"""
        + """<a:solidFill><a:schemeClr val="phClr"/></a:solidFill></a:bgFillStyleLst></a:fmtScheme>"""
        + """</a:themeElements><a:objectDefaults/><a:extraClrSchemeLst/></a:theme>""";

    /// <summary>A number as OOXML writes one: round-trippable, invariant, never in exponent form.</summary>
    internal static string Number(double value) =>
        value.ToString("0.###############", CultureInfo.InvariantCulture);

    /// <summary>The A1 letters of a 1-based column index.</summary>
    private static string ColumnName(int index1)
    {
        var letters = new StringBuilder();
        int remaining = index1;
        while (remaining > 0)
        {
            int digit = (remaining - 1) % 26;
            letters.Insert(0, (char)('A' + digit));
            remaining = (remaining - 1 - digit) / 26;
        }

        return letters.ToString();
    }
}
