using System.Globalization;
using System.Security;
using System.Text;
using Rendlio.Harness;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/show-zeros</c> — FS-03 §10's one flag of a view that a page follows: a sheet that
/// states <c>showZeros="0"</c>, and its twin that does not.
/// </summary>
/// <remarks>
/// <see cref="Cases"/> holds what Excel 16.0.20625 shows on the first sheet, read as <c>Range.Text</c> and
/// printed. The workbook is written from the same table, only when <c>RENDLIO_WRITE_FIXTURES=1</c>.
/// </remarks>
public sealed class ShowZerosFixtureTests
{
    private const string Fixture = "LAY/show-zeros";

    private const string HidesZeros = "Without";

    private const string ShowsZeros = "With";

    /// <summary>One cell a row: its <c>@t</c>, its value, its format code, and what Excel shows.</summary>
    private static readonly (string Type, string Value, string Code, string Shown)[] Cases =
    [
        ("n", "0", "General", ""),
        ("n", "0", "0.00", ""),
        ("n", "0", "0%", ""),
        ("n", "0", "m/d/yyyy", ""),
        ("n", "0", "h:mm", ""),
        ("n", "0", "\"x\"0", ""),
        ("n", "0", "\"lit\"", ""),
        ("n", "0", "@", ""),
        ("n", "0", "# ?/?", ""),
        ("n", "0", "0.00E+00", ""),
        ("n", "0", "[Red]0", ""),
        ("n", "-0", "0", ""),
        ("n", "0", "0;-0", ""),
        ("n", "0", "0;@", ""),
        ("n", "0", "[=0]\"nil\";0", ""),
        ("n", "0", "[>=0]\"pos\";\"neg\"", ""),

        // Three sections for numbers say what a zero looks like, and that is shown.
        ("n", "0", "0;-0;\"nil\"", "nil"),
        ("n", "0", "0;-0;0;@", "0"),
        ("n", "0", "0;-0;0.00", "0.00"),
        ("n", "0", "_(* #,##0.00_);_(* \\(#,##0.00\\);_(* \"-\"??_);_(@_)", "-"),
        ("n", "0", "[=0]\"nil\";0;0", "nil"),
        ("n", "0", "[>=100]\"big\";[<0]\"neg\";\"other\"", "other"),
        ("n", "0", "0;-0;;@", ""),

        // No section takes it: the cell is full of `#`, as on any sheet.
        ("n", "0", "[>5]0;[<-5]0", "#"),

        // What only looks like a zero stays.
        ("n", "0.4", "0", "0"),
        ("n", "-0.4", "0", "0"),
        ("n", "0.001", "0.00", "0.00"),
        ("n", "1E-300", "0.00", "0.00"),
        ("str", "0", "General", "0"),
        ("b", "0", "General", "FALSE"),
        ("n", "5", "0", "5"),
    ];

    [Fact]
    public void Rewrites_the_workbook_only_when_asked()
    {
        string path = RepoPaths.FixtureFile(Fixture, "input.xlsx");
        if (string.Equals(Environment.GetEnvironmentVariable("RENDLIO_WRITE_FIXTURES"), "1", StringComparison.Ordinal))
        {
            Directory.CreateDirectory(RepoPaths.Fixture(Fixture));
            File.WriteAllBytes(path, Workbook());
        }

        File.ReadAllBytes(path).ShouldBe(Workbook(), "the committed bytes are the generator's");
    }

    [Fact]
    public void Every_cell_shows_what_Excel_shows()
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(Fixture);
        Shown(parse, HidesZeros).ShouldBe([.. Cases.Select(static entry => entry.Shown)]);

        // The same cells on a sheet that states nothing: no zero is empty but the one its code hides.
        IReadOnlyList<string> twin = Shown(parse, ShowsZeros);
        twin.Count(static text => text.Length == 0).ShouldBe(1);
        twin[0].ShouldBe("0");
        twin[1].ShouldBe("0.00");
    }

    [Fact]
    public void The_pages_follow_the_flag()
    {
        DocumentIr document = LayoutEngineRun.Layout(Fixture).Result.Ir;
        document.Pages.Count.ShouldBe(2);

        OnPage(document.Pages[0]).ShouldBe(string.Concat(Cases.Select(static entry => entry.Shown).Where(static text => text != "#")));
        OnPage(document.Pages[1]).ShouldStartWith("00.000%");

        static string OnPage(IrPage page) => string.Concat(
            page.Ops.OfType<IrTextOp>().Select(static op => op.Unicode.Trim()).Where(static text => !text.StartsWith('#')));
    }

    private static IReadOnlyList<string> Shown(LayoutFixtureRunResult parse, string name)
    {
        Sheet sheet = parse.Workbook.Sheets.Single(sheet => string.Equals(sheet.Name, name, StringComparison.Ordinal));
        var formatter = new CellDisplayFormatter(
            parse.Styles,
            CultureSpec.EnUs,
            parse.Workbook.DateSystem,
            new ReportBuilder(LayoutEngineRun.Messages));
        return
        [
            .. sheet.Rows.Select(row =>
            {
                Cell cell = row.Cells.ShouldHaveSingleItem();
                CellDisplay display = formatter.Display(
                    cell.Value,
                    parse.Styles.Resolve(StyleTable.StyleIndexFor(cell, row, sheet.Columns)),
                    ErrorDisplay.Displayed,
                    ReportLocation.ForCell(name, cell.Ref.ToA1()),
                    sheet.ShowZeros);
                return display.Segments is [OutFill fill]
                    ? fill.Ch.ToString()
                    : string.Concat(display.Segments.OfType<OutText>().Select(static text => text.Text)).Trim();
            }),
        ];
    }

    private static byte[] Workbook()
    {
        const string Head = """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>""";
        const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        const string Package = "http://schemas.openxmlformats.org/package/2006/";
        const string Spreadsheet = "application/vnd.openxmlformats-officedocument.spreadsheetml.";

        string[] codes = [.. Cases.Select(static entry => entry.Code).Distinct(StringComparer.Ordinal)];
        var formats = new StringBuilder();
        var cellFormats = new StringBuilder();
        for (int index = 0; index < codes.Length; index++)
        {
            formats.Append(CultureInfo.InvariantCulture, $"""<numFmt numFmtId="{164 + index}" formatCode="{SecurityElement.Escape(codes[index])}"/>""");
            cellFormats.Append(CultureInfo.InvariantCulture, $"""<xf numFmtId="{164 + index}" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>""");
        }

        var rows = new StringBuilder();
        for (int index = 0; index < Cases.Length; index++)
        {
            (string type, string value, string code, _) = Cases[index];
            string formula = type == "str" ? "<f>\"0\"</f>" : string.Empty;
            rows.Append(CultureInfo.InvariantCulture, $"""<row r="{index + 1}"><c r="A{index + 1}" s="{Array.IndexOf(codes, code)}" t="{type}">{formula}<v>{value}</v></c></row>""");
        }

        return ZipBuilder.BuildStored(
        [
            ZipEntrySpec.Text("[Content_Types].xml", $"""{Head}<Types xmlns="{Package}content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="{Spreadsheet}sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="{Spreadsheet}worksheet+xml"/><Override PartName="/xl/worksheets/sheet2.xml" ContentType="{Spreadsheet}worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="{Spreadsheet}styles+xml"/></Types>"""),
            ZipEntrySpec.Text("_rels/.rels", $"""{Head}<Relationships xmlns="{Package}relationships"><Relationship Id="rId1" Type="{Office}/officeDocument" Target="xl/workbook.xml"/></Relationships>"""),
            ZipEntrySpec.Text("xl/workbook.xml", $"""{Head}<workbook xmlns="{Main}" xmlns:r="{Office}"><sheets><sheet name="{HidesZeros}" sheetId="1" r:id="rId1"/><sheet name="{ShowsZeros}" sheetId="2" r:id="rId2"/></sheets></workbook>"""),
            ZipEntrySpec.Text("xl/_rels/workbook.xml.rels", $"""{Head}<Relationships xmlns="{Package}relationships"><Relationship Id="rId1" Type="{Office}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{Office}/worksheet" Target="worksheets/sheet2.xml"/><Relationship Id="rId3" Type="{Office}/styles" Target="styles.xml"/></Relationships>"""),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", Worksheet("""showZeros="0" """)),
            ZipEntrySpec.Text("xl/worksheets/sheet2.xml", Worksheet(string.Empty)),
            ZipEntrySpec.Text("xl/styles.xml", $"""{Head}<styleSheet xmlns="{Main}"><numFmts count="{codes.Length}">{formats}</numFmts><fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="{codes.Length}">{cellFormats}</cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>"""),
        ]);

        string Worksheet(string flag) =>
            $"""{Head}<worksheet xmlns="{Main}"><sheetViews><sheetView {flag}workbookViewId="0"/></sheetViews><cols><col min="1" max="1" width="22" customWidth="1"/></cols><sheetData>{rows}</sheetData></worksheet>""";
    }
}
