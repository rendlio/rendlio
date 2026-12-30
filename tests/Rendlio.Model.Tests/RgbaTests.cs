namespace Rendlio.Model.Tests;

/// <summary>
/// <see cref="Rgba"/> as the boundary type FS-00 §6 and FS-01 §6.7 make it: RGBA storage, ARGB
/// input, and an alpha channel that every resolved workbook colour carries as <c>0xFF</c>.
/// </summary>
/// <remarks>
/// The packing is the point of these tests. The format writes <c>@rgb</c> as ARGB and FS-00 §6
/// stores RGBA, so the one bug this type exists to prevent is a colour that survives every
/// round-trip while being byte-rotated — which is invisible for any shade of grey and wrong for
/// everything else. Every literal below is therefore asymmetric.
/// </remarks>
public sealed class RgbaTests
{
    [Fact]
    public void Channels_pack_red_into_the_most_significant_byte()
    {
        var color = Rgba.FromRgb(0x11, 0x22, 0x33);

        color.Value.ShouldBe(0x1122_33FFu);
        color.R.ShouldBe((byte)0x11);
        color.G.ShouldBe((byte)0x22);
        color.B.ShouldBe((byte)0x33);
        color.A.ShouldBe((byte)0xFF);
        color.IsOpaque.ShouldBeTrue();
    }

    [Fact]
    public void A_twenty_four_bit_value_is_the_palette_tables_own_spelling()
    {
        // FS-01 §6.7.1 prints its palette as RRGGBB, so the uint overload takes exactly that and
        // appends the opaque alpha rather than making every table row spell FF.
        Rgba.FromRgb(0x11_2233u).ShouldBe(Rgba.FromRgb(0x11, 0x22, 0x33));
    }

    [Fact]
    public void A_value_wider_than_twenty_four_bits_is_refused()
    {
        // The likeliest way to reach here is by handing the ARGB spelling to the RGB overload,
        // which would silently drop blue and shift everything else.
        Should.Throw<ArgumentOutOfRangeException>(static () => Rgba.FromRgb(0xFF11_2233u));
    }

    [Fact]
    public void The_two_context_defaults_are_opaque_black_and_opaque_white()
    {
        // FS-01 §6.7 rule 1 writes them as FF000000 and FFFFFFFF — ARGB. In FS-00 §6's storage
        // that is 0x000000FF and 0xFFFFFFFF, and the first of those is the pair that catches a
        // rotation.
        Rgba.Black.Value.ShouldBe(0x0000_00FFu);
        Rgba.White.Value.ShouldBe(0xFFFF_FFFFu);
    }

    [Theory]
    [InlineData("FF112233", 0x1122_33FFu)]
    [InlineData("00112233", 0x1122_33FFu)]
    [InlineData("7F112233", 0x1122_33FFu)]
    [InlineData("ff1122aa", 0x1122_AAFFu)]
    [InlineData("Ff1122Aa", 0x1122_AAFFu)]

    // Fewer digits: what is missing in front is zero. Read from Excel 16.0.20625.
    [InlineData("112233", 0x1122_33FFu)]
    [InlineData("a7cdf0", 0xA7CD_F0FFu)]
    [InlineData("FA7CDF0", 0xA7CD_F0FFu)]
    [InlineData("7CDF0", 0x07CD_F0FFu)]
    [InlineData("CDF", 0x000C_DFFFu)]
    [InlineData("0", 0x0000_00FFu)]
    public void An_rgb_attribute_is_read_as_argb_with_the_alpha_nibble_pair_ignored(string text, uint expected)
    {
        // "§6.7: alpha forced FF — the @rgb alpha nibble pair is ignored." So a producer's
        // 00FF0000 is red, not invisible.
        Rgba.TryParseArgb(text, out Rgba color).ShouldBeTrue();

        color.Value.ShouldBe(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("FF1122334")]
    [InlineData("FF11223G")]
    [InlineData("0xFF1122")]
    [InlineData(" FF112233")]
    [InlineData("FF112233 ")]
    [InlineData("#112233")]
    public void An_rgb_attribute_that_is_not_one_to_eight_hex_digits_is_malformed(string text)
    {
        // Whitespace is not trimmed — the schema type has no whitespace facet to trim with.
        Rgba.TryParseArgb(text, out Rgba color).ShouldBeFalse();

        color.ShouldBe(default(Rgba));
    }

    [Theory]
    [InlineData("112233", 0x1122_33FFu)]
    [InlineData("aabbcc", 0xAABB_CCFFu)]
    public void A_drawingml_srgbClr_val_is_read_as_six_digit_rgb(string text, uint expected)
    {
        Rgba.TryParseRgb(text, out Rgba color).ShouldBeTrue();

        color.Value.ShouldBe(expected);
    }

    [Theory]
    [InlineData("FF112233")]
    [InlineData("11223")]
    [InlineData("")]
    [InlineData("11223Z")]
    public void A_drawingml_srgbClr_val_that_is_not_six_hex_digits_is_malformed(string text) =>
        Rgba.TryParseRgb(text, out _).ShouldBeFalse();

    [Fact]
    public void Forcing_opacity_leaves_the_three_colour_channels_alone()
    {
        new Rgba(0x1122_3300u).ToOpaque().Value.ShouldBe(0x1122_33FFu);
        new Rgba(0x1122_337Fu).ToOpaque().Value.ShouldBe(0x1122_33FFu);
        Rgba.Black.ToOpaque().ShouldBe(Rgba.Black);
    }

    [Fact]
    public void The_text_form_is_the_canonical_IR_spelling()
    {
        // FS-08 §4's "#rrggbbaa", so a colour reads the same in a test failure as it does in a
        // golden IR file.
        Rgba.FromRgb(0x11, 0x22, 0x33).ToString().ShouldBe("#112233ff");
        Rgba.White.ToString().ShouldBe("#ffffffff");
        new Rgba(0xAABB_CCDDu).ToString().ShouldBe("#aabbccdd");
    }

    [Fact]
    public void The_stored_value_is_what_the_IR_carries_unchanged()
    {
        // FS-00 §6 keeps colour as a bare uint 0xRRGGBBAA inside Rendlio.Ir, and this type is the
        // same bits with a name on them. Asserted as a round trip through the number so a future
        // change of representation cannot pass silently.
        var color = Rgba.FromRgb(0x59, 0x59, 0x59);

        new Rgba(color.Value).ShouldBe(color);
        color.Value.ShouldBe(0x5959_59FFu);
    }
}
