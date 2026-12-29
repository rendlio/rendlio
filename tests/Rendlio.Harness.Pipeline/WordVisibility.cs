using System.Runtime.InteropServices;

namespace Rendlio.Harness.Pipeline;

/// <summary>Whether a word both documents hold can be read on our page as on Excel's.</summary>
internal enum WordSight
{
    /// <summary>As much of it shows as on Excel's page, or Excel does not show the whole of it either.</summary>
    Whole,

    /// <summary>Excel shows the whole word and we show a part.</summary>
    CutOff,

    /// <summary>
    /// Excel shows it and we show none of it: it is cut away, covered, or as dark as what is behind it.
    /// </summary>
    Unseen,
}

/// <summary>
/// Looks at the page for the letters a PDF only says are there (FS-13 §3.2).
/// </summary>
/// <remarks>
/// <para>The text of a PDF holds a word whole even when a cell's border cuts it, a shape lies over it or it
/// is black on black. Somebody who reads the page does not have that word.</para>
/// <para>Letter by letter and not word by word, because a word can lose a letter anywhere: at its end, at
/// its beginning, and in its middle where two cells' text runs together in the document.</para>
/// <para>In doubt a letter shows. Only what Excel shows clearly can be missing from ours, and the faintest
/// ink counts there. A word that Excel cuts off too is not held against us, however much shorter ours is.
/// And a letter that something else is drawn over, such as the neighbour's text, may pass for shown. So the
/// count is a lower bound.</para>
/// </remarks>
internal static class WordVisibility
{
    // How far a pixel is from what is behind the letter, in one colour channel, to be ink. Much is asked of
    // Excel's page and little of ours, so that thin type is never the difference.
    private const int ClearInk = 64;
    private const int AnyInk = 24;

    // A letter with a quarter of it gone is damaged. One and a half pixels are what rounding and soft edges
    // can take from a letter that is whole.
    private const double Quarter = 0.25;
    private const double Rounding = 1.5;

    // The raster sets a letter down up to a pixel beside the place the document gives it: the foot of a "1"
    // can lie just under its own box.
    private const int Play = 1;

    /// <summary>Compares how a word shows on the two pages.</summary>
    /// <param name="excel">Excel's page.</param>
    /// <param name="excelWord">The word there, in one part or several.</param>
    /// <param name="ours">Our page.</param>
    /// <param name="ourWord">The same text there, in one part or several.</param>
    /// <returns>How much of it a reader of our page has.</returns>
    /// <exception cref="ArgumentNullException">Any argument is null.</exception>
    internal static WordSight Compare(
        RasterPage excel,
        IEnumerable<NormalisedToken> excelWord,
        RasterPage ours,
        IEnumerable<NormalisedToken> ourWord)
    {
        ArgumentNullException.ThrowIfNull(excel);
        ArgumentNullException.ThrowIfNull(excelWord);
        ArgumentNullException.ThrowIfNull(ours);
        ArgumentNullException.ThrowIfNull(ourWord);

        bool[] there = [.. excelWord.SelectMany(static word => word.Letters.Boxes).Select(box => Shows(excel, box, ClearInk))];
        bool[] here = [.. ourWord.SelectMany(static word => word.Letters.Boxes).Select(box => Shows(ours, box, AnyInk))];

        if (here.Length == 0 || !there.Contains(true))
        {
            return WordSight.Whole;
        }

        return !here.Contains(true) ? WordSight.Unseen
            : !there.Contains(false) && here.Contains(false) ? WordSight.CutOff
            : WordSight.Whole;
    }

    private static bool Shows(RasterPage page, RectPt box, int ink)
    {
        double scale = page.WidthPx / page.WidthPt;
        (double From, double To) across = (box.LeftPt * scale, (box.LeftPt + box.WidthPt) * scale);
        (double From, double To) down = (box.TopPt * scale, (box.TopPt + box.HeightPt) * scale);
        if (across.To <= across.From || down.To <= down.From)
        {
            // A letter without a shape, or one the reader has no box for. Nobody can miss it.
            return true;
        }

        int left = (int)Math.Floor(across.From) - Play;
        int right = (int)Math.Ceiling(across.To) + Play;
        int top = (int)Math.Floor(down.From) - Play;
        int bottom = (int)Math.Ceiling(down.To) + Play;

        if (Behind(page, left, right, top, bottom) is not { } behind)
        {
            return false;
        }

        ReadOnlySpan<byte> pixels = page.Rgb.Span;
        (int Low, int High) columns = (int.MaxValue, int.MinValue);
        (int Low, int High) rows = (int.MaxValue, int.MinValue);
        for (int y = Math.Max(0, top); y < Math.Min(bottom, page.HeightPx); y++)
        {
            for (int x = Math.Max(0, left); x < Math.Min(right, page.WidthPx); x++)
            {
                if (Apart(pixels, ((y * page.WidthPx) + x) * RasterConstants.RgbBytesPerPixel, behind) >= ink)
                {
                    columns = (Math.Min(columns.Low, x), Math.Max(columns.High, x));
                    rows = (Math.Min(rows.Low, y), Math.Max(rows.High, y));
                }
            }
        }

        // Both ways, because a cell's border through the place where a letter was cut away is ink too.
        return columns.High >= columns.Low && Filled(across, columns) && Filled(down, rows);
    }

    // How much of the letter there is, and not where: see Play.
    private static bool Filled((double From, double To) box, (int Low, int High) ink)
    {
        double size = box.To - box.From;
        return size - (ink.High - ink.Low + 1) <= Math.Max(Rounding, Quarter * size);
    }

    // The commonest colour just above and just below the letter, which is where its neighbours are not. Null
    // for a letter outside the page.
    private static (int R, int G, int B)? Behind(RasterPage page, int left, int right, int top, int bottom)
    {
        const int Rows = 2;
        const int Coarse = 8;

        ReadOnlySpan<byte> pixels = page.Rgb.Span;
        var seen = new Dictionary<(int, int, int), int>();
        ((int R, int G, int B) Colour, int Times) most = default;
        for (int row = 1; row <= Rows; row++)
        {
            foreach (int y in (ReadOnlySpan<int>)[top - row, bottom - 1 + row])
            {
                if (y < 0 || y >= page.HeightPx)
                {
                    continue;
                }

                for (int x = Math.Max(0, left); x < Math.Min(right, page.WidthPx); x++)
                {
                    int at = ((y * page.WidthPx) + x) * RasterConstants.RgbBytesPerPixel;
                    (int R, int G, int B) colour = (pixels[at], pixels[at + 1], pixels[at + 2]);
                    ref int times = ref CollectionsMarshal.GetValueRefOrAddDefault(
                        seen, (colour.R / Coarse, colour.G / Coarse, colour.B / Coarse), out _);
                    if (++times > most.Times)
                    {
                        most = (colour, times);
                    }
                }
            }
        }

        return most.Times == 0 ? null : most.Colour;
    }

    private static int Apart(ReadOnlySpan<byte> pixels, int at, (int R, int G, int B) behind) =>
        Math.Max(
            Math.Abs(pixels[at] - behind.R),
            Math.Max(Math.Abs(pixels[at + 1] - behind.G), Math.Abs(pixels[at + 2] - behind.B)));
}
