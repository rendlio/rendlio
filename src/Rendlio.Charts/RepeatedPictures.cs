namespace Rendlio.Charts;

/// <summary>How large Excel draws a picture that an element repeats (FS-05 §7.1, measured).</summary>
/// <remarks>
/// <para>
/// Excel puts a repeated picture into the document once, with as many dots as the largest use of it so far needs on
/// paper, and lays every use out by the dots that this one alone needs. So the first use has the size that the file
/// states, and so has each larger one; a smaller one after them is drawn too large, by up to three dots of the printer
/// for one of the picture.
/// </para>
/// <para>One of these for a document, asked in the order in which its pages are painted.</para>
/// </remarks>
internal sealed class RepeatedPictures
{
    /// <summary>A dot of the printer that Excel measures by, 600 to the inch.</summary>
    internal const double PrinterDotPt = 0.12;

    /// <summary>The longest side of a repeated picture, in dots. A longer one is made smaller first.</summary>
    private const int LongestSide = 1536;

    /// <summary>How many dots to the inch a picture may have on paper before Excel leaves some out.</summary>
    private const double MostDotsPerInch = 275.0;

    /// <summary>Of how many dots of the printer it then makes one: 200 to the inch are left.</summary>
    private const double Together = 3.0;

    private readonly Dictionary<(ChartPicture Picture, int Across, int Down), (double Across, double Down)> _held = [];

    /// <summary>How large one of the pictures is drawn, asked with the width and the height that the file gives it on the page.</summary>
    /// <param name="picture">The picture as the file states it. Two that differ in how they are laid alone are one.</param>
    /// <param name="image">Its dots, and what it shares with the same picture in another part.</param>
    /// <returns>The question. Each answer counts as a use.</returns>
    internal Func<double, double, (double Width, double Height)> Of(ChartPicture picture, ChartImage image)
    {
        ChartPicture seen = picture with
        {
            ImagePartName = image.Digest ?? picture.ImagePartName,
            FillRect = null,
            Tile = null,
            Format = null,
            StackUnit = null,
        };
        double less = Math.Min(1.0, (double)LongestSide / Math.Max(image.DotsAcross, image.DotsDown));

        // One whose dots are not known counts as one dot, which always has the size stated.
        int across = Math.Max(1, (int)Math.Round(image.DotsAcross * less));
        int down = Math.Max(1, (int)Math.Round(image.DotsDown * less));

        return (width, height) =>
        {
            // A side that has less than a dot of the printer for each of its own is made as small as it is drawn, and
            // the picture is another one from then on.
            (int Across, int Down) own = (Own(across, width), Own(down, height));
            (double Across, double Down) need = (Need(own.Across, width), Need(own.Down, height));

            (double Across, double Down) held = _held.GetValueOrDefault((seen, own.Across, own.Down));
            held = (Math.Max(held.Across, need.Across), Math.Max(held.Down, need.Down));
            _held[(seen, own.Across, own.Down)] = held;
            return (width * (held.Across / need.Across), height * (held.Down / need.Down));
        };
    }

    /// <summary>The dots of one side before any are left out.</summary>
    private static int Own(int dots, double lengthPt) => (int)Math.Min(dots, Math.Round(lengthPt / PrinterDotPt));

    /// <summary>The dots that one use needs along a side.</summary>
    private static double Need(int dots, double lengthPt) =>
        dots * 72.0 / lengthPt <= MostDotsPerInch
            ? Math.Max(1, dots)
            : Math.Max(1.0, Math.Floor((Math.Ceiling((lengthPt / PrinterDotPt) - 1e-6) - 1.0) / Together));
}
