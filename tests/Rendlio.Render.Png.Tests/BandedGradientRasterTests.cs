using Rendlio.Ir;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// FS-19 §4's banded gradient as this back-end draws it: <c>LAY/shapes-basic</c>'s
/// <c>Gradient Rect</c>, read from the committed golden — the display list the layout stage emits for
/// it (RE-1162 phase 4b) — and rasterised at the resolutions a conversion asks for.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is held is the picture, not the construction.</b> A gradient banded into strips
/// approximates a ramp, and a ramp has no pixel row lighter than both of its neighbours: every row
/// between two bands is a mix of those two bands' colours. A row that is lighter than both has
/// mixed in something else — the page background, showing through the shape's own fill. Down a
/// column through a white-to-<c>4472C4</c> ramp that is a row standing out against the rows either
/// side of it, so the check is a local maximum of the channel sum, with two levels of slack for
/// rounding.
/// </para>
/// <para>
/// <b>Why it can happen at all.</b> FS-07 §11 fills every path antialiased. Two fills that only
/// abut along an edge falling inside a pixel each cover that pixel partly, and the second is
/// composited over a pixel the first left partly page-coloured, so the page is never fully covered
/// there — the conflation artefact of abutting antialiased fills. Where the shared edge lands on a
/// pixel boundary nothing shows. The rest of this project measures at 144 dpi so that the edges of
/// its hand-authored pages land on whole pixels; a gradient's band edges fall wherever the frame and
/// the band count put them, so this class measures at the resolutions a conversion asks for —
/// <c>PngGeometry.MinimumDpi</c>, <c>ConvertOptions.DefaultDpi</c> (150, the <c>--dpi</c> default)
/// and 300.
/// </para>
/// <para>
/// <b>Not vacuous in either direction.</b> The control row paints the same bands cumulatively —
/// each from its own top edge down to the frame's bottom, in the same order, so every shared edge
/// lies over a band already painted in full — and that picture passes the same check. So the check
/// measures the page showing through and nothing else, and any construction that leaves no pixel
/// under an edge unpainted satisfies it.
/// </para>
/// </remarks>
public sealed class BandedGradientRasterTests
{
    /// <summary>The fixture's committed display list.</summary>
    private const string Golden = "LAY/shapes-basic/expected.ir.json";

    [Theory]
    [InlineData(96)]
    [InlineData(150)]
    [InlineData(300)]
    public void Shapes_basics_gradient_rect_rasterises_with_no_row_lighter_than_both_of_its_neighbours(int dpi)
    {
        (IrPage page, IrFillPathOp[] bands) = GradientPage();

        List<string> lighter = LighterRows(page, bands, dpi);

        Assert.True(
            lighter.Count == 0,
            $"At {dpi} dpi, {lighter.Count} rows inside the banded gradient are lighter than both of their "
                + "neighbours — the page showing through between two abutting bands:\n"
                + string.Join("\n", lighter));
    }

    [Theory]
    [InlineData(96)]
    [InlineData(150)]
    [InlineData(300)]
    public void The_same_bands_painted_cumulatively_pass_the_same_check(int dpi)
    {
        (IrPage page, IrFillPathOp[] bands) = GradientPage();
        double bottom = bands.Max(static band => Extent(band).Bottom);

        // Each band's rectangle stretched from its own top edge to the frame's bottom, colour and
        // order unchanged: the band after it is drawn over a pixel this one has already covered.
        Dictionary<IrFillPathOp, IrFillPathOp> stretched = bands.ToDictionary(
            static band => band,
            band =>
            {
                (double left, double top, double right, _) = Extent(band);
                return band with
                {
                    Path =
                    [
                        new IrPathSeg('M', [left, top]),
                        new IrPathSeg('L', [right, top]),
                        new IrPathSeg('L', [right, bottom]),
                        new IrPathSeg('L', [left, bottom]),
                        new IrPathSeg('Z', []),
                    ],
                };
            });

        IrPage cumulative = page with
        {
            Ops = [.. page.Ops.Select(op => op is IrFillPathOp fill && stretched.TryGetValue(fill, out IrFillPathOp? wide) ? wide : op)],
        };

        List<string> lighter = LighterRows(cumulative, [.. bands.Select(band => stretched[band])], dpi);

        Assert.True(lighter.Count == 0, string.Join("\n", lighter));
    }

    /// <summary>
    /// The golden's first page with the ops this front draws without a face or image seam — the
    /// shapes, not the sheet's text — and the gradient's bands among them.
    /// </summary>
    /// <remarks>
    /// The bands are found by what they are rather than by where the fixture puts them: polygons with
    /// no curve, sharing one horizontal extent — a 90° <c>a:lin</c>'s strips span the frame's whole
    /// width — and the largest such set on the page. Every other frame on the page is one fill.
    /// </remarks>
    private static (IrPage Page, IrFillPathOp[] Bands) GradientPage()
    {
        DocumentIr document = IrJson.ReadUtf8(SpecFixtures.ReadAllBytes(Golden));
        IrPage first = document.Pages[0];

        IrFillPathOp[] bands =
        [
            .. first.Ops.OfType<IrFillPathOp>()
                .Where(static fill => fill.Path.All(static segment => segment.Cmd is 'M' or 'L' or 'Z'))
                .GroupBy(static fill => (Math.Round(Extent(fill).Left, 3), Math.Round(Extent(fill).Right, 3)))
                .MaxBy(static group => group.Count())!,
        ];

        Assert.True(bands.Length >= 2, $"{Golden}: no banded gradient found on page 1 ({bands.Length} candidate fill).");

        IrPage drawable = first with { Ops = [.. first.Ops.Where(static op => op is not IrTextOp and not IrImageOp)] };
        return (drawable, bands);
    }

    /// <summary>
    /// The rows, down a column through the middle of the bands, whose channel sum exceeds both
    /// neighbours' by more than two levels — the shape's own first and last rows left out, because
    /// there the shape's edge is antialiased against the page by design.
    /// </summary>
    private static List<string> LighterRows(IrPage page, IrFillPathOp[] bands, int dpi)
    {
        double scale = dpi / 72.0;
        double left = bands.Min(static band => Extent(band).Left);
        double right = bands.Max(static band => Extent(band).Right);
        double top = bands.Min(static band => Extent(band).Top);
        double bottom = bands.Max(static band => Extent(band).Bottom);

        int x = (int)Math.Floor((left + right) / 2.0 * scale);
        int first = (int)Math.Ceiling(top * scale) + 1;
        int last = (int)Math.Floor(bottom * scale) - 2;

        using RasterisedPage raster = new(page, dpi);

        List<string> lighter = [];
        for (int y = first + 1; y < last; y++)
        {
            SKColor above = raster.At(x, y - 1);
            SKColor here = raster.At(x, y);
            SKColor below = raster.At(x, y + 1);

            if (Sum(here) > Sum(above) + 2 && Sum(here) > Sum(below) + 2)
            {
                lighter.Add($"  row {y}, column {x}: {here} between {above} and {below}");
            }
        }

        return lighter;
    }

    private static int Sum(SKColor colour) => colour.Red + colour.Green + colour.Blue;

    /// <summary>A fill's bounding box as (left, top, right, bottom), from its path's points.</summary>
    private static (double Left, double Top, double Right, double Bottom) Extent(IrFillPathOp fill)
    {
        double[] xs = [.. fill.Path.Where(static segment => segment.Args.Length >= 2).Select(static segment => segment.Args[0])];
        double[] ys = [.. fill.Path.Where(static segment => segment.Args.Length >= 2).Select(static segment => segment.Args[1])];
        return (xs.Min(), ys.Min(), xs.Max(), ys.Max());
    }
}
