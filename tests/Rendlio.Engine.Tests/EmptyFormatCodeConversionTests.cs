using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// A number format whose code is empty, from the file to the page (FS-02 §3 and §16, FS-04 §6). ClosedXML writes one for
/// id 0 into every workbook it builds.
/// </summary>
/// <remarks>Every text here is what Excel 16.0.20625 printed of such a workbook on 2027-01-02.</remarks>
public sealed class EmptyFormatCodeConversionTests
{
    private const string Normal = """<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""";

    /// <summary>
    /// A list in columns that nobody widened prints its numbers rounded to them, with nothing to report, whichever way the
    /// workbook says <c>General</c>. The first line is ClosedXML's.
    /// </summary>
    /// <param name="id">The id of the cells' number format.</param>
    /// <param name="code">What the workbook states for it.</param>
    /// <param name="cellStyles">The <c>cellStyles</c> of its style part.</param>
    [Theory]
    [InlineData(0, "", Normal)]
    [InlineData(0, "", "")]
    [InlineData(0, "General", Normal)]
    [InlineData(0, "0.00", "")]
    [InlineData(164, "", Normal)]
    [InlineData(164, "General", Normal)]
    public void A_list_in_columns_nobody_widened_prints_its_numbers_and_no_hashes(int id, string code, string cellStyles)
    {
        (string[] rows, CompatibilityReport report, int exitCode) = Convert(
            """
            <row r="1"><c r="C1" s="1"><v>0.333333333333333</v></c><c r="D1" s="1"><v>49.5</v></c></row>
            <row r="2"><c r="C2" s="1"><v>0.666666666666667</v></c><c r="D2" s="1"><v>1234.56789</v></c></row>
            <row r="3"><c r="C3" s="1"><v>0.5</v></c><c r="D3" s="1"><v>92.5833333333333</v></c></row>
            """,
            Styles(
                $"""<numFmt numFmtId="{id}" formatCode="{code}"/>""",
                $"""<xf numFmtId="{id}" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>""",
                cellStyles));

        rows.ShouldBe(["0.333333 | 49.5", "0.666667 | 1234.568", "0.5 | 92.58333"]);
        exitCode.ShouldBe(0);
        report.Warnings.Select(static warning => warning.Code).ShouldBe(["W5002"], "only the face that stands in for Calibri");
    }

    /// <summary>
    /// A conditional format with an empty code makes its cells bold and leaves them their number format, or gives them that of
    /// the next rule. In A a cell under <c>0.000</c>, in B one under <c>General</c>.
    /// </summary>
    /// <param name="second">A rule behind the one with the empty code.</param>
    /// <param name="shown">What the two cells print.</param>
    [Theory]
    [InlineData("", "1234.568 | 1234.56789")]
    [InlineData("""<cfRule type="cellIs" dxfId="1" priority="2" operator="notEqual"><formula>99</formula></cfRule>""", "1234.6r | 1234.6r")]
    public void A_rule_with_an_empty_code_leaves_the_number_format_alone(string second, string shown)
    {
        const string Rules = """
            <dxfs count="2"><dxf><font><b/></font><numFmt numFmtId="165" formatCode=""/></dxf><dxf><numFmt numFmtId="166" formatCode="0.0&quot;r&quot;"/></dxf></dxfs>
            """;

        (string[] rows, _, int exitCode) = Convert(
            """<row r="1"><c r="A1" s="1"><v>1234.56789</v></c><c r="B1"><v>1234.56789</v></c></row>""",
            Styles(
                """<numFmt numFmtId="164" formatCode="0.000"/>""",
                """<xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>""",
                Normal + Rules),
            $"""<conditionalFormatting sqref="A1:B1"><cfRule type="cellIs" dxfId="0" priority="1" operator="notEqual"><formula>99</formula></cfRule>{second}</conditionalFormatting>""",
            bold: true);

        rows.ShouldBe([shown]);
        exitCode.ShouldBe(0);
    }

    /// <summary>A style part with one number format, and one cell format behind the plain one.</summary>
    private static string Styles(string numberFormat, string cellFormat, string behind) =>
        $"""<numFmts count="1">{numberFormat}</numFmts>"""
        + """<fonts count="1"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font></fonts>"""
        + """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>"""
        + """<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>"""
        + """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>"""
        + $"""<cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>{cellFormat}</cellXfs>"""
        + behind;

    /// <summary>What a workbook prints, row by row and in each from the left.</summary>
    private static (string[] Rows, CompatibilityReport Report, int ExitCode) Convert(
        string rows,
        string styles,
        string behindTheRows = "",
        bool bold = false)
    {
        using var scratch = new OutputDirectory();
        string path = scratch.PathTo("input.xlsx");
        File.WriteAllBytes(path, OtherProgramsConversionTests.Package(rows, styles, behindTheRows));

        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: path);
        DocumentIr ir = IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));
        IrTextOp[] texts = [.. ir.Pages.ShouldHaveSingleItem().Ops.OfType<IrTextOp>()];

        texts.Select(op => ir.Fonts[op.FontId].Weight == 700).Distinct().ShouldBe([bold]);
        return (
            [
                .. texts.GroupBy(static op => op.YBaselinePt).OrderBy(static row => row.Key)
                    .Select(static row => string.Join(" | ", row.OrderBy(static op => op.XPt).Select(static op => op.Unicode))),
            ],
            run.Report,
            run.Outcome.ExitCode);
    }
}
