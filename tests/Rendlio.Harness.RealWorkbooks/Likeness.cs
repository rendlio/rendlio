using Rendlio.Harness.Pipeline;

namespace Rendlio.Harness.RealWorkbooks;

/// <summary>
/// How alike two printed pages are, 0 to 100: of everything that is on the two sheets, how much is the same
/// in the same place.
/// </summary>
/// <remarks>
/// The page's mean SSIM alone says little: most of a page is white paper, white paper is alike everywhere,
/// and a page with its one line of text in the wrong place still has 0.99. So what the two pages differ by is
/// set against what each of them differs from an empty sheet by, and the paper has no weight. It is done at
/// three sizes, of which the coarsest sees only where the blocks stand, and the mean of the three is taken.
/// </remarks>
internal static class Likeness
{
    /// <summary>The highest number for two pages that are not the same picture.</summary>
    internal const double HighestUnequal = 99.9;

    private const int Sizes = 3;

    internal static double Of(RasterPage excel, RasterPage ours, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(excel);
        ArgumentNullException.ThrowIfNull(ours);

        if (excel.WidthPx == ours.WidthPx && excel.HeightPx == ours.HeightPx
            && excel.Rgb.Span.SequenceEqual(ours.Rgb.Span))
        {
            return 100.0;
        }

        int width = Math.Max(excel.WidthPx, ours.WidthPx);
        int height = Math.Max(excel.HeightPx, ours.HeightPx);
        byte[] left = RasterPairing.Pad(excel, width, height).Gray.ToArray();
        byte[] right = RasterPairing.Pad(ours, width, height).Gray.ToArray();

        double sum = 0.0;
        for (int size = 0; size < Sizes; size++)
        {
            left = Half(left, width, height);
            right = Half(right, width, height);
            width /= 2;
            height /= 2;

            byte[] paper = new byte[left.Length];
            Array.Fill(paper, RasterConstants.PadLuma);
            double most = Apart(left, paper, width, height, ct) + Apart(right, paper, width, height, ct);
            sum += most <= 0.0 ? 1.0 : Math.Clamp(1.0 - (Apart(left, right, width, height, ct) / most), 0.0, 1.0);
        }

        return Math.Min(
            Math.Round(100.0 * sum / Sizes, 1, MidpointRounding.AwayFromZero),
            HighestUnequal);
    }

    private static double Apart(byte[] a, byte[] b, int width, int height, CancellationToken ct) =>
        1.0 - (Ssim.Compute(a, b, width, height, ct).Mean ?? 1.0);

    private static byte[] Half(byte[] plane, int width, int height)
    {
        byte[] half = new byte[width / 2 * (height / 2)];
        for (int row = 0; row < height / 2; row++)
        {
            for (int column = 0; column < width / 2; column++)
            {
                int at = (2 * row * width) + (2 * column);
                half[(row * (width / 2)) + column] =
                    (byte)((plane[at] + plane[at + 1] + plane[at + width] + plane[at + width + 1] + 2) / 4);
            }
        }

        return half;
    }
}
