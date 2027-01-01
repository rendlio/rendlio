using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;
using System.Text.Json.Nodes;
using Rendlio.Ooxml;

namespace Rendlio.Cli.Tests;

/// <summary>
/// A number merged over a whole row, <c>A1:XFD1</c>, under a format that fills its cell, from the command line: it was refused
/// after five minutes (RE-1966), and Excel prints one page of it.
/// </summary>
/// <remarks>
/// <c>FilledCellTests</c> of the layout holds what stands on that page. Here is what a person sees: the exit code, the number
/// of pages, and that nothing is reported as printed otherwise.
/// </remarks>
public sealed class MergedWholeRowCliTests : IDisposable
{
    private const string Prefix = "rendlio-merged-whole-row-";

    /// <summary>A conversion takes a second. Where it takes for ever again, the test says so after a minute.</summary>
    private const string LimitSeconds = "60";

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const string ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.";

    private const string Accounting = """_-* #,##0.00_-;\-* #,##0.00_-;_-* "-"??_-;_-@_-""";

    private readonly string _directory = Directory.CreateTempSubdirectory(Prefix).FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    [Theory]
    [InlineData("*-0", 1234.0, 0)]
    [InlineData(Accounting, 1234.5, 0)]
    [InlineData(Accounting, -1234.5, 0)]
    [InlineData("*-0", 2100.0, 20)]
    [InlineData(Accounting, 2100.0, 20)]
    public void It_prints_on_the_page_of_the_rows_above_it(string code, double value, int rowsAbove)
    {
        string input = Path.Combine(_directory, "input.xlsx");
        WriteWorkbook(input, code, value, rowsAbove);

        byte[] once = Converted(input);
        Converted(input).ShouldBe(once, "the same input gives the same bytes.");
    }

    private static byte[] Converted(string input)
    {
        using var output = new DocumentOutput(Prefix);
        var run = CliRun.Of(
            "sheets",
            CliGrammar.Convert,
            input,
            CliGrammar.ShortOutputOption,
            output.Path,
            CliGrammar.ReportOption,
            output.ReportPath,
            ResourceLimits.TimeoutFlag,
            LimitSeconds,
            CliGrammar.DeterministicOption);

        run.ExitCode.ShouldBe(0, run.Diagnostics);
        output.ShouldBeADocument();

        JsonNode report = JsonNode.Parse(File.ReadAllText(output.ReportPath))!;
        report["pages"]!["count"]!.GetValue<int>().ShouldBe(1);
        report["features"]!.AsArray().Select(static feature => feature!["status"]!.GetValue<string>())
            .Where(static status => status != "rendered").ShouldBeEmpty();
        return output.Bytes;
    }

    /// <summary>A list of so many rows in the same format, and under it the number in column A, merged as far as XFD.</summary>
    private static void WriteWorkbook(string path, string code, double value, int rowsAbove)
    {
        var rows = new StringBuilder();
        for (int row = 1; row <= rowsAbove; row++)
        {
            rows.Append(CultureInfo.InvariantCulture, $"<row r=\"{row}\"><c r=\"A{row}\" s=\"1\"><v>{row * 10}</v></c></row>");
        }

        int last = rowsAbove + 1;
        rows.Append(CultureInfo.InvariantCulture, $"<row r=\"{last}\"><c r=\"A{last}\" s=\"1\"><v>{value}</v></c></row>");

        using ZipArchive package = ZipFile.Open(path, ZipArchiveMode.Create);
        Write(
            "[Content_Types].xml",
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
            + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
            + $"<Override PartName=\"/xl/workbook.xml\" ContentType=\"{ContentType}sheet.main+xml\"/>"
            + $"<Override PartName=\"/xl/styles.xml\" ContentType=\"{ContentType}styles+xml\"/>"
            + $"<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"{ContentType}worksheet+xml\"/></Types>");
        Write("_rels/.rels", Links(("officeDocument", "xl/workbook.xml")));
        Write("xl/_rels/workbook.xml.rels", Links(("worksheet", "worksheets/sheet1.xml"), ("styles", "styles.xml")));
        Write(
            "xl/workbook.xml",
            $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Relationships}\"><sheets><sheet name=\"Sheet1\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
        Write(
            "xl/styles.xml",
            $"<styleSheet xmlns=\"{Main}\"><numFmts count=\"1\"><numFmt numFmtId=\"164\" formatCode=\"{SecurityElement.Escape(code)}\"/></numFmts>"
            + "<fonts count=\"1\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts>"
            + "<fills count=\"1\"><fill><patternFill patternType=\"none\"/></fill></fills><borders count=\"1\"><border/></borders>"
            + "<cellStyleXfs count=\"1\"><xf/></cellStyleXfs>"
            + "<cellXfs count=\"2\"><xf/><xf numFmtId=\"164\" applyNumberFormat=\"1\"/></cellXfs></styleSheet>");
        Write(
            "xl/worksheets/sheet1.xml",
            $"<worksheet xmlns=\"{Main}\"><sheetViews><sheetView workbookViewId=\"0\"/></sheetViews><sheetFormatPr defaultRowHeight=\"15\"/>"
            + $"<sheetData>{rows}</sheetData><mergeCells count=\"1\"><mergeCell ref=\"A{last}:XFD{last}\"/></mergeCells></worksheet>");

        void Write(string part, string xml)
        {
            using var writer = new StreamWriter(package.CreateEntry(part).Open(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            writer.Write(xml);
        }

        static string Links(params (string Kind, string Target)[] links) =>
            $"<Relationships xmlns=\"{PackageRelationships}\">"
            + string.Concat(links.Select(static (link, at) =>
                $"<Relationship Id=\"rId{at + 1}\" Type=\"{Relationships}/{link.Kind}\" Target=\"{link.Target}\"/>"))
            + "</Relationships>";
    }
}
