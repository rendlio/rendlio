using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §14.1's arithmetic for a picture's blip effects, held to the samples Excel wrote.
/// </summary>
/// <remarks>
/// <b>Every expected sample is Excel's.</b> The unpublished oracle-probe record
/// FS-03-grouped-pictures (2026-12-29, Excel 16.0 build 20625) exported a raster of three ramps, one per
/// channel, under each effect; the rules give all 768 samples of every lossless export, and the rows here
/// are some of them. <c>a:grayscl</c>'s rule is RE-1241's reading.
/// </remarks>
public sealed class RecolouredSamplesTests
{
    /// <summary>The steps of the ramp the <c>a:lum</c> rows name.</summary>
    private static readonly int[] Steps = [0, 51, 102, 153, 204, 255];

    /// <summary><c>a:lum</c> over six steps of a ramp, one attribute at a time and then the two together.</summary>
    /// <param name="bright"><c>@bright</c>.</param>
    /// <param name="contrast"><c>@contrast</c>.</param>
    /// <param name="expected">What 0, 51, 102, 153, 204 and 255 become.</param>
    [Theory]
    [InlineData(0, -70_000, "89 104 119 135 150 165")]
    [InlineData(0, -30_000, "38 73 109 145 181 216")]
    [InlineData(0, 30_000, "0 18 91 163 236 255")]
    [InlineData(0, 60_000, "0 0 63 191 255 255")]
    [InlineData(25_000, 0, "63 114 165 216 255 255")]
    [InlineData(50_000, 0, "127 178 229 255 255 255")]
    [InlineData(-25_000, 0, "0 0 38 89 140 191")]
    [InlineData(-50_000, 0, "0 0 0 25 76 127")]
    [InlineData(50_000, -70_000, "172 187 202 218 233 248")]
    [InlineData(25_000, 40_000, "0 84 169 254 255 255")]
    [InlineData(-40_000, -20_000, "0 0 15 56 96 137")]
    public void Brightness_and_contrast_give_Excels_samples(int bright, int contrast, string expected)
    {
        var recolour = new PictureRecolour(Luminance: new PictureLuminance(bright, contrast));

        string drawn = string.Join(' ', Steps
            .Select(sample => One((sample, 0, 0), recolour).R.ToString(CultureInfo.InvariantCulture)));

        drawn.ShouldBe(expected);
    }

    /// <summary>
    /// The threshold falls between 239 and 240 of red and between 71 and 72 of green at 20 %, which is
    /// where Rec. 709's own weights put it and <c>a:grayscl</c>'s rounded ones do not; and brightness and
    /// contrast act after it.
    /// </summary>
    /// <param name="red">The red sample.</param>
    /// <param name="green">The green sample.</param>
    /// <param name="plain">What the threshold makes of it.</param>
    /// <param name="dimmed">And <c>bright="20000" contrast="-40000"</c> after that.</param>
    [Theory]
    [InlineData(239, 0, 0, 91)]
    [InlineData(240, 0, 255, 244)]
    [InlineData(0, 71, 0, 91)]
    [InlineData(0, 72, 255, 244)]
    public void Two_levels_are_told_apart_where_Excel_tells_them_apart(int red, int green, int plain, int dimmed)
    {
        var two = new PictureRecolour(Threshold: 20_000);

        One((red, green, 0), two).ShouldBe((plain, plain, plain, null));
        One((red, green, 0), two with { Greyscale = true }).ShouldBe((plain, plain, plain, null));
        One((red, green, 0), two with { Luminance = new PictureLuminance(20_000, -40_000) })
            .ShouldBe((dimmed, dimmed, dimmed, null));
    }

    /// <summary>
    /// The colour key takes the source's own sample, one step either way with it, whatever effect stands
    /// beside it; the new colour is recoloured like any other.
    /// </summary>
    /// <param name="red">The red sample; the key is 100.</param>
    /// <param name="keyed">Whether Excel keyed it.</param>
    [Theory]
    [InlineData(98, false)]
    [InlineData(99, true)]
    [InlineData(100, true)]
    [InlineData(101, true)]
    [InlineData(102, false)]
    public void One_colour_of_the_source_is_keyed_before_anything_else(int red, bool keyed)
    {
        var from = Rgba.FromRgb(100, 0, 0);
        var clear = new PictureRecolour(Key: new PictureColourKey(from, new Rgba(0x6400_0000u)));
        var blue = new PictureRecolour(Key: new PictureColourKey(from, Rgba.FromRgb(0, 0, 255)), Greyscale: true);

        One((red, 0, 0), clear).A.ShouldBe(keyed ? 0 : null);
        One((red, 0, 0), clear with { Luminance = new PictureLuminance(20_000, -40_000) }).A.ShouldBe(keyed ? 0 : null);
        One((red, 0, 0), clear with { Alpha = 50_000 }).A.ShouldBe(keyed ? 0 : 128);

        // 18 is blue's own grey; what is not keyed has the red's.
        One((red, 0, 0), blue).R.ShouldBe(keyed ? 18 : ((54 * red) + 128) >> 8);
        One((red, 0, 0), blue).A.ShouldBeNull();
    }

    /// <summary><c>a:alphaModFix</c> multiplies the alpha a sample has, and rounds a half up.</summary>
    /// <param name="amount"><c>@amt</c>.</param>
    /// <param name="own">The sample's own alpha.</param>
    /// <param name="expected">What is left of it.</param>
    [Theory]
    [InlineData(25_000, 255, 64)]
    [InlineData(33_000, 255, 84)]
    [InlineData(50_000, 255, 128)]
    [InlineData(75_000, 255, 191)]
    [InlineData(50_000, 101, 51)]
    [InlineData(0, 255, 0)]
    public void Transparency_multiplies_the_alpha_that_is_there(int amount, int own, int expected)
    {
        var image = new DecodedImage(1, 1, [10, 20, 30], [(byte)own]);

        DecodedImage drawn = RecolouredSamples.Of(image, new PictureRecolour(Alpha: amount));

        drawn.Rgb.ShouldBe([10, 20, 30]);
        drawn.Alpha.ShouldBe([(byte)expected]);
    }

    /// <summary>The grey of each primary, and of white: RE-1241's three weights over 256.</summary>
    [Fact]
    public void Grey_is_Excels_grey()
    {
        var grey = new PictureRecolour(Greyscale: true);

        One((255, 0, 0), grey).ShouldBe((54, 54, 54, null));
        One((0, 255, 0), grey).ShouldBe((182, 182, 182, null));
        One((0, 0, 255), grey).ShouldBe((18, 18, 18, null));
        One((255, 255, 255), grey).ShouldBe((254, 254, 254, null));
    }

    /// <summary>A key nothing in the picture has, and a full alpha, leave a picture without a mask.</summary>
    [Fact]
    public void A_picture_nothing_was_hidden_in_has_no_alpha()
    {
        One((1, 2, 3), new PictureRecolour(Key: new PictureColourKey(Rgba.White, new Rgba(0xFFFF_FF00u)))).A.ShouldBeNull();
        One((1, 2, 3), new PictureRecolour(Alpha: 100_000)).A.ShouldBeNull();
    }

    /// <summary>Two pictures share a payload exactly when every effect on them is the same.</summary>
    [Fact]
    public void Every_effect_is_part_of_the_payloads_name()
    {
        PictureRecolour[] all =
        [
            new(Greyscale: true),
            new(Threshold: 50_000),
            new(Threshold: 5_000),
            new(Luminance: new PictureLuminance(1, 23)),
            new(Luminance: new PictureLuminance(12, 3)),
            new(Alpha: 50_000),
            new(Key: new PictureColourKey(Rgba.White, Rgba.Black)),
            new(Key: new PictureColourKey(Rgba.Black, Rgba.White)),
        ];

        all.Select(RecolouredSamples.Key).Distinct(StringComparer.Ordinal).Count().ShouldBe(all.Length);
    }

    private static (int R, int G, int B, int? A) One((int R, int G, int B) sample, PictureRecolour recolour)
    {
        DecodedImage drawn = RecolouredSamples.Of(
            new DecodedImage(1, 1, [(byte)sample.R, (byte)sample.G, (byte)sample.B], Alpha: null),
            recolour);

        return (drawn.Rgb[0], drawn.Rgb[1], drawn.Rgb[2], drawn.Alpha?[0]);
    }
}
