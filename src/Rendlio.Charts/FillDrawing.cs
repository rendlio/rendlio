using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Layout;
using Rendlio.Model;

namespace Rendlio.Charts;

/// <summary>
/// How an element is painted whose fill is more than one colour (FS-05 §7.1). The plan holds the element as it would
/// be painted in one colour, and this in its place on every page.
/// </summary>
/// <remarks>
/// On the page and not in the plan, because two of the three depend on it: a pattern's dots are of one size at every
/// scale and lie on a grid of the page, and how far a band runs under the next one is a matter of a viewer's pixels.
/// </remarks>
internal abstract record FillDrawing
{
    /// <summary>Paints the element.</summary>
    /// <param name="shape">The element, where it lies on the page: a <c>fillRect</c> or a <c>fillPath</c>.</param>
    /// <param name="transform">Sheet points to page points.</param>
    /// <param name="clip">The part of the page that is drawn on.</param>
    /// <param name="ops">Where the ops go.</param>
    internal abstract void Paint(IrOp shape, ChartFrameTransform transform, IrRect clip, List<IrOp> ops);

    /// <summary>The same on a sheet in black and white, where each colour prints as its grey (measured).</summary>
    /// <returns>The fill in grey.</returns>
    internal abstract FillDrawing InGrey();

    /// <summary>Whether two rectangles share a point.</summary>
    private protected static bool Meet(IrRect one, IrRect other) =>
        one.X <= other.X + other.W && other.X <= one.X + one.W && one.Y <= other.Y + other.H && other.Y <= one.Y + one.H;
}

/// <summary>A gradient, as bands of one colour each.</summary>
/// <param name="Gradient">The stops and how they run.</param>
/// <param name="Tile">
/// The insets of an <c>a:tileRect</c>, which gives the box the gradient runs over in the place of the element's own,
/// or <see langword="null"/>.
/// </param>
/// <param name="Count">The most bands it gets; a small one has no use for as many.</param>
internal sealed record GradientDrawing(BandedGradient Gradient, GradientInsets? Tile, int Count) : FillDrawing
{
    /// <summary>The gradient with as many bands as one element may have.</summary>
    /// <param name="shape">The element, in sheet points.</param>
    /// <param name="bands">The most bands it may have.</param>
    /// <param name="work">The most corners it may hold against the edges of a band.</param>
    /// <returns>The gradient, what it costs, and whether its bands are too fine to be told apart.</returns>
    internal (GradientDrawing Settled, long Work, bool Enough) Within(IrOp shape, int bands, int work)
    {
        ImmutableArray<ImmutableArray<(double X, double Y)>> outline = Outline(shape);
        if (Bounds(outline) is not { } box)
        {
            return (this with { Count = 1 }, 0, true);
        }

        IrRect laid = Tile?.Of(box) ?? box;
        (int wanted, int enough) = GradientBands.CountFor(Gradient, laid);
        long each = GradientBands.WorkFor(Gradient, laid, outline.Sum(static polygon => (long)polygon.Length));
        int most = (int)Math.Clamp(Math.Min(bands, work / each), 1, GradientBands.MaxCount);

        // The edges of translucent bands are seen however many there are: none may lie under the next one.
        bool seamless = !Gradient.Translucent || Math.Min(most, wanted) == 1;
        return (this with { Count = most }, Math.Min(most, wanted) * each, most >= enough && seamless);
    }

    /// <inheritdoc/>
    internal override void Paint(IrOp shape, ChartFrameTransform transform, IrRect clip, List<IrOp> ops)
    {
        ImmutableArray<ImmutableArray<(double X, double Y)>> outline = Outline(shape);
        if (Bounds(outline) is not { } box || !Meet(box, clip))
        {
            return;
        }

        IrRect laid = Tile?.Of(box) ?? box;
        int count = Math.Min(Count, GradientBands.CountFor(Gradient, laid).Wanted);
        int over = GradientBands.OverFor(Gradient, laid, count);
        foreach (GradientBand band in GradientBands.Band(Gradient, laid, outline, count, over))
        {
            if (band.IsEmpty || band.Color.A == 0 || Bounds(band.Painted) is not { } reach || !Meet(reach, clip))
            {
                continue;
            }

            IrOp op = BandFill.Op(band.Painted, band.Color);
            if (band.Color.IsOpaque)
            {
                ops.Add(op);
            }
            else
            {
                ops.AddRange([new IrSaveOp(), op, new IrRestoreOp()]);
            }
        }
    }

    /// <inheritdoc/>
    internal override GradientDrawing InGrey() => this with
    {
        Gradient = Gradient with { Stops = [.. Gradient.Stops.Select(static stop => stop with { Color = stop.Color.ToGrey() })] },
    };

    /// <summary>The element's outline as polygons.</summary>
    private static ImmutableArray<ImmutableArray<(double X, double Y)>> Outline(IrOp shape) => shape switch
    {
        IrFillRectOp { Rect: var rect } =>
        [
            [(rect.X, rect.Y), (rect.X + rect.W, rect.Y), (rect.X + rect.W, rect.Y + rect.H), (rect.X, rect.Y + rect.H)],
        ],
        IrFillPathOp path => BezierFlattening.Flatten([.. path.Path], BezierFlattening.TolerancePt),
        _ => [],
    };

    /// <summary>The box round all the polygons, which is what a gradient runs over whatever the element's form is.</summary>
    private static IrRect? Bounds(ImmutableArray<ImmutableArray<(double X, double Y)>> polygons)
    {
        (double left, double top) = (double.PositiveInfinity, double.PositiveInfinity);
        (double right, double bottom) = (double.NegativeInfinity, double.NegativeInfinity);
        foreach (ImmutableArray<(double X, double Y)> polygon in polygons)
        {
            foreach ((double x, double y) in polygon)
            {
                (left, top) = (Math.Min(left, x), Math.Min(top, y));
                (right, bottom) = (Math.Max(right, x), Math.Max(bottom, y));
            }
        }

        return left <= right && top <= bottom ? new IrRect(left, top, right - left, bottom - top) : null;
    }
}

/// <summary>A pattern: a picture of 8 × 8 dots that the element repeats, in its own colour and another.</summary>
/// <param name="Dots">The picture; see <see cref="ChartHatches"/>.</param>
/// <param name="Between">The colour of the dots that are not set. The others have the element's own.</param>
internal sealed record HatchDrawing(ulong Dots, Rgba Between) : FillDrawing
{
    /// <inheritdoc/>
    internal override void Paint(IrOp shape, ChartFrameTransform transform, IrRect clip, List<IrOp> ops)
    {
        // The grid begins as far before the page's corner as the sheet's own first corner lies after it, also on a
        // page that begins farther down or to the right in the sheet (measured).
        var tile = new IrTile(
            Dots, Between.Value, ChartHatches.TilePt, Phase(transform.OriginXPt), Phase(transform.OriginYPt));
        ops.Add(shape switch
        {
            IrFillRectOp rect => rect with { Tile = tile },
            IrFillPathOp path => path with { Tile = tile },
            _ => shape,
        });
    }

    /// <inheritdoc/>
    internal override HatchDrawing InGrey() => this with { Between = Between.ToGrey() };

    private static double Phase(double corner)
    {
        double phase = -corner % ChartHatches.TilePt;
        return phase < 0.0 ? phase + ChartHatches.TilePt : phase;
    }
}

/// <summary>A picture, stretched over a rectangle or repeated in it.</summary>
/// <param name="Image">The picture.</param>
/// <param name="Layout">Where it lies.</param>
/// <param name="Drawn">How large it is drawn where it is repeated; see <see cref="RepeatedPictures.Of"/>.</param>
internal sealed record PictureDrawing(ChartImage Image, PictureLayout Layout, Func<double, double, (double Width, double Height)> Drawn)
    : FillDrawing
{
    /// <inheritdoc/>
    internal override void Paint(IrOp shape, ChartFrameTransform transform, IrRect clip, List<IrOp> ops)
    {
        if (shape is not IrFillRectOp { Rect: var box } || !Meet(box, clip))
        {
            return;
        }

        (IrRect first, int columns, int rows) = Layout.In(box, transform.Scale, Drawn);
        if (columns == 0 || rows == 0)
        {
            return;
        }

        bool clipped = columns > 1
            || rows > 1
            || first.X < box.X || first.Y < box.Y || first.X + first.W > box.X + box.W || first.Y + first.H > box.Y + box.H;
        if (clipped)
        {
            ops.AddRange([new IrSaveOp(), new IrClipRectOp(box)]);
        }

        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                IrRect place = first with { X = first.X + (column * first.W), Y = first.Y + (row * first.H) };
                if (Meet(place, clip))
                {
                    ops.AddRange(Image.Paint(place));
                }
            }
        }

        if (clipped)
        {
            ops.Add(new IrRestoreOp());
        }
    }

    /// <inheritdoc/>
    /// <remarks>Who gives the picture gives it in grey (<see cref="ChartRenderContext.Pictures"/>).</remarks>
    internal override PictureDrawing InGrey() => this;
}

/// <summary>Where the pictures of a rectangle lie: the first one's place, and how many there are beside and below it.</summary>
internal abstract record PictureLayout
{
    /// <summary>Lays the pictures into the rectangle.</summary>
    /// <param name="box">The rectangle, on the page.</param>
    /// <param name="scale">The page's scale.</param>
    /// <param name="drawn">How large a picture of a width and a height is drawn where it is repeated.</param>
    internal abstract (IrRect First, int Columns, int Rows) In(
        IrRect box, double scale, Func<double, double, (double Width, double Height)> drawn);

    /// <summary>A picture that is drawn as large as the file states it.</summary>
    internal static (double Width, double Height) AsStated(double width, double height) => (width, height);

    /// <summary>Repeats a picture to all sides until it covers the rectangle.</summary>
    /// <param name="box">The rectangle.</param>
    /// <param name="one">One of the pictures as the file places it. One that is drawn larger begins at the same corner.</param>
    /// <param name="drawn">How large it is drawn.</param>
    private protected static (IrRect First, int Columns, int Rows) Repeated(
        IrRect box, IrRect one, Func<double, double, (double Width, double Height)> drawn)
    {
        (double width, double height) = drawn(one.W, one.H);
        (double x, int columns) = Along(box.X, box.W, one.X, width);
        (double y, int rows) = Along(box.Y, box.H, one.Y, height);
        return (new IrRect(x, y, width, height), columns, rows);
    }

    /// <summary>The first picture's place along one side, not after the side's beginning, and how many follow to its end.</summary>
    private static (double At, int Count) Along(double from, double length, double one, double size)
    {
        double before = (one - from) % size;
        before = before > size * Unseen ? before - size : before;
        return (from + before, Covering(length - before, size));
    }

    /// <summary>How many of a size it takes to cover a length, or more than any chart needs.</summary>
    private static int Covering(double length, double size) =>
        !(size > 0.0) || length / size >= Most ? Most : Math.Max(1, (int)Math.Ceiling((length / size) - Unseen));

    /// <summary>The part of a picture for which none is added.</summary>
    private const double Unseen = 1e-6;

    /// <summary>A number of pictures that no page shows apart.</summary>
    internal const int Most = 100_000;

    /// <summary>A length of which no page shows more than the beginning, and that a PDF can still hold.</summary>
    internal const double LongestPt = 1e9;
}

/// <summary>One picture over the whole rectangle, or over what an <c>a:fillRect</c> leaves of it.</summary>
/// <param name="Insets">The sides of the <c>a:fillRect</c>; one below 0 goes beyond the rectangle and is cut off.</param>
internal sealed record StretchedLayout(GradientInsets Insets) : PictureLayout
{
    /// <inheritdoc/>
    internal override (IrRect First, int Columns, int Rows) In(
        IrRect box, double scale, Func<double, double, (double Width, double Height)> drawn) =>
        (Insets == default ? box : Insets.Of(box) ?? box, 1, 1);
}

/// <summary>Pictures piled up in a bar, each as wide as the bar.</summary>
/// <param name="Up">Whether the bar stands upright and not on its side.</param>
/// <param name="NearFirst">Whether the pile begins at the rectangle's upper or left edge: a negative column, a positive bar on its side.</param>
/// <param name="Aspect">The picture's height by its width.</param>
/// <param name="LengthPt">How long one picture is along the bar, in sheet points; <see langword="null"/> where it keeps its shape.</param>
internal sealed record StackedLayout(bool Up, bool NearFirst, double Aspect, double? LengthPt) : PictureLayout
{
    /// <inheritdoc/>
    internal override (IrRect First, int Columns, int Rows) In(
        IrRect box, double scale, Func<double, double, (double Width, double Height)> drawn)
    {
        if (LengthPt is <= 0.0)
        {
            return (box, 0, 0);
        }

        double width = Up ? box.W : LengthPt * scale ?? box.H / Aspect;
        double height = Up ? LengthPt * scale ?? box.W * Aspect : box.H;
        return Repeated(
            box,
            new IrRect(
                Up || NearFirst ? box.X : box.X + box.W - width,
                !Up || NearFirst ? box.Y : box.Y + box.H - height,
                width,
                height),
            drawn);
    }
}

/// <summary>Pictures of one size side by side, from a corner, an edge or the middle of the rectangle.</summary>
/// <param name="Tile">What the file states.</param>
/// <param name="WidthPt">A picture's width, in sheet points.</param>
/// <param name="HeightPt">Its height.</param>
internal sealed record TiledLayout(ChartPictureTile Tile, double WidthPt, double HeightPt) : PictureLayout
{
    /// <inheritdoc/>
    internal override (IrRect First, int Columns, int Rows) In(
        IrRect box, double scale, Func<double, double, (double Width, double Height)> drawn)
    {
        (double across, double down) = Tile.Alignment switch
        {
            "t" => (0.5, 0.0),
            "tr" => (1.0, 0.0),
            "l" => (0.0, 0.5),
            "ctr" => (0.5, 0.5),
            "r" => (1.0, 0.5),
            "bl" => (0.0, 1.0),
            "b" => (0.5, 1.0),
            "br" => (1.0, 1.0),
            _ => (0.0, 0.0),
        };

        (double width, double height) = (WidthPt * scale, HeightPt * scale);
        return Repeated(
            box,
            new IrRect(
                box.X + (across * (box.W - width)) + (Tile.OffsetXPt * scale),
                box.Y + (down * (box.H - height)) + (Tile.OffsetYPt * scale),
                width,
                height),
            drawn);
    }
}
