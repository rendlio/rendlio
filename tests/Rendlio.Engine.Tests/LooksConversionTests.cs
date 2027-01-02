using System.Globalization;
using System.Text.Json;
using SkiaSharp;

namespace Rendlio.Engine.Tests;

/// <summary>
/// Every frame of <c>IMG/picture-looks</c>, <c>LAY/shape-looks</c>, <c>LAY/shape-outlines</c>, <c>LAY/shape-fills</c>,
/// <c>LAY/shape-relief</c> and <c>LAY/wordart</c> against Excel's page of the same workbook: pictures that are turned, cut, framed and tiled (FS-03 §14.5, FS-19 §4.2),
/// shadows, glows, soft edges and reflections (FS-19 §6), arcs, corners and turns (§2.3, §5, §3), the outlines of sixty-six
/// presets with the place of their text (§2.1, §7.1), patterns and gradients in shapes, lines and groups (§4, §4.1, §9.1),
/// lines of several strips (§5), the light and the bevel (§6.1), and the letters of WordArt (§7.7).
/// </summary>
/// <remarks>
/// <para>
/// <c>tools/oracle-probe/fs19-looks.py</c> and <c>fs19-wordart.py</c> write the workbooks and, out of Excel's own PDF, one picture of each
/// sheet beside them, a pixel to a point. A page of ours at two pixels to a point is brought to the same size, and
/// each frame is compared on its box and what stands around it.
/// </para>
/// <para>
/// <b>What is asserted is a mean difference</b>, in levels of 255, over the frame: an effect is a field of faint
/// colours, and whether it is the right one shows in every pixel a little and in none much. An effect that is left
/// away or lies on the other side costs 10 to 40, a text at the wrong edge of its shape 3. The pictures are of few pixels in hard colours, and how two
/// programs draw the edge between two of them is most of what is left on their sheets.
/// </para>
/// </remarks>
public sealed class LooksConversionTests
{
    /// <summary>
    /// Frames that look the same and differ by more than their sheet's bound: a wide blur, whose tail is not quite a
    /// Gaussian's, dashes and tiles that begin half a pixel further on, and the shadow and the glow of dashes, which Excel
    /// does not lay quite where the dashes themselves are. The lid of a can and the tiles of a whole
    /// group stand otherwise in Excel, which FS-19 §4 says. Of letters it is the faces: ours are metric-compatible stand-ins,
    /// whose underline lies higher; and on some paths of a warp Excel stops a fiftieth short (FS-19 §7.7).
    /// </summary>
    private static readonly Dictionary<string, double> Wider = new(StringComparer.Ordinal)
    {
        ["Bent letters/double line alone"] = 5.3,
        ["Bent letters/of an unfilled shape"] = 5.3,
        ["Bent letters/several"] = 6.1,
        ["Bent letters/underlined"] = 16.6,
        ["Bevels/a line alone"] = 5.1,
        ["Bevels/a line that turns in less than its width"] = 4.7,
        ["Bevels/picture"] = 4.7,
        ["Blocks/adjusted fade"] = 4.8,
        ["Blocks/adjusted ring"] = 6.5,
        ["Blocks/body turned"] = 5.5,
        ["Blocks/lines of one side"] = 7.7,
        ["Blocks/two lines"] = 5.7,
        ["Blocks/two lines, two pairs"] = 5.0,
        ["Blocks/underlined"] = 18.5,
        ["Bodies/glow"] = 4.2,
        ["Bodies/picture, bevel and soft edge"] = 3.8,
        ["Clear/ends half, about the middle"] = 3.7,
        ["Clear/line with ends"] = 4.0,
        ["Cut/dash"] = 5.6,
        ["Effects/glow and shadow"] = 5.9,
        ["Effects/glow veil"] = 5.0,
        ["Effects/soft"] = 5.2,
        ["Effects/soft and shadow"] = 6.3,
        ["Fills/tiles half as large"] = 5.9,
        ["Fills/tiles moved"] = 5.4,
        ["Letters/double line alone"] = 4.5,
        ["Letters/line of a ramp"] = 4.7,
        ["Letters/of an unfilled shape"] = 4.6,
        ["Letters/several"] = 5.5,
        ["Letters/underlined"] = 12.5,
        ["Parts/round dashes and their shadow"] = 18.6,
        ["Parts/round dots and their glow"] = 13.5,
        ["Parts/round dots and their shadow"] = 5.6,
        ["Parts/soft and glow"] = 6.3,
        ["Parts/soft and inner"] = 5.9,
        ["Parts/square dots of a pattern"] = 7.7,
        ["Paths/Circle, too long"] = 2.1,
        ["Paths/underlined"] = 1.5,
        ["Shadows/blur 20"] = 3.3,
        ["Shared/group, pattern"] = 15.2,
        ["Shared/shape in can"] = 7.8,
        ["Sizes/inner shadow at 44"] = 3.8,
        ["Sizes/shadow at 44"] = 3.9,
        ["Smaller/line"] = 7.9,
        ["Smaller/shadow through it"] = 5.9,
        ["Strips/dotted"] = 3.2,
        ["Strips/ramp"] = 3.6,
        ["Thrown/beyond a faint face"] = 4.5,
        ["Thrown/shadow and reflection"] = 4.6,
        ["Warps/textArchUp"] = 5.9,
        ["Warps/textButton"] = 7.1,
        ["Warps/textCanUp"] = 6.3,
        ["Warps/textCircle"] = 9.7,
        ["Warps/textCirclePour"] = 5.4,
        ["Warps/textPlain"] = 5.4,
    };

    private static readonly Dictionary<string, Lazy<Dictionary<string, double>>> Compared = new(StringComparer.Ordinal)
    {
        ["IMG/picture-looks"] = new(static () => Compare("IMG/picture-looks")),
        ["LAY/shape-looks"] = new(static () => Compare("LAY/shape-looks")),
        ["LAY/shape-outlines"] = new(static () => Compare("LAY/shape-outlines")),
        ["LAY/shape-fills"] = new(static () => Compare("LAY/shape-fills")),
        ["LAY/shape-relief"] = new(static () => Compare("LAY/shape-relief")),
        ["LAY/wordart"] = new(static () => Compare("LAY/wordart")),
    };

    [Theory]
    [InlineData("IMG/picture-looks", "Turned", 4.0)]
    [InlineData("IMG/picture-looks", "Cut", 3.2)]
    [InlineData("IMG/picture-looks", "Effects", 4.2)]
    [InlineData("IMG/picture-looks", "Fills", 4.5)]
    [InlineData("IMG/picture-looks", "Parts", 3.6)]
    [InlineData("LAY/shape-looks", "Shadows", 2.0)]
    [InlineData("LAY/shape-looks", "Glows", 5.0)]
    [InlineData("LAY/shape-looks", "Reflections", 3.0)]
    [InlineData("LAY/shape-looks", "Arcs", 1.0)]
    [InlineData("LAY/shape-looks", "Joins", 1.0)]
    [InlineData("LAY/shape-looks", "Turns", 1.0)]
    [InlineData("LAY/shape-outlines", "Default", 1.5)]
    [InlineData("LAY/shape-outlines", "Adjusted down", 1.5)]
    [InlineData("LAY/shape-outlines", "Adjusted up", 1.5)]
    [InlineData("LAY/shape-outlines", "Markup", 1.5)]
    [InlineData("LAY/shape-fills", "Patterns", 3.6)]
    [InlineData("LAY/shape-fills", "Smaller", 5.2)]
    [InlineData("LAY/shape-fills", "Contours", 3.4)]
    [InlineData("LAY/shape-fills", "Clear", 2.8)]
    [InlineData("LAY/shape-fills", "Shared", 3.3)]
    [InlineData("LAY/shape-relief", "Strips", 1.3)]
    [InlineData("LAY/shape-relief", "Bevels", 3.7)]
    [InlineData("LAY/shape-relief", "Lights", 1.9)]
    [InlineData("LAY/shape-relief", "Bodies", 2.7)]
    [InlineData("LAY/wordart", "Warps", 4.9)]
    [InlineData("LAY/wordart", "Blocks", 4.5)]
    [InlineData("LAY/wordart", "Paths", 1.0)]
    [InlineData("LAY/wordart", "Letters", 3.5)]
    [InlineData("LAY/wordart", "Bent letters", 4.7)]
    [InlineData("LAY/wordart", "Sizes", 2.9)]
    [InlineData("LAY/wordart", "Thrown", 3.5)]
    public void Every_frame_looks_as_Excel_prints_it(string fixture, string sheet, double bound)
    {
        KeyValuePair<string, double>[] frames =
        [
            .. Compared[fixture].Value.Where(frame => frame.Key.StartsWith(sheet + "/", StringComparison.Ordinal)),
        ];

        frames.Length.ShouldBeGreaterThan(8);
        frames
            .Where(frame => frame.Value > Wider.GetValueOrDefault(frame.Key, bound))
            .Select(static frame => string.Create(CultureInfo.InvariantCulture, $"{frame.Key} {frame.Value:0.00}"))
            .ShouldBeEmpty();
    }

    private static Dictionary<string, double> Compare(string fixture)
    {
        string folder = RepoPaths.Fixture(fixture);
        using var output = new OutputDirectory();
        string input = Path.Combine(folder, "input.xlsx");
        ConversionOutcome outcome = ConversionEngine.Convert(
            ConversionRun.Request(input, ConversionRun.Options(format: OutputFormat.Png, dpi: 144)),
            WorkbookConversion.ForFile(input, ConversionDestination.ToDirectory(output.FullPath, null), RecalcEngineSources.None),
            static _ => { });
        outcome.Failure.ShouldBeNull();

        using var sheets = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "excel.json")));
        string[] pages = [.. output.FileNames().Select(output.PathTo)];
        pages.Length.ShouldBe(sheets.RootElement.GetArrayLength());

        Dictionary<string, double> compared = new(StringComparer.Ordinal);
        int page = 0;
        foreach (JsonElement sheet in sheets.RootElement.EnumerateArray())
        {
            using SKBitmap ours = Decode(pages[page++]);
            using SKBitmap excel = Decode(Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"excel-{page}.png")));
            foreach (JsonProperty frame in sheet.GetProperty("frames").EnumerateObject())
            {
                double[] box = [.. frame.Value.EnumerateArray().Select(static side => side.GetDouble())];
                compared.Add(sheet.GetProperty("sheet").GetString() + "/" + frame.Name, Difference(ours, excel, box));
            }
        }

        return compared;
    }

    /// <summary>The mean over a frame's surroundings of the channel that differs most.</summary>
    private static double Difference(SKBitmap ours, SKBitmap excel, double[] box)
    {
        // The box counts from the first cell, which the margins of 36 pt put inside the page.
        int left = (int)(box[0] + 36.0 - 14.0);
        int top = (int)(box[1] + 36.0 - 14.0);
        int right = Math.Min((int)(box[0] + box[2] + 36.0 + 16.0), excel.Width);
        int bottom = Math.Min((int)(box[1] + box[3] + 36.0 + 20.0), excel.Height);
        double sum = 0.0;
        for (int y = top; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                SKColor theirs = excel.GetPixel(x, y);
                double red = 0.0;
                double green = 0.0;
                double blue = 0.0;
                for (int at = 0; at < 4; at++)
                {
                    SKColor one = ours.GetPixel((2 * x) + (at % 2), (2 * y) + (at / 2));
                    red += one.Red / 4.0;
                    green += one.Green / 4.0;
                    blue += one.Blue / 4.0;
                }

                sum += Math.Max(Math.Abs(red - theirs.Red), Math.Max(Math.Abs(green - theirs.Green), Math.Abs(blue - theirs.Blue)));
            }
        }

        return sum / ((right - left) * (bottom - top));
    }

    // From its bytes: a file that Skia opens itself is held by every program another test starts in that moment.
    private static SKBitmap Decode(string path) =>
        SKBitmap.Decode(File.ReadAllBytes(path)) ?? throw new InvalidOperationException("Skia did not decode " + path);
}
