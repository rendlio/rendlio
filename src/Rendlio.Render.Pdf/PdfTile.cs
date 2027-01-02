using Rendlio.Ir;

namespace Rendlio.Render.Pdf;

/// <summary>
/// One repeated picture as a tiling pattern (ISO 32000-1 §8.7.3): a fill's two colours and its
/// <see cref="IrTile"/>, on pages of one height.
/// </summary>
/// <param name="Front">The colour of the dots that are set: the fill's own, 0xRRGGBBAA (FS-08 §4).</param>
/// <param name="Tile">The dots, the colour of the others, and where they lie.</param>
/// <param name="PageHeightPt">
/// The page's height. A pattern's matrix leads to the page as it is before any <c>cm</c>, so the flip of
/// FS-07 §3 does not reach it and the origin is turned here.
/// </param>
/// <remarks>
/// <b>Written the way Excel writes its own hatches</b>, as an image of eight by eight pixels in a pattern
/// that repeats: a viewer draws a pattern of dots smaller than its pixels in its own way, and one spelled
/// otherwise would look otherwise beside Excel's page.
/// </remarks>
internal readonly record struct PdfTile(uint Front, IrTile Tile, double PageHeightPt)
{
    /// <summary>The picture's side in the pattern's own units: a dot is one.</summary>
    internal const int Side = IrTile.Side;

    private const int Dots = Side * Side;

    /// <inheritdoc/>
    public override int GetHashCode() => KeyHash.Of(
        (int)Front,
        (int)Tile.Rgba,
        (int)Tile.Dots,
        (int)(Tile.Dots >> 32),
        KeyHash.Of(Tile.SizePt),
        KeyHash.Of(Tile.X),
        KeyHash.Of(Tile.Y),
        KeyHash.Of(PageHeightPt));

    /// <summary>The pattern's matrix, <c>[s 0 0 s x y]</c>: from dots to points, and to the picture's corner.</summary>
    internal string Matrix
    {
        get
        {
            string scale = PdfOperands.Coordinate(Tile.SizePt / Side);
            return $"[{scale} 0 0 {scale} {PdfOperands.Coordinate(Tile.X)} {PdfOperands.Coordinate(PageHeightPt - Tile.Y)}]";
        }
    }

    /// <summary>The pattern's content: the image over the whole cell.</summary>
    internal static ReadOnlySpan<byte> Content => "q 8 0 0 8 0 0 cm /Im Do Q\n"u8;

    /// <summary>The picture's colours, three bytes a dot, the top row first.</summary>
    internal byte[] Colours()
    {
        byte[] samples = new byte[Dots * 3];
        for (int dot = 0; dot < Dots; dot++)
        {
            uint colour = ColourOf(dot);
            samples[dot * 3] = (byte)(colour >> 24);
            samples[(dot * 3) + 1] = (byte)(colour >> 16);
            samples[(dot * 3) + 2] = (byte)(colour >> 8);
        }

        return samples;
    }

    /// <summary>The picture's alphas, a byte a dot, or <see langword="null"/> where both colours are opaque.</summary>
    internal byte[]? Alphas()
    {
        if ((Front & Tile.Rgba & 0xFFu) == 0xFFu)
        {
            return null;
        }

        byte[] samples = new byte[Dots];
        for (int dot = 0; dot < Dots; dot++)
        {
            samples[dot] = (byte)ColourOf(dot);
        }

        return samples;
    }

    private uint ColourOf(int dot) => ((Tile.Dots >> (Dots - 1 - dot)) & 1) != 0 ? Front : Tile.Rgba;
}
