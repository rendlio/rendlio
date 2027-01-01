using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;

namespace Rendlio.Layout;

/// <summary>How a picture goes on beyond its own edges.</summary>
internal enum PictureEdge
{
    /// <summary>Nothing is there: what lies outside the picture is paper.</summary>
    Paper,

    /// <summary>The last pixels go on: an outline cuts the picture, and its own edge is no second one.</summary>
    Continued,

    /// <summary>The picture again, in both directions (<c>a:tile</c>).</summary>
    Repeated,
}

/// <summary>A picture that is asked for its colour at places between its pixels.</summary>
internal sealed class PictureSampler : InkSource
{
    /// <summary>How many times each side of a target pixel is asked where more than one source pixel lies under it.</summary>
    private const int Asked = 4;

    // The picture itself, or the samples of a part that are not read yet: one of the two.
    private readonly DecodedImage? _pixels;
    private readonly PictureSamples? _part;
    private readonly int _width;
    private readonly int _height;
    private readonly PictureEdge _edge;

    // From the sheet to the picture's columns and rows.
    private readonly ShapeTransform _fromSheet;

    /// <summary>Makes the sampler of one picture.</summary>
    /// <param name="pixels">Its samples.</param>
    /// <param name="edge">How it goes on beyond its edges.</param>
    /// <param name="toSheet">What takes a column and a row of it to the sheet.</param>
    internal PictureSampler(DecodedImage pixels, PictureEdge edge, ShapeTransform toSheet)
        : this(pixels, null, pixels.Width, pixels.Height, edge, toSheet)
    {
    }

    /// <summary>Makes the sampler of a part's picture, which is read when it is painted (<see cref="For"/>).</summary>
    /// <param name="part">Its samples.</param>
    /// <param name="edge">How it goes on beyond its edges.</param>
    /// <param name="toSheet">What takes a column and a row of it to the sheet.</param>
    internal PictureSampler(PictureSamples part, PictureEdge edge, ShapeTransform toSheet)
        : this(null, part, part.Width, part.Height, edge, toSheet)
    {
    }

    private PictureSampler(
        DecodedImage? pixels,
        PictureSamples? part,
        int width,
        int height,
        PictureEdge edge,
        ShapeTransform toSheet)
    {
        _pixels = pixels;
        _part = part;
        _width = width;
        _height = height;
        _edge = edge;
        _fromSheet = toSheet.Inverse() ?? default;
        IsDrawn = toSheet.Inverse() is not null;
        PerPoint = Math.Sqrt(Math.Max(
            (_fromSheet.A * _fromSheet.A) + (_fromSheet.B * _fromSheet.B),
            (_fromSheet.C * _fromSheet.C) + (_fromSheet.D * _fromSheet.D)));
        ToSheet = toSheet;
    }

    /// <inheritdoc/>
    internal override bool IsDrawn { get; }

    /// <inheritdoc/>
    internal override double PerPoint { get; }

    /// <inheritdoc/>
    internal override (double X, double Y)? Corner => ToSheet is { B: 0.0, C: 0.0 } ? (ToSheet.E, ToSheet.F) : null;

    /// <summary>What takes a column and a row of the picture to the sheet.</summary>
    private ShapeTransform ToSheet { get; }

    /// <inheritdoc/>
    internal override InkSource Moved(ShapeTransform by) =>
        new PictureSampler(_pixels, _part, _width, _height, _edge, ShapeTransform.Compose(by, ToSheet));

    /// <inheritdoc/>
    internal override bool Describe(BinaryWriter to)
    {
        to.Write(_part?.Name ?? string.Empty);
        if (_pixels is { } pixels)
        {
            to.Write(_width);
            to.Write(_height);
            to.Write(pixels.Rgb);
            to.Write(pixels.Alpha is not null);
            to.Write(pixels.Alpha ?? []);
        }

        to.Write((int)_edge);
        FrameLook.Describe(to, ToSheet);
        return true;
    }

    /// <summary>
    /// The same picture with so few pixels that no two of them lie under a quarter of a target pixel: the mean of
    /// each block of them.
    /// </summary>
    /// <param name="perPoint">The target's pixels on a point.</param>
    /// <returns>This sampler where nothing has to be read or put together.</returns>
    internal override InkSource For(double perPoint)
    {
        int across = Blocks(_fromSheet.A, _fromSheet.C, _width, perPoint);
        int down = Blocks(_fromSheet.B, _fromSheet.D, _height, perPoint);
        if (_pixels is not null && across == _width && down == _height)
        {
            return this;
        }

        double wide = (double)_width / across;
        double high = (double)_height / down;
        return new PictureSampler(
            _part?.Reduced(across, down) ?? InkCanvas.Reduced(_pixels!, across, down),
            _edge,
            ShapeTransform.Compose(ToSheet, new ShapeTransform(wide, 0.0, 0.0, high, 0.0, 0.0)));
    }

    private static int Blocks(double x, double y, int pixels, double perPoint)
    {
        double under = Math.Sqrt((x * x) + (y * y)) / perPoint;
        return under < 2.0 ? pixels : (int)Math.Clamp(Math.Ceiling(pixels / Math.Floor(under)), 1.0, pixels);
    }

    /// <inheritdoc/>
    internal override (float R, float G, float B, float A) At(double x, double y, double side)
    {
        (double u, double v) = _fromSheet.Apply(x, y);
        double half = side / 2.0;
        double reachU = (Math.Abs(_fromSheet.A) + Math.Abs(_fromSheet.C)) * half;
        double reachV = (Math.Abs(_fromSheet.B) + Math.Abs(_fromSheet.D)) * half;
        if (Math.Floor(u - reachU) == Math.Floor(u + reachU) && Math.Floor(v - reachV) == Math.Floor(v + reachV))
        {
            return Pixel(u, v);
        }

        (float r, float g, float b, float a) = (0.0f, 0.0f, 0.0f, 0.0f);
        for (int down = 0; down < Asked; down++)
        {
            double dy = (((down + 0.5) / Asked) - 0.5) * side;
            for (int across = 0; across < Asked; across++)
            {
                double dx = (((across + 0.5) / Asked) - 0.5) * side;
                (float pr, float pg, float pb, float pa) = Pixel(
                    u + (_fromSheet.A * dx) + (_fromSheet.C * dy),
                    v + (_fromSheet.B * dx) + (_fromSheet.D * dy));
                r += pr;
                g += pg;
                b += pb;
                a += pa;
            }
        }

        const float share = 1.0f / (Asked * Asked);
        return (r * share, g * share, b * share, a * share);
    }

    private (float R, float G, float B, float A) Pixel(double u, double v)
    {
        if (!double.IsFinite(u) || !double.IsFinite(v))
        {
            return default;
        }

        switch (_edge)
        {
            case PictureEdge.Paper when u < 0.0 || v < 0.0 || u >= _width || v >= _height:
                return default;

            case PictureEdge.Repeated:
                u -= Math.Floor(u / _width) * _width;
                v -= Math.Floor(v / _height) * _height;
                break;

            default:
                break;
        }

        int column = (int)Math.Clamp(u, 0.0, _width - 1);
        int row = (int)Math.Clamp(v, 0.0, _height - 1);
        int at = (row * _width) + column;
        byte[] rgb = _pixels!.Rgb;
        float alpha = _pixels.Alpha is { } plane ? plane[at] / 255.0f : 1.0f;
        return (rgb[at * 3] * alpha, rgb[(at * 3) + 1] * alpha, rgb[(at * 3) + 2] * alpha, alpha);
    }
}

/// <summary>One thing painted on a grid: a colour, or a picture, a pattern or a gradient, inside an outline.</summary>
/// <param name="Outline">What it covers.</param>
/// <param name="Color">The colour, where it is one.</param>
/// <param name="Source">What it is painted with where that is no single colour, or null.</param>
/// <param name="Shade">The shading mode of the path it fills (FS-19 §2.1), for a source.</param>
internal sealed record InkLayer(InkOutline Outline, Rgba Color, InkSource? Source = null, GeometryPathFill Shade = GeometryPathFill.Norm);

/// <summary>
/// The pixels this module makes itself: what the IR has no operator for — a picture that is turned or cut, a
/// shadow, a glow — is painted here and goes to the page as a PNG with alpha (FS-19 §6).
/// </summary>
internal static class InkCanvas
{
    /// <summary>The least standard deviation, in pixels, that a spread shows from.</summary>
    private const double LeastSpread = 0.05;

    /// <summary>Paints layers over each other on an empty grid.</summary>
    /// <param name="layers">The layers, the lowest first. Each is spent by it.</param>
    /// <param name="grid">The grid.</param>
    /// <param name="governor">The run's governor, whose clock runs on.</param>
    /// <param name="bare">What a pixel without ink holds in each colour. Nothing shows of it but where a viewer mixes neighbours.</param>
    /// <returns>The pixels.</returns>
    internal static DecodedImage Paint(IReadOnlyList<InkLayer> layers, InkGrid grid, ResourceGovernor governor, byte bare = 0)
    {
        byte[] rgb = new byte[grid.Pixels * 3];
        rgb.AsSpan().Fill(bare);
        byte[] alpha = new byte[grid.Pixels];
        Rows(layers, grid, governor, (row, ink) =>
        {
            int at = row * grid.Width;
            for (int column = 0; column < grid.Width; column++, at++)
            {
                float a = ink.A[column];
                if (a <= 0.0f)
                {
                    continue;
                }

                rgb[at * 3] = Byte(ink.R[column] / a);
                rgb[(at * 3) + 1] = Byte(ink.G[column] / a);
                rgb[(at * 3) + 2] = Byte(ink.B[column] / a);
                alpha[at] = Byte(a * 255.0f);
            }
        });

        return new DecodedImage(grid.Width, grid.Height, rgb, alpha);
    }

    /// <summary>How much ink layers leave on each pixel, whatever its colour.</summary>
    /// <param name="layers">The layers, the lowest first. Each is spent by it.</param>
    /// <param name="grid">The grid.</param>
    /// <param name="governor">The run's governor, whose clock runs on.</param>
    /// <param name="any">Whether the faintest ink counts as full: what is there, and not how strong it is.</param>
    /// <returns>One number from 0 to 1 per pixel.</returns>
    internal static float[] Mask(IReadOnlyList<InkLayer> layers, InkGrid grid, ResourceGovernor governor, bool any = false)
    {
        float[] mask = new float[grid.Pixels];
        Rows(layers, grid, governor, (row, ink) => ink.A.AsSpan().CopyTo(mask.AsSpan(row * grid.Width)), any);
        return mask;
    }

    /// <summary>One colour, as strong at each pixel as a mask says.</summary>
    /// <param name="mask">The mask.</param>
    /// <param name="grid">Its grid.</param>
    /// <param name="color">The colour, whose own alpha counts as well.</param>
    /// <returns>The pixels.</returns>
    internal static DecodedImage Tinted(float[] mask, InkGrid grid, Rgba color)
    {
        byte[] rgb = new byte[mask.Length * 3];
        byte[] alpha = new byte[mask.Length];
        for (int at = 0; at < mask.Length; at++)
        {
            rgb[at * 3] = color.R;
            rgb[(at * 3) + 1] = color.G;
            rgb[(at * 3) + 2] = color.B;
            alpha[at] = Byte(mask[at] * color.A);
        }

        return new DecodedImage(grid.Width, grid.Height, rgb, alpha);
    }

    private sealed class InkRow(int width)
    {
        internal float[] R { get; } = new float[width];

        internal float[] G { get; } = new float[width];

        internal float[] B { get; } = new float[width];

        internal float[] A { get; } = new float[width];

        internal void Clear()
        {
            Array.Clear(R);
            Array.Clear(G);
            Array.Clear(B);
            Array.Clear(A);
        }

        internal void Over(int column, float r, float g, float b, float a)
        {
            float left = 1.0f - a;
            R[column] = r + (R[column] * left);
            G[column] = g + (G[column] * left);
            B[column] = b + (B[column] * left);
            A[column] = a + (A[column] * left);
        }
    }

    private static void Rows(
        IReadOnlyList<InkLayer> layers,
        InkGrid grid,
        ResourceGovernor governor,
        Action<int, InkRow> done,
        bool any = false)
    {
        var ink = new InkRow(grid.Width);
        float[] coverage = new float[grid.Width];
        double side = 1.0 / grid.PerPoint;
        InkSource?[] sources = [.. layers.Select(layer => layer.Source?.For(grid.PerPoint))];

        var rows = CheckpointCounter.PerEntry(governor, PipelineStage.Layout);
        for (int row = 0; row < grid.Height; row++)
        {
            rows.Advance();
            ink.Clear();
            double y = grid.Y + ((row + 0.5) * side);
            for (int at = 0; at < layers.Count; at++)
            {
                InkLayer layer = layers[at];
                if (!layer.Outline.Cover(row, coverage))
                {
                    continue;
                }

                float strength = any && layer.Color.A > 0 ? 1.0f : layer.Color.A / 255.0f;
                for (int column = 0; column < coverage.Length; column++)
                {
                    float covered = Math.Min(coverage[column], 1.0f);
                    if (covered <= 0.0f)
                    {
                        continue;
                    }

                    if (sources[at] is { } source)
                    {
                        (float r, float g, float b, float a) = source.At(grid.X + ((column + 0.5) * side), y, side);
                        if (layer.Shade is not (GeometryPathFill.Norm or GeometryPathFill.None) && a > 0.0f)
                        {
                            Rgba shaded = ShapeStyleTables.Shaded(
                                Rgba.FromRgb(Byte(r / a), Byte(g / a), Byte(b / a)), layer.Shade);
                            (r, g, b) = (shaded.R * a, shaded.G * a, shaded.B * a);
                        }

                        ink.Over(column, r * covered, g * covered, b * covered, (any && a > 0.0f ? 1.0f : a) * covered);
                    }
                    else
                    {
                        float a = covered * strength;
                        ink.Over(column, layer.Color.R * a, layer.Color.G * a, layer.Color.B * a, a);
                    }
                }
            }

            done(row, ink);
        }
    }

    private static byte Byte(float value) => (byte)Math.Clamp((int)(value + 0.5f), 0, 255);

    /// <summary>A picture with fewer pixels, each the mean of the ones it stands for.</summary>
    /// <param name="source">The picture.</param>
    /// <param name="width">The columns to leave: no more than it has.</param>
    /// <param name="height">The rows to leave.</param>
    /// <returns>The smaller picture.</returns>
    internal static DecodedImage Reduced(DecodedImage source, int width, int height)
    {
        byte[] rgb = new byte[width * height * 3];
        byte[]? alpha = source.Alpha is null ? null : new byte[width * height];
        long[] sums = new long[width * 4];
        int[] cells = new int[source.Width];
        int[] columns = new int[width];
        for (int column = 0; column < width; column++)
        {
            int first = (int)((long)column * source.Width / width);
            int next = (int)((long)(column + 1) * source.Width / width);
            cells.AsSpan(first, next - first).Fill(column * 4);
            columns[column] = next - first;
        }

        int from = 0;
        for (int row = 0; row < height; row++)
        {
            int to = (int)((long)(row + 1) * source.Height / height);
            Array.Clear(sums);
            for (int line = from; line < to; line++)
            {
                int at = line * source.Width;
                for (int column = 0; column < source.Width; column++, at++)
                {
                    int cell = cells[column];
                    int a = source.Alpha?[at] ?? 255;
                    sums[cell] += source.Rgb[at * 3] * a;
                    sums[cell + 1] += source.Rgb[(at * 3) + 1] * a;
                    sums[cell + 2] += source.Rgb[(at * 3) + 2] * a;
                    sums[cell + 3] += a;
                }
            }

            for (int column = 0; column < width; column++)
            {
                int at = (row * width) + column;
                int cell = column * 4;
                long a = sums[cell + 3];
                if (a > 0)
                {
                    rgb[at * 3] = (byte)((sums[cell] + (a / 2)) / a);
                    rgb[(at * 3) + 1] = (byte)((sums[cell + 1] + (a / 2)) / a);
                    rgb[(at * 3) + 2] = (byte)((sums[cell + 2] + (a / 2)) / a);
                }

                if (alpha is not null)
                {
                    long under = (long)columns[column] * (to - from);
                    alpha[at] = (byte)((a + (under / 2)) / under);
                }
            }

            from = to;
        }

        return new DecodedImage(width, height, rgb, alpha);
    }

    /// <summary>
    /// Spreads a mask as a bell curve of a given width does: three passes of a box whose two ends count for a
    /// part, so that each has exactly a third of the curve's variance.
    /// </summary>
    /// <param name="mask">The mask, written over.</param>
    /// <param name="grid">Its grid; what lies outside it is empty.</param>
    /// <param name="sigma">The curve's standard deviation, in pixels.</param>
    internal static void Blur(float[] mask, InkGrid grid, double sigma)
    {
        if (!(sigma > LeastSpread))
        {
            return;
        }

        // What is spread over many times the grid is gone from it, and a box of that width is no count of pixels.
        sigma = Math.Min(sigma, 4.0 * Math.Max(grid.Width, grid.Height));
        double variance = sigma * sigma / 3.0;
        int radius = (int)((Math.Sqrt((12.0 * variance) + 1.0) - 1.0) / 2.0);
        double end = ((2 * radius) + 1) * ((radius * (radius + 1.0)) - (3.0 * variance))
            / (6.0 * (variance - ((radius + 1.0) * (radius + 1.0))));
        double whole = 1.0 / ((2 * radius) + 1 + (2.0 * end));

        double[] line = new double[Math.Max(grid.Width, grid.Height)];
        double[] spread = new double[line.Length];
        for (int row = 0; row < grid.Height; row++)
        {
            Lines(mask, row * grid.Width, 1, grid.Width);
        }

        for (int column = 0; column < grid.Width; column++)
        {
            Lines(mask, column, grid.Width, grid.Height);
        }

        void Lines(float[] plane, int start, int step, int count)
        {
            for (int at = 0; at < count; at++)
            {
                line[at] = plane[start + (at * step)];
            }

            for (int pass = 0; pass < 3; pass++)
            {
                double sum = 0.0;
                for (int at = 0; at < Math.Min(radius, count); at++)
                {
                    sum += line[at];
                }

                for (int at = 0; at < count; at++)
                {
                    // The box holds at − radius … at + radius, and a part of the pixel on each side of it.
                    sum += at + radius < count ? line[at + radius] : 0.0;
                    double near = at - radius - 1 >= 0 ? line[at - radius - 1] : 0.0;
                    double far = at + radius + 1 < count ? line[at + radius + 1] : 0.0;
                    spread[at] = Math.Max(0.0, (sum + (end * (near + far))) * whole);
                    sum -= at - radius >= 0 ? line[at - radius] : 0.0;
                }

                (line, spread) = (spread, line);
            }

            for (int at = 0; at < count; at++)
            {
                plane[start + (at * step)] = (float)line[at];
            }
        }
    }

    /// <summary>A picture spread as <see cref="Blur"/> spreads a mask, each colour as strong as its alpha.</summary>
    /// <param name="picture">The picture, with an alpha plane.</param>
    /// <param name="grid">Its grid.</param>
    /// <param name="sigma">The curve's standard deviation, in pixels.</param>
    /// <returns>The spread picture, or the same one where nothing is spread.</returns>
    internal static DecodedImage Blurred(DecodedImage picture, InkGrid grid, double sigma)
    {
        if (!(sigma > LeastSpread))
        {
            return picture;
        }

        byte[] alpha = new byte[picture.Alpha!.Length];
        byte[] rgb = new byte[alpha.Length * 3];
        float[] strength = new float[alpha.Length];
        for (int at = 0; at < strength.Length; at++)
        {
            strength[at] = picture.Alpha[at] / 255.0f;
        }

        float[] whole = [.. strength];
        Blur(whole, grid, sigma);
        float[] plane = new float[alpha.Length];
        for (int channel = 0; channel < 3; channel++)
        {
            for (int at = 0; at < plane.Length; at++)
            {
                plane[at] = picture.Rgb[(at * 3) + channel] * strength[at];
            }

            Blur(plane, grid, sigma);
            for (int at = 0; at < plane.Length; at++)
            {
                rgb[(at * 3) + channel] = whole[at] > 0.0f ? Byte(plane[at] / whole[at]) : (byte)0;
            }
        }

        for (int at = 0; at < alpha.Length; at++)
        {
            alpha[at] = Byte(whole[at] * 255.0f);
        }

        return new DecodedImage(picture.Width, picture.Height, rgb, alpha);
    }

    /// <summary>The mask of everything within a distance of the ink: a mask spread by a round pen.</summary>
    /// <param name="mask">The mask; a pixel counts as ink from half on.</param>
    /// <param name="grid">Its grid.</param>
    /// <param name="by">The distance, in pixels.</param>
    /// <returns>The wider mask.</returns>
    internal static float[] Grown(float[] mask, InkGrid grid, double by)
    {
        double[] squares = Distances(grid, at => mask[at] >= 0.5f, outside: false);
        float[] grown = new float[mask.Length];
        for (int at = 0; at < grown.Length; at++)
        {
            grown[at] = (float)Math.Clamp(by + 1.0 - Math.Sqrt(squares[at]), 0.0, 1.0);
        }

        return grown;
    }

    /// <summary>The mask of everything farther than a distance from what is not ink.</summary>
    /// <param name="mask">The mask; a pixel counts as ink from half on.</param>
    /// <param name="grid">Its grid; outside it there is none.</param>
    /// <param name="by">The distance, in pixels.</param>
    /// <returns>The narrower mask.</returns>
    internal static float[] Shrunk(float[] mask, InkGrid grid, double by)
    {
        double[] squares = Distances(grid, at => mask[at] < 0.5f, outside: true);
        float[] shrunk = new float[mask.Length];
        for (int at = 0; at < shrunk.Length; at++)
        {
            shrunk[at] = (float)Math.Clamp(Math.Sqrt(squares[at]) - by, 0.0, 1.0);
        }

        return shrunk;
    }

    /// <summary>
    /// The square of each pixel's distance to the nearest one that counts, exactly: down the columns first, then
    /// along each row the lowest of the parabolas that the columns give.
    /// </summary>
    private static double[] Distances(InkGrid grid, Func<int, bool> counts, bool outside)
    {
        int width = grid.Width;
        int height = grid.Height;
        double far = 4.0 * ((double)width + height) * ((double)width + height);
        double[] squares = new double[(long)width * height];
        for (int column = 0; column < width; column++)
        {
            double since = outside ? 0.0 : far;
            for (int row = 0; row < height; row++)
            {
                int at = (row * width) + column;
                since = counts(at) ? 0.0 : since + 1.0;
                squares[at] = since;
            }

            since = outside ? 0.0 : far;
            for (int row = height - 1; row >= 0; row--)
            {
                int at = (row * width) + column;
                since = squares[at] == 0.0 ? 0.0 : since + 1.0;
                double nearest = Math.Min(squares[at], since);
                squares[at] = nearest >= far ? far : nearest * nearest;
            }
        }

        // The parabolas on the lower envelope, by the column of their lowest point, and where each begins. Paper
        // beside the grid is two more columns, at −1 and at its width.
        int[] roots = new int[width + 2];
        double[] begins = new double[width + 3];
        double[] line = new double[width + 2];
        for (int row = 0; row < height; row++)
        {
            int start = row * width;
            line[0] = outside ? 0.0 : far;
            line[^1] = line[0];
            squares.AsSpan(start, width).CopyTo(line.AsSpan(1));

            int last = 0;
            roots[0] = 0;
            begins[0] = double.NegativeInfinity;
            begins[1] = double.PositiveInfinity;
            for (int at = 1; at < line.Length; at++)
            {
                double meets = Meets(line, roots[last], at);
                while (meets <= begins[last])
                {
                    last--;
                    meets = Meets(line, roots[last], at);
                }

                last++;
                roots[last] = at;
                begins[last] = meets;
                begins[last + 1] = double.PositiveInfinity;
            }

            last = 0;
            for (int at = 1; at <= width; at++)
            {
                while (begins[last + 1] < at)
                {
                    last++;
                }

                double away = at - roots[last];
                squares[start + at - 1] = Math.Min(far, (away * away) + line[roots[last]]);
            }
        }

        return squares;
    }

    private static double Meets(double[] line, int one, int other) =>
        ((line[other] + ((double)other * other)) - (line[one] + ((double)one * one))) / (2.0 * (other - one));
}
