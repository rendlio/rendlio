using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Render.Pdf.Tests;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-01 §6.5 on the page: the pictures that a PDF of <c>STY/pattern-fills-all</c> repeats over its cells, one
/// cell for each of Excel's nineteen fills.
/// </summary>
/// <remarks>
/// The other suites stop at the dots the style table answers. This one reads what a person sees, the
/// operands of the document itself, so a layer between the two that took another colour fails here.
/// </remarks>
public sealed class PatternFillConversionTests
{
    /// <summary>
    /// A colour or a pattern, and the rectangle it fills. The text of the cells sets a colour too, and no
    /// rectangle follows it.
    /// </summary>
    private static readonly Regex FilledRectangle = new(
        @"(?:([\d.]+) ([\d.]+) ([\d.]+) rg|/Pattern cs /(Pt\d+) scn)\r?\n[-\d.]+ [-\d.]+ [\d.]+ [\d.]+ re f\b",
        RegexOptions.CultureInvariant);

    /// <summary>
    /// What Excel's own page has on average in each row, from the second one down; the first is
    /// <c>none</c> and paints nothing.
    /// </summary>
    /// <remarks>
    /// The mean of the 8 × 8 picture in Excel's PDF: orange <c>FF8000</c> on blue <c>0040FF</c>, and black on
    /// white for the <c>gray125</c> that names no colour. Written out, so that the table under test has no part
    /// in what is expected of it.
    /// </remarks>
    private static readonly (string Pattern, string Colour)[] Rows =
    [
        ("gray125", "EFEFEF"),
        ("solid", "FF8000"),
        ("gray0625", "0842F7"),
        ("lightGray", "2048DF"),
        ("mediumGray", "4050BF"),
        ("darkGray", "806080"),
        ("lightHorizontal", "4050BF"),
        ("lightVertical", "4050BF"),
        ("lightDown", "4050BF"),
        ("lightUp", "4050BF"),
        ("lightGrid", "705C8F"),
        ("lightTrellis", "705C8F"),
        ("darkHorizontal", "806080"),
        ("darkVertical", "806080"),
        ("darkDown", "806080"),
        ("darkUp", "806080"),
        ("darkGrid", "806080"),
        ("darkTrellis", "BF7040"),
    ];

    [Fact]
    public void Every_dotted_and_hatched_cell_repeats_a_picture_with_the_mean_colour_of_Excels_own()
    {
        using ConversionRunResult run = ConversionRun.Run(
            path: Path.Combine(RepoPaths.Fixture("STY/pattern-fills-all"), "input.xlsx"));

        run.Outcome.Failure.ShouldBeNull();

        var file = new PdfFile(run.Pdf);
        PdfObject page = PdfStreams.PageContents(file).ShouldHaveSingleItem();
        string content = PdfStreams.InflateToText(PdfStreams.StreamBytes(file, page));

        // The page itself is the first rectangle, and white.
        Match[] rectangles = FilledRectangle.Matches(content).ToArray();
        Hex(rectangles[0]).ShouldBe("FFFFFF");
        Match[] painted = rectangles[1..];
        painted.Zip(Rows, (match, row) => (row.Pattern, Colour: match.Groups[4].Success ? MeanOf(file, match.Groups[4].Value) : Hex(match)))
            .ShouldBe(Rows);
        painted.Length.ShouldBe(Rows.Length);
        painted.Count(static match => match.Groups[4].Success).ShouldBe(Rows.Length - 1); // all but "solid"
    }

    /// <summary>The mean of the picture that a pattern repeats.</summary>
    private static string MeanOf(PdfFile file, string name)
    {
        PdfObject resources = file.Objects.First(one => Regex.IsMatch(one.Body, $@"/{name}\s+\d+ 0 R"));
        PdfObject pattern = file.Object(NumberAfter(resources.Body, "/" + name));
        PdfObject image = file.Object(NumberAfter(pattern.Dictionary, "/Im"));
        byte[] samples = PdfStreams.Inflate(PdfStreams.StreamBytes(file, image));
        return string.Concat(Enumerable.Range(0, 3).Select(channel =>
            ((int)Math.Round(samples.Where((_, place) => place % 3 == channel).Average(static sample => sample), MidpointRounding.AwayFromZero)).ToString("X2", CultureInfo.InvariantCulture)));
    }

    private static int NumberAfter(string body, string key) =>
        int.Parse(Regex.Match(body, key + @"\s+(\d+) 0 R").Groups[1].Value, CultureInfo.InvariantCulture);

    private static string Hex(Match match) => string.Concat(
        Enumerable.Range(1, 3).Select(channel =>
            ((int)Math.Round(255 * double.Parse(match.Groups[channel].Value, CultureInfo.InvariantCulture)))
                .ToString("X2", CultureInfo.InvariantCulture)));
}
