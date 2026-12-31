using HarfBuzzSharp;
using Rendlio.Ir;

namespace Rendlio.Text.Tests;

/// <summary>
/// FS-06 §6 step 5 — a cell's text stands letter by letter, except in the stretch that holds one of
/// <see cref="KerningSigns"/>. What each case asserts was read off Excel's own pages.
/// </summary>
public sealed class KerningSignsTests
{
    /// <summary>Liberation Sans, which stands in for Arial and kerns a blank with an <c>A</c> on either side.</summary>
    private const string SansFamily = "Liberation Sans";

    [Theory]
    [InlineData("\n", "a line feed, which is dropped and still seen")]
    [InlineData("\r", "a carriage return")]
    [InlineData("\t", "a tab, drawn as a blank")]
    [InlineData("\u0001", "any other control character")]
    [InlineData("\u2192", "an arrow")]
    [InlineData("\u2212", "the minus sign")]
    [InlineData("\u2020", "the dagger")]
    [InlineData("\u221E", "infinity")]
    [InlineData("\u25CF", "the black circle")]
    [InlineData("\u2460", "a number in a circle")]
    [InlineData("\u200B", "a blank without width")]
    public void A_sign_kerns_the_pairs_on_both_sides_of_it(string sign, string what)
    {
        IrGlyph[] glyphs = Glyphs(ShapedRuns.Of("AVx" + sign + "xAV"));

        Advances(glyphs, CarlitoTables.CapitalA).ShouldBe([Kerned, Kerned], what);
    }

    [Theory]
    [InlineData(" ")]
    [InlineData("\u00A0")]
    [InlineData("\u2022")]
    [InlineData("\u2013")]
    [InlineData("\u2019")]
    [InlineData("\u2026")]
    [InlineData("\u20AC")]
    [InlineData("\u2122")]
    [InlineData("\u2265")]
    [InlineData("\u00E9")]
    [InlineData("\u0416")]
    [InlineData("\u03A9")]
    public void Any_other_character_leaves_the_letters_where_they_are(string character)
    {
        IrGlyph[] glyphs = Glyphs(ShapedRuns.Of("AVx" + character + "xAV"));

        Advances(glyphs, CarlitoTables.CapitalA).ShouldBe([Plain, Plain]);
    }

    [Fact]
    public void A_kerned_stretch_still_joins_no_two_letters()
    {
        Glyphs(ShapedRuns.Of("fi\nfi")).Select(static glyph => glyph.Gid).ShouldBe(
        [
            CarlitoTables.SmallF, CarlitoTables.SmallI, CarlitoTables.SmallF, CarlitoTables.SmallI,
        ]);
    }

    [Fact]
    public void A_sign_reaches_no_further_than_its_own_run()
    {
        IrGlyph[] glyphs = Glyphs(ShapedRuns.Of("AV"), ShapedRuns.Of("AV\u2192"), ShapedRuns.Of("AV"));

        Advances(glyphs, CarlitoTables.CapitalA).ShouldBe([Plain, Kerned, Plain]);
    }

    /// <summary>
    /// Excel leaves the letters beside a sign plain when another face draws it. A sign that no face has, for
    /// which a placeholder stands, is treated alike.
    /// </summary>
    [Theory]
    [InlineData("\u25A0", "Carlito does not have it, Liberation Sans does")]
    [InlineData("\u2139", "no bundled face has it")]
    public void A_sign_the_runs_own_face_does_not_have_kerns_nothing(string sign, string what)
    {
        IrGlyph[] glyphs = Glyphs(ShapedRuns.Of("AV" + sign + "AV"));

        Advances(glyphs, CarlitoTables.CapitalA).ShouldBe([Plain, Plain], what);
    }

    [Fact]
    public void A_stretch_ends_where_another_face_draws()
    {
        Advances(Glyphs(ShapedRuns.Of("AV\u25A0AV\u2020")), CarlitoTables.CapitalA).ShouldBe([Plain, Kerned]);
        Advances(Glyphs(ShapedRuns.Of("AV\u2020\u25A0AV")), CarlitoTables.CapitalA).ShouldBe([Kerned, Plain]);
    }

    [Fact]
    public void An_emoji_leaves_the_whole_run_as_it_is()
    {
        IrGlyph[] glyphs = Glyphs(ShapedRuns.Of("AV\nAV\U0001F600"));

        Advances(glyphs, CarlitoTables.CapitalA).ShouldBe([Plain, Plain]);
    }

    [Fact]
    public void A_shape_asks_its_own_kerning_and_no_sign()
    {
        Advances(Glyphs(ShapedRuns.Of("AV\u2192") with { Kerned = false }), CarlitoTables.CapitalA).ShouldBe([Plain]);
        Advances(Glyphs(ShapedRuns.Of("AV") with { Kerned = true }), CarlitoTables.CapitalA).ShouldBe([Kerned]);
    }

    /// <summary>
    /// A blank is kerned with an <c>A</c> like any pair, but not the blank after a sign. Nor is a sign with what
    /// follows it: a dropped one keeps the letters beside it apart.
    /// </summary>
    [Fact]
    public void The_pair_after_a_sign_and_the_one_after_its_blank_are_not_kerned()
    {
        double[] plain = SansAdvances("A A\u2022 A");
        double[] blanks = SansAdvances("A A\u2212 A");

        // A, blank, A, sign, blank, A: the first two pairs move, the blank behind the sign does not.
        blanks[0].ShouldBeLessThan(plain[0]);
        blanks[1].ShouldBeLessThan(plain[1]);
        blanks[4].ShouldBe(plain[4]);

        // The same blank and A where no sign stands before them.
        SansAdvances("\u2212x A")[2].ShouldBeLessThan(plain[4]);

        // Nothing is drawn for the line feed, and the pair over it is still not one.
        SansAdvances("A\nVAV")[0].ShouldBe(SansAdvances("AV")[0]);
    }

    /// <summary>
    /// The scripts that stand letter by letter, and those that are left to the font until they are measured
    /// (FS-06 OPEN-3).
    /// </summary>
    [Fact]
    public void Letters_that_join_or_change_their_place_keep_what_their_font_does()
    {
        Script[] plain =
        [
            Script.Common, Script.Latin, Script.Greek, Script.Cyrillic, Script.Armenian, Script.Georgian, Script.Han,
            Script.Hiragana, Script.Katakana, Script.Hangul,
        ];
        Script[] joining = [Script.Arabic, Script.Hebrew, Script.Thai, Script.Devanagari, Script.Khmer, Script.Mongolian];

        plain.Select(ShapingFeatures.KernedOf).ShouldAllBe(static kerned => kerned == false);
        joining.Select(ShapingFeatures.KernedOf).ShouldAllBe(static kerned => kerned == null);
    }

    [Fact]
    public void A_place_is_counted_in_the_text_that_is_drawn()
    {
        KerningSigns.In("a\nb\u2212c\td").ShouldBe([new SignPlace(1, 1), new SignPlace(2, 3), new SignPlace(4, 5)]);
        KerningSigns.In("plain text, 1\u20132 \u2022 \u20AC").ShouldBeEmpty();
        KerningSigns.In(string.Empty).ShouldBeEmpty();
        KerningSigns.In("a\nb\uD83D").ShouldBeEmpty();
    }

    private static double Plain => CarlitoTables.Pt(CarlitoTables.AdvanceA);

    private static double Kerned => CarlitoTables.Pt(CarlitoTables.AdvanceA + CarlitoTables.KernAV);

    private static double[] Advances(IrGlyph[] glyphs, ushort gid) =>
        [.. glyphs.Where(glyph => glyph.Gid == gid).Select(static glyph => glyph.AdvPt)];

    private static IrGlyph[] Glyphs(params StyledRun[] runs)
    {
        using var run = new ShaperRun(TestOptions.Default);
        return [.. run.Shape(runs).Ops.SelectMany(static op => op.Glyphs)];
    }

    private static double[] SansAdvances(string text) =>
        [.. Glyphs(ShapedRuns.Of(text, SansFamily)).Select(static glyph => glyph.AdvPt)];
}
