using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Text.Tests;

/// <summary>
/// What GDI answers for a font file, read from its own tables: <see cref="FontMeasurement.ReadWindowsMetrics"/> for the
/// lines and the widest digit, <see cref="WindowsTextWidths"/> for a text a character at a time. A font of the user's own
/// gets its rows and columns from here (FS-03 §2.1 and §3.2).
/// </summary>
public sealed class WindowsMeasuresTests
{
    private const ushort UnitsPerEm = 1000;

    [Fact]
    public void A_line_is_the_Windows_pair_and_not_the_hhea_one()
    {
        // Caladea states hhea 900 and -250 against usWin 1050 and 250. The widest digit is 517 of 1000.
        FontMeasurement.ReadWindowsMetrics(Bundled("Caladea-Regular.ttf"))
            .ShouldBe(new WindowsFontMetrics(0.517, 1.05, 0.25, 0.0));

        // Carlito's two pairs are the same: 1038, 1950 and 550 of 2048.
        FontMeasurement.ReadWindowsMetrics(Bundled("Carlito-Regular.ttf"))
            .ShouldBe(new WindowsFontMetrics(1038 / 2048.0, 1950 / 2048.0, 550 / 2048.0, 0.0));
    }

    [Theory]

    // hhea ascender, descender, line gap; what is left of the gap beside a Windows pair of 900 and 250.
    [InlineData(900, -250, 100, 0.1)]
    [InlineData(800, -200, 200, 0.05)]
    [InlineData(800, -200, 150, 0.0)]
    [InlineData(800, -200, 100, 0.0)]
    [InlineData(900, -250, 0, 0.0)]
    public void The_leading_is_what_the_Windows_pair_leaves_of_the_line_gap(int ascender, int descender, int lineGap, double leading)
    {
        byte[] font = SyntheticSfnt.Assemble(
            SyntheticSfnt.TrueTypeVersion,
            ("OS/2", SyntheticSfnt.Os2(version: 1, windowsAscent: 900, windowsDescent: 250, strikeoutSize: 50, strikeoutPosition: 300)),
            ("cmap", Digits()),
            ("head", SyntheticSfnt.Head(UnitsPerEm)),
            ("hhea", SyntheticSfnt.Hhea(12, ascender, descender, lineGap)),
            ("hmtx", SyntheticSfnt.Hmtx(100, 500, 500, 500, 500, 500, 500, 500, 500, 640, 500, 100)),
            ("maxp", SyntheticSfnt.Maxp(12)),
            ("post", SyntheticSfnt.Post(-100, 50)));

        WindowsFontMetrics measured = FontMeasurement.ReadWindowsMetrics(Own(font));

        measured.ExternalLeading.ShouldBe(leading, 1e-12);
        measured.MaxDigitAdvance.ShouldBe(0.64, "the widest of the ten, which is not the 0");
    }

    [Fact]
    public void Each_character_is_rounded_to_a_whole_pixel_by_itself()
    {
        var carlito = WindowsTextWidths.Read(Bundled("Carlito-Regular.ttf"));

        // A digit is 1038 of 2048: 12.67 pixels of an em of 25, 46.63 of one of 92.
        carlito.AdvancePx('0', 25.0).ShouldBe(13);
        carlito.AdvancePx('0', 92.0).ShouldBe(47);

        // Exactly half a pixel goes up: 1024 of 2048 in Liberation Serif.
        WindowsTextWidths.Read(Bundled("LiberationSerif-Regular.ttf")).AdvancePx('0', 25.0).ShouldBe(13);
    }

    [Fact]
    public void A_character_the_font_does_not_have_is_an_em_wide_where_its_script_is()
    {
        ushort[] advances = [300, 500, 500, 500, 500, 500, 500, 500, 500, 500, 500, 100];
        var own = WindowsTextWidths.Read(Own(SyntheticSfnt.Font(UnitsPerEm, 12, advances, Digits())));

        own.AdvancePx(0x6F22, 25.4).ShouldBe(25);
        own.AdvancePx(0x20000, 25.4).ShouldBe(25, "an ideograph beyond the first plane");

        // Any other one is as wide as the box the font has for it: 300 of 1000.
        own.AdvancePx(0x00E9, 20.0).ShouldBe(6);
    }

    [Fact]
    public void The_measures_do_not_move_with_the_culture_and_reading_changes_no_byte()
    {
        ResolvedFont font = Bundled("Caladea-Bold.ttf");
        byte[] before = [.. font.FontBytes];
        WindowsFontMetrics expected = FontMeasurement.ReadWindowsMetrics(font);
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            0.75.ToString(CultureInfo.CurrentCulture).ShouldBe("0,75");

            FontMeasurement.ReadWindowsMetrics(font).ShouldBe(expected);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        font.FontBytes.ShouldBe(before);
    }

    [Fact]
    public void A_font_that_cannot_be_read_is_refused_by_both_on_the_same_terms()
    {
        Should.Throw<ArgumentNullException>(() => FontMeasurement.ReadWindowsMetrics(null!)).ParamName.ShouldBe("font");
        Should.Throw<ArgumentNullException>(() => WindowsTextWidths.Read(null!)).ParamName.ShouldBe("font");

        foreach (byte[]? none in (byte[]?[])[null, []])
        {
            Should.Throw<ArgumentException>(() => FontMeasurement.ReadWindowsMetrics(Own(none!))).ParamName.ShouldBe("font");
            Should.Throw<ArgumentException>(() => WindowsTextWidths.Read(Own(none!))).ParamName.ShouldBe("font");
        }

        Should.Throw<FormatException>(() => FontMeasurement.ReadWindowsMetrics(Own(new byte[8])));
        Should.Throw<FormatException>(() => WindowsTextWidths.Read(Own(new byte[8])));
    }

    /// <summary>A character map with the ten digits at glyphs 1 to 10.</summary>
    private static byte[] Digits() => SyntheticSfnt.Cmap(
        (SyntheticSfnt.WindowsPlatform, SyntheticSfnt.WindowsFullEncoding, SyntheticSfnt.CoverageSubtable((0x30, 0x39, 1))));

    private static ResolvedFont Bundled(string file)
    {
        BundledFontFace face = BundledFonts.Faces.Single(
            candidate => candidate.ResourceName == "Rendlio.Text.Assets.Fonts." + file);
        return Own(face.ReadBytes());
    }

    private static ResolvedFont Own(byte[] bytes) => new(
        IrFontId: 0,
        Requested: new FontKey("A Face Of Its Own", Bold: false, Italic: false),
        UsedFamily: "A Face Of Its Own",
        UsedBold: false,
        UsedItalic: false,
        Source: FontSource.UserDir,
        SubstitutionReason: null,
        FontBytes: bytes,
        SourceSha256: new string('0', 64),
        Synthetic: SyntheticStyle.None);
}
