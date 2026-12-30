using System.Buffers.Binary;
using System.Security.Cryptography;
using Rendlio.Ir;
using Rendlio.Ir.Tests;
using SkiaSharp;

namespace Rendlio.Render.Png.Tests;

/// <summary>
/// A page of text in an <c>.otf</c> font is the same picture on Windows and on Linux (FS-07 §11,
/// OPEN-14): its glyphs come from the font's own charstrings and from no platform scaler.
/// </summary>
public sealed class OpenTypeRasterTests
{
    private const uint Black = 0x000000FFu;

    /// <summary>
    /// The page's pixels at each resolution. One table: the Windows and the Linux run both assert
    /// against it, so a digest that is red on one of them alone is a scaler back on the route.
    /// </summary>
    private static readonly (int Dpi, string Digest)[] Pinned =
    [
        (96, "553c7bc878557f5e1e8cd441ee6c3823d492285bf5d1e857aa53465878e6c51a"),
        (144, "253c4abec5d71f5d73fcf6d829020228c4d4fe70af31f0e22be84bceaf6bd5fd"),
        (300, "940114ee94b8961483165754fa919804864095e1bdc886322159047d8decf857"),
    ];

    [Fact]
    public void A_page_in_an_otf_font_has_the_pixels_both_platforms_assert_against()
    {
        List<string> moved = [];
        foreach ((int dpi, string digest) in Pinned)
        {
            using RasterisedPage page = new(Page(), dpi, new OneFace(CffFace.Font()));
            string actual = Digest(page);
            if (actual != digest)
            {
                moved.Add(FormattableString.Invariant($"({dpi}, \"{actual}\"),"));
            }
        }

        Assert.True(moved.Count == 0, string.Join("\n", moved));
    }

    [Fact]
    public void The_two_ways_an_otf_font_names_its_glyphs_draw_one_picture()
    {
        // The last glyph is another one in the CID-keyed face, which has no accented letters of the old
        // form, so the page is drawn without it.
        IrPage page = new(200.0, 60.0, [Run(0, 1, 2, 3, 4, 5, 6, 7)]);
        using RasterisedPage names = new(page, 144, new OneFace(CffFace.Font()));
        using RasterisedPage cids = new(page, 144, new OneFace(CffFace.Font(CffFace.CidTable())));

        Assert.Equal(Digest(names), Digest(cids));
    }

    [Fact]
    public void The_ink_is_where_the_charstrings_put_it()
    {
        // The l at 40 pt: 90 units of stem from 75 on, 740 high, on a baseline at 50 pt. At 72 dpi a
        // pixel is a point, so the stem covers x = 13 … 16.6 and y = 20.4 … 50.
        using RasterisedPage page = new(new IrPage(60.0, 60.0, [Run(5) with { SizePt = 40.0 }]), 144, new OneFace(CffFace.Font()));

        Assert.Equal(new SKColor(0, 0, 0), page.At(2 * 14, 2 * 30));
        Assert.Equal(PngRasteriser.PageBackground, page.At(2 * 14, 2 * 19));
        Assert.Equal(PngRasteriser.PageBackground, page.At((2 * 17) + 1, 2 * 30));
        Assert.Equal(PngRasteriser.PageBackground, page.At(2 * 14, 2 * 51));
    }

    private static IrPage Page() => new(
        200.0,
        60.0,
        [
            Run(3, 2, 5, 4, 6, 8, 1, 0),
            Run(4, 6, 8) with { SizePt = 7.3, YBaselinePt = 20.0, Rgba = 0xB0302080u },
        ]);

    private static IrTextOp Run(params ushort[] gids) => new(
        0,
        24.0,
        Black,
        10.0,
        50.0,
        IrTextDirection.Ltr,
        new string('x', gids.Length),
        [.. gids.Select(static gid => new IrGlyph(gid, CffFace.Advances[gid] * 24.0 / CffFace.UnitsPerEm, 0.0, 0.0))]);

    private static string Digest(RasterisedPage page)
    {
        byte[] pixels = new byte[page.Width * page.Height * sizeof(uint)];
        for (int at = 0; at < page.Width * page.Height; at++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(pixels.AsSpan(at * sizeof(uint)), (uint)page.At(at % page.Width, at / page.Width));
        }

        return Convert.ToHexStringLower(SHA256.HashData(pixels));
    }

    private sealed class OneFace(byte[] font) : IFontFaceSource
    {
        public ReadOnlyMemory<byte> FaceBytes(int fontId) => font;

        public SyntheticStyle SyntheticStyleOf(int fontId) => SyntheticStyle.None;
    }
}
