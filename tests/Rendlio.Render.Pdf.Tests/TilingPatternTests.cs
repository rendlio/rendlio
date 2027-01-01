using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Ir;

namespace Rendlio.Render.Pdf.Tests;

/// <summary>
/// FS-07 §4.2: a fill that repeats a picture (<see cref="IrTile"/>) is a tiling pattern whose cell is an image of
/// eight by eight pixels, read here out of the finished file.
/// </summary>
public sealed class TilingPatternTests
{
    private const uint Front = 0xC00000FF;
    private const uint Back = 0xF0C000FF;

    /// <summary>A left half of set dots in the four upper rows, and one more at the lower right.</summary>
    private static readonly IrTile Tile = new(0xF0F0F0F000000001, Back, 6.0, 3.0, 20.0);

    private static readonly IrRect Area = new(10.0, 10.0, 40.0, 30.0);

    [Theory]
    [InlineData(PdfProfile.Pdf17)]
    [InlineData(PdfProfile.PdfA2b)]
    public void A_tile_is_a_pattern_of_an_image(PdfProfile profile)
    {
        PdfFile file = Emit([new IrFillRectOp(Area, Front) { Tile = Tile }], profile);

        // The page is 100 pt high: the picture's corner lies at 3, 20 from its upper left, so at 3, 80 from below.
        PdfObject pattern = Assert.Single(file.Objects, static one => one.Type == "Pattern");
        string written = Regex.Replace(pattern.Dictionary, @"\s*([/\[\]<>])\s*", "$1");
        Assert.Contains("/PatternType 1", written, StringComparison.Ordinal);
        Assert.Contains("/PaintType 1", written, StringComparison.Ordinal);
        Assert.Contains("/BBox[0 0 8 8]", written, StringComparison.Ordinal);
        Assert.Contains("/XStep 8", written, StringComparison.Ordinal);
        Assert.Contains("/YStep 8", written, StringComparison.Ordinal);
        Assert.Contains("/Matrix[0.75 0 0 0.75 3 80]", written, StringComparison.Ordinal);
        Assert.Equal("q 8 0 0 8 0 0 cm /Im Do Q\n", Text(file, pattern));

        PdfObject image = Assert.Single(file.Objects, static one => one.Name("Subtype") == "Image");
        Assert.DoesNotContain("/SMask", image.Dictionary, StringComparison.Ordinal);
        byte[] samples = PdfStreams.Inflate(PdfStreams.StreamBytes(file, image));
        Assert.Equal(8 * 8 * 3, samples.Length);
        for (int dot = 0; dot < 64; dot++)
        {
            bool set = (dot < 32 && dot % 8 < 4) || dot == 63;
            Assert.Equal(set ? new byte[] { 0xC0, 0, 0 } : [0xF0, 0xC0, 0], samples[(dot * 3)..((dot * 3) + 3)]);
        }

        Assert.Contains("/Pattern cs /Pt1 scn\n10 10 40 30 re f", Text(file, PdfStreams.PageContents(file)[0]), StringComparison.Ordinal);
        Assert.Matches(@"/Pattern\s*<<\s*/Pt1 " + pattern.Number + " 0 R", Page(file).Body);
    }

    [Fact]
    public void Fills_of_one_look_share_one_pattern_and_others_have_their_own()
    {
        PdfFile file = Emit(
        [
            new IrFillRectOp(Area, Front) { Tile = Tile },
            new IrFillPathOp([new IrPathSeg('M', [0.0, 0.0]), new IrPathSeg('L', [9.0, 0.0]), new IrPathSeg('L', [0.0, 9.0]), new IrPathSeg('Z', [])], Front, IrFillRule.Nonzero) { Tile = Tile },
            new IrFillRectOp(Area, Back) { Tile = Tile with { Rgba = Front } },
            new IrFillRectOp(Area, Front) { Tile = Tile with { X = 4.0 } },
            new IrFillRectOp(Area, Front),
        ]);

        Assert.Equal(3, file.Objects.Count(static one => one.Type == "Pattern"));
        Assert.Equal(
            ["/Pt1", "/Pt1", "/Pt2", "/Pt3"],
            Regex.Matches(Text(file, PdfStreams.PageContents(file)[0]), "/Pt[0-9]+").Select(static name => name.Value));
    }

    [Fact]
    public void A_translucent_colour_of_a_tile_is_in_the_images_soft_mask_and_not_in_the_graphics_state()
    {
        PdfFile file = Emit([new IrFillRectOp(Area, 0xC0000080) { Tile = Tile with { Rgba = 0xF0C00040 } }]);

        PdfObject image = Assert.Single(file.Objects, static one => one.Name("Subtype") == "Image" && one.Dictionary.Contains("/SMask", StringComparison.Ordinal));
        int mask = int.Parse(Regex.Match(image.Dictionary, @"/SMask\s+(\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
        byte[] alphas = PdfStreams.Inflate(PdfStreams.StreamBytes(file, file.Object(mask)));

        Assert.Equal(64, alphas.Length);
        Assert.Equal([0x80, 0x80, 0x80, 0x80, 0x40, 0x40, 0x40, 0x40], alphas[..8]);
        Assert.Equal(0x80, alphas[63]);
        Assert.DoesNotContain(" gs", Text(file, PdfStreams.PageContents(file)[0]), StringComparison.Ordinal);
    }

    private static PdfFile Emit(IReadOnlyList<IrOp> ops, PdfProfile profile = PdfProfile.Pdf17)
    {
        DocumentIr document = PdfEmission.Input("PDF/links");
        IrPage[] pages = [new IrPage(100.0, 100.0, ops)];
        document = document with { IrVersion = IrJson.VersionOf(pages), Pages = pages };
        PdfDocMeta meta = PdfEmission.DeterministicMeta(document);
        return new PdfFile(PdfEmission.Emit(document, meta, deterministic: true, profile, SpecFixtures.PayloadsFor(document)));
    }

    private static PdfObject Page(PdfFile file) => Assert.Single(file.Objects, static one => one.Type == "Page");

    private static string Text(PdfFile file, PdfObject stream) => PdfStreams.InflateToText(PdfStreams.StreamBytes(file, stream));
}
