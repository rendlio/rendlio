using System.Globalization;
using System.IO.Compression;
using System.Text;
using Rendlio.Ir;
using Rendlio.Layout;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// Shapes, lines, text boxes and charts in groups through <see cref="ConversionEngine.Convert"/>: every run
/// writes the same bytes, whatever language the computer speaks, and a text that leaves its shape is printed on
/// the page it runs onto (FS-19 §10.1).
/// </summary>
public sealed class ShapesConversionTests
{
    /// <summary>The workbook whose sheet and drawing are written anew for a text box of our own.</summary>
    private const string Fixture = "LAY/drawing-extent";

    private const string SheetPart = "xl/worksheets/sheet1.xml";

    private const string DrawingPart = "xl/drawings/drawing1.xml";

    /// <summary>
    /// Two conversions write the same bytes and say the same, and so does one under a culture that writes numbers
    /// another way or folds an <c>i</c> to another letter: colours, dashes, guides and the numbers of a list are
    /// all read and written without it.
    /// </summary>
    /// <param name="fixture">The workbook.</param>
    /// <param name="format">The output format.</param>
    /// <param name="culture">The second run's culture.</param>
    [Theory]
    [InlineData("LAY/shape-rules", OutputFormat.Pdf, "")]
    [InlineData("LAY/shape-rules", OutputFormat.PdfA, "de-DE")]
    [InlineData("LAY/shape-rules", OutputFormat.Pdf, "tr-TR")]
    [InlineData("LAY/textbox-rich", OutputFormat.Pdf, "de-DE")]
    [InlineData("LAY/connectors", OutputFormat.PdfA, "tr-TR")]
    [InlineData("LAY/grouped-chart", OutputFormat.Pdf, "de-DE")]
    public void Every_run_writes_the_same_bytes_and_says_the_same(string fixture, OutputFormat format, string culture)
    {
        string path = Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");
        using ConversionRunResult first = ConversionRun.Run(ConversionRun.Options(format: format), path: path);
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            using ConversionRunResult second = ConversionRun.Run(ConversionRun.Options(format: format), path: path);

            second.Pdf.SequenceEqual(first.Pdf).ShouldBeTrue(culture);
            Said(second).ShouldBe(Said(first), culture);
            second.Outcome.ExitCode.ShouldBe(first.Outcome.ExitCode);
            second.Outcome.ExitCode.ShouldBeLessThan(2);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    /// A text box of two rows that ends where page 1 does, with six lines in it: the lines below its shape
    /// are printed on page 2, as in Excel. Where the text is cut at the shape's edge nothing of it is there.
    /// </summary>
    /// <param name="overflow">The body's <c>@vertOverflow</c>.</param>
    /// <param name="onTheNextPage">Whether page 2 holds a part of the text.</param>
    [Theory]
    [InlineData("overflow", true)]
    [InlineData("clip", false)]
    public void A_text_that_leaves_its_shape_is_printed_on_the_page_it_runs_onto(string overflow, bool onTheNextPage)
    {
        using var directory = new OutputDirectory();

        // Rows of 20 pt: 34 of them fill a page. The box covers rows 33 and 34, and A60 keeps the sheet long.
        string input = Workbook(directory, overflow, row: 32, last: 60);
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: input);
        DocumentIr ir = IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));

        ir.Pages.Count.ShouldBe(2);
        Lines(ir.Pages[0]).ShouldContain("line 1");
        Lines(ir.Pages[1]).Contains("line 5").ShouldBe(onTheNextPage);
        run.Report.Warnings.Any(static warning => warning.Code == ShapeWarnings.FrameCutByPageBreak).ShouldBe(onTheNextPage);
        run.Report.Warnings.ShouldNotContain(static warning => warning.Code == ShapeWarnings.FramePastPrintArea);
    }

    /// <summary>
    /// The same box at the end of the sheet, which states no print area: Excel prints a few rows more for such a text
    /// and this engine does not (FS-03 OPEN-49), so the report says that the text is cut. A text that stays in
    /// its shape is not worth a word.
    /// </summary>
    /// <param name="overflow">The body's <c>@vertOverflow</c>.</param>
    /// <param name="reported">Whether <c>W4214</c> names the box.</param>
    [Theory]
    [InlineData("overflow", true)]
    [InlineData("clip", false)]
    public void A_text_cut_at_the_end_of_the_sheet_is_reported(string overflow, bool reported)
    {
        using var directory = new OutputDirectory();
        using ConversionRunResult run = ConversionRun.Run(path: Workbook(directory, overflow, row: 2, last: 2));

        ReportWarning[] cut = [.. run.Report.Warnings.Where(static warning => warning.Code == ShapeWarnings.FramePastPrintArea)];
        cut.Select(static warning => warning.Location?.ObjectId).ShouldBe(reported ? ["Box"] : []);
    }

    /// <summary>
    /// A box over nothing but hidden rows is on no page, as in Excel. It has no
    /// height then, and is told from a level line, which has none by its own anchor and is printed.
    /// </summary>
    /// <param name="hidden">Whether the two rows below the box are hidden.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_box_over_hidden_rows_alone_is_not_printed(bool hidden)
    {
        using var directory = new OutputDirectory();
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: Workbook(directory, "clip", row: 2, last: 9, hidden));
        IrPage page = IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages.ShouldHaveSingleItem();

        Lines(page).Contains("line 1").ShouldBe(!hidden);
        run.Report.Features.Where(static entry => entry.Id == Features.F_LAY_Textbox).Select(static entry => entry.Status)
            .ShouldBe(hidden ? [FeatureStatus.Skipped] : []);
    }

    private static List<string> Said(ConversionRunResult run) =>
        [.. run.Report.Warnings.Select(static warning => $"{warning.Code} {warning.Location?.ObjectId}: {warning.Message}")];

    private static List<string> Lines(IrPage page) =>
        [.. page.Ops.OfType<IrTextOp>().Select(static op => op.Unicode)];

    /// <summary>
    /// A workbook of one sheet with rows of 20 pt, a number in A1 and one in the last row, and one text box of six
    /// lines, set to its top: over columns B and C and the two rows below <paramref name="row"/>, which may be hidden.
    /// </summary>
    private static string Workbook(OutputDirectory directory, string overflow, int row, int last, bool hidden = false)
    {
        const string sheetNamespace = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        const string relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        string between = hidden ? $"<row r=\"{row + 1}\" hidden=\"1\"/><row r=\"{row + 2}\" hidden=\"1\"/>" : string.Empty;
        string sheet =
            $"<worksheet xmlns=\"{sheetNamespace}\" xmlns:r=\"{relationships}\"><sheetViews><sheetView workbookViewId=\"0\"/></sheetViews>"
            + "<sheetFormatPr defaultRowHeight=\"20\" customHeight=\"1\"/>"
            + $"<sheetData><row r=\"1\"><c r=\"A1\"><v>1</v></c></row>{between}"
            + $"<row r=\"{last}\"><c r=\"A{last}\"><v>{last}</v></c></row></sheetData>"
            + "<drawing r:id=\"rId1\"/></worksheet>";

        string lines = string.Concat(Enumerable.Range(1, 6).Select(static line =>
            $"<a:p><a:r><a:rPr lang=\"en-US\" sz=\"1200\"/><a:t>line {line}</a:t></a:r></a:p>"));
        string drawing =
            "<xdr:wsDr xmlns:xdr=\"http://schemas.openxmlformats.org/drawingml/2006/spreadsheetDrawing\""
            + " xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\">"
            + $"<xdr:twoCellAnchor><xdr:from><xdr:col>1</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{row}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:from>"
            + $"<xdr:to><xdr:col>3</xdr:col><xdr:colOff>0</xdr:colOff><xdr:row>{row + 2}</xdr:row><xdr:rowOff>0</xdr:rowOff></xdr:to>"
            + "<xdr:sp macro=\"\" textlink=\"\">"
            + "<xdr:nvSpPr><xdr:cNvPr id=\"2\" name=\"Box\"/><xdr:cNvSpPr txBox=\"1\"/></xdr:nvSpPr>"
            + "<xdr:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"1270000\" cy=\"508000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></xdr:spPr>"
            + $"<xdr:txBody><a:bodyPr vertOverflow=\"{overflow}\" horzOverflow=\"{overflow}\" anchor=\"t\"/><a:lstStyle/>{lines}</xdr:txBody>"
            + "</xdr:sp><xdr:clientData/></xdr:twoCellAnchor></xdr:wsDr>";

        string path = directory.PathTo("input.xlsx");
        File.Copy(Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx"), path);
        File.SetAttributes(path, FileAttributes.Normal);
        using ZipArchive package = ZipFile.Open(path, ZipArchiveMode.Update);
        foreach ((string part, string text) in (ReadOnlySpan<(string, string)>)[(SheetPart, sheet), (DrawingPart, drawing)])
        {
            package.GetEntry(part).ShouldNotBeNull(part).Delete();
            using Stream stream = package.CreateEntry(part).Open();
            stream.Write(Encoding.UTF8.GetBytes(text));
        }

        return path;
    }
}
