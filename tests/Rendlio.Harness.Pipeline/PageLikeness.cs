namespace Rendlio.Harness.Pipeline;

/// <summary>
/// How alike two printed pages are, from 0 to 100 (FS-13 §3.2).
/// </summary>
/// <remarks>
/// <para><strong>Of everything that is on the two sheets, how much is the same in the same place.</strong>
/// 100 is Excel's own page against itself. An empty sheet gets 0, and so does a page whose whole
/// content stands somewhere else.</para>
/// <para><strong>Why not the page's mean SSIM.</strong> Most of a printed page is white paper, and white
/// paper is alike everywhere: a page with one line of text in the wrong place has a mean SSIM of 0.99.
/// Here the paper has no weight. Each window's difference is set against what the two pages differ from
/// an empty sheet by, so a window that is white on both sides adds nothing to either sum.</para>
/// <para><strong>Five sizes, equally weighted.</strong> The page is looked at with one pixel to 0.96,
/// 1.92, 3.84, 7.68 and 15.36 pt. The finest sees the letters, the coarsest only where the blocks
/// stand. A page that is right but for half a point keeps about 95, one that is two points off about
/// 75, one that is ten off about 50.</para>
/// <para>Each colour channel is compared by itself, so a red cell where Excel prints a green one of the
/// same brightness counts as different.</para>
/// </remarks>
internal static class PageLikeness
{
    /// <summary>How many sizes the page is looked at in, each half the one before.</summary>
    internal const int Sizes = 5;

    /// <summary>The highest number two pages get that are not the same picture.</summary>
    internal const double HighestUnequal = 99.9;

    /// <summary>
    /// What a page may lose without being called worse. Half a point off costs about 5, so this is what a page
    /// loses that moves by a twentieth of a point, which nobody sees.
    /// </summary>
    internal const double Unseen = 0.5;

    // The coarsest size needs a window's worth of pixels on both axes: 11 windows of 11 pixels at a
    // thirty-second of the raster. Pages are padded with paper up to it, which weighs nothing.
    private const int LeastPixels = 700;

    /// <summary>Whether a page is worse than it was, by more than <see cref="Unseen"/>.</summary>
    /// <param name="was">Its number before.</param>
    /// <param name="now">Its number now.</param>
    /// <returns>True when somebody could see the difference.</returns>
    internal static bool IsWorse(double was, double now) =>
        Math.Round(was - now, 1, MidpointRounding.AwayFromZero) > Unseen;

    /// <summary>Compares two rasters of one resolution.</summary>
    /// <param name="excel">Excel's page.</param>
    /// <param name="ours">The page under test.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>0 to 100, to one decimal; 100 only for two equal pictures.</returns>
    /// <exception cref="ArgumentNullException">Either page is null.</exception>
    internal static double Compare(RasterPage excel, RasterPage ours, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(excel);
        ArgumentNullException.ThrowIfNull(ours);

        if (excel.WidthPx == ours.WidthPx && excel.HeightPx == ours.HeightPx
            && excel.Rgb.Span.SequenceEqual(ours.Rgb.Span))
        {
            return 100.0;
        }

        int width = Math.Max(Math.Max(excel.WidthPx, ours.WidthPx), LeastPixels);
        int height = Math.Max(Math.Max(excel.HeightPx, ours.HeightPx), LeastPixels);

        double[] apart = new double[Sizes];
        double[] most = new double[Sizes];
        var found = new (double Between, double FromPaper)[Sizes];

        for (int channel = 0; channel < RasterConstants.RgbBytesPerPixel; channel++)
        {
            // Black on white, as most pages are, is one picture three times: it is looked at once and counted thrice.
            if (channel == 0 || !Repeats(excel, channel) || !Repeats(ours, channel))
            {
                var left = Plane.Of(excel, channel, width, height);
                var right = Plane.Of(ours, channel, width, height);
                for (int size = 0; size < Sizes; size++)
                {
                    ct.ThrowIfCancellationRequested();
                    left = left.Half();
                    right = right.Half();
                    found[size] = Differences(left, right);
                }
            }

            for (int size = 0; size < Sizes; size++)
            {
                apart[size] += found[size].Between;
                most[size] += found[size].FromPaper;
            }
        }

        double total = 0.0;
        for (int size = 0; size < Sizes; size++)
        {
            // Nothing on either page at this size: there is nothing that could differ.
            total += most[size] <= 0.0 ? 1.0 : Math.Clamp(1.0 - (apart[size] / most[size]), 0.0, 1.0);
        }

        double likeness = Math.Round(100.0 * total / Sizes, 1, MidpointRounding.AwayFromZero);
        return Math.Min(likeness, HighestUnequal);
    }

    private static bool Repeats(RasterPage page, int channel)
    {
        ReadOnlySpan<byte> rgb = page.Rgb.Span;
        for (int at = channel; at < rgb.Length; at += RasterConstants.RgbBytesPerPixel)
        {
            if (rgb[at] != rgb[at - 1])
            {
                return false;
            }
        }

        return true;
    }

    // Per window, one minus SSIM: between the two pages, and of each page from an empty sheet. The
    // window and the two constants are RUBRIC §2's.
    private static (double Between, double FromPaper) Differences(Plane left, Plane right)
    {
        double[] meanLeft = Smooth(left.Values, left.Width, left.Height);
        double[] meanRight = Smooth(right.Values, left.Width, left.Height);
        double[] squareLeft = Smooth(Product(left.Values, left.Values), left.Width, left.Height);
        double[] squareRight = Smooth(Product(right.Values, right.Values), left.Width, left.Height);
        double[] product = Smooth(Product(left.Values, right.Values), left.Width, left.Height);

        double between = 0.0;
        double fromPaper = 0.0;
        for (int at = 0; at < meanLeft.Length; at++)
        {
            double a = meanLeft[at];
            double b = meanRight[at];
            double varianceA = squareLeft[at] - (a * a);
            double varianceB = squareRight[at] - (b * b);

            between += 1.0 - Similarity(a, b, varianceA + varianceB, product[at] - (a * b));
            fromPaper += 1.0 - Similarity(a, Paper, varianceA, 0.0);
            fromPaper += 1.0 - Similarity(b, Paper, varianceB, 0.0);
        }

        // White windows leave a rounding error of either sign behind, and a page of them must not
        // come out as a page with something on it.
        return (Math.Max(between, 0.0), fromPaper < 1e-6 ? 0.0 : fromPaper);
    }

    private const double Paper = 255.0;

    private static double Similarity(double a, double b, double variances, double covariance) =>
        ((2.0 * a * b) + SsimParameters.C1) * ((2.0 * covariance) + SsimParameters.C2)
        / (((a * a) + (b * b) + SsimParameters.C1) * (variances + SsimParameters.C2));

    private static double[] Product(double[] a, double[] b)
    {
        double[] product = new double[a.Length];
        for (int at = 0; at < a.Length; at++)
        {
            product[at] = a[at] * b[at];
        }

        return product;
    }

    private static double[] Smooth(double[] values, int width, int height)
    {
        ReadOnlySpan<double> weights = SsimParameters.Weights;
        int columns = width - SsimParameters.WindowPx + 1;
        int rows = height - SsimParameters.WindowPx + 1;

        double[] across = new double[columns * height];
        for (int row = 0; row < height; row++)
        {
            ReadOnlySpan<double> from = values.AsSpan(row * width, width);
            Span<double> to = across.AsSpan(row * columns, columns);
            for (int column = 0; column < columns; column++)
            {
                double sum = 0.0;
                for (int k = 0; k < weights.Length; k++)
                {
                    sum += weights[k] * from[column + k];
                }

                to[column] = sum;
            }
        }

        double[] smooth = new double[columns * rows];
        for (int row = 0; row < rows; row++)
        {
            Span<double> to = smooth.AsSpan(row * columns, columns);
            for (int k = 0; k < weights.Length; k++)
            {
                double weight = weights[k];
                ReadOnlySpan<double> from = across.AsSpan((row + k) * columns, columns);
                for (int column = 0; column < columns; column++)
                {
                    to[column] += weight * from[column];
                }
            }
        }

        return smooth;
    }

    private sealed record Plane(double[] Values, int Width, int Height)
    {
        internal static Plane Of(RasterPage page, int channel, int width, int height)
        {
            double[] values = new double[width * height];
            Array.Fill(values, Paper);

            ReadOnlySpan<byte> rgb = page.Rgb.Span;
            for (int row = 0; row < page.HeightPx; row++)
            {
                int from = ((row * page.WidthPx) * RasterConstants.RgbBytesPerPixel) + channel;
                int to = row * width;
                for (int column = 0; column < page.WidthPx; column++)
                {
                    values[to + column] = rgb[from + (column * RasterConstants.RgbBytesPerPixel)];
                }
            }

            return new Plane(values, width, height);
        }

        internal Plane Half()
        {
            int width = Width / 2;
            int height = Height / 2;
            double[] values = new double[width * height];
            for (int row = 0; row < height; row++)
            {
                int upper = 2 * row * Width;
                int lower = upper + Width;
                for (int column = 0; column < width; column++)
                {
                    int at = 2 * column;
                    values[(row * width) + column] = (Values[upper + at] + Values[upper + at + 1]
                        + Values[lower + at] + Values[lower + at + 1]) / 4.0;
                }
            }

            return new Plane(values, width, height);
        }
    }
}
