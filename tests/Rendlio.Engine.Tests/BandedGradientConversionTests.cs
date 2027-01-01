using System.Globalization;
using System.IO.Compression;
using System.Text;
using Rendlio.Ir;
using Rendlio.Layout;
using Rendlio.Render.Png;
using SkiaSharp;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-19 §4's banded gradient through <see cref="ConversionEngine.Convert"/>, for the layouts
/// <c>LAY/shapes-basic</c>'s committed gradient does not reach: its <c>Gradient Rect</c> restated as
/// an <c>a:path</c> gradient toward a centre point, as one toward a corner, and as a 45°
/// <c>a:lin</c>; each converted, its bands rasterised by the shipped PNG back-end at the resolutions
/// a conversion asks for, and walked for a pixel lighter than both of its neighbours — the page
/// showing through between two bands (RE-1247).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a second home for the check.</b> <c>Rendlio.Render.Png.Tests</c>'
/// <c>BandedGradientRasterTests</c> makes it over the fixture's committed golden, which is a 90°
/// <c>a:lin</c>: horizontal strips, every edge on one axis. FS-19 §4 paints a band over the band
/// after it too in both of <c>GradientBands</c>' constructions, but a concentric band is up to four
/// rectangles in one op, a slanted strip's edges cross pixels on a diagonal, and no committed
/// fixture states either. So the workbook is rewritten here — the frame's stops and shading and
/// nothing else — and converted, which is the one route from a workbook to a display list this
/// assembly has.
/// </para>
/// <para>
/// <b>Only the frame's own fills are drawn.</b> They are the page's <c>fillPath</c> ops lying inside
/// the frame, whose rectangle is read off the committed golden's 64 strips. The rest of the page —
/// the other frames and the cells — is left
/// out, so nothing but the bands can put a pixel in the walk, and the selection is held to the count
/// W4202 reports.
/// </para>
/// <para>
/// <b>The walk</b> is <c>BandedGradientRasterTests</c>' — a pixel whose channel sum beats both
/// neighbours' by more than two levels, the frame's own first and last two pixels left out — down
/// the frame's centre column and along its centre row. The stops are chosen so that the ramp itself
/// never puts a lighter pixel in either walk: toward a centre point the darker stop is the focus, so
/// both walks are a valley; toward a corner, and at 45°, both are monotone.
/// </para>
/// </remarks>
public sealed class BandedGradientConversionTests
{
    /// <summary>The fixture whose workbook is rewritten.</summary>
    private const string Fixture = "LAY/shapes-basic";

    /// <summary>The drawing part the frame is in.</summary>
    private const string DrawingPart = "xl/drawings/drawing1.xml";

    /// <summary>The frame's stops as the fixture states them: white, then <c>4472C4</c>.</summary>
    private const string FixtureStops =
        "<a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"FFFFFF\"/></a:gs>"
        + "<a:gs pos=\"100000\"><a:srgbClr val=\"4472C4\"/></a:gs></a:gsLst>";

    /// <summary>The same two stops the other way round, so that a path gradient's focus is the darker.</summary>
    private const string DarkFirstStops =
        "<a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"4472C4\"/></a:gs>"
        + "<a:gs pos=\"100000\"><a:srgbClr val=\"FFFFFF\"/></a:gs></a:gsLst>";

    /// <summary>The frame's shading as the fixture states it.</summary>
    private const string FixtureShading = "<a:lin ang=\"5400000\" scaled=\"0\"/>";

    /// <summary>The frame's outline as the fixture states it, up to its fill.</summary>
    private const string FixtureOutline = "name=\"Gradient Rect\"/><xdr:cNvSpPr/></xdr:nvSpPr><xdr:spPr><a:prstGeom prst=\"rect\">";

    [Theory]
    [InlineData("centre", 96)]
    [InlineData("centre", 150)]
    [InlineData("centre", 300)]
    [InlineData("corner", 96)]
    [InlineData("corner", 150)]
    [InlineData("corner", 300)]
    [InlineData("slant", 96)]
    [InlineData("slant", 150)]
    [InlineData("slant", 300)]
    public void Shapes_basics_gradient_restated_converts_with_no_pixel_lighter_than_both_of_its_neighbours(string layout, int dpi)
    {
        (string stops, string shading) = layout switch
        {
            // §20.1.8.31: a focus with every inset at half is the box's centre point.
            "centre" => (DarkFirstStops, "<a:path path=\"rect\"><a:fillToRect l=\"50000\" t=\"50000\" r=\"50000\" b=\"50000\"/></a:path>"),

            // Left and top inset by the whole box: the focus is the bottom-right corner.
            "corner" => (FixtureStops, "<a:path path=\"rect\"><a:fillToRect l=\"100000\" t=\"100000\"/></a:path>"),

            // §20.1.8.41: 45° clockwise, unscaled — strips whose edges run on the diagonal.
            "slant" => (FixtureStops, "<a:lin ang=\"2700000\" scaled=\"0\"/>"),
            _ => throw new ArgumentOutOfRangeException(nameof(layout), layout, "no such layout"),
        };

        using var scratch = new OutputDirectory();
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: Restated(scratch.FullPath, stops, shading));

        IrPage first = IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages[0];
        (double left, double top, double right, double bottom) = Frame;

        IrFillPathOp[] bands =
        [
            .. first.Ops.OfType<IrFillPathOp>().Where(fill =>
            {
                (double l, double t, double r, double b) = Extent(fill);
                return l >= left - 0.01 && t >= top - 0.01 && r <= right + 0.01 && b <= bottom + 0.01;
            }),
        ];

        // The selection is what the frame drew: one op per band that reached the outline, the
        // number W4202 states.
        string banded = run.Report.Warnings.Single(static warning => warning.Code == ShapeWarnings.GradientBanded).Message;
        banded.ShouldBe(string.Create(CultureInfo.InvariantCulture, $"Gradient fill banded into strips; strips: {bands.Length}"));
        bands.Length.ShouldBeGreaterThanOrEqualTo(63);

        using SKSurface surface = PngRasteriser.RasterisePage(first with { Ops = [.. bands] }, dpi);
        using SKPixmap pixels = surface.PeekPixels().ShouldNotBeNull();

        double scale = dpi / 72.0;
        int column = (int)Math.Floor((left + right) / 2.0 * scale);
        int row = (int)Math.Floor((top + bottom) / 2.0 * scale);

        List<string> lighter =
        [
            .. Lighter(pixels, column, (int)Math.Ceiling(top * scale) + 1, (int)Math.Floor(bottom * scale) - 2, down: true),
            .. Lighter(pixels, row, (int)Math.Ceiling(left * scale) + 1, (int)Math.Floor(right * scale) - 2, down: false),
        ];

        // Not vacuous: both walks run through the bands rather than along one of them.
        Colours(pixels, column, (int)Math.Ceiling(top * scale), (int)Math.Floor(bottom * scale), down: true)
            .ShouldBeGreaterThanOrEqualTo(10, "the centre column crosses the bands");
        Colours(pixels, row, (int)Math.Ceiling(left * scale), (int)Math.Floor(right * scale), down: false)
            .ShouldBeGreaterThanOrEqualTo(10, "the centre row crosses the bands");

        Assert.True(
            lighter.Count == 0,
            $"'{layout}' at {dpi} dpi: {lighter.Count} pixels inside the banded gradient are lighter than both of "
                + "their neighbours — the page showing through between two bands:\n"
                + string.Join("\n", lighter));
    }

    /// <summary>
    /// A callout whose gradient closes on a corner: its tail lies past the gradient's rectangle and is the
    /// outermost ring's, while every other ring ends at that edge. In one colour from end to end, the page
    /// shows nowhere down a column through the tail, however the edge falls among the pixels.
    /// </summary>
    [Theory]
    [InlineData(96)]
    [InlineData(131)]
    [InlineData(150)]
    [InlineData(211)]
    [InlineData(300)]
    public void No_page_shows_where_a_callouts_tail_leaves_the_gradients_rectangle(int dpi)
    {
        const string stops =
            "<a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"4472C4\"/></a:gs>"
            + "<a:gs pos=\"100000\"><a:srgbClr val=\"4472C4\"/></a:gs></a:gsLst>";

        using var scratch = new OutputDirectory();
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: Restated(
            scratch.FullPath,
            stops,
            "<a:path path=\"rect\"><a:fillToRect l=\"100000\" t=\"100000\"/></a:path>",
            "wedgeRectCallout"));

        IrPage first = IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages[0];
        IrFillPathOp[] bands = [.. first.Ops.OfType<IrFillPathOp>().Where(static fill => fill.Rgba == 0x4472C4FFu)];
        (double left, double top, double right, double bottom) = Frame;
        bands.Max(static fill => Extent(fill).Bottom).ShouldBe(bottom + ((bottom - top) / 8.0), 0.01, "the tail's tip");

        using SKSurface surface = PngRasteriser.RasterisePage(first with { Ops = [.. bands] }, dpi);
        using SKPixmap pixels = surface.PeekPixels().ShouldNotBeNull();

        // The tail's base runs from a sixth to five twelfths of the width, and its tip is at 29 %.
        double scale = dpi / 72.0;
        int column = (int)Math.Floor((left + ((right - left) * 0.29)) * scale);
        int from = (int)Math.Ceiling(top * scale) + 1;
        int to = (int)Math.Floor((bottom + ((bottom - top) / 16.0)) * scale);

        Enumerable.Range(from, to - from)
            .Select(row => pixels.GetPixelColor(column, row).ToString())
            .Distinct()
            .ShouldBe(["#ff4472c4"]);
    }

    /// <summary>
    /// The frame's rectangle, as (left, top, right, bottom) in points: the extent of the committed
    /// golden's strips — polygons with no curve sharing one horizontal extent, the largest such set
    /// on page 1, as <c>BandedGradientRasterTests</c> finds them.
    /// </summary>
    private static (double Left, double Top, double Right, double Bottom) Frame { get; } = FrameOfGolden();

    private static (double Left, double Top, double Right, double Bottom) FrameOfGolden()
    {
        DocumentIr golden = IrJson.ReadUtf8(File.ReadAllBytes(Path.Combine(RepoPaths.Fixture(Fixture), "expected.ir.json")));

        (double Left, double Top, double Right, double Bottom)[] strips =
        [
            .. golden.Pages[0].Ops.OfType<IrFillPathOp>()
                .Where(static fill => fill.Path.All(static segment => segment.Cmd is 'M' or 'L' or 'Z'))
                .Select(static fill => Extent(fill))
                .GroupBy(static extent => (Math.Round(extent.Left, 3), Math.Round(extent.Right, 3)))
                .MaxBy(static group => group.Count())!,
        ];

        strips.Length.ShouldBe(64, $"{Fixture}'s golden: the gradient's 64 strips");
        return (strips.Min(static s => s.Left), strips.Min(static s => s.Top), strips.Max(static s => s.Right), strips.Max(static s => s.Bottom));
    }

    /// <summary>
    /// The fixture's workbook with the gradient frame's stops, shading and outline replaced, written into
    /// <paramref name="directory"/>; every other part is copied as it is.
    /// </summary>
    private static string Restated(string directory, string stops, string shading, string preset = "rect")
    {
        string path = Path.Combine(directory, "restated.xlsx");

        using ZipArchive source = ZipFile.OpenRead(Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx"));
        using FileStream file = File.Create(path);
        using var target = new ZipArchive(file, ZipArchiveMode.Create);

        foreach (ZipArchiveEntry entry in source.Entries)
        {
            using Stream reading = entry.Open();
            using Stream writing = target.CreateEntry(entry.FullName, CompressionLevel.Optimal).Open();

            if (!string.Equals(entry.FullName, DrawingPart, StringComparison.Ordinal))
            {
                reading.CopyTo(writing);
                continue;
            }

            using var text = new StreamReader(reading, Encoding.UTF8);
            string drawing = text.ReadToEnd();

            // The rewrite only means something if it lands on the one gradient the sheet states.
            Occurrences(drawing, FixtureStops).ShouldBe(1, $"{DrawingPart} of {Fixture}: the gradient's stops");
            Occurrences(drawing, FixtureShading).ShouldBe(1, $"{DrawingPart} of {Fixture}: the gradient's a:lin");
            Occurrences(drawing, FixtureOutline).ShouldBe(1, $"{DrawingPart} of {Fixture}: the gradient's outline");

            using var rewritten = new StreamWriter(writing, new UTF8Encoding(false));
            rewritten.Write(drawing
                .Replace(FixtureStops, stops, StringComparison.Ordinal)
                .Replace(FixtureShading, shading, StringComparison.Ordinal)
                .Replace(FixtureOutline, FixtureOutline.Replace("\"rect\"", $"\"{preset}\"", StringComparison.Ordinal), StringComparison.Ordinal));
        }

        return path;
    }

    /// <summary>
    /// The pixels of one walk, strictly between <paramref name="from"/> and <paramref name="to"/>,
    /// whose channel sum beats both neighbours' by more than two levels.
    /// </summary>
    private static List<string> Lighter(SKPixmap pixels, int at, int from, int to, bool down)
    {
        List<string> lighter = [];
        for (int i = from + 1; i < to; i++)
        {
            SKColor before = Pixel(pixels, at, i - 1, down);
            SKColor here = Pixel(pixels, at, i, down);
            SKColor after = Pixel(pixels, at, i + 1, down);

            if (Sum(here) > Sum(before) + 2 && Sum(here) > Sum(after) + 2)
            {
                lighter.Add(down
                    ? $"  row {i}, column {at}: {here} between {before} and {after}"
                    : $"  column {i}, row {at}: {here} between {before} and {after}");
            }
        }

        return lighter;
    }

    /// <summary>How many different colours one walk meets.</summary>
    private static int Colours(SKPixmap pixels, int at, int from, int to, bool down) =>
        Enumerable.Range(from, to - from).Select(i => Pixel(pixels, at, i, down)).Distinct().Count();

    private static SKColor Pixel(SKPixmap pixels, int at, int i, bool down) =>
        down ? pixels.GetPixelColor(at, i) : pixels.GetPixelColor(i, at);

    private static int Sum(SKColor colour) => colour.Red + colour.Green + colour.Blue;

    private static int Occurrences(string text, string value)
    {
        int count = 0;
        for (int at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal))
        {
            count++;
        }

        return count;
    }

    /// <summary>A fill's bounding box as (left, top, right, bottom), from its path's points.</summary>
    private static (double Left, double Top, double Right, double Bottom) Extent(IrFillPathOp fill)
    {
        double[] xs = [.. fill.Path.Where(static segment => segment.Args.Length >= 2).Select(static segment => segment.Args[0])];
        double[] ys = [.. fill.Path.Where(static segment => segment.Args.Length >= 2).Select(static segment => segment.Args[1])];
        return (xs.Min(), ys.Min(), xs.Max(), ys.Max());
    }
}
