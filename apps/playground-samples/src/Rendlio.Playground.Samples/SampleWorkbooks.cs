using System.Globalization;
using System.Text;

namespace Rendlio.Playground.Samples;

/// <summary>
/// The recipe for the public sample workbooks — the executable half of
/// <c>apps/playground-samples/fixtures/README.md</c>.
/// </summary>
/// <remarks>
/// <para><b>Every one of these is ours.</b> Authored here, from a fixed recipe, with no clock, no
/// random source and no capture from a real Excel install: no third-party document, no corpus file
/// (the corpus is not redistributable and lives outside this repository, FS-13), and nothing that
/// could not be published to a public-read container. That is a licensing constraint on the gallery
/// as much as a testing one.</para>
/// <para><b>Minimal SpreadsheetML, but genuinely valid.</b> Each package carries the parts a
/// workbook must have — <c>[Content_Types].xml</c>, the package relationships, the workbook, its
/// relationships, the sheet, the styles and the shared strings — plus, for the chart sample, a real
/// DrawingML chart part reached through a drawing. <c>docProps</c> is deliberately absent: Excel
/// writes it, nothing requires it, and its <c>dcterms:created</c> would be a clock in a fixture
/// whose whole value is that it does not change.</para>
/// <para><b>Titles are claims, so the workbooks make them true.</b> "Invoice (3 pages)" is fixed by
/// two manual row breaks rather than by hoping a renderer's row-height arithmetic lands on three;
/// "Wide timesheet" is fourteen columns and a landscape <c>pageSetup</c>; "Budget with charts"
/// carries a chart part, not a picture of one.</para>
/// </remarks>
internal static class SampleWorkbooks
{
    private const string SpreadsheetMl = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string OfficeRelationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string ContentTypesNamespace = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string SpreadsheetDrawing = "http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing";
    private const string ChartNamespace = "http://schemas.openxmlformats.org/drawingml/2006/chart";

    /// <summary>Builds every sample workbook.</summary>
    /// <returns>File name to bytes, in <see cref="SampleSet.All"/> order.</returns>
    internal static IReadOnlyList<(string FileName, byte[] Content)> BuildAll() =>
        [
            ("invoice-3p.xlsx", Invoice()),
            ("budget-charts.xlsx", Budget()),
            ("timesheet-wide.xlsx", Timesheet()),
        ];

    /// <summary>
    /// A three-page invoice: a header block, forty line items and a totals block, with manual page
    /// breaks after rows 20 and 40.
    /// </summary>
    private static byte[] Invoice()
    {
        const int firstItemRow = 8;
        const int itemCount = 40;
        int totalsRow = firstItemRow + itemCount + 1;

        var strings = new SharedStrings();
        var sheet = new SheetBuilder(5);

        sheet.Text(1, "A", strings, "Rendlio Sheets — sample invoice", bold: true);
        sheet.Text(2, "A", strings, "Northwind Stationery Ltd");
        sheet.Text(3, "A", strings, "Invoice INV-2026-0148");
        sheet.Text(4, "A", strings, "Terms: net 30");

        sheet.Text(6, "A", strings, "Item", bold: true);
        sheet.Text(6, "B", strings, "Description", bold: true);
        sheet.Text(6, "C", strings, "Qty", bold: true);
        sheet.Text(6, "D", strings, "Unit price", bold: true);
        sheet.Text(6, "E", strings, "Amount", bold: true);

        decimal total = 0m;
        for (int index = 0; index < itemCount; index++)
        {
            int row = firstItemRow + index;
            int quantity = 1 + (index % 7);
            decimal unit = 12.50m + (index * 0.75m);
            decimal amount = quantity * unit;
            total += amount;

            sheet.Text(row, "A", strings, "SKU-" + (1000 + index).ToString(CultureInfo.InvariantCulture));
            sheet.Text(row, "B", strings, Descriptions[index % Descriptions.Length]);
            sheet.Number(row, "C", quantity);
            sheet.Money(row, "D", unit);
            sheet.Money(row, "E", amount);
        }

        sheet.Text(totalsRow, "D", strings, "Total", bold: true);
        sheet.Formula(
            totalsRow,
            "E",
            $"SUM(E{firstItemRow.ToString(CultureInfo.InvariantCulture)}:E{(firstItemRow + itemCount - 1).ToString(CultureInfo.InvariantCulture)})",
            total);

        string body = Worksheet(
            sheet,
            dimension: "A1:E" + totalsRow.ToString(CultureInfo.InvariantCulture),
            columns:
                "<cols><col min=\"1\" max=\"1\" width=\"12\" customWidth=\"1\"/>"
                + "<col min=\"2\" max=\"2\" width=\"38\" customWidth=\"1\"/>"
                + "<col min=\"3\" max=\"5\" width=\"14\" customWidth=\"1\"/></cols>",
            pageSetup: "<pageSetup paperSize=\"9\" orientation=\"portrait\"/>",
            // Two manual breaks, so the page count is a property of the workbook rather than of one
            // renderer's row-height arithmetic. max="16383" is the last column index, which is how
            // a full-width row break is spelled.
            rowBreaks:
                "<rowBreaks count=\"2\" manualBreakCount=\"2\">"
                + "<brk id=\"20\" max=\"16383\" man=\"1\"/>"
                + "<brk id=\"40\" max=\"16383\" man=\"1\"/></rowBreaks>");

        return Workbook("Invoice", body, strings, chart: null);
    }

    /// <summary>A departmental budget with a clustered column chart over planned and actual spend.</summary>
    private static byte[] Budget()
    {
        const int firstRow = 4;

        var strings = new SharedStrings();
        var sheet = new SheetBuilder(3);

        sheet.Text(1, "A", strings, "Rendlio Sheets — sample budget", bold: true);
        sheet.Text(3, "A", strings, "Department", bold: true);
        sheet.Text(3, "B", strings, "Planned", bold: true);
        sheet.Text(3, "C", strings, "Actual", bold: true);

        decimal planned = 0m;
        decimal actual = 0m;
        for (int index = 0; index < Departments.Length; index++)
        {
            int row = firstRow + index;
            sheet.Text(row, "A", strings, Departments[index]);
            sheet.Money(row, "B", PlannedSpend[index]);
            sheet.Money(row, "C", ActualSpend[index]);
            planned += PlannedSpend[index];
            actual += ActualSpend[index];
        }

        int totals = firstRow + Departments.Length;
        int last = totals - 1;
        sheet.Text(totals, "A", strings, "Total", bold: true);
        sheet.Formula(totals, "B", Range("B", firstRow, last), planned);
        sheet.Formula(totals, "C", Range("C", firstRow, last), actual);

        string body = Worksheet(
            sheet,
            dimension: "A1:C" + totals.ToString(CultureInfo.InvariantCulture),
            columns:
                "<cols><col min=\"1\" max=\"1\" width=\"26\" customWidth=\"1\"/>"
                + "<col min=\"2\" max=\"3\" width=\"16\" customWidth=\"1\"/></cols>",
            pageSetup: "<pageSetup paperSize=\"9\" orientation=\"portrait\"/>",
            rowBreaks: string.Empty,
            drawing: "<drawing r:id=\"rId1\"/>");

        return Workbook("Budget", body, strings, chart: Chart("Budget", firstRow, last));
    }

    /// <summary>A landscape timesheet fourteen columns across, fitted to one page wide.</summary>
    private static byte[] Timesheet()
    {
        const int firstRow = 4;
        const int peopleCount = 22;

        var strings = new SharedStrings();
        var sheet = new SheetBuilder(14);

        sheet.Text(1, "A", strings, "Rendlio Sheets — sample timesheet", bold: true);

        string[] headers =
        [
            "Team member", "Role", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun",
            "Billable", "Internal", "Leave", "Overtime", "Total",
        ];
        for (int column = 0; column < headers.Length; column++)
        {
            sheet.Text(3, Column(column), strings, headers[column], bold: true);
        }

        for (int index = 0; index < peopleCount; index++)
        {
            int row = firstRow + index;
            sheet.Text(row, "A", strings, People[index % People.Length] + " " + (index + 1).ToString(CultureInfo.InvariantCulture));
            sheet.Text(row, "B", strings, Roles[index % Roles.Length]);

            decimal week = 0m;
            for (int day = 0; day < 7; day++)
            {
                decimal hours = ((index + day) % 9) * 0.5m;
                week += hours;
                sheet.Money(row, Column(2 + day), hours);
            }

            decimal billable = decimal.Round(week * 0.8m, 2, MidpointRounding.ToEven);
            decimal internalHours = decimal.Round(week - billable, 2, MidpointRounding.ToEven);
            decimal leave = (index % 5) * 1.5m;
            decimal overtime = week > 30m ? week - 30m : 0m;

            sheet.Money(row, "J", billable);
            sheet.Money(row, "K", internalHours);
            sheet.Money(row, "L", leave);
            sheet.Money(row, "M", overtime);
            sheet.Money(row, "N", week + leave + overtime);
        }

        int lastRow = firstRow + peopleCount - 1;
        string body = Worksheet(
            sheet,
            dimension: "A1:N" + lastRow.ToString(CultureInfo.InvariantCulture),
            columns:
                "<cols><col min=\"1\" max=\"1\" width=\"22\" customWidth=\"1\"/>"
                + "<col min=\"2\" max=\"2\" width=\"18\" customWidth=\"1\"/>"
                + "<col min=\"3\" max=\"14\" width=\"11\" customWidth=\"1\"/></cols>",
            pageSetup:
                "<pageSetup paperSize=\"9\" orientation=\"landscape\" fitToWidth=\"1\" fitToHeight=\"0\"/>",
            rowBreaks: string.Empty,
            fitToPage: true);

        return Workbook("Timesheet", body, strings, chart: null);
    }

    /// <summary>The line-item descriptions the invoice cycles through.</summary>
    private static readonly string[] Descriptions =
    [
        "A5 notebook, ruled, 96 pages",
        "Ballpoint pen, blue, box of 12",
        "Manila folder, foolscap, box of 50",
        "Sticky notes, 76 x 76 mm, pack of 6",
        "Copier paper, A4 80 gsm, ream",
        "Highlighter, assorted, pack of 4",
        "Lever-arch file, 75 mm, black",
    ];

    /// <summary>The budget's row labels.</summary>
    private static readonly string[] Departments =
        ["Engineering", "Design", "Support", "Marketing", "Operations", "Research"];

    /// <summary>The budget's planned column.</summary>
    private static readonly decimal[] PlannedSpend =
        [184_000m, 62_500m, 48_250m, 73_000m, 39_750m, 96_400m];

    /// <summary>The budget's actual column.</summary>
    private static readonly decimal[] ActualSpend =
        [176_320m, 68_900m, 45_100m, 81_640m, 37_020m, 91_875m];

    /// <summary>The timesheet's name column.</summary>
    private static readonly string[] People =
        ["Alex Kerr", "Bea Nolan", "Cai Fischer", "Dana Ruiz", "Emil Sato", "Fay Okonjo"];

    /// <summary>The timesheet's role column.</summary>
    private static readonly string[] Roles =
        ["Engineer", "Designer", "Analyst", "Support", "Operations"];

    /// <summary>A <c>SUM</c> over one column.</summary>
    private static string Range(string column, int first, int last) =>
        $"SUM({column}{first.ToString(CultureInfo.InvariantCulture)}:{column}{last.ToString(CultureInfo.InvariantCulture)})";

    /// <summary>The column letter for a zero-based index, A to Z.</summary>
    private static string Column(int index) => ((char)('A' + index)).ToString();

    /// <summary>
    /// Assembles one package: the same seven parts every time, plus the three chart parts when a
    /// chart was built.
    /// </summary>
    private static byte[] Workbook(string sheetName, string worksheet, SharedStrings strings, string? chart)
    {
        var package = new XlsxPackage();

        StringBuilder overrides = new StringBuilder()
            .Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>")
            .Append("<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>")
            .Append("<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>")
            .Append("<Override PartName=\"/xl/sharedStrings.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml\"/>");

        if (chart is not null)
        {
            overrides
                .Append("<Override PartName=\"/xl/drawings/drawing1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.drawing+xml\"/>")
                .Append("<Override PartName=\"/xl/charts/chart1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.drawingml.chart+xml\"/>");
        }

        package.Add(
            "[Content_Types].xml",
            $"<Types xmlns=\"{ContentTypesNamespace}\">"
            + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
            + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
            + overrides
            + "</Types>");

        package.Add(
            "_rels/.rels",
            $"<Relationships xmlns=\"{PackageRelationships}\">"
            + $"<Relationship Id=\"rId1\" Type=\"{OfficeRelationships}/officeDocument\" Target=\"xl/workbook.xml\"/>"
            + "</Relationships>");

        package.Add(
            "xl/workbook.xml",
            $"<workbook xmlns=\"{SpreadsheetMl}\" xmlns:r=\"{OfficeRelationships}\">"
            + $"<sheets><sheet name=\"{XlsxPackage.Escape(sheetName)}\" sheetId=\"1\" r:id=\"rId1\"/></sheets>"
            + "<calcPr calcId=\"0\" fullCalcOnLoad=\"0\"/>"
            + "</workbook>");

        package.Add(
            "xl/_rels/workbook.xml.rels",
            $"<Relationships xmlns=\"{PackageRelationships}\">"
            + $"<Relationship Id=\"rId1\" Type=\"{OfficeRelationships}/worksheet\" Target=\"worksheets/sheet1.xml\"/>"
            + $"<Relationship Id=\"rId2\" Type=\"{OfficeRelationships}/styles\" Target=\"styles.xml\"/>"
            + $"<Relationship Id=\"rId3\" Type=\"{OfficeRelationships}/sharedStrings\" Target=\"sharedStrings.xml\"/>"
            + "</Relationships>");

        package.Add("xl/worksheets/sheet1.xml", worksheet);

        if (chart is not null)
        {
            package.Add(
                "xl/worksheets/_rels/sheet1.xml.rels",
                $"<Relationships xmlns=\"{PackageRelationships}\">"
                + $"<Relationship Id=\"rId1\" Type=\"{OfficeRelationships}/drawing\" Target=\"../drawings/drawing1.xml\"/>"
                + "</Relationships>");

            package.Add("xl/drawings/drawing1.xml", Drawing());

            package.Add(
                "xl/drawings/_rels/drawing1.xml.rels",
                $"<Relationships xmlns=\"{PackageRelationships}\">"
                + $"<Relationship Id=\"rId1\" Type=\"{OfficeRelationships}/chart\" Target=\"../charts/chart1.xml\"/>"
                + "</Relationships>");

            package.Add("xl/charts/chart1.xml", chart);
        }

        package.Add("xl/styles.xml", Styles());
        package.Add("xl/sharedStrings.xml", strings.ToXml());

        return package.ToBytes();
    }

    /// <summary>
    /// The worksheet part. The child order is CT_Worksheet's own and is not negotiable: a reader
    /// that validates against the schema rejects a sheet whose <c>pageSetup</c> precedes its
    /// <c>sheetData</c>, and <c>rowBreaks</c> follows <c>pageSetup</c> rather than preceding it.
    /// </summary>
    private static string Worksheet(
        SheetBuilder sheet,
        string dimension,
        string columns,
        string pageSetup,
        string rowBreaks,
        string drawing = "",
        bool fitToPage = false)
    {
        string sheetProperties = fitToPage
            ? "<sheetPr><pageSetUpPr fitToPage=\"1\"/></sheetPr>"
            : string.Empty;

        return $"<worksheet xmlns=\"{SpreadsheetMl}\" xmlns:r=\"{OfficeRelationships}\">"
            + sheetProperties
            + $"<dimension ref=\"{dimension}\"/>"
            + "<sheetViews><sheetView workbookViewId=\"0\"/></sheetViews>"
            + "<sheetFormatPr defaultRowHeight=\"15\"/>"
            + columns
            + sheet.ToXml()
            + "<pageMargins left=\"0.7\" right=\"0.7\" top=\"0.75\" bottom=\"0.75\" header=\"0.3\" footer=\"0.3\"/>"
            + pageSetup
            + rowBreaks
            + drawing
            + "</worksheet>";
    }

    /// <summary>The drawing that anchors the chart onto the budget sheet.</summary>
    private static string Drawing() =>
        $"<xdr:wsDr xmlns:xdr=\"{SpreadsheetDrawing}\" xmlns:a=\"{DrawingMl}\">"
        + "<xdr:twoCellAnchor>"
        + "<xdr:from><xdr:col>0</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>12</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>"
        + "<xdr:to><xdr:col>6</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>32</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>"
        + "<xdr:graphicFrame macro=\"\">"
        + "<xdr:nvGraphicFramePr><xdr:cNvPr id=\"2\" name=\"Planned vs actual\"/><xdr:cNvGraphicFramePr/></xdr:nvGraphicFramePr>"
        + "<xdr:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/></xdr:xfrm>"
        + $"<a:graphic><a:graphicData uri=\"{ChartNamespace}\">"
        + $"<c:chart xmlns:c=\"{ChartNamespace}\" xmlns:r=\"{OfficeRelationships}\" r:id=\"rId1\"/>"
        + "</a:graphicData></a:graphic>"
        + "</xdr:graphicFrame>"
        + "<xdr:clientData/>"
        + "</xdr:twoCellAnchor>"
        + "</xdr:wsDr>";

    /// <summary>
    /// The chart part: a clustered column chart with two series, each carrying the cache a reader
    /// uses when it does not recalculate (FS-11 makes <c>off</c> the default).
    /// </summary>
    private static string Chart(string sheetName, int firstRow, int lastRow)
    {
        const string categoryAxis = "111111111";
        const string valueAxis = "222222222";

        return $"<c:chartSpace xmlns:c=\"{ChartNamespace}\" xmlns:a=\"{DrawingMl}\" xmlns:r=\"{OfficeRelationships}\">"
            + "<c:chart>"
            + "<c:title><c:tx><c:rich><a:bodyPr/><a:lstStyle/>"
            + "<a:p><a:r><a:t>Planned vs actual</a:t></a:r></a:p>"
            + "</c:rich></c:tx><c:overlay val=\"0\"/></c:title>"
            + "<c:autoTitleDeleted val=\"0\"/>"
            + "<c:plotArea><c:layout/>"
            + "<c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:varyColors val=\"0\"/>"
            + Series(0, sheetName, "B", "Planned", PlannedSpend, firstRow, lastRow)
            + Series(1, sheetName, "C", "Actual", ActualSpend, firstRow, lastRow)
            + $"<c:axId val=\"{categoryAxis}\"/><c:axId val=\"{valueAxis}\"/>"
            + "</c:barChart>"
            + $"<c:catAx><c:axId val=\"{categoryAxis}\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling>"
            + $"<c:delete val=\"0\"/><c:axPos val=\"b\"/><c:crossAx val=\"{valueAxis}\"/></c:catAx>"
            + $"<c:valAx><c:axId val=\"{valueAxis}\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling>"
            + $"<c:delete val=\"0\"/><c:axPos val=\"l\"/><c:crossAx val=\"{categoryAxis}\"/></c:valAx>"
            + "</c:plotArea>"
            + "<c:legend><c:legendPos val=\"b\"/><c:overlay val=\"0\"/></c:legend>"
            + "<c:plotVisOnly val=\"1\"/><c:dispBlanksAs val=\"gap\"/>"
            + "</c:chart></c:chartSpace>";
    }

    /// <summary>One chart series, with its category and value caches.</summary>
    private static string Series(
        int index,
        string sheetName,
        string column,
        string name,
        decimal[] values,
        int firstRow,
        int lastRow)
    {
        var categories = new StringBuilder();
        var numbers = new StringBuilder();
        for (int row = 0; row < Departments.Length; row++)
        {
            string position = row.ToString(CultureInfo.InvariantCulture);
            categories.Append($"<c:pt idx=\"{position}\"><c:v>{XlsxPackage.Escape(Departments[row])}</c:v></c:pt>");
            numbers.Append($"<c:pt idx=\"{position}\"><c:v>{values[row].ToString(CultureInfo.InvariantCulture)}</c:v></c:pt>");
        }

        string count = Departments.Length.ToString(CultureInfo.InvariantCulture);
        string first = firstRow.ToString(CultureInfo.InvariantCulture);
        string last = lastRow.ToString(CultureInfo.InvariantCulture);
        string position2 = index.ToString(CultureInfo.InvariantCulture);
        string headerRow = (firstRow - 1).ToString(CultureInfo.InvariantCulture);

        return $"<c:ser><c:idx val=\"{position2}\"/><c:order val=\"{position2}\"/>"
            + $"<c:tx><c:strRef><c:f>{sheetName}!${column}${headerRow}</c:f>"
            + $"<c:strCache><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>{name}</c:v></c:pt></c:strCache></c:strRef></c:tx>"
            + $"<c:cat><c:strRef><c:f>{sheetName}!$A${first}:$A${last}</c:f>"
            + $"<c:strCache><c:ptCount val=\"{count}\"/>{categories}</c:strCache></c:strRef></c:cat>"
            + $"<c:val><c:numRef><c:f>{sheetName}!${column}${first}:${column}${last}</c:f>"
            + $"<c:numCache><c:formatCode>General</c:formatCode><c:ptCount val=\"{count}\"/>{numbers}</c:numCache></c:numRef></c:val>"
            + "</c:ser>";
    }

    /// <summary>
    /// The styles part. Three cell formats: default, bold, and the built-in <c>#,##0.00</c> money
    /// format (<c>numFmtId</c> 4), which is why no <c>numFmts</c> element is needed.
    /// </summary>
    private static string Styles() =>
        $"<styleSheet xmlns=\"{SpreadsheetMl}\">"
        + "<fonts count=\"2\">"
        + "<font><sz val=\"11\"/><name val=\"Calibri\"/><family val=\"2\"/></font>"
        + "<font><b/><sz val=\"11\"/><name val=\"Calibri\"/><family val=\"2\"/></font>"
        + "</fonts>"
        + "<fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill>"
        + "<fill><patternFill patternType=\"gray125\"/></fill></fills>"
        + "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>"
        + "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>"
        + "<cellXfs count=\"3\">"
        + "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>"
        + "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/>"
        + "<xf numFmtId=\"4\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyNumberFormat=\"1\"/>"
        + "</cellXfs>"
        + "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>"
        + "</styleSheet>";

    /// <summary>The shared-string table, built in first-use order.</summary>
    private sealed class SharedStrings
    {
        private readonly List<string> _values = [];
        private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);

        /// <summary>
        /// How many cells reference this table — ECMA-376's <c>count</c>, which is the number of
        /// string-cell REFERENCES and not the number of <c>si</c> entries. That second number is
        /// <c>uniqueCount</c>, and writing one value into both attributes is the easy mistake: the
        /// two coincide only when every string is used exactly once, which is true of no real
        /// workbook and was not true of these.
        /// </summary>
        private int _references;

        /// <summary>The index of a string, adding it on first use.</summary>
        internal int IndexOf(string value)
        {
            _references++;

            if (_index.TryGetValue(value, out int existing))
            {
                return existing;
            }

            _index[value] = _values.Count;
            _values.Add(value);
            return _values.Count - 1;
        }

        /// <summary>The <c>sharedStrings.xml</c> part.</summary>
        internal string ToXml()
        {
            var body = new StringBuilder();
            foreach (string value in _values)
            {
                // xml:space="preserve" because a description could end in a space and a reader is
                // otherwise free to trim it.
                body.Append($"<si><t xml:space=\"preserve\">{XlsxPackage.Escape(value)}</t></si>");
            }

            string references = _references.ToString(CultureInfo.InvariantCulture);
            string unique = _values.Count.ToString(CultureInfo.InvariantCulture);
            return $"<sst xmlns=\"{SpreadsheetMl}\" count=\"{references}\" uniqueCount=\"{unique}\">{body}</sst>";
        }
    }

    /// <summary>Accumulates cells and emits <c>sheetData</c> in row order.</summary>
    private sealed class SheetBuilder(int columnCount)
    {
        private readonly SortedDictionary<int, SortedDictionary<int, string>> _rows = [];

        /// <summary>A shared-string cell.</summary>
        internal void Text(int row, string column, SharedStrings strings, string value, bool bold = false)
        {
            string index = strings.IndexOf(value).ToString(CultureInfo.InvariantCulture);
            Cell(row, column, bold ? " s=\"1\"" : string.Empty, " t=\"s\"", $"<v>{index}</v>");
        }

        /// <summary>A plain numeric cell.</summary>
        internal void Number(int row, string column, int value) =>
            Cell(row, column, string.Empty, string.Empty, $"<v>{value.ToString(CultureInfo.InvariantCulture)}</v>");

        /// <summary>A numeric cell carrying the built-in <c>#,##0.00</c> format.</summary>
        internal void Money(int row, string column, decimal value) =>
            Cell(row, column, " s=\"2\"", string.Empty, $"<v>{value.ToString(CultureInfo.InvariantCulture)}</v>");

        /// <summary>A formula cell and its cached result.</summary>
        internal void Formula(int row, string column, string formula, decimal cached) =>
            Cell(
                row,
                column,
                " s=\"2\"",
                string.Empty,
                $"<f>{XlsxPackage.Escape(formula)}</f><v>{cached.ToString(CultureInfo.InvariantCulture)}</v>");

        /// <summary>The <c>sheetData</c> element.</summary>
        internal string ToXml()
        {
            var body = new StringBuilder("<sheetData>");
            foreach ((int number, SortedDictionary<int, string> cells) in _rows)
            {
                body.Append(
                    $"<row r=\"{number.ToString(CultureInfo.InvariantCulture)}\" spans=\"1:{columnCount.ToString(CultureInfo.InvariantCulture)}\">");
                foreach (string cell in cells.Values)
                {
                    body.Append(cell);
                }

                body.Append("</row>");
            }

            return body.Append("</sheetData>").ToString();
        }

        private void Cell(int row, string column, string style, string type, string content)
        {
            if (!_rows.TryGetValue(row, out SortedDictionary<int, string>? cells))
            {
                cells = [];
                _rows[row] = cells;
            }

            string reference = column + row.ToString(CultureInfo.InvariantCulture);
            cells[column[0] - 'A'] = $"<c r=\"{reference}\"{style}{type}>{content}</c>";
        }
    }
}
