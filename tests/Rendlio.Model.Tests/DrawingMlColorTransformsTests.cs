using System.Globalization;

namespace Rendlio.Model.Tests;

/// <summary>FS-01 §6.7.2's DrawingML transforms, against what Excel painted for them.</summary>
/// <remarks>
/// The table of <see cref="A_chain_of_transforms_comes_out_as_Excel_paints_it"/> is Excel's own: 63 chains over
/// six colours, printed to a PDF and read out of it (2026-12-30, Excel 16.0 build 20625;
/// <c>tools/oracle-probe/fs19-shapes.py</c>, sheet "Chains").
/// </remarks>
public sealed class DrawingMlColorTransformsTests
{
    [Theory]
    [InlineData("4472C4", 50_000, "C0C9E4")]
    [InlineData("FF0000", 50_000, "FFBCBC")]
    [InlineData("808080", 50_000, "CDCDCD")]
    public void A_tint_blends_towards_white_in_linearised_light(string source, int value, string expected) =>
        Hex(DrawingMlColorTransforms.Tint(Parse(source), value)).ShouldBe(expected);

    [Theory]
    [InlineData("4472C4")]
    [InlineData("FF0000")]
    [InlineData("000000")]
    public void A_tint_of_a_hundred_percent_leaves_the_colour_where_it_is(string source)
    {
        // lin' = lin·1 + (1 − 1) = lin. Unlike SpreadsheetML's @tint, DrawingML's identity is the
        // MAXIMUM of its range, not zero — which is the confusion this type's split exists to stop.
        Hex(DrawingMlColorTransforms.Tint(Parse(source), DrawingMlColorTransforms.PercentageScale))
            .ShouldBe(source);
    }

    [Theory]
    [InlineData("4472C4")]
    [InlineData("000000")]
    public void A_tint_of_zero_is_white(string source) =>
        DrawingMlColorTransforms.Tint(Parse(source), 0).ShouldBe(Rgba.White);

    [Theory]
    [InlineData("4472C4", 50_000, "2F528F")]
    [InlineData("FF0000", 50_000, "BC0000")]
    [InlineData("808080", 50_000, "5C5C5C")]
    public void A_shade_scales_towards_black_in_linearised_light(string source, int value, string expected) =>
        Hex(DrawingMlColorTransforms.Shade(Parse(source), value)).ShouldBe(expected);

    [Theory]
    [InlineData("4472C4")]
    [InlineData("FFFFFF")]
    public void A_shade_of_a_hundred_percent_leaves_the_colour_where_it_is(string source) =>
        Hex(DrawingMlColorTransforms.Shade(Parse(source), DrawingMlColorTransforms.PercentageScale))
            .ShouldBe(source);

    [Theory]
    [InlineData("4472C4")]
    [InlineData("FFFFFF")]
    public void A_shade_of_zero_is_black(string source) =>
        DrawingMlColorTransforms.Shade(Parse(source), 0).ShouldBe(Rgba.Black);

    [Theory]
    [InlineData("4472C4", 60_000, 40_000, "8FAADC")]
    [InlineData("4472C4", 20_000, 80_000, "DAE3F3")]
    [InlineData("FF0000", 60_000, 40_000, "FF6666")]
    [InlineData("FF0000", 20_000, 80_000, "FFCCCC")]
    public void Luminance_modulation_scales_then_offsets_the_HSL_luminance(
        string source,
        int modulation,
        int offset,
        string expected) =>
        Hex(DrawingMlColorTransforms.LuminanceModulation(Parse(source), modulation, offset)).ShouldBe(expected);

    [Fact]
    public void Absent_lumMod_and_lumOff_are_a_hundred_percent_and_zero()
    {
        // The elements are optional, and their absence must be the identity rather than a
        // multiply-by-nothing that collapses the colour to black.
        Rgba source = Parse("4472C4");

        DrawingMlColorTransforms.LuminanceModulation(source, null, null).ShouldBe(source);
        DrawingMlColorTransforms.LuminanceModulation(source, DrawingMlColorTransforms.PercentageScale, 0)
            .ShouldBe(source);
    }

    [Theory]
    [InlineData(0, 0, "000000")]
    [InlineData(100_000, 100_000, "FFFFFF")]
    [InlineData(100_000, 200_000, "FFFFFF")]
    [InlineData(-100_000, 0, "000000")]
    public void A_luminance_that_leaves_the_unit_interval_is_clamped_into_it(
        int modulation,
        int offset,
        string expected)
    {
        // Not an approximation of a rendering decision: ST_Percentage admits a pair whose product
        // leaves [0, 1], and a luminance outside it does not name a colour for §6.7.2 step 3 to
        // convert back.
        Hex(DrawingMlColorTransforms.LuminanceModulation(Parse("4472C4"), modulation, offset))
            .ShouldBe(expected);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100_001)]
    [InlineData(int.MaxValue)]
    public void A_tint_or_shade_outside_the_schema_range_is_refused(int value)
    {
        // ST_PositiveFixedPercentage runs 0-100000. Outside it the linear-light blend would push a
        // channel past white or below black, so the value is refused at the boundary.
        Should.Throw<ArgumentOutOfRangeException>(() => DrawingMlColorTransforms.Tint(Rgba.Black, value));
        Should.Throw<ArgumentOutOfRangeException>(() => DrawingMlColorTransforms.Shade(Rgba.Black, value));
    }

    [Fact]
    public void Every_transformed_colour_is_opaque()
    {
        Rgba transparent = new(0x4472_C400u);

        DrawingMlColorTransforms.Tint(transparent, 50_000).IsOpaque.ShouldBeTrue();
        DrawingMlColorTransforms.Shade(transparent, 50_000).IsOpaque.ShouldBeTrue();
        DrawingMlColorTransforms.LuminanceModulation(transparent, 60_000, 40_000).IsOpaque.ShouldBeTrue();
    }

    /// <summary>The six colours the chains start from, in the order of the readings.</summary>
    private static readonly string[] Bases = ["4472C4", "ED7D31", "5A8C28", "808080", "FFC000", "112233"];

    [Theory]
    [InlineData("satMod=50000", "647BA4 BE8660 5A7341 808080 BFA040 1A222A")]
    [InlineData("satMod=105000", "4171C7 F27C2C 5A8E26 808080 FFC300 102234")]
    [InlineData("satMod=120000", "376ED1 FF791E 5A961E 808080 FFCD00 0E2236")]
    [InlineData("satMod=200000", "0460FF FF6B00 5ABE00 808080 FFFF00 002244")]
    [InlineData("satMod=350000", "0045FF FF5000 5AFF00 808080 FFFF00 00225D")]
    [InlineData("satOff=20000", "2B6BDD FF791B 5A9E16 996701 FFCD00 0A223A")]
    [InlineData("satOff=-20000", "5D79AB D78147 5A7A3A 6799FF E5B319 18222C")]
    [InlineData("sat=30000", "5F7AA9 B1896D 5A753F A65A00 A69359 18222C")]
    [InlineData("hueMod=50000", "5BC444 ED5731 8C7328 808080 FF6000 1A3311")]
    [InlineData("hueOff=3600000", "9644C4 A1ED31 288C5A 808080 3FFF00 221133")]
    [InlineData("hue=7200000", "44C444 31ED31 288C28 808080 00FF00 113311")]
    [InlineData("lum=30000", "254174 8D400C 4D7722 4D4D4D 997300 264D73")]
    [InlineData("lumOff=20000", "92ACDC F5B88F 8DCC4E B3B3B3 FFD966 2B557F")]
    [InlineData("lumMod=60000", "264478 9E480E 365418 4D4D4D 997300 0A141F")]
    [InlineData("lumMod=110000", "5881CA EF8E4B 639A2C 8D8D8D FFC619 132538")]
    [InlineData("red=20000", "7C72C4 7C7D31 7C8C28 7C8080 7CC000 7C2233")]
    [InlineData("green=20000", "447CC4 ED7C31 5A7C28 807C80 FF7C00 117C33")]
    [InlineData("blue=20000", "44727C ED7D7C 5A8C7C 80807C FFC07C 11227C")]
    [InlineData("redMod=50000", "2F72C4 AE7D31 408C28 5C8080 BCC000 092233")]
    [InlineData("greenMod=50000", "4452C4 ED5A31 5A6528 805C80 FF8C00 111633")]
    [InlineData("blueMod=50000", "44728F ED7D21 5A8C1A 80805C FFC000 112223")]
    [InlineData("redOff=10000", "6F72C4 F97D31 7C8C28 988080 FFC000 5B2233")]
    [InlineData("greenOff=10000", "448DC4 ED9631 5AA228 809880 FFCF00 116033")]
    [InlineData("blueOff=10000", "4472D3 ED7D65 5A8C62 808098 FFC059 112266")]
    [InlineData("gray", "6E6E6E 8F8F8F 7A7A7A 808080 C0C0C0 202020")]
    [InlineData("comp", "C49644 31A1ED 5A288C 808080 003FFF 332211")]
    [InlineData("inv", "F8EBB3 6DE6FC F3DFFD E5E5E5 00B7FF FEFDFB")]
    [InlineData("gamma", "8DB2E3 F7BA79 A0C46E BCBCBC FFE100 49667C")]
    [InlineData("invGamma", "0F2B8D D83408 1A4305 373737 FF8600 010408")]
    [InlineData("tint=20000", "E9EBF5 FCECE8 EAEEE8 EDEDED FFF4E7 E7E8E8")]
    [InlineData("tint=40000", "CFD5EA F8D7CD D1DBCD D8D8D8 FFE8CB CCCCCD")]
    [InlineData("tint=60000", "B0BCDE F4BFAD B5C5AC C0C0C0 FFDCAA AAABAD")]
    [InlineData("tint=80000", "889CD2 F1A382 91AB80 A4A4A4 FFCF7C 7D7F83")]
    [InlineData("shade=20000", "1C335D 723912 27410E 3B3B3B 7C5B00 040B13")]
    [InlineData("shade=40000", "2A4981 9D511D 395B17 535353 AA7F00 07131E")]
    [InlineData("shade=60000", "34599C BD6225 466E1E 656565 CB9900 0B1927")]
    [InlineData("shade=80000", "3D67B1 D7712B 517E23 737373 E7AE00 0E1E2D")]
    [InlineData("shade=95000", "426FC0 E87A30 588927 7D7D7D F9BC00 102132")]
    [InlineData("tint=40000 shade=60000", "A5AABA C6ABA3 A7AEA3 ACACAC CBB9A2 A2A3A3")]
    [InlineData("shade=60000 tint=40000", "CED1DE E8D3CD CFD5CC D3D3D3 ECDDCB CCCCCD")]
    [InlineData("lumMod=60000 lumOff=40000", "8FAADC F4B183 9CD365 B3B3B3 FFD966 3D7AB8")]
    [InlineData("lumOff=40000 lumMod=60000", "517CC8 EE8238 73B333 8A8A8A FFC514 29527A")]
    [InlineData("lumMod=20000 lumOff=80000", "DAE3F3 FBE5D6 DEF0CC E6E6E6 FFF2CC BDD3E9")]
    [InlineData("lumMod=75000 lumOff=25000", "7395D3 F19E64 83C83F A0A0A0 FFD040 2D5986")]
    [InlineData("lumMod=50000 tint=40000", "CCCED3 D9CECC CDCFCC CECECE D8D2CB CCCCCC")]
    [InlineData("tint=40000 lumMod=50000", "435899 C7441C 657B59 6C6C6C E58100 656668")]
    [InlineData("lumMod=50000 tint=40000 lumOff=20000", "FFFFFF FFFFFF FFFFFF FFFFFF FFFFFF FFFFFF")]
    [InlineData("satMod=200000 lumMod=50000", "002F82 7F3500 2D5F00 404040 7F7F00 001122")]
    [InlineData("lumMod=50000 satMod=200000", "002F87 C03100 2D5F00 404040 BF8000 001122")]
    [InlineData("shade=95000 satMod=105000", "3F6EC3 EC792B 588B24 7D7D7D FFBF00 102132")]
    [InlineData("tint=50000 satMod=300000", "9DB7FF FFAF86 BEE3AB CDCDCD FFED78 BABCC1")]
    [InlineData("tint=37000 satMod=300000", "BBCCFF FFC6AB D1EAC5 DBDBDB FFF0A1 CFD0D3")]
    [InlineData("tint=15000 satMod=350000", "E3EAFF FFE7DC EDF8E8 F1F1F1 FFF9D7 EDEEEF")]
    [InlineData("shade=51000 satMod=130000", "214F9F C5570C 41720F 5D5D5D DA9C00 061627")]
    [InlineData("shade=80000 satMod=130000", "2B62C3 F06C12 518C16 737373 FFBF00 0A1E32")]
    [InlineData("shade=93000 satMod=130000", "2F69D0 FF7414 579618 7C7C7C FFCD00 0B2136")]
    [InlineData("shade=94000 satMod=135000", "2C69D4 FF730F 579916 7C7C7C FFD100 0A2137")]
    [InlineData("lumMod=110000 satMod=105000 tint=67000", "A8B7DF F7BDA4 ACC49F BDBDBD FFDD9C 9C9EA1")]
    [InlineData("lumMod=105000 satMod=103000 tint=73000", "9AABD9 F5B195 A0B992 B2B2B2 FFD78E 8F9194")]
    [InlineData("lumMod=105000 satMod=109000 tint=81000", "879ED7 F8A581 91B27D A7A7A7 FFD479 7A7D81")]
    [InlineData("satMod=103000 lumMod=102000 tint=94000", "6083CB F18C55 6F9A50 8E8E8E FFC746 484E56")]
    [InlineData("satMod=110000 lumMod=100000 shade=100000", "3E70CA F67B28 5A9123 808080 FFC600 0F2235")]
    [InlineData("lumMod=99000 satMod=120000 shade=78000", "2E61BA E56B17 4F8519 717171 E5B600 0B1D2F")]
    public void A_chain_of_transforms_comes_out_as_Excel_paints_it(string chain, string painted)
    {
        ColorTransform[] transforms = [.. chain.Split(' ').Select(static step => step.Split('=') is [var name, var value]
            ? new ColorTransform(name, int.Parse(value, CultureInfo.InvariantCulture))
            : new ColorTransform(step, null))];

        foreach ((string start, string expected) in Bases.Zip(painted.Split(' ')))
        {
            (Rgba color, IReadOnlyList<string> notApplied) = DrawingMlColorTransforms.Apply(Parse(start), transforms);

            // A grey has no hue: Excel paints a brown or a blue for a saturation given to it, which no rule
            // explains, so the helper says that it did not apply it.
            if (start == "808080" && transforms[0].Element is "sat" or "satOff")
            {
                notApplied.ShouldBe([transforms[0].Element]);
                continue;
            }

            Rgba excel = Parse(expected);
            notApplied.ShouldBeEmpty($"{start} {chain}");
            Math.Abs(color.R - excel.R).ShouldBeLessThanOrEqualTo(1, $"{start} {chain}: {Hex(color)} for {expected}");
            Math.Abs(color.G - excel.G).ShouldBeLessThanOrEqualTo(1, $"{start} {chain}: {Hex(color)} for {expected}");
            Math.Abs(color.B - excel.B).ShouldBeLessThanOrEqualTo(1, $"{start} {chain}: {Hex(color)} for {expected}");
        }
    }

    [Theory]
    [InlineData("alpha=50000", 0x80)]
    [InlineData("alpha=33000", 0x54)]
    [InlineData("alpha=80000 alphaMod=50000", 0x66)]
    [InlineData("alpha=80000 alphaOff=-20000", 0x99)]
    [InlineData("alphaMod=50000", 0x80)]
    [InlineData("alphaOff=-20000", 0xCC)]
    public void The_alpha_elements_make_the_colours_alpha(string chain, byte expected)
    {
        ColorTransform[] transforms = [.. chain.Split(' ').Select(static step =>
            new ColorTransform(step.Split('=')[0], int.Parse(step.Split('=')[1], CultureInfo.InvariantCulture)))];

        (Rgba color, IReadOnlyList<string> notApplied) = DrawingMlColorTransforms.Apply(Parse("4472C4"), transforms);

        color.A.ShouldBe(expected);
        Hex(color).ShouldBe("4472C4");
        notApplied.ShouldBeEmpty();
    }

    [Fact]
    public void A_transform_without_a_value_and_one_nobody_knows_are_named_and_the_others_applied()
    {
        (Rgba color, IReadOnlyList<string> notApplied) = DrawingMlColorTransforms.Apply(
            Parse("4472C4"),
            [new("tint", null), new("lumMod", 60_000), new("glimmer", 10_000), new("lumOff", 40_000), new("shade", 100_001)]);

        Hex(color).ShouldBe("8FAADC");
        notApplied.ShouldBe(["tint", "glimmer", "shade"]);
    }

    [Theory]
    [InlineData(0, 0, 0, "000000")]
    [InlineData(50_000, 50_000, 50_000, "BCBCBC")]
    [InlineData(20_000, 50_000, 80_000, "7CBCE7")]
    [InlineData(1_000, 3_000, 10_000, "193059")]
    public void Shares_of_linear_light_are_the_colour_Excel_paints(int red, int green, int blue, string expected) =>
        Hex(DrawingMlColorTransforms.FromLinearLight(red, green, blue)).ShouldBe(expected);

    [Theory]
    [InlineData(0, 100_000, 50_000, "FF0000")]
    [InlineData(7_200_000, 50_000, 50_000, "40BF40")]
    [InlineData(13_000_000, 30_000, 70_000, "9CADC9")]
    [InlineData(20_000_000, 80_000, 20_000, "5C0A2E")]
    [InlineData(3_000_000, 0, 40_000, "666666")]
    public void A_hue_a_saturation_and_a_luminance_are_the_colour_Excel_paints(int hue, int saturation, int luminance, string expected) =>
        Hex(DrawingMlColorTransforms.FromHsl(hue, saturation, luminance)).ShouldBe(expected);

    [Theory]
    [InlineData(0, "FF0000")]
    [InlineData(32, "FA003F")]
    [InlineData(64, "EE006A")]
    [InlineData(96, "D90094")]
    [InlineData(128, "BA00BB")]
    [InlineData(160, "9300D9")]
    [InlineData(192, "6800EE")]
    [InlineData(224, "3E00FA")]
    [InlineData(255, "0000FF")]
    public void The_colours_between_two_stops_are_the_ones_Excel_writes(int at, string expected)
    {
        // Every 32nd of the 256 samples in the function Excel's PDF holds for red to blue.
        Rgba excel = Parse(expected);
        Rgba color = DrawingMlColorTransforms.Bell(Parse("FF0000"), Parse("0000FF"), at / 255.0);

        Math.Abs(color.R - excel.R).ShouldBeLessThanOrEqualTo(1, Hex(color));
        color.G.ShouldBe((byte)0);
        Math.Abs(color.B - excel.B).ShouldBeLessThanOrEqualTo(1, Hex(color));
    }

    [Fact]
    public void A_neutral_lumMod_and_lumOff_are_the_identity_over_a_broad_colour_sweep()
    {
        // Chart markup writes the neutral pair explicitly — <a:lumMod val="100000"/> beside a
        // <a:lumOff val="0"/> is how a theme colour says "unmodified" — so this path runs on
        // colours that are not meant to move at all. It is also the only place §6.7.2's HSL round
        // trip is exercised whole: ApplyTint short-circuits t = 0 and never converts, so if
        // RGB->HSL->RGB were lossy for some colours, nothing else in the suite would notice and
        // every neutral chart fill would shift by a byte.
        //
        // The identity is exact, not approximate: step 4's round(255*x) absorbs the last-bit error
        // of the conversion for all 16 777 216 colours. Stride 3 (86^3) plus the full grey axis
        // keeps the regression net dense while staying inside a fifth of a second.
        var failures = new List<string>();

        for (int red = 0; red < 256; red += 3)
        {
            for (int green = 0; green < 256; green += 3)
            {
                for (int blue = 0; blue < 256; blue += 3)
                {
                    RoundTrip(failures, Rgba.FromRgb((byte)red, (byte)green, (byte)blue));
                }
            }
        }

        // Every grey: the C = 0 branch of step 1 returns hue 0 and saturation 0, and a sign slip
        // in step 3's chroma would show here and nowhere else.
        for (int grey = 0; grey < 256; grey++)
        {
            RoundTrip(failures, Rgba.FromRgb((byte)grey, (byte)grey, (byte)grey));
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public void A_hundred_percent_tint_or_shade_is_the_identity_for_every_channel_value()
    {
        // The linearise/re-encode pair of §6.7.2 with the transform set to 1: c -> (c/255)^2.2 ->
        // ^(1/2.2) -> round(255*x). Mathematically the identity, but it is two Math.Pow calls, and
        // the tabulated cases above only try it on three colours. Swept over all 256 channel
        // values on each axis so a gamma constant that stopped agreeing with its own inverse
        // cannot pass as a rounding artefact.
        var failures = new List<string>();

        for (int channel = 0; channel < 256; channel++)
        {
            foreach (Rgba source in new[]
            {
                Rgba.FromRgb((byte)channel, 0, 0),
                Rgba.FromRgb(0, (byte)channel, 0),
                Rgba.FromRgb(0, 0, (byte)channel),
                Rgba.FromRgb((byte)channel, (byte)channel, (byte)channel),
            })
            {
                Rgba tinted = DrawingMlColorTransforms.Tint(source, DrawingMlColorTransforms.PercentageScale);
                if (tinted != source)
                {
                    Add(failures, FormattableString.Invariant($"tint {source} -> {tinted}"));
                }

                Rgba shaded = DrawingMlColorTransforms.Shade(source, DrawingMlColorTransforms.PercentageScale);
                if (shaded != source)
                {
                    Add(failures, FormattableString.Invariant($"shade {source} -> {shaded}"));
                }
            }
        }

        failures.ShouldBeEmpty();
    }

    private static void RoundTrip(List<string> failures, Rgba source)
    {
        Rgba result = DrawingMlColorTransforms.LuminanceModulation(
            source,
            DrawingMlColorTransforms.PercentageScale,
            0);

        if (result != source)
        {
            Add(failures, FormattableString.Invariant($"{source} -> {result}"));
        }
    }

    // Capped: one broken branch would otherwise report half a million lines.
    private static void Add(List<string> failures, string failure)
    {
        if (failures.Count < 10)
        {
            failures.Add(failure);
        }
    }

    private static Rgba Parse(string source)
    {
        Rgba.TryParseRgb(source, out Rgba color).ShouldBeTrue(source);
        return color;
    }

    private static string Hex(Rgba color) =>
        FormattableString.Invariant($"{color.R:X2}{color.G:X2}{color.B:X2}");
}
