using Rendlio.Ir;
using Rendlio.Layout;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts;

/// <summary>
/// §7.1: the gradients, patterns and pictures that fill bars, slices, areas, markers, the plot, the chart itself
/// and the boxes of its titles and its legend.
/// </summary>
internal sealed partial class ChartPlanBuilder
{
    /// <summary>The detail of every fill that is not drawn as Excel draws it: one for all, because the report keeps one for an id and a status (FS-09 §6).</summary>
    private const string FillSimplifiedDetail =
        "A gradient, pattern or picture fill is drawn more simply than Excel draws it: in one colour, in steps "
        + "of colour that can be seen or with fine lines between them, once where Excel repeats it, or without "
        + "an effect of the picture.";

    private readonly Dictionary<IrOp, FillDrawing> _fills = new(ReferenceEqualityComparer.Instance);
    private readonly List<(IrOp Shape, FillStyle Fill)> _dressed = [];
    private readonly HashSet<FillStyle> _simplified = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(ChartGradient Gradient, bool Inverted), GradientDrawing?> _gradients = [];
    private readonly Dictionary<ChartPicture, ChartImage?> _images = new(ReferenceEqualityComparer.Instance);

    /// <summary>A fill that is more than one colour, or <see langword="null"/> for any other.</summary>
    private static FillStyle? Rich(FillStyle? fill) =>
        fill is { Kind: FillKind.Gradient or FillKind.Pattern or FillKind.Picture } ? fill : null;

    /// <summary>A fill that is not drawn as Excel draws it: once in the report, however many elements have it.</summary>
    private void Simplified(FillStyle fill)
    {
        if (_simplified.Add(fill))
        {
            Warn(ChartWarnings.FillApproximatedAsSolid, []);
            Record(ChartConstruct.SeriesColors, FeatureStatus.Approximated, FillSimplifiedDetail);
        }
    }

    /// <summary>Fills a rectangle.</summary>
    /// <param name="into">Where the op goes.</param>
    /// <param name="box">The rectangle.</param>
    /// <param name="color">Its one colour, which a gradient, a pattern or a picture that cannot be drawn leaves it with; <see langword="null"/> for none.</param>
    /// <param name="fill">The gradient, the pattern or the picture, or <see langword="null"/>.</param>
    /// <param name="bar">How the bar stands that this is, or <see langword="null"/> when it is none.</param>
    /// <param name="inverted">Whether it is a negative bar that <c>c:invertIfNegative</c> turns.</param>
    private void Paint(List<IrOp> into, IrRect box, Rgba? color, FillStyle? fill, BarStand? bar = null, bool inverted = false) =>
        Dress(into, fill, color, inverted, rgba => new IrFillRectOp(box, rgba), picture => Laid(picture, fill!, box, bar));

    /// <summary>Fills an outline, which takes no picture: the IR cuts nothing to an outline.</summary>
    /// <param name="into">Where the op goes.</param>
    /// <param name="path">The outline.</param>
    /// <param name="color">As for a rectangle.</param>
    /// <param name="fill">As for a rectangle.</param>
    private void Paint(List<IrOp> into, IReadOnlyList<IrPathSeg> path, Rgba? color, FillStyle? fill) =>
        Dress(into, fill, color, inverted: false, rgba => new IrFillPathOp(path, rgba, IrFillRule.Nonzero), static _ => null);

    private void Dress(
        List<IrOp> into,
        FillStyle? fill,
        Rgba? color,
        bool inverted,
        Func<uint, IrOp> shape,
        Func<ChartPicture, FillDrawing?> picture)
    {
        FillDrawing? drawing = null;
        switch (fill)
        {
            case { Gradient: { } gradient }:
                drawing = Banded(gradient, inverted);
                break;

            case { Hatch: { Foreground: { } front, Background: { } back } hatch } when ChartHatches.TryDots(hatch.Preset, out ulong dots):
                (color, Rgba between) = inverted ? (back, front) : (front, back);
                drawing = new HatchDrawing(dots, between);
                break;

            case { Picture: { } stated }:
                drawing = picture(stated);
                break;
        }

        // A stop that cannot be read is not among those that are drawn.
        if (fill is not null && (drawing is null || fill.Gradient is { Unread: true }))
        {
            Simplified(fill);
        }

        if (drawing is null && color is null)
        {
            return;
        }

        IrOp op = shape((color ?? default).Value);
        into.Add(op);
        if (drawing is not null)
        {
            _fills.Add(op, drawing);
            _dressed.Add((op, fill!));
        }
    }

    /// <summary>A gradient as its bands take it, one for all the elements that share it; the number of bands comes later.</summary>
    private GradientDrawing? Banded(ChartGradient gradient, bool inverted)
    {
        if (_gradients.TryGetValue((gradient, inverted), out GradientDrawing? known))
        {
            return known;
        }

        GradientStop[] told = [.. Told(gradient.Stops)];
        return _gradients[(gradient, inverted)] = told.Length == 0
            ? null
            : new GradientDrawing(
                new BandedGradient(
                    [
                        .. told.Select(stop => inverted
                            ? new GradientBandStop(1.0 - stop.Position, stop.Color)
                            : new GradientBandStop(stop.Position, stop.Color)),
                    ],
                    gradient.Shading switch
                    {
                        GradientShading.Linear linear => new GradientBandLayout.Linear(linear.Angle, linear.Scaled),
                        GradientShading.Path { Kind: "circle" } => new GradientBandLayout.Circular(),
                        GradientShading.Path path => new GradientBandLayout.Concentric(Focus(path)),
                        _ => new GradientBandLayout.Linear(0.0, Scaled: false),
                    },
                    // One that is left out still makes the rest straight, but not on the way there and back (measured).
                    Straight: told.Length != gradient.Stops.Count && !ThereAndBack(gradient.Stops)),
                gradient is { TileRect: { } tile, Shading: not GradientShading.Path or GradientShading.Path { Kind: "circle" } }
                    ? Insets(tile)
                    : null,
                GradientBands.MaxCount);
    }

    /// <summary>The stops that are seen: one at each place, for Excel knows no hard edge in a chart (measured).</summary>
    /// <remarks>
    /// The one written first, but at the beginning the one written last; and at the end, where two or more stand,
    /// the last but one.
    /// </remarks>
    private static IEnumerable<GradientStop> Told(IReadOnlyList<GradientStop> stops) =>
        stops
            .GroupBy(static stop => new NumberKey(stop.Position))
            .Select(static place => place.Key.Number switch
            {
                <= 0.0 => place.Last(),
                >= 1.0 when place.Count() > 1 => place.SkipLast(1).Last(),
                _ => place.First(),
            });

    /// <summary>Whether these are three stops, the first and the last of one colour.</summary>
    private static bool ThereAndBack(IReadOnlyList<GradientStop> stops) =>
        stops.OrderBy(static stop => stop.Position).ToArray() is [var first, _, var last] && first.Color == last.Color;

    /// <summary>
    /// The one point a rectangle that is no circle begins at (measured), as insets: where the two sides of an
    /// <c>a:fillToRect</c> divide what is left between them, and the middle without one.
    /// </summary>
    private static GradientInsets Focus(GradientShading.Path path)
    {
        GradientInsets stated = path.FillToRect is { } rectangle ? Insets(rectangle) : new GradientInsets(0.5, 0.5, 0.5, 0.5);
        double x = Point(stated.Left, stated.Right);
        double y = Point(stated.Top, stated.Bottom);
        return new GradientInsets(x, y, 1.0 - x, 1.0 - y);

        // A side on the wrong side of the other one lies on it.
        static double Point(double near, double far)
        {
            double both = near + Math.Min(far, 1.0 - near);
            return both > 0.0 ? near / both : 0.0;
        }
    }

    private static GradientInsets Insets(GradientRectangle stated)
    {
        const double scale = DrawingMlColorTransforms.PercentageScale;
        return new GradientInsets(stated.Left / scale, stated.Top / scale, stated.Right / scale, stated.Bottom / scale);
    }

    /// <summary>A picture in a rectangle, or <see langword="null"/> when there is none to draw.</summary>
    private PictureDrawing? Laid(ChartPicture picture, FillStyle fill, IrRect box, BarStand? bar)
    {
        if (!_images.TryGetValue(picture, out ChartImage? image))
        {
            _images[picture] = image = _context.Pictures?.Invoke(picture);
        }

        if (image is null || !(image.Width > 0.0 && image.Height > 0.0))
        {
            return null;
        }

        if (picture.OtherEffects)
        {
            Simplified(fill);
        }

        PictureLayout? layout = (bar, picture) switch
        {
            ({ } stand, { Format: "stack" }) =>
                new StackedLayout(stand.Up, stand.NearFirst, image.Height / image.Width, LengthPt: null),
            // One unit of the axis where the file states none, and nothing at all for a picture that stands for
            // nothing (measured).
            ({ } stand, { Format: "stackScale" }) when (picture.StackUnit ?? 1.0) * stand.PointsPerUnit is >= 0.0 and var length =>
                new StackedLayout(stand.Up, stand.NearFirst, image.Height / image.Width, Math.Min(length, PictureLayout.LongestPt)),
            ({ }, { Format: "stackScale" }) => null,
            (_, { Tile: { } tile }) => Side(image.Width * tile.ScaleX) && Side(image.Height * tile.ScaleY)
                ? new TiledLayout(tile, image.Width * tile.ScaleX, image.Height * tile.ScaleY)
                : null,
            _ => new StretchedLayout(picture.FillRect is { } rectangle ? Insets(rectangle) : default),
        };

        // Excel repeats a picture that a crop adds paper to in another way than with its paper round each (measured).
        if (layout is StackedLayout or TiledLayout
            && picture.Crop is { } crop
            && Math.Min(Math.Min(crop.Left, crop.Top), Math.Min(crop.Right, crop.Bottom)) < 0)
        {
            Simplified(fill);
        }

        // One of them over the whole element, where how many there are cannot be told.
        if (layout is null)
        {
            Simplified(fill);
            layout = new StretchedLayout(default);
        }

        return layout is StretchedLayout { Insets: var insets } && insets.Of(box) is not { W: > 0.0, H: > 0.0 }
            ? null
            : new PictureDrawing(image, layout, _context.Fills.Repeated.Of(picture, image));

        static bool Side(double length) => length > 0.0 && double.IsFinite(length);
    }

    /// <summary>
    /// How many bands each gradient gets and which pictures are repeated, now that it is known how many elements
    /// share what the chart and the document have; and the entry for what that leaves to be seen.
    /// </summary>
    private void SettleFills()
    {
        int gradients = 0;
        int pictures = 0;
        foreach (FillDrawing drawing in _fills.Values)
        {
            gradients += drawing is GradientDrawing ? 1 : 0;
            pictures += drawing is PictureDrawing ? 1 : 0;
        }

        if (gradients + pictures == 0)
        {
            return;
        }

        ChartFillBudget budget = _context.Fills;
        int bands = budget.Bands.Share(ChartFillBudget.ChartBands, gradients);
        int work = budget.Work.Share(ChartFillBudget.ChartWork, gradients);
        int repeats = budget.Pictures.Share(ChartFillBudget.ChartPictures, pictures);

        foreach ((IrOp shape, FillStyle fill) in _dressed)
        {
            switch (_fills[shape])
            {
                case GradientDrawing gradient:
                    (GradientDrawing settled, long cost, bool enough) = gradient.Within(shape, bands, work);
                    _fills[shape] = settled;
                    budget.Bands.Take(settled.Count);
                    budget.Work.Take(cost);
                    if (!enough
                        || settled is { Gradient.Layout: GradientBandLayout.Linear, Tile: { } tile }
                        && (tile.Left > 0.0 || tile.Top > 0.0 || tile.Right > 0.0 || tile.Bottom > 0.0))
                    {
                        Simplified(fill);
                    }

                    break;

                case PictureDrawing picture when shape is IrFillRectOp { Rect: var box }:
                    (_, int columns, int rows) = picture.Layout.In(box, 1.0, PictureLayout.AsStated);
                    long count = (long)columns * rows;
                    if (count > repeats)
                    {
                        _fills[shape] = picture with { Layout = new StretchedLayout(default) };
                        count = 1;
                        Simplified(fill);
                    }

                    budget.Pictures.Take(count);
                    break;
            }
        }
    }

    /// <summary>The finished chart.</summary>
    private ChartPlan Finished()
    {
        SettleFills();
        Flush();
        return _isBlackAndWhite
            ? ChartBlackAndWhite.Printed(_ops, _fills, isClear: _chart.AreaFill is { Kind: FillKind.None })
            : new ChartPlan(_ops, _fills);
    }
}

/// <summary>How a bar stands, which is what pictures piled up in it go by.</summary>
/// <param name="Up">Whether it is a column and not a bar on its side.</param>
/// <param name="NearFirst">Whether they begin at its upper or its left edge.</param>
/// <param name="PointsPerUnit">How long one unit of a picture is, in points.</param>
internal readonly record struct BarStand(bool Up, bool NearFirst, double PointsPerUnit);

/// <summary>A picture that fills an element of a chart (§7.1).</summary>
/// <param name="Width">How wide it is at its own size, in points.</param>
/// <param name="Height">How high.</param>
/// <param name="Paint">Its ops for one rectangle of a page.</param>
public sealed record ChartImage(double Width, double Height, Func<IrRect, IReadOnlyList<IrOp>> Paint)
{
    /// <summary>How many dots a crop leaves of it across, or 0 where that is not known: it is drawn at the size stated then.</summary>
    public int DotsAcross { get; init; }

    /// <summary>How many it leaves down.</summary>
    public int DotsDown { get; init; }

    /// <summary>
    /// What two parts share that hold the same picture, or <see langword="null"/>: each part has a picture of its own then.
    /// </summary>
    public string? Digest { get; init; }
}

/// <summary>What the charts of one document share for fills that are more than one op each.</summary>
/// <remarks>
/// Our numbers, not Excel's. A chart of a hundred gradient bars has all the bands an eye can tell apart; a
/// hundred thousand bars, or a thousand charts of them, would make a file of gigabytes out of a small workbook.
/// </remarks>
internal sealed class ChartFillBudget
{
    /// <summary>The most bands the gradients of one chart share.</summary>
    internal const int ChartBands = 20_000;

    /// <summary>The most corners one chart's gradients hold against the edges of a band.</summary>
    internal const int ChartWork = 50_000_000;

    /// <summary>The most pictures the elements of one chart share.</summary>
    internal const int ChartPictures = 10_000;

    /// <summary>What is left of the bands.</summary>
    internal Rest Bands { get; } = new(20 * ChartBands);

    /// <summary>What is left of the work.</summary>
    internal Rest Work { get; } = new(10 * ChartWork);

    /// <summary>What is left of the pictures.</summary>
    internal Rest Pictures { get; } = new(10 * ChartPictures);

    /// <summary>How large each picture has been that the charts repeat, which later ones follow.</summary>
    internal RepeatedPictures Repeated { get; } = new();

    /// <summary>A number that is used up.</summary>
    internal sealed class Rest(int left)
    {
        private long _left = left;

        /// <summary>What each of a number of elements may take: one at least.</summary>
        internal int Share(int most, int elements) => (int)Math.Max(1, Math.Min(most, _left) / Math.Max(1, elements));

        /// <summary>Takes something away.</summary>
        internal void Take(long count) => _left = Math.Max(0, _left - count);
    }
}
