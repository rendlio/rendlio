using System.Globalization;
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
