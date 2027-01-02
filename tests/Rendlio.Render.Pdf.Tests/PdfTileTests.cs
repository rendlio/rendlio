using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>FS-12 §2, T19: the hatches of a file, one pattern for each pair of colours, do not stand in one list of a table.</summary>
public sealed class PdfTileTests
{
    [Fact]
    public void Hatches_stand_apart_whose_two_colours_have_one_sum()
    {
        // The compiler's hash multiplies with this between two members, twice between the two colours. The last eight bits
        // are how opaque they are, so the others come round after 2^24.
        const uint step = unchecked((uint)-1_521_134_295);
        const uint places = 36_353;
        uint[] backs = [.. Enumerable.Range(1, 16_000).Select(static at => ((uint)at << 8) | 0xFF)];
        PdfTile[] tiles =
        [
            .. backs.Select(static back => new PdfTile(
                (uint)(0x336699FF - ((back & ~0xFFu) * step * step)), new IrTile(0x8040201008040201, back, 6.0, 1.5, 0.0), 842.0)),
        ];

        Assert.All(tiles, static tile => Assert.Equal(0xFFu, tile.Front & 0xFF));
        Assert.Single(tiles.Select(static tile => ((tile.Front * step) + (tile.Tile.Rgba * step * step * step)) * step).Distinct());
        Assert.InRange(tiles.GroupBy(static tile => (uint)tile.GetHashCode() % places).Max(static list => list.Count()), 1, 20);

        PdfTile below = tiles[0] with { Tile = tiles[0].Tile with { Y = -0.0 } };
        Assert.Equal(tiles[0], below);
        Assert.Equal(tiles[0].GetHashCode(), below.GetHashCode());
    }
}
