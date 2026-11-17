using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.5 step 1 — "literal LF (U+000A) in the string always ends a line" — over styled runs.
/// </summary>
/// <remarks>
/// Over runs rather than over a string, because that is the input the section's step 3 hands FS-06
/// and because it is where the rule can go wrong: FS-02 §12 rule 3's rich text puts several runs in
/// one cell, a break can fall inside any of them, and both sides have to keep the face, size, colour
/// and <c>vertAlign</c> the run they came from stated.
/// </remarks>
public sealed class CellLinesTests
{
    private static readonly FontKey Calibri = new("Calibri", Bold: false, Italic: false);

    private static readonly FontKey Cambria = new("Cambria", Bold: true, Italic: false);

    [Fact]
    public void Text_with_no_hard_break_is_one_line_and_the_runs_are_not_copied()
    {
        // The common case, and the one whose cost matters: every cell of an ordinary sheet takes
        // this path, so the undivided run keeps its own instance rather than being rebuilt.
        StyledRun run = Run("no break here");

        List<List<StyledRun>> lines = CellLines.HardLines([run]);

        lines.ShouldHaveSingleItem().ShouldHaveSingleItem().ShouldBeSameAs(run);
    }

    [Fact]
    public void A_hard_break_ends_a_line_and_is_not_carried_into_either_side()
    {
        // The LF is a break and not a character to shape — U+000A handed to the shaper as content
        // is a .notdef box on the page.
        List<List<StyledRun>> lines = CellLines.HardLines([Run("one\ntwo")]);

        Texts(lines).ShouldBe([["one"], ["two"]]);
        lines.SelectMany(static line => line).ShouldAllBe(static run => !run.Text.Contains('\n'));
    }

    [Theory]
    [InlineData("\nafter", 2)]
    [InlineData("before\n", 2)]
    [InlineData("a\n\nb", 3)]
    [InlineData("\n", 2)]
    [InlineData("\n\n\n", 4)]
    public void The_line_count_is_always_one_more_than_the_breaks(string text, int expected)
    {
        // Including the degenerate shapes: text that opens with a break, ends with one, or is
        // nothing but breaks. Each of those lines occupies §8.3's block height and draws nothing,
        // which is why a count and not a list of non-empty lines is what the section needs.
        CellLines.HardLines([Run(text)]).Count.ShouldBe(expected);
    }

    [Fact]
    public void A_line_the_division_left_empty_carries_no_runs_at_all()
    {
        // An empty run would be a segment TextShaper.ShapeCell shapes for nothing and a line of the
        // shaped result that no visual line draws from, so the slice is dropped as it is produced.
        List<List<StyledRun>> lines = CellLines.HardLines([Run("a\n\nb")]);

        lines.Count.ShouldBe(3);
        lines[0].ShouldHaveSingleItem().Text.ShouldBe("a");
        lines[1].ShouldBeEmpty();
        lines[2].ShouldHaveSingleItem().Text.ShouldBe("b");
    }

    [Fact]
    public void A_rich_run_that_spans_a_break_keeps_its_own_face_on_both_sides()
    {
        // FS-02 §12 rule 3's runs survive the division. Splitting the concatenated characters
        // instead would break in the right place and lose which run each side came from — the whole
        // reason §8.5 step 1 is applied to runs here and not to the display's strings.
        List<List<StyledRun>> lines = CellLines.HardLines(
        [
            Run("plain "),
            new StyledRun("bold\nstill bold", Cambria, 20.0, 0xFF0000FFu, VertAlignKind.Superscript),
            Run(" plain again"),
        ]);

        Texts(lines).ShouldBe([["plain ", "bold"], ["still bold", " plain again"]]);

        foreach (StyledRun run in (StyledRun[])[lines[0][1], lines[1][0]])
        {
            run.Font.ShouldBe(Cambria);
            run.SizePt.ShouldBe(20.0);
            run.Rgba.ShouldBe(0xFF0000FFu);
            run.VertAlign.ShouldBe(VertAlignKind.Superscript);
        }
    }

    [Fact]
    public void A_break_at_a_run_boundary_divides_without_leaving_an_empty_run_behind()
    {
        // "abc\n" then "def" is two lines of one run each — not two lines the first of which carries
        // a run of nothing after the break it ended on.
        List<List<StyledRun>> lines = CellLines.HardLines([Run("abc\n"), Run("def")]);

        Texts(lines).ShouldBe([["abc"], ["def"]]);
    }

    [Fact]
    public void Several_breaks_inside_one_run_divide_it_into_several_lines()
    {
        Texts(CellLines.HardLines([Run("a\nb\nc\nd")])).ShouldBe([["a"], ["b"], ["c"], ["d"]]);
    }

    [Fact]
    public void No_runs_at_all_is_still_one_line()
    {
        // A display with no text — every segment a skip — has a line, because §8.3's block is
        // `lines × lineHeightPt` and a cell that draws nothing still occupies one line's worth.
        CellLines.HardLines([]).ShouldHaveSingleItem().ShouldBeEmpty();
    }

    [Fact]
    public void A_carriage_return_is_not_a_break_because_section_8_5_names_one_character()
    {
        // §8.5 says "literal LF (U+000A)" and nothing else, so nothing else divides. XML's own
        // line-ending normalization means a CR reaching a cell's text at all is FS-01's question,
        // and answering it here would be this section inventing a second break character.
        CellLines.HardLines([Run("one\rtwo")]).ShouldHaveSingleItem();
        CellLines.HardLines([Run("one\r\ntwo")]).Count.ShouldBe(2);
    }

    [Fact]
    public void The_division_refuses_arguments_it_cannot_divide()
    {
        Should.Throw<ArgumentNullException>(static () => CellLines.HardLines(null!));
        Should.Throw<ArgumentNullException>(static () => CellLines.HardLines([null!]));
    }

    [Fact]
    public void The_break_character_is_the_one_section_8_5_names()
    {
        ((int)CellLines.HardBreak).ShouldBe(0x000A);
    }

    private static StyledRun Run(string text) => new(text, Calibri, 11.0, 0xFF, VertAlignKind.Baseline);

    /// <summary>Each line's run texts, in order — what a division comes to on the page.</summary>
    private static IReadOnlyList<IReadOnlyList<string>> Texts(List<List<StyledRun>> lines) =>
        [.. lines.Select(static line => (IReadOnlyList<string>)[.. line.Select(static run => run.Text)])];
}
