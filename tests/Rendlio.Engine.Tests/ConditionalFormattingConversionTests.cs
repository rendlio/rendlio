using System.Globalization;
using Rendlio.Render.Pdf.Tests;
using SkiaSharp;

namespace Rendlio.Engine.Tests;

/// <summary>
/// Conditional formatting and sparklines from a workbook's bytes to the PDF and the PNG a user gets:
/// what a rule paints is in both files.
/// </summary>
/// <remarks>
/// <para><b>Why the whole conversion.</b> The rules were worked out, tested and reported for a long time
/// while not a pixel of them was on the page. The layout suite holds where each mark stands
/// (<c>CfPageTests</c>); this holds that the marks come out at the other end.</para>
/// <para><b>Every colour below is stated by a rule or a sparkline alone</b>, never by a cell of the
/// workbook. The areas are about a third of what is there, so that another column width or row height
/// moves nothing here.</para>
/// </remarks>
public sealed class ConditionalFormattingConversionTests
{
    private const int Dpi = 96;

    [Theory]
    [InlineData("CF/color-scale", "0000FF:5000 FF0000:2500")]
    [InlineData("CF/data-bar-x14", "0000FF:9000 FF00FF:2500")]
    [InlineData("CF/icon-sets-all", "68A490:1000 D65532:900")]
    [InlineData("CF/dxf-merge", "00B0F0:250 0000FF:70")]
    [InlineData("CF/text-rules", "FFEB9C:4000 C6EFCE:3500")]
    [InlineData("CF/sparkline-line", "1F77B4:60")]
    [InlineData("CF/sparkline-column", "1F77B4:2000 D62728:250")]
    [InlineData("CF/sparkline-winloss", "1F77B4:500 D62728:350")]
    public void What_a_rule_or_a_sparkline_paints_is_in_the_pdf_and_in_the_png(string fixture, string painted)
    {
        var pdf = new PdfFile(Files(fixture, OutputFormat.Pdf).ShouldHaveSingleItem());
        string operators = string.Concat(PdfStreams.PageContents(pdf)
            .Select(page => PdfStreams.InflateToText(PdfStreams.StreamBytes(pdf, page))));
        List<byte[]> pages = Files(fixture, OutputFormat.Png);

        foreach (string[] stated in painted.Split(' ').Select(static each => each.Split(':')))
        {
            uint colour = Convert.ToUInt32(stated[0], 16);
            operators.ShouldContain(Operands(colour), Case.Sensitive, $"No page of the PDF sets #{stated[0]}.");
            pages.Sum(page => Count(page, colour)).ShouldBeGreaterThan(
                int.Parse(stated[1], CultureInfo.InvariantCulture),
                $"The pages of the PNG have too little of #{stated[0]}.");
        }
    }

    [Theory]
    [InlineData("CF/data-bar-x14", OutputFormat.Pdf)]
    [InlineData("CF/data-bar-x14", OutputFormat.Png)]
    [InlineData("CF/sparkline-line", OutputFormat.Pdf)]
    [InlineData("CF/sparkline-line", OutputFormat.Png)]
    public void The_files_are_the_same_bytes_again_and_where_a_comma_is_the_decimal_point(string fixture, OutputFormat format)
    {
        List<byte[]> expected = Files(fixture, format);
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5");
            Files(fixture, format).ShouldBe(expected);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>One conversion's files: the document, or the pages in name order.</summary>
    private static List<byte[]> Files(string fixture, OutputFormat format)
    {
        string input = Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx");
        using var output = new OutputDirectory();

        ConversionOutcome outcome = ConversionEngine.Convert(
            ConversionRun.Request(input, ConversionRun.Options(format: format, dpi: Dpi)),
            WorkbookConversion.ForFile(
                input,
                format == OutputFormat.Png
                    ? ConversionDestination.ToDirectory(output.FullPath)
                    : ConversionDestination.ToFile(output.PathTo(ConversionRun.DocumentName)),
                RecalcEngineSources.None),
            static _ => { });

        outcome.Failure.ShouldBeNull();
        return [.. output.FileNames().Select(name => File.ReadAllBytes(output.PathTo(name)))];
    }

    /// <summary>A colour as the PDF states it: three numbers of four decimals.</summary>
    private static string Operands(uint rgb) => string.Create(
        CultureInfo.InvariantCulture,
        $"{((rgb >> 16) & 0xFF) / 255d:F4} {((rgb >> 8) & 0xFF) / 255d:F4} {(rgb & 0xFF) / 255d:F4} ");

    /// <summary>How many pixels of a page have exactly one colour.</summary>
    private static int Count(byte[] png, uint rgb)
    {
        using SKBitmap page = SKBitmap.Decode(png) ?? throw new InvalidOperationException("A page did not decode.");
        return page.Pixels.Count(pixel => ((uint)pixel & 0xFFFFFF) == rgb);
    }
}
