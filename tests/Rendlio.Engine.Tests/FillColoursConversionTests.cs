using System.Globalization;
using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Engine.Tests;

/// <summary>
/// The colours of a page's gradients, patterns and pictures beside the ones Excel printed (FS-01 §6.5 for cells,
/// FS-05 §7.1 for charts): a test workbook goes the whole way to a picture of its pages, and at every place that its
/// <c>colours.tsv</c> names the picture has Excel's colour.
/// </summary>
/// <remarks>
/// The places were read off Excel's own PDF, which lies beside the workbook, by
/// <c>tools/oracle-probe/fs01-gradients.py</c>. The two pictures differ by a little everywhere: Excel's bands and ours
/// do not end at the same dots, and where a gradient runs over a few points one dot is several steps of colour.
/// </remarks>
public sealed class FillColoursConversionTests
{
    /// <summary>The most one channel of one place may differ, of 255.</summary>
    private const int MostOfOne = 20;

    /// <summary>What the places of a workbook may differ on average.</summary>
    private const double MostOnAverage = 6.0;

    /// <summary>A multiple of the 75 dots to the inch at which a tile of a cell's pattern is one dot.</summary>
    private const int Dpi = 300;

    [Theory]
    [InlineData("STY/gradient-fills", 121)]
    [InlineData("CHT/rich-fills", 352)]
    public void Every_place_has_the_colour_Excel_printed(string fixture, int count)
    {
        using ConversionRunResult run = ConversionRun.Run(
            ConversionRun.Options(format: OutputFormat.Png, dpi: Dpi, pngPattern: "page-{page}.png"),
            path: Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx"));
        Place[] places = [.. File.ReadLines(Path.Combine(RepoPaths.Fixture(fixture), "colours.tsv")).Skip(1).Select(Place.Parse)];
        places.Length.ShouldBe(count);

        var wrong = new List<string>();
        double sum = 0.0;
        foreach (IGrouping<int, Place> page in places.GroupBy(static place => place.Page))
        {
            // From bytes: by its path the file is opened in native code, and a program that another test starts in that moment
            // keeps it open, so that the folder cannot be removed.
            string picture = run.Output.PathTo($"page-{page.Key.ToString(CultureInfo.InvariantCulture)}.png");
            using var pixels = SKBitmap.Decode(File.ReadAllBytes(picture));
            foreach (Place place in page)
            {
                SKColor ours = Mean(pixels, place);
                int off = new[]
                {
                    Math.Abs(ours.Red - place.Colour.Red),
                    Math.Abs(ours.Green - place.Colour.Green),
                    Math.Abs(ours.Blue - place.Colour.Blue),
                }.Max();

                sum += off;
                if (off > MostOfOne)
                {
                    wrong.Add($"{place}: {ours}");
                }
            }
        }

        wrong.ShouldBeEmpty();
        (sum / count).ShouldBeLessThanOrEqualTo(MostOnAverage);
    }

    /// <summary>
    /// A bar of the third sheet has the picture of 36 by 24 pt as tiles of 30 %. They are drawn too large there, for
    /// the sheets before repeat the same picture larger (FS-05 §7.1). Printed alone the sheet has nothing before it,
    /// whatever this process has converted until then, and the tiles have the size that the file states.
    /// </summary>
    [Fact]
    public void What_a_picture_has_been_before_counts_in_its_own_document_alone()
    {
        IrRect after = TileOfTheThirdSheet(sheets: null, page: 2);
        IrRect alone = TileOfTheThirdSheet(sheets: ["Turned"], page: 0);

        after.W.ShouldBe(17.87, 0.01);
        after.H.ShouldBe(12.12, 0.01);
        alone.W.ShouldBe(0.3 * 36.0, 0.01);
        alone.H.ShouldBe(0.3 * 24.0, 0.01);

        // The one in the corner of the bar, where the first tile begins at either size.
        static IrRect TileOfTheThirdSheet(string[]? sheets, int page)
        {
            using ConversionRunResult run = ConversionRun.Run(
                ConversionRun.Options(sheets: sheets),
                emitIr: true,
                path: Path.Combine(RepoPaths.Fixture("CHT/rich-fills"), "input.xlsx"));
            return IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages[page].Ops
                .OfType<IrImageOp>()
                .Select(static op => op.Rect)
                .Where(static place => Math.Abs(place.X - 57.44) < 0.05 && Math.Abs(place.Y - 649.8) < 0.05)
                .ShouldHaveSingleItem();
        }
    }

    /// <summary>
    /// The gradients, patterns and pictures of a workbook are the same bytes each time (FS-00 §3 R4), and no number
    /// of them is written the way a computer writes its numbers.
    /// </summary>
    [Theory]
    [InlineData("STY/gradient-fills")]
    [InlineData("CHT/rich-fills")]
    public void A_workbook_full_of_fills_is_the_same_document_again_and_under_another_culture(string fixture)
    {
        (byte[] pdf, byte[] layout) = Documents();

        (byte[] again, byte[] layoutAgain) = Documents();
        again.ShouldBe(pdf);
        layoutAgain.ShouldBe(layout);

        (byte[] elsewhere, byte[] layoutElsewhere) = InCommaDecimalCulture(Documents);
        elsewhere.ShouldBe(pdf);
        layoutElsewhere.ShouldBe(layout);

        // The layout repeats pictures, so it is a 1.2 (FS-08 §2 rule 4), and its reader takes it for what it is.
        DocumentIr read = IrJson.ReadUtf8(layout);
        read.IrVersion.ShouldBe("1.2");
        IrValidator.Validate(read).IsValid.ShouldBeTrue();
        IrJson.WriteUtf8(read).ShouldBe(layout);

        (byte[] Pdf, byte[] Layout) Documents()
        {
            using ConversionRunResult run = ConversionRun.Run(
                emitIr: true,
                path: Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx"));
            return (run.Pdf, File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));
        }
    }

    /// <summary>The mean of the four by four dots about a place, which are 0.96 by 0.96 points; of a pattern's dot the one.</summary>
    private static SKColor Mean(SKBitmap pixels, Place place)
    {
        if (place.What.StartsWith("dot ", StringComparison.Ordinal))
        {
            return pixels.GetPixel((int)(place.X * Dpi / 72.0), (int)(place.Y * Dpi / 72.0));
        }

        int left = (int)Math.Round((place.X * Dpi / 72.0) - 2.0);
        int top = (int)Math.Round((place.Y * Dpi / 72.0) - 2.0);
        (int red, int green, int blue) = (0, 0, 0);
        for (int y = top; y < top + 4; y++)
        {
            for (int x = left; x < left + 4; x++)
            {
                SKColor colour = pixels.GetPixel(x, y);
                (red, green, blue) = (red + colour.Red, green + colour.Green, blue + colour.Blue);
            }
        }

        return new SKColor((byte)(red / 16), (byte)(green / 16), (byte)(blue / 16));
    }

    /// <summary>
    /// Runs under a comma for the decimal point. The repo builds with <c>InvariantGlobalization=true</c>, so a clone
    /// of the invariant culture stands for a German one, as in <see cref="OutputCultureInvarianceTests"/>.
    /// </summary>
    private static T InCommaDecimalCulture<T>(Func<T> body)
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            culture.NumberFormat.NumberDecimalSeparator = ",";
            culture.NumberFormat.NumberGroupSeparator = ".";
            CultureInfo.CurrentCulture = culture;
            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>One row of <c>colours.tsv</c>: a place on a page, and the colour Excel printed there.</summary>
    private sealed record Place(int Page, double X, double Y, SKColor Colour, string What)
    {
        internal static Place Parse(string line)
        {
            string[] fields = line.Split('\t');
            return new Place(
                int.Parse(fields[0], CultureInfo.InvariantCulture),
                double.Parse(fields[1], CultureInfo.InvariantCulture),
                double.Parse(fields[2], CultureInfo.InvariantCulture),
                SKColor.Parse(fields[3]),
                fields[4]);
        }
    }
}
