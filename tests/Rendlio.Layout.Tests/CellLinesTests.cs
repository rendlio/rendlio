using Rendlio.Model;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.5's two divisions over styled runs — step 1's "literal LF (U+000A) in the string always
/// ends a line", and step 2's greedy fill over the UAX #14 opportunities.
/// </summary>
/// <remarks>
/// <para>
/// Over runs rather than over a string, because that is the input the section's step 3 hands FS-06
/// and because it is where the rule can go wrong: FS-02 §12 rule 3's rich text puts several runs in
/// one cell, a break can fall inside any of them, and both sides have to keep the face, size, colour
/// and <c>vertAlign</c> the run they came from stated.
/// </para>
/// <para>
/// <b>The fill is measured here with a stated arithmetic and not with a font.</b> Step 2's rule is
/// "the longest prefix of break-units whose shaped width ≤ <c>wIn − indentPt + EPS</c>", and what
/// this file is about is the word <em>longest</em> and the comparison — not what Calibri makes of a
/// string. So the measure charges one point per character, a width is stated in characters, and the
/// boundary rows can sit a known fraction of an EPS from the edge. What a real face does with real
/// prose is the <c>LAY/wrap-greedy</c> golden's, through the shaper.
/// </para>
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

    [Fact]
    public void With_no_fill_asked_for_the_division_is_step_1s_and_nothing_else()
    {
        // A cell that does not wrap reaches the same code and takes step 1 only: `Lines(runs, null)`
        // is `HardLines(runs)`, down to the uncopied run instances.
        StyledRun run = Run("a line far wider than one point");

        CellLines.Lines([run], fill: null).ShouldHaveSingleItem().ShouldHaveSingleItem().ShouldBeSameAs(run);
    }

    [Fact]
    public void The_fill_places_the_longest_prefix_of_units_that_fits()
    {
        // §8.5 step 2's own sentence, over units of a known width: at one point per character, four
        // characters of room take "ab " (3) and not "ab cd " (6), so the division is after the space
        // LB7 glued to "ab" — where UAX #14 puts the opportunity and not where the room runs out.
        Texts(CellLines.Lines([Run("ab cd ef")], Fill(4.0))).ShouldBe([["ab "], ["cd "], ["ef"]]);

        // Room for two units and not three.
        Texts(CellLines.Lines([Run("ab cd ef")], Fill(6.0))).ShouldBe([["ab cd "], ["ef"]]);

        // Room for all of it: one line, and the fill chose nothing.
        Texts(CellLines.Lines([Run("ab cd ef")], Fill(8.0))).ShouldBe([["ab cd ef"]]);
    }

    [Theory]
    [InlineData(6.0, "ab cd ")]
    [InlineData(6.0 + LayoutConstants.Eps, "ab cd ")]
    [InlineData(6.0 - (LayoutConstants.Eps / 2), "ab cd ")]
    [InlineData(6.0 - (2 * LayoutConstants.Eps), "ab ")]
    public void A_unit_landing_on_the_boundary_is_placed_and_one_past_it_is_not(double availablePt, string first)
    {
        // The comparison §8.5 step 2 states is `≤ wIn − indentPt + EPS`, and the prefix "ab cd "
        // measures exactly 6 pt through the measure below — so the four rows walk the boundary: a
        // unit landing exactly ON `wIn` (6.0), one a hair UNDER it (6 + EPS of room), one a hair
        // over `wIn` but still inside the tolerance EPS buys (half an EPS less room), and one over
        // it by more than EPS, which is the only row where the prefix that fits is a unit shorter.
        //
        // The rows are half and double EPS rather than exactly EPS on purpose: `w − EPS + EPS == w`
        // is not something IEEE 754 owes anyone, and a boundary pin that could be decided by the
        // last bit of a double would be pinning the arithmetic of the test and not the rule.
        //
        // The FIRST line and not the line count is what is read back: the fourth row still divides
        // into two lines, because the tail "cd ef" is 5 pt and fits what is left — so a count would
        // pass on every row and pin nothing at all.
        Texts(CellLines.Lines([Run("ab cd ef")], Fill(availablePt)))[0].ShouldBe([first]);
    }

    [Fact]
    public void A_unit_wider_than_the_whole_line_is_placed_alone_and_overflows()
    {
        // "a single break-unit wider than the line is placed alone and overflows (clipped by §8.10)"
        // — so the fill never returns an empty line to make room, and never breaks inside a unit.
        Texts(CellLines.Lines([Run("ab enormous cd")], Fill(4.0))).ShouldBe([["ab "], ["enormous "], ["cd"]]);

        // And a text that is nothing but such a unit is one line, uncopied: there was no choice to
        // make, so no measurement was taken either.
        StyledRun run = Run("enormous");
        CellLines.Lines([run], Fill(1.0)).ShouldHaveSingleItem().ShouldHaveSingleItem().ShouldBeSameAs(run);
    }

    [Fact]
    public void Step_1_runs_before_step_2_and_a_hard_break_ends_its_line_however_much_room_is_left()
    {
        // Both steps over one string, in the order §8.5 states them. The LF ends line 1 with plenty
        // of room left on it, and each half is then filled on its own.
        Texts(CellLines.Lines([Run("ab\ncd ef gh")], Fill(6.0))).ShouldBe([["ab"], ["cd ef "], ["gh"]]);
    }

    [Fact]
    public void The_fill_breaks_across_a_rich_run_boundary_and_each_side_keeps_its_own_face()
    {
        // FS-02 §12 rule 3's rich text through step 2: the opportunity is computed over the
        // concatenation — which is why "ab cd" breaks between the words although neither run
        // contains both — and the runs on each side of the break keep the face they came from.
        List<List<StyledRun>> lines = CellLines.Lines([Run("ab c"), Other("d ef")], Fill(6.0));

        Texts(lines).ShouldBe([["ab c", "d "], ["ef"]]);
        lines[0][0].Font.ShouldBe(Calibri);
        lines[0][1].Font.ShouldBe(Cambria);
        lines[1][0].Font.ShouldBe(Cambria);
    }

    [Fact]
    public void The_fill_measures_the_prefix_whole_and_not_one_unit_at_a_time()
    {
        // Shaping is contextual, so "the shaped width of a prefix" is not the sum of its units'
        // widths — a kern or a ligature across a unit boundary belongs to neither unit alone. The
        // measure below charges 1 pt per character and 10 pt for the whole call, which no sum of
        // per-unit measurements could produce, and the division has to be the one the whole-prefix
        // arithmetic gives: "ab " alone is 3 + 10 = 13 > 12, so nothing but a lone unit ever fits.
        var fill = new LineFill(12.0, static runs => 10.0 + runs.Sum(static run => run.Text.Length));

        Texts(CellLines.Lines([Run("ab cd ef")], fill)).ShouldBe([["ab "], ["cd "], ["ef"]]);
    }

    /// <summary>
    /// A fill of a stated width whose measure charges one point per character — so a test states a
    /// width in characters and reads the division back in them, with no font in the way.
    /// </summary>
    private static LineFill Fill(double availablePt) =>
        new(availablePt, static runs => runs.Sum(static run => run.Text.Length));

    private static StyledRun Run(string text) => new(text, Calibri, 11.0, 0xFF, VertAlignKind.Baseline);

    private static StyledRun Other(string text) => new(text, Cambria, 11.0, 0xFF, VertAlignKind.Baseline);

    /// <summary>Each line's run texts, in order — what a division comes to on the page.</summary>
    private static IReadOnlyList<IReadOnlyList<string>> Texts(List<List<StyledRun>> lines) =>
        [.. lines.Select(static line => (IReadOnlyList<string>)[.. line.Select(static run => run.Text)])];
}
