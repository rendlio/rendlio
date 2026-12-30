using Rendlio.Model;

namespace Rendlio.Charts.Tests;

/// <summary>
/// FS-05 §7's series colour cycle, replayed against the eighteen colours the section's own table was
/// written from.
/// </summary>
/// <remarks>
/// <para>
/// <b>The expectations are the rig's, not this engine's.</b> An 18-series line chart was drawn on
/// the oracle rig at build 16.0.20326 and every variant colour eyedropped
/// (the unpublished oracle-probe record FS-05-open-1-13 §6); the twelve below are that record's
/// table, transcribed. Nothing here is read back from <see cref="SeriesPalette"/>, so a row failing
/// says the cycle stopped reproducing Excel rather than that it stopped reproducing itself.
/// </para>
/// <para>
/// <b>Worth a suite of its own because the cycle is otherwise unreachable.</b> The variants need a
/// seventh series and no fixture in the tree has one, so until a chart with eighteen series is
/// committed these rows are the only thing standing between the section and a renderer that quietly
/// goes back to per-channel arithmetic in RGB — which is what it did until the rig ran, with
/// <c>r = 1</c> lighter and <c>r = 2</c> darker, both the wrong way round.
/// </para>
/// </remarks>
public sealed class Fs05Section7MeasuredPaletteTests
{
    /// <summary>The six accents the rig's own theme declares, as §7's <c>k</c> order.</summary>
    /// <remarks>
    /// Themselves a reading — no in-tree artefact states that theme — but a confirmed one: the
    /// record cross-checked three of them against Excel's <c>Series.Format.Line.ForeColor.RGB</c>.
    /// </remarks>
    private static readonly string[] Accents =
        ["156082", "E97132", "196B24", "0F9ED5", "A02B93", "4EA72E"];

    /// <summary>
    /// The eighteen series of the rig's chart: index <c>j</c> (0-based) and the colour Excel drew.
    /// </summary>
    public static TheoryData<int, string> MeasuredCycle => new()
    {
        // r = 0, series 1–6: the accent unchanged.
        { 0, "156082" },
        { 1, "E97132" },
        { 2, "196B24" },
        { 3, "0F9ED5" },
        { 4, "A02B93" },
        { 5, "4EA72E" },

        // r = 1, series 7–12: L' = 0.60 × L. DARKER, and it is the FIRST variant band.
        { 6, "0D3A4E" },
        { 7, "994010" },
        { 8, "0F4016" },
        { 9, "095F80" },
        { 10, "601A58" },
        { 11, "2F641C" },

        // r = 2, series 13–18: L' = 0.80 × L + 0.20. Lighter, and it is the SECOND.
        { 12, "1F8EC0" },
        { 13, "ED8D5B" },
        { 14, "27A839" },
        { 15, "2CBAF0" },
        { 16, "CB3DBB" },
        { 17, "68CC45" },
    };

    [Theory]
    [MemberData(nameof(MeasuredCycle))]
    public void The_cycle_is_the_one_section_7_measured(int index, string expected)
    {
        SeriesPalette.Color(index, RigTheme)
            .ShouldBe(Parse(expected), $"§7's cycle at j = {index}");
    }

    /// <summary>
    /// The cycle's period is eighteen, so series 19 is series 1 again — §7's <c>k = j mod 6</c> and
    /// <c>r = floor(j/6) mod 3</c> together.
    /// </summary>
    [Fact]
    public void The_cycle_repeats_with_a_period_of_eighteen()
    {
        for (int index = 0; index < 18; index++)
        {
            SeriesPalette.Color(index + 18, RigTheme).ShouldBe(SeriesPalette.Color(index, RigTheme));
        }
    }

    /// <summary>
    /// §7's transform is on HSL luminance, which is what keeps a variant the <em>same</em> hue as
    /// its accent — the property per-channel RGB arithmetic does not have.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Stated as a property rather than as a thirteenth colour because it is the reason the two
    /// readings differ visibly rather than by a rounding: §7's superseded per-channel formulas
    /// applied to accent1 <c>#156082</c> give <c>#73A0B4</c> and <c>#104862</c>, which are a
    /// different blue, where the measured transform gives <c>#0D3A4E</c> and <c>#1F8EC0</c>, which
    /// are the same one at two luminances.
    /// </para>
    /// <para>
    /// The tolerance is the <b>byte quantisation at the end of the round trip</b>, not slack. §7
    /// rounds each channel to an integer, and one unit of a channel is worth more hue the darker the
    /// colour: over the twelve measured variants the drift runs from 0.03° to <b>0.52°</b>, the
    /// largest on accent3's darker variant <c>#0F4016</c>, whose green channel is 64. One degree is
    /// comfortably above that and far below the 25° that separates any two of these accents.
    /// </para>
    /// </remarks>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void Both_variants_keep_their_accents_hue(int accent)
    {
        double hue = Hue(SeriesPalette.Color(accent, RigTheme));

        Hue(SeriesPalette.Color(accent + 6, RigTheme)).ShouldBe(hue, 1.0, "the darker variant");
        Hue(SeriesPalette.Color(accent + 12, RigTheme)).ShouldBe(hue, 1.0, "the lighter variant");
    }

    /// <summary>
    /// A workbook with no theme keeps the cycle's shape and loses its accents — FS-05
    /// <c>OPEN-32</c>(a)'s documented fallback, and three greys rather than one.
    /// </summary>
    [Fact]
    public void A_themeless_workbook_still_separates_the_three_variant_bands()
    {
        List<Rgba> bands =
        [
            SeriesPalette.Color(0, null),
            SeriesPalette.Color(6, null),
            SeriesPalette.Color(12, null),
        ];

        bands[0].ShouldBe(Rgba.FromRgb(89, 89, 89), "§7's own text colour is the base");
        bands.Distinct().Count().ShouldBe(3, "the r variants still separate three bands");
        bands.ShouldAllBe(colour => colour.R == colour.G && colour.G == colour.B);

        // Darker first, lighter second — the same order as with accents, on a colour that makes it
        // plain which is which.
        bands[1].R.ShouldBeLessThan(bands[0].R);
        bands[2].R.ShouldBeGreaterThan(bands[0].R);
    }

    /// <summary>
    /// §7's other cycle, of a part with no chart-style part: the colours Excel drew, series by series and
    /// slice by slice, under the 2007 Office theme and under the test workbooks' own.
    /// </summary>
    [Theory]
    [InlineData("4F81BD C0504D 9BBB59 8064A2 4BACC6 F79646", 5, "4F81BD C0504D 9BBB59 8064A2 4BACC6")]
    [InlineData("4F81BD C0504D 9BBB59 8064A2 4BACC6 F79646", 6, "4572A7 AA4643 89A54E 71588F 4198AF DB843D")]
    [InlineData("4F81BD C0504D 9BBB59 8064A2 4BACC6 F79646", 7, "4572A7 AA4643 89A54E 71588F 4198AF DB843D 93A9CF")]
    [InlineData("4F81BD C0504D 9BBB59 8064A2 4BACC6 F79646", 13, "40699C 9E413E 7F9A48 695185 3C8DA3 CC7B38 4F81BD")]
    [InlineData("4472C4 ED7D31 A5A5A5 FFC000 5B9BD5 70AD47", 16, "375DA1 C46627 888888 D39E00 4A7FB0 5B8E39 4472C4 ED7D31 A5A5A5 FFC000")]
    [InlineData("4472C4 ED7D31 A5A5A5 FFC000 5B9BD5 70AD47", 18, "335899 BA6124 818181 C89600 4679A7 568736 3F6AB7 DE752D 9A9A9A EFB300 5591C7 68A242 7991CE F09971 B5B5B5 FFCA69 84AEDC 90BB7A")]
    public void Without_a_style_part_every_group_of_six_stands_at_its_own_step(string accents, int count, string drawn)
    {
        Rgba[] six = [.. accents.Split(' ').Select(Parse)];
        var theme = new ResolvedTheme(
            [Rgba.Black, Rgba.White, Rgba.Black, Rgba.White, .. six, Rgba.Black, Rgba.Black],
            "Calibri Light",
            "Calibri");

        string[] expected = drawn.Split(' ');
        for (int index = 0; index < expected.Length; index++)
        {
            Rgba ours = SeriesPalette.Color(index, count, theme);
            Rgba excels = Parse(expected[index]);

            // Two levels: FS-01 §6.7.2 linearises by a plain 2.2 power, and Excel by the sRGB curve.
            Math.Max(Math.Abs(ours.R - excels.R), Math.Max(Math.Abs(ours.G - excels.G), Math.Abs(ours.B - excels.B)))
                .ShouldBeLessThanOrEqualTo(2, $"{index} of {count}: {ours} against {excels}");
        }
    }

    /// <summary>The rig's theme, with the six accents in the twelve-slot order the model takes.</summary>
    private static ResolvedTheme RigTheme { get; } = new(
        [
            Rgba.Black,
            Rgba.White,
            Rgba.FromRgb(0x44, 0x54, 0x6A),
            Rgba.FromRgb(0xE7, 0xE6, 0xE6),
            Parse(Accents[0]),
            Parse(Accents[1]),
            Parse(Accents[2]),
            Parse(Accents[3]),
            Parse(Accents[4]),
            Parse(Accents[5]),
            Rgba.FromRgb(0x05, 0x63, 0xC1),
            Rgba.FromRgb(0x95, 0x4F, 0x72),
        ],
        "Calibri Light",
        "Calibri");

    private static Rgba Parse(string hex) => Rgba.FromRgb(
        byte.Parse(hex[..2], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture),
        byte.Parse(hex[2..4], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture),
        byte.Parse(hex[4..], System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>The colour's hue in degrees, for the property above and nothing else.</summary>
    private static double Hue(Rgba colour)
    {
        double red = colour.R / 255.0;
        double green = colour.G / 255.0;
        double blue = colour.B / 255.0;

        double max = Math.Max(red, Math.Max(green, blue));
        double chroma = max - Math.Min(red, Math.Min(green, blue));
        if (chroma == 0.0)
        {
            return 0.0;
        }

        double sextant = max == red ? ((green - blue) / chroma) % 6.0
            : max == green ? ((blue - red) / chroma) + 2.0
            : ((red - green) / chroma) + 4.0;

        double hue = 60.0 * sextant;
        return hue < 0.0 ? hue + 360.0 : hue;
    }
}
