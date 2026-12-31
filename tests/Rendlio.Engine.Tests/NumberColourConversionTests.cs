using System.Globalization;
using System.Text;
using Rendlio.Ir;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The colours a number format gives, on the page (FS-02 §14): <c>STY/numfmt-colors</c> under the default
/// palette and <c>NUM/colors</c> under a palette of its own.
/// </summary>
/// <remarks>
/// Every colour here is what Excel 16.0.20625 printed from the committed workbooks on 2026-12-30. The first
/// workbook is written from the tables, only when <c>RENDLIO_WRITE_FIXTURES=1</c>.
/// </remarks>
public sealed class NumberColourConversionTests
{
    private const string Numbered = "STY/numfmt-colors";
    private const string OwnPalette = "NUM/colors";

    /// <summary>The colour of the cells' font, which a format without a colour leaves alone.</summary>
    private const string Font = "123456";

    /// <summary>What Excel prints for <c>[Color1]</c> to <c>[Color56]</c>.</summary>
    private static readonly string[] Colours =
    [
        "000000", "FFFFFF", "FF0000", "00FF00", "0000FF", "FFFF00", "FF00FF", "00FFFF",
        "800000", "008000", "000080", "808000", "800080", "008080", "C0C0C0", "808080",
        "9999FF", "993366", "FFFFCC", "CCFFFF", "660066", "FF8080", "0066CC", "CCCCFF",
        "000080", "FF00FF", "FFFF00", "00FFFF", "800080", "800000", "008080", "0000FF",
        "00CCFF", "CCFFFF", "CCFFCC", "FFFF99", "99CCFF", "FF99CC", "CC99FF", "FFCC99",
        "3366FF", "33CCCC", "99CC00", "FFCC00", "FF9900", "FF6600", "666699", "969696",
        "003366", "339966", "003300", "333300", "993300", "993366", "333399", "333333",
    ];

    /// <summary>
    /// One cell each: its format code, its <c>@t</c> and content, and the text and the colour Excel prints.
    /// </summary>
    private static readonly (string Code, string Type, string Content, string Shown, string Excel)[] Sections =
    [
        // A colour in one section says nothing about the others.
        ("[Color10]0;-0;0", "n", "5", "5", "008000"),
        ("[Color10]0;-0;0", "n", "-5", "-5", Font),
        ("[Color10]0;-0;0", "n", "0", "0", Font),
        ("0;[Color10]-0", "n", "5", "5", Font),
        ("0;[Color10]-0", "n", "-5", "-5", "008000"),
        ("0;-0;[Color10]0", "n", "0", "0", "008000"),
        ("0;-0;0;[Color10]@", "str", "words", "words", "008000"),
        ("0;-0;0;[Color10]@", "n", "5", "5", Font),
        ("[Color10]+0.0%;[Color3]-0.0%", "n", "0.125", "+12.5%", "008000"),
        ("[Color10]+0.0%;[Color3]-0.0%", "n", "-0.125", "-12.5%", "FF0000"),
        ("[Color10][>=1]0;[Color46][<0]-0;[Color13]0.0", "n", "5", "5", "008000"),
        ("[Color10][>=1]0;[Color46][<0]-0;[Color13]0.0", "n", "-5", "-5", "FF6600"),
        ("[Color10][>=1]0;[Color46][<0]-0;[Color13]0.0", "n", "0.5", "0.5", "800080"),

        // Texts, booleans and errors under a code that has no section for them.
        ("[Color10]0", "str", "words", "words", Font),
        ("[Color10]0", "b", "1", "TRUE", Font),
        ("[Color10]General;[Color46]-0", "str", "words", "words", "008000"),
        ("[Color10]General;[Color46]-0", "b", "1", "TRUE", "008000"),
        ("[Color10]General;[Color46]-0", "e", "#N/A", "#N/A", Font),
        ("[Color10][$-409]General", "str", "words", "words", Font),
        ("0;[Color10]General", "str", "words", "words", Font),

        // And a number under a code that has a section for texts alone.
        ("[Color10]@", "str", "words", "words", "008000"),
        ("[Color10]@", "n", "5", "5", Font),

        // The names are fixed colours beside the numbered ones.
        ("[Green]0", "n", "5", "5", "00FF00"),
    ];

    private static IEnumerable<(string Code, string Type, string Content, string Shown, string Excel)> Cells =>
    [
        .. Colours.Select(static (colour, index) =>
        {
            string number = (index + 1).ToString(CultureInfo.InvariantCulture);
            return ($"[Color{number}]0", "n", number, number, colour);
        }),
        .. Sections,
    ];

    [Fact]
    public void Rewrites_the_workbook_only_when_asked()
    {
        string path = InputPath(Numbered);
        byte[] workbook = Workbook();
        if (string.Equals(Environment.GetEnvironmentVariable("RENDLIO_WRITE_FIXTURES"), "1", StringComparison.Ordinal))
        {
            Directory.CreateDirectory(RepoPaths.Fixture(Numbered));
            File.WriteAllBytes(path, workbook);
        }

        File.ReadAllBytes(path).ShouldBe(workbook, "the committed bytes are the generator's");
    }

    [Fact]
    public void Every_cell_prints_in_the_colour_Excel_gives_it() =>
        ColumnA(Numbered).ShouldBe(Cells.Select(static cell => $"{cell.Shown} {cell.Excel}"));

    [Fact]
    public void A_numbered_colour_comes_out_of_the_palette_the_workbook_declares() =>
        ColumnA(OwnPalette).ShouldBe(
            ["255 units 0000FF", "7 0A0A0A", "7 0A0A0A", "7 FF0000", "7 0A0808", "7 333333"]);

    /// <summary>What stands in the first column, cell by cell: the text and its colour.</summary>
    private static IEnumerable<string> ColumnA(string fixture)
    {
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: InputPath(fixture));
        DocumentIr ir = IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));
        return
        [
            .. ir.Pages.SelectMany(static page => page.Ops.OfType<IrTextOp>()
                .GroupBy(static op => op.YBaselinePt)
                .OrderBy(static row => row.Key)
                .Select(static row => row.MinBy(static op => op.XPt)!)
                .Select(static op => $"{op.Unicode} {(op.Rgba >> 8).ToString("X6", CultureInfo.InvariantCulture)}")),
        ];
    }

    private static string InputPath(string fixture) => Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");

    /// <summary>One cell a row in column A, and its code beside it as a text.</summary>
    private static byte[] Workbook()
    {
        string[] codes = [.. Cells.Select(static cell => cell.Code).Distinct(StringComparer.Ordinal)];
        var formats = new StringBuilder();
        var styles = new StringBuilder();
        for (int index = 0; index < codes.Length; index++)
        {
            formats.Append(CultureInfo.InvariantCulture, $"""<numFmt numFmtId="{164 + index}" formatCode="{Escaped(codes[index])}"/>""");
            styles.Append(CultureInfo.InvariantCulture, $"""<xf numFmtId="{164 + index}" fontId="1" fillId="0" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1"/>""");
        }

        var rows = new StringBuilder();
        int row = 0;
        foreach ((string code, string type, string content, _, _) in Cells)
        {
            row++;
            string value = type == "str" ? $"<is><t>{content}</t></is>" : $"<v>{content}</v>";
            rows.Append(CultureInfo.InvariantCulture, $"""<row r="{row}"><c r="A{row}" s="{Array.IndexOf(codes, code) + 1}" t="{(type == "str" ? "inlineStr" : type)}">{value}</c><c r="B{row}" t="inlineStr"><is><t>{Escaped(code)}</t></is></c></row>""");
        }

        return OtherProgramsConversionTests.Package(
            rows.ToString(),
            $"""<numFmts count="{codes.Length}">{formats}</numFmts>"""
                + $"""<fonts count="2"><font><sz val="11"/><name val="Calibri"/><family val="2"/></font><font><sz val="11"/><color rgb="FF{Font}"/><name val="Calibri"/><family val="2"/></font></fonts>"""
                + """<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>"""
                + """<borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders>"""
                + """<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>"""
                + $"""<cellXfs count="{codes.Length + 1}"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>{styles}</cellXfs>"""
                + """<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>""");
    }

    private static string Escaped(string code) => code
        .Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal);
}
