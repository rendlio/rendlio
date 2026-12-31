using System.Globalization;
using Rendlio.Ir;

namespace Rendlio.Text.Tests;

/// <summary>
/// What GDI answers for a font file, read from its own tables: <see cref="FontMeasurement.ReadWindowsMetrics"/> for the
/// lines and the widest digit, <see cref="WindowsTextWidths"/> for a text a character at a time. A font of the user's own
/// gets its rows and columns from here (FS-03 §2.1 and §3.2), the lines of a shape's text from
/// <see cref="FontMeasurement.ReadShapeLineMetrics"/> (FS-19 §7.6), and those of an axis's labels from
/// <see cref="FontMeasurement.ReadChartLineMetrics"/> (FS-05 §4.9).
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
    public void A_line_of_a_shape_is_the_Windows_pair_with_the_leading_above()
    {
        ShouldBe(FontMeasurement.ReadShapeLineMetrics(Bundled("Carlito-Regular.ttf")), 1950 / 2048.0, 550 / 2048.0);

        // Caladea asks for its typographic pair, 900 and 250, where a cell takes 1050 and 250.
        ShouldBe(FontMeasurement.ReadShapeLineMetrics(Bundled("Caladea-Regular.ttf")), 0.9, 0.25);

        // Of a line gap of 200 the Windows pair leaves 50.
        ShouldBe(Shape(new Lines { Hhea = (800, -200, 200) }), 0.95, 0.25);
        ShouldBe(Shape(new Lines { Hhea = (800, -200, 100) }), 0.9, 0.25);
    }

    /// <summary>The numbers a font asks for by bit 7 of its <c>fsSelection</c>, as Aptos and Cambria Math do, and no others.</summary>
    [Theory]
    [InlineData(0x00C0, 850, -210, 40, 0.89, 0.21)]
    [InlineData(0x0040, 850, -210, 40, 0.95, 0.25)]
    [InlineData(0x0080, 850, -210, -40, 0.85, 0.21)]
    [InlineData(0x0080, 850, 0, 0, 0.85, 0.0)]
    [InlineData(0x0080, 850, short.MinValue, 40, 0.89, 32.768)]

    // Where no line can be made of them, the Windows pair stands.
    [InlineData(0x0080, 0, -210, 40, 0.95, 0.25)]
    [InlineData(0x0080, -850, -210, 40, 0.95, 0.25)]
    [InlineData(0x0080, 850, 210, 40, 0.95, 0.25)]
    public void A_line_of_a_shape_is_the_typographic_one_where_the_font_asks_for_it(
        int selection, int ascender, int descender, int lineGap, double above, double below) =>
        ShouldBe(Shape(new Lines { Selection = selection, Typographic = (ascender, descender, lineGap) }), above, below);

    /// <summary>Japanese, simplified Chinese, Korean and traditional Chinese: bits 17 to 20. Beside them Thai and Johab.</summary>
    [Theory]
    [InlineData(16, false)]
    [InlineData(17, true)]
    [InlineData(18, true)]
    [InlineData(19, true)]
    [InlineData(20, true)]
    [InlineData(21, false)]
    public void An_East_Asian_font_has_three_tenths_more_and_no_leading(int bit, bool asian)
    {
        // 0.15 of 900 and 250 on either side, and 0.15 of 850 and 210.
        ShouldBe(Shape(new Lines { CodePages = 1u << bit }), asian ? 1.0725 : 0.95, asian ? 0.4225 : 0.25);
        ShouldBe(
            Shape(new Lines { CodePages = 1u << bit, Selection = 0x0080, Typographic = (850, -210, 40) }),
            asian ? 1.009 : 0.89,
            asian ? 0.369 : 0.21);
    }

    /// <summary>
    /// A line of an axis's labels is the Windows pair too, with the leading kept apart — and in the ascent, where the font
    /// asks for its typographic three. An East Asian font's is like any other's.
    /// </summary>
    [Theory]
    [InlineData(0x0040, 0u, 850, -210, 40, 0.9, 0.25, 0.05)]
    [InlineData(0x0080, 0u, 850, -210, 40, 0.89, 0.21, 0.0)]
    [InlineData(0x0080, 0u, 850, -210, -40, 0.85, 0.21, 0.0)]
    [InlineData(0x0080, 0u, 0, -210, 40, 0.9, 0.25, 0.05)]
    [InlineData(0x0040, 1u << 17, 850, -210, 40, 0.9, 0.25, 0.05)]
    [InlineData(0x0080, 1u << 17, 850, -210, 40, 0.89, 0.21, 0.0)]
    public void A_line_of_an_axis_keeps_its_leading_apart(
        int selection, uint codePages, int ascender, int descender, int lineGap, double ascent, double descent, double leading)
    {
        ChartLineMetrics line = FontMeasurement.ReadChartLineMetrics(
            Face(new Lines { Selection = selection, CodePages = codePages, Typographic = (ascender, descender, lineGap) }));

        line.Ascent.ShouldBe(ascent, 1e-12);
        line.Descent.ShouldBe(descent, 1e-12);
        line.Leading.ShouldBe(leading, 1e-12);
    }

    /// <summary>The bundled faces have the numbers they always had: only fonts whose <c>hhea</c> pair is another one differ.</summary>
    [Theory]
    [InlineData("Carlito-Regular.ttf")]
    [InlineData("LiberationSans-Regular.ttf")]
    [InlineData("LiberationSerif-Italic.ttf")]
    [InlineData("LiberationMono-Bold.ttf")]
    [InlineData("Caladea-Regular.ttf")]
    [InlineData("Gelasio-Regular.ttf")]
    public void A_line_of_an_axis_in_a_bundled_face_is_the_one_it_is_drawn_with(string file)
    {
        FontMetrics drawn = FontMeasurement.ReadMetrics(Bundled(file));

        FontMeasurement.ReadChartLineMetrics(Bundled(file)).ShouldBe(new ChartLineMetrics(drawn.Ascent, drawn.Descent, drawn.LineGap));
    }

    [Fact]
    public void A_table_without_room_for_the_code_pages_names_none()
    {
        ShouldBe(Shape(new Lines { Version = 0, CodePages = 1u << 17 }), 0.95, 0.25);
        ShouldBe(Shape(new Lines { CodePages = 1u << 17, Length = 80 }), 0.95, 0.25);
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
        Should.Throw<ArgumentNullException>(() => FontMeasurement.ReadShapeLineMetrics(null!)).ParamName.ShouldBe("font");
        Should.Throw<ArgumentNullException>(() => FontMeasurement.ReadChartLineMetrics(null!)).ParamName.ShouldBe("font");
        Should.Throw<ArgumentNullException>(() => WindowsTextWidths.Read(null!)).ParamName.ShouldBe("font");

        foreach (byte[]? none in (byte[]?[])[null, []])
        {
            Should.Throw<ArgumentException>(() => FontMeasurement.ReadWindowsMetrics(Own(none!))).ParamName.ShouldBe("font");
            Should.Throw<ArgumentException>(() => FontMeasurement.ReadShapeLineMetrics(Own(none!))).ParamName.ShouldBe("font");
            Should.Throw<ArgumentException>(() => FontMeasurement.ReadChartLineMetrics(Own(none!))).ParamName.ShouldBe("font");
            Should.Throw<ArgumentException>(() => WindowsTextWidths.Read(Own(none!))).ParamName.ShouldBe("font");
        }

        Should.Throw<FormatException>(() => FontMeasurement.ReadWindowsMetrics(Own(new byte[8])));
        Should.Throw<FormatException>(() => FontMeasurement.ReadShapeLineMetrics(Own(new byte[8])));
        Should.Throw<FormatException>(() => FontMeasurement.ReadChartLineMetrics(Own(new byte[8])));
        Should.Throw<FormatException>(() => WindowsTextWidths.Read(Own(new byte[8])));
    }

    private static ShapeLineMetrics Shape(Lines lines) => FontMeasurement.ReadShapeLineMetrics(Face(lines));

    private static ResolvedFont Face(Lines lines)
    {
        byte[] os2 = SyntheticSfnt.Os2(
            version: 1, 900, 250, 50, 300, selection: lines.Selection, typographic: lines.Typographic, codePages: lines.CodePages);
        os2[1] = (byte)lines.Version;

        return Own(SyntheticSfnt.MetricsFont(
            UnitsPerEm,
            SyntheticSfnt.Hhea(1, lines.Hhea.Ascender, lines.Hhea.Descender, lines.Hhea.LineGap),
            [.. os2.Take(lines.Length)],
            SyntheticSfnt.Post(-100, 50)));
    }

    private static void ShouldBe(ShapeLineMetrics line, double above, double below)
    {
        line.Above.ShouldBe(above, 1e-12);
        line.Below.ShouldBe(below, 1e-12);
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

    /// <summary>What a test states of a font's lines: 1000 units to the em, and a Windows pair of 900 and 250.</summary>
    private sealed record Lines
    {
        /// <summary>What the <c>OS/2</c> table says it is. It has the fields of version 1 whatever that is.</summary>
        internal int Version { get; init; } = 1;

        internal (int Ascender, int Descender, int LineGap) Hhea { get; init; } = (800, -200, 200);

        internal int Selection { get; init; } = 0x0040;

        internal (int Ascender, int Descender, int LineGap)? Typographic { get; init; }

        internal uint CodePages { get; init; }

        /// <summary>How much of the <c>OS/2</c> table the file has.</summary>
        internal int Length { get; init; } = int.MaxValue;
    }
}
