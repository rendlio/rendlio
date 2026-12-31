using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §11.4: where a line of a header or footer that is longer than its room divides. Every character here is
/// ten pixels wide, and twenty in bold.
/// </summary>
public sealed class HeaderFooterLinesTests
{
    private static readonly HeaderFooterRunStyle Plain = new(
        new FontKey("Calibri", Bold: false, Italic: false), 11.0, 0xFF, VertAlignKind.Baseline, UnderlineKind.None, Strike: false);

    private static readonly HeaderFooterRunStyle Bold = Plain with { Key = new FontKey("Calibri", Bold: true, Italic: false) };

    [Theory]
    [InlineData("one two three", 130, "one two three")]
    [InlineData("one two three", 129, "one two |three")]
    [InlineData("one two three", 80, "one two |three")]
    [InlineData("one two three", 70, "one two|three")]
    [InlineData("one two three", 69, "one |two |three")]
    [InlineData("long-distance", 90, "long-|distance")]
    [InlineData("a long-distance", 80, "a long-|distance")]
    [InlineData("a/long/way", 50, "a/lon|g/way")]
    [InlineData("a abcdefghij", 50, "a |abcde|fghij")]
    [InlineData("one     two", 50, "one  |two")]
    [InlineData("one     two", 30, "one|two")]
    [InlineData("  one two", 50, "  one|two")]
    [InlineData("abc     ", 50, "abc  ")]
    [InlineData("one\u00A0two three", 70, "one\u00A0two|three")]
    [InlineData("x", 5, "x")]
    [InlineData("ab", 0, "ab")]
    [InlineData("ab", -5, "ab")]
    public void A_line_divides_after_blanks_and_hyphens_and_a_word_too_long_at_any_character(string text, double room, string expected)
    {
        // What a blank does that no longer fits: it takes no room and stands on no line.
        Divided(Line((text, Plain)), room).ShouldBe(expected.Split('|'));
    }

    [Fact]
    public void A_word_of_two_styles_stays_whole_and_each_part_keeps_its_style()
    {
        HeaderFooterLine line = Line(("one tw", Plain), ("o six", Bold));

        IReadOnlyList<HeaderFooterLine> lines = Divide(line, 75.0);

        lines.Select(Text).ShouldBe(["one ", "two ", "six"]);
        lines[1].Pieces.Select(static piece => (piece.Text, piece.Style)).ShouldBe([("tw", Plain), ("o ", Bold)]);
        lines[2].StyleAtStart.ShouldBe(Bold);
    }

    [Fact]
    public void Only_the_last_line_keeps_the_break_the_string_ends_it_with()
    {
        HeaderFooterLine line = Line(("one two", Plain));
        line.Break = Bold;

        IReadOnlyList<HeaderFooterLine> lines = Divide(line, 40.0);

        lines.Select(static one => one.Wrapped).ShouldBe([true, false]);
        lines.Select(static one => one.Break).ShouldBe([null, Bold]);
    }

    [Fact]
    public void A_picture_is_one_thing_of_a_line_and_takes_its_width_and_the_gaps_beside_it()
    {
        var picture = new HeaderFooterInlinePicture(100.0, 50.0, OpensSection: false, Plan: null);
        HeaderFooterLine line = Line(("go ", Plain));
        line.Pieces.Add(new HeaderFooterPiece(string.Empty, Plain, picture));
        line.Pieces.Add(new HeaderFooterPiece(" on", Plain));

        // 0.13 em of a text of 11 pt, 92 printer pixels, on both sides.
        double gaps = 2 * 0.13 * 92;
        line.GapsPx(1).ShouldBe(gaps, tolerance: 1e-9);

        Divide(line, 160.0 + gaps).ShouldHaveSingleItem();
        IReadOnlyList<HeaderFooterLine> two = Divide(line, 159.0 + gaps);
        two.Select(Text).ShouldBe(["go  ", "on"]);
        two[0].Pieces.Count(static piece => piece.Picture is not null).ShouldBe(1);
        IReadOnlyList<HeaderFooterLine> three = Divide(line, 100.0 + gaps);
        three.Select(Text).ShouldBe(["go ", string.Empty, "on"]);
        three[1].Pieces.ShouldHaveSingleItem().Picture.ShouldBe(picture);

        // Printed at half its size the picture takes half the room; the letters are already as wide as on the paper.
        HeaderFooterLines.Divide(line, 110.0 + (gaps / 2), 0.5, Width, static () => { }).ShouldHaveSingleItem();
        HeaderFooterLines.Divide(line, 109.0 + (gaps / 2), 0.5, Width, static () => { }).Count.ShouldBe(2);
    }

    [Fact]
    public void A_surrogate_pair_is_never_divided()
    {
        Divided(Line(("\U0001F600\U0001F600", Plain)), 15.0).ShouldBe(["\U0001F600", "\U0001F600"]);
    }

    [Fact]
    public void A_long_text_looks_at_the_clock_now_and_then()
    {
        int looks = 0;

        HeaderFooterLines.Divide(Line((new string('x', 5_000), Plain)), 100.0, 1.0, Width, () => looks++).Count.ShouldBe(500);
        looks.ShouldBe(5);
    }

    private static HeaderFooterLine Line(params (string Text, HeaderFooterRunStyle Style)[] texts)
    {
        var line = new HeaderFooterLine(texts[0].Style);
        foreach ((string text, HeaderFooterRunStyle style) in texts)
        {
            line.Append(text, style);
        }

        return line;
    }

    private static string[] Divided(HeaderFooterLine line, double room) => [.. Divide(line, room).Select(Text)];

    private static IReadOnlyList<HeaderFooterLine> Divide(HeaderFooterLine line, double room) =>
        HeaderFooterLines.Divide(line, room, 1.0, Width, static () => { });

    private static int Width(string text, HeaderFooterRunStyle style) =>
        new System.Globalization.StringInfo(text).LengthInTextElements * (style.Key.Bold ? 20 : 10);

    private static string Text(HeaderFooterLine line) => string.Concat(line.Pieces.Select(static piece => piece.Text));
}
