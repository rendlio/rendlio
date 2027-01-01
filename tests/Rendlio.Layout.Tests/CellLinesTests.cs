using System.Globalization;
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
        // is `HardLines(runs)`, down to the uncopied run instances. A stated share changes nothing
        // there — with no fill there is no width comparison for it to enter.
        StyledRun run = Run("a line far wider than one point");

        CellLines.Lines([run], fill: null, LineShare.None).ShouldHaveSingleItem().ShouldHaveSingleItem().ShouldBeSameAs(run);
        CellLines.Lines([run], fill: null, new LineShare(99.0, 0.0)).ShouldHaveSingleItem().ShouldHaveSingleItem().ShouldBeSameAs(run);
    }

    [Fact]
    public void The_fill_places_the_longest_prefix_of_units_that_fits()
    {
        // §8.5 step 2's own sentence, over units of a known width: at one point per character, four
        // characters of room take "ab " (3) and not "ab cd " (6), so the division is after the space
        // LB7 glued to "ab" — where UAX #14 puts the opportunity and not where the room runs out.
        Texts(CellLines.Lines([Run("ab cd ef")], Fill(4.0), LineShare.None)).ShouldBe([["ab "], ["cd "], ["ef"]]);

        // Room for two units and not three.
        Texts(CellLines.Lines([Run("ab cd ef")], Fill(6.0), LineShare.None)).ShouldBe([["ab cd "], ["ef"]]);

        // Room for all of it: one line, and the fill chose nothing.
        Texts(CellLines.Lines([Run("ab cd ef")], Fill(8.0), LineShare.None)).ShouldBe([["ab cd ef"]]);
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
        Texts(CellLines.Lines([Run("ab cd ef")], Fill(availablePt), LineShare.None))[0].ShouldBe([first]);
    }

    [Fact]
    public void A_unit_wider_than_the_whole_line_is_placed_alone_and_overflows()
    {
        // "a single break-unit wider than the line is placed alone and overflows (clipped by §8.10)"
        // — so the fill never returns an empty line to make room, and never breaks inside a unit.
        Texts(CellLines.Lines([Run("ab enormous cd")], Fill(4.0), LineShare.None)).ShouldBe([["ab "], ["enormous "], ["cd"]]);

        // And a text that is nothing but such a unit is one line, uncopied: there was no choice to
        // make, so no measurement was taken either.
        StyledRun run = Run("enormous");
        CellLines.Lines([run], Fill(1.0), LineShare.None).ShouldHaveSingleItem().ShouldHaveSingleItem().ShouldBeSameAs(run);
    }

    [Theory]
    // Korean: between the words, where UAX #14 would let the line end between any two syllables.
    [InlineData(6, "한국어 문장은 단어 사이에 공백이 있습니다.", "한국어 ", "문장은 단어 ", "사이에 ", "공백이 ", "있습니다.")]
    // A word longer than a line starts one of its own and is cut where it is full; the rest shares its line.
    [InlineData(8, "가나다 대한민국헌법재판소재판관 라마", "가나다 ", "대한민국헌법재판", "소재판관 라마")]
    // Chinese and Japanese, alone and beside other letters, are words like any other.
    [InlineData(5, "ab 漢字漢字漢字 cd", "ab ", "漢字漢字漢", "字 cd")]
    [InlineData(5, "ab ひらがなカタ cd", "ab ", "ひらがなカ", "タ cd")]
    [InlineData(7, "서울 漢字漢字한국 규칙", "서울 ", "漢字漢字한국 ", "규칙")]
    [InlineData(4, "日本語です。注意", "日本語で", "す。注意")]
    // A hyphen ends a word whatever stands behind it: a digit, a bracket, another hyphen, but not a blank.
    [InlineData(6, "010-1234-5678", "010-", "1234-", "5678")]
    [InlineData(6, "abcdef-)gh", "abcdef-", ")gh")]
    [InlineData(3, "영어--일본", "영어--", "일본")]
    [InlineData(4, "abc- def", "abc- ", "def")]
    // A blank does too, beside a bracket, a quotation mark or a unit as well.
    [InlineData(6, "abcd ( efgh ) ij", "abcd ( ", "efgh ) ", "ij")]
    [InlineData(6, "about $ 200 € on", "about ", "$ 200 ", "€ on")]
    // No other sign does: these are cut, and so is the word that holds one.
    [InlineData(6, "abcd ef/gh,ij?kl", "abcd ", "ef/gh,", "ij?kl")]
    [InlineData(6, "abcd ef‐gh–ij—kl", "abcd ", "ef‐gh–", "ij—kl")]
    [InlineData(6, "abcd ef­gh​ij	kl", "abcd ", "ef­gh​", "ij	kl")]
    [InlineData(6, "abcd ef gh ij　kl", "abcd ", "ef gh ", "ij　kl")]
    // Nor does a blank of another kind, where the line has room for what stands before it.
    [InlineData(8, "abcd ef\u00A0gh", "abcd ", "ef\u00A0gh")]
    [InlineData(8, "abcd ef\u2003gh", "abcd ", "ef\u2003gh")]
    [InlineData(8, "abcd ef\u3000gh", "abcd ", "ef\u3000gh")]
    [InlineData(8, "abcd ef\u200Bgh", "abcd ", "ef\u200Bgh")]
    [InlineData(8, "abcd ef\u2028gh", "abcd ", "ef\u2028gh")]
    [InlineData(8, "abcd ef\tgh", "abcd ", "ef\tgh")]
    public void A_cell_ends_a_line_behind_a_blank_and_a_hyphen_and_nowhere_else(int width, string text, params string[] expected)
    {
        // Where Excel 16.0.20625 ended the lines of these texts and of some two hundred more, in ten column widths each
        // (31 December 2026). The widths here are counted in characters, so the lines are the rule's and not a font's.
        List<List<StyledRun>> lines = CellLines.Lines([Run(text)], Fill(width) with { Cell = true }, LineShare.None);

        lines.Select(Drawn).ShouldBe(expected);
    }

    [Theory]
    // Between two Chinese or Japanese characters, not in front of a full stop, and not at a slash or a comma.
    [InlineData(5, "ab 漢字漢字 cd", "ab 漢字", "漢字 cd")]
    [InlineData(5, "日本語です。注意", "日本語で", "す。注意")]
    [InlineData(6, "abcd ef/gh,ij", "abcd ", "ef/gh,", "ij")]
    // Behind a dash and a soft hyphen too.
    [InlineData(6, "abcd ef–gh", "abcd ", "ef–gh")]
    [InlineData(5, "abc–def", "abc–", "def")]
    public void A_shape_ends_a_line_beside_a_Chinese_or_Japanese_character_too(int width, string text, params string[] expected)
    {
        List<List<StyledRun>> lines = CellLines.Lines([Run(text)], Fill(width) with { Shape = true }, LineShare.None);

        lines.Select(Drawn).ShouldBe(expected);
    }

    [Theory]
    [InlineData("漢字漢字 ab", true)]
    [InlineData("한국 ab", false)]
    [InlineData("12-34", false)]
    [InlineData("12–34", true)]
    public void A_piece_of_a_cell_moves_to_a_line_of_its_own_by_its_first_whole_word(string text, bool opens)
    {
        // Three characters of room are left on the line the piece begins on.
        CellLines.OpensItsOwnLine([Run(text)], Fill(8.0) with { Cell = true }, new LineShare(5.0, 0.0)).ShouldBe(opens);
    }

    [Fact]
    public void A_word_of_a_cell_that_goes_over_two_runs_is_not_divided_between_them()
    {
        // "문장은" begins in one font and ends in another: one word, which goes to the next line whole.
        List<List<StyledRun>> lines =
            CellLines.Lines([Run("한국어 문"), Other("장은 단어")], Fill(6.0) with { Cell = true }, LineShare.None);

        Texts(lines).ShouldBe([["한국어 "], ["문", "장은 단어"]]);
        lines[1][0].Font.ShouldBe(Calibri);
        lines[1][1].Font.ShouldBe(Cambria);

        // Longer than a line it is cut where the line is full, here inside the second run, and not where the runs meet.
        Texts(CellLines.Lines([Run("한국 대한"), Other("민국헌법")], Fill(4.0) with { Cell = true }, LineShare.None))
            .ShouldBe([["한국 "], ["대한", "민국"], ["헌법"]]);
    }

    [Theory]
    [InlineData("\U00020000\U00020001\U00020002\U00020003\U00020004")]
    [InlineData("ab\U0001F600\U0001F600-\U0001F600cd")]
    [InlineData("e\u0301e\u0301e\u0301e\u0301")]
    public void A_word_of_a_cell_is_cut_between_two_characters_and_never_inside_one(string text)
    {
        // Ideographs and pictures of two code units each, and letters with a mark of their own, in every width up to the
        // whole text: half of a pair would print as a box, and a lost one not at all.
        int[] starts = StringInfo.ParseCombiningCharacters(text);
        for (int width = 1; width <= text.Length; width++)
        {
            List<List<StyledRun>> lines = CellLines.Lines([Run(text)], Fill(width) with { Cell = true }, LineShare.None);

            string.Concat(lines.Select(Drawn)).ShouldBe(text);
            int at = 0;
            foreach (List<StyledRun> line in lines)
            {
                starts.ShouldContain(at, $"width {width}");
                Drawn(line).ShouldNotBeEmpty($"width {width}");
                at += Drawn(line).Length;
            }
        }
    }

    /// <summary>§8.5 step 2 as Excel's pages have it, in a cell and in a text box, at one point per character.</summary>
    [Theory]
    [InlineData("ab cd-ef", 5.0, "ab cd-|ef", "ab |cd-ef")] // the hyphen hangs over a cell's edge, not over a box's
    [InlineData("ab cd-ef", 6.0, "ab cd-|ef", "ab cd-|ef")]
    [InlineData("ab cd-ef", 4.0, "ab |cd-|ef", "ab |cd-|ef")]
    [InlineData("ab cd- ef", 5.0, "ab cd- |ef", "ab |cd- |ef")] // and so does the space behind it
    [InlineData("ab cd", 4.0, "ab |cd", "ab |cd")]
    [InlineData("ab cd-", 5.0, "ab cd-", "ab |cd-")]
    [InlineData("abcd-", 3.0, "abc|d-", "abc|d-")]
    [InlineData("ab--cdef", 3.0, "ab--|cde|f", "ab-|-|cde|f")] // one hyphen hangs, and a line may end between two
    [InlineData("ab--cdef", 2.0, "ab-|-|cd|ef", "ab|--|cd|ef")]
    [InlineData("ab-12", 3.0, "ab-|12", "ab-|12")] // whatever follows the hyphen
    [InlineData("ab-. cd", 3.0, "ab-|. |cd", "ab-|. |cd")]
    [InlineData("ab cd/ef", 6.0, "ab |cd/ef", "ab |cd/ef")]
    [InlineData("ab cd\u2013ef", 6.0, "ab |cd\u2013ef", "ab cd\u2013|ef")] // a dash ends no word of a cell
    [InlineData("ab cd\u2014ef", 6.0, "ab |cd\u2014ef", "ab cd\u2014|ef")]
    [InlineData("ab cd\u2003ef", 6.0, "ab |cd\u2003ef", "ab cd\u2003|ef")]
    [InlineData("ab \u4E00\u4E8C\u4E09", 4.0, "ab |\u4E00\u4E8C\u4E09", "ab \u4E00|\u4E8C\u4E09")] // nor do two Han characters
    [InlineData("\u4E00\u4E8C\u4E09\u3002\u4E00", 3.0, "\u4E00\u4E8C\u4E09|\u3002\u4E00", "\u4E00\u4E8C|\u4E09\u3002\u4E00")]
    public void A_line_ends_where_Excel_ends_it(string text, double availablePt, string cell, string box)
    {
        Divided(Fill(availablePt) with { Cell = true }).ShouldBe(cell);
        Divided(Fill(availablePt) with { Shape = true }).ShouldBe(box);

        string Divided(LineFill fill) => string.Join(
            '|',
            CellLines.Lines([Run(text)], fill, LineShare.None).Select(Drawn));
    }

    [Fact]
    public void Step_1_runs_before_step_2_and_a_hard_break_ends_its_line_however_much_room_is_left()
    {
        // Both steps over one string, in the order §8.5 states them. The LF ends line 1 with plenty
        // of room left on it, and each half is then filled on its own.
        Texts(CellLines.Lines([Run("ab\ncd ef gh")], Fill(6.0), LineShare.None)).ShouldBe([["ab"], ["cd ef "], ["gh"]]);
    }

    [Fact]
    public void The_fill_breaks_across_a_rich_run_boundary_and_each_side_keeps_its_own_face()
    {
        // FS-02 §12 rule 3's rich text through step 2: the opportunity is computed over the
        // concatenation — which is why "ab cd" breaks between the words although neither run
        // contains both — and the runs on each side of the break keep the face they came from.
        List<List<StyledRun>> lines = CellLines.Lines([Run("ab c"), Other("d ef")], Fill(6.0), LineShare.None);

        Texts(lines).ShouldBe([["ab c", "d "], ["ef"]]);
        lines[0][0].Font.ShouldBe(Calibri);
        lines[0][1].Font.ShouldBe(Cambria);
        lines[1][0].Font.ShouldBe(Cambria);
    }

    [Fact]
    public void A_line_that_starts_past_a_whole_run_keeps_only_the_runs_it_covers()
    {
        // FS-02 §12 rule 3 puts as many runs in one cell as it likes, and a break past the SECOND
        // of three opens a line whose slice begins beyond two whole runs. That is the arm where a
        // run's range within the slice runs backwards rather than merely empty, and it is reached
        // by an ordinary rich-text cell — three runs, one break, no unusual width.
        List<List<StyledRun>> lines = CellLines.Lines(
            [Run("ab "), Other("cd "), Run("ef")],
            Fill(6.0),
            LineShare.None);

        Texts(lines).ShouldBe([["ab ", "cd "], ["ef"]]);
        lines[0][0].Font.ShouldBe(Calibri);
        lines[0][1].Font.ShouldBe(Cambria);
        lines[1][0].Font.ShouldBe(Calibri);
    }

    [Fact]
    public void The_fill_slices_at_the_units_own_boundaries_and_never_inside_a_code_point()
    {
        // Step 2 is the first thing in this assembly that cuts a string at offsets it did not
        // compute, so its UTF-16 arithmetic has to agree with the one LineBreaker handed it.
        // U+1F600 is two code units and U+0301 is a combining mark on the `d` before it, so a cut
        // one code unit out of place hands FS-06 half a surrogate pair — a .notdef box on the page
        // — or a mark whose base is on the line above.
        string astral = char.ConvertFromUtf32(0x1F600);
        char acute = (char)0x0301;
        string text = "ab" + astral + " cd" + acute + "e fg";

        // The units are measured and not assumed: LineBreaker gives four over this string — "ab",
        // the emoji with the space LB7 glues to it, "cd" + the mark + "e" + its space, and "fg" —
        // and the measure charges one point per CODE UNIT, so the emoji costs two of the six.
        List<List<StyledRun>> lines = CellLines.Lines([Run(text)], Fill(6.0), LineShare.None);

        Texts(lines).ShouldBe([["ab" + astral + " "], ["cd" + acute + "e "], ["fg"]]);
        string.Concat(lines.Select(Drawn)).ShouldBe(text);

        // The property behind those three rows, stated so that a division this file does not
        // enumerate cannot slip past it either.
        foreach (List<StyledRun> line in lines)
        {
            string drawn = Drawn(line);
            char.IsLowSurrogate(drawn[0]).ShouldBeFalse(drawn);
            char.IsHighSurrogate(drawn[^1]).ShouldBeFalse(drawn);
        }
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

        Texts(CellLines.Lines([Run("ab cd ef")], fill, LineShare.None)).ShouldBe([["ab "], ["cd "], ["ef"]]);
    }

    /// <summary>
    /// A line of many words ends at the word at which it would end if they were tried one after the other, and they are
    /// not: that measures a text of thousands of words in one line millions of times over.
    /// </summary>
    /// <param name="width">The width of a line, in characters.</param>
    [Theory]
    [InlineData(17.0)]
    [InlineData(60.0)]
    [InlineData(61.0)]
    [InlineData(75.0)]
    [InlineData(333.0)]
    [InlineData(4_321.0)]
    [InlineData(100_000.0)]
    public void A_line_of_many_words_ends_where_it_would_word_by_word(double width)
    {
        string[] words = [.. Enumerable.Range(0, 3_000).Select(static at => new string('a', 1 + (at * at % 7)) + " ")];
        long measured = 0;
        var fill = new LineFill(width, runs =>
        {
            int characters = runs.Sum(static run => run.Text.Length);
            measured += characters;
            return characters;
        }, Cell: true);

        string[] lines = [.. CellLines.Lines([Run(string.Concat(words))], fill, LineShare.None).Select(Drawn)];

        List<string> expected = [string.Empty];
        foreach (string word in words)
        {
            // The blank at the end of a line weighs nothing.
            if (expected[^1].Length + word.Length - 1 > width)
            {
                expected.Add(string.Empty);
            }

            expected[^1] += word;
        }

        lines.ShouldBe(expected);
        measured.ShouldBeLessThan(50L * words.Sum(static word => word.Length));
    }

    [Fact]
    public void A_stretch_beginning_on_an_occupied_line_is_filled_to_what_is_left_of_it()
    {
        // §8.5 step 2 compares against the LINE's width, and a display whose format code puts a skip
        // between two stretches of text hands the second stretch a line that is already partly
        // spent (FS-02 §1, §17 — CellContentLayout.Pieces.Of is where the width comes from). Six
        // points of column with three already on the line leaves three: "ab " fits and "ab cd " does
        // not, so the same call that divides after "cd " on an empty line divides after "ab " here.
        Texts(CellLines.Lines([Run("ab cd ef")], Fill(6.0), new LineShare(3.0, 0.0))).ShouldBe([["ab "], ["cd ef"]]);

        // And the width comes BACK on the line the fill opens: "cd ef" is 5 pt, which fits the whole
        // 6 and not the 3 the first line had left. A fill that kept subtracting the consumed width
        // would have broken again and given three lines.
        Texts(CellLines.Lines([Run("ab cd ef")], Fill(6.0), LineShare.None)).ShouldBe([["ab cd "], ["ef"]]);
    }

    [Fact]
    public void Only_the_first_hard_segment_of_a_stretch_begins_on_the_occupied_line()
    {
        // A hard break ends the line it is on however much room is left (step 1), so a stretch's
        // second and later segments open lines that carry nothing — whatever preceded the stretch
        // was on the first line only.
        //
        // Six points of column, three already spent. Segment 1 ("ab cd") has 3 left and divides;
        // segment 2 ("ef gh ij") has all 6 and divides where an unspent line would.
        Texts(CellLines.Lines([Run("ab cd\nef gh ij")], Fill(6.0), new LineShare(3.0, 0.0)))
            .ShouldBe([["ab "], ["cd"], ["ef gh "], ["ij"]]);

        // The control: with nothing on the line, segment 1 is 5 pt and does not divide at all.
        Texts(CellLines.Lines([Run("ab cd\nef gh ij")], Fill(6.0), LineShare.None))
            .ShouldBe([["ab cd"], ["ef gh "], ["ij"]]);
    }

    [Fact]
    public void The_fill_never_answers_with_an_empty_line_however_little_room_is_left()
    {
        // The fill's own floor, asked at the width that would break it: half a point of room and a
        // 3 pt first unit. It places the unit rather than returning nothing — an empty prefix is the
        // one answer that could loop, and §8.5's disposition for a unit that does not fit is to
        // place it, not to skip it. Whether the stretch belongs on this line at all is a question
        // this method does not answer; OpensItsOwnLine does, and Pieces.Of asks it first.
        Texts(CellLines.Lines([Run("ab cd")], Fill(6.0), new LineShare(5.5, 0.0))).ShouldBe([["ab "], ["cd"]]);
    }

    [Theory]
    [InlineData(0.0, 0.0, false)]
    [InlineData(3.0, 0.0, false)]
    [InlineData(3.5, 0.0, true)]
    [InlineData(6.0, 0.0, true)]
    public void A_stretch_opens_its_own_line_when_its_first_unit_does_not_fit_the_room_left(
        double consumedPt,
        double reservedPt,
        bool expected)
    {
        // The seam rule FS-03 OPEN-41 documents, at its boundary. Six points of column and a first
        // unit "ab " of three: three points already spent leaves exactly three, which the unit fits;
        // half a point more and it does not, so the longest prefix that fits the line ends at the
        // piece boundary and the stretch starts the next one. The first row is the ordinary cell —
        // nothing precedes it, so there is no boundary and no other line to move to.
        CellLines.OpensItsOwnLine([Run("ab cd ef")], Fill(6.0), new LineShare(consumedPt, reservedPt))
            .ShouldBe(expected);
    }

    [Fact]
    public void A_stretch_of_one_unit_opens_its_own_line_when_the_skip_glued_to_it_does_not_fit_either()
    {
        // The reserved width is glued to the stretch's LAST unit, so it enters this question only
        // when the stretch is a single unit — one segment, one opportunity. "ab" is 2 pt and fits
        // the 3 pt left; with a 1.5 pt skip behind it the pair is 3.5 and does not.
        CellLines.OpensItsOwnLine([Run("ab")], Fill(6.0), new LineShare(3.0, 0.0)).ShouldBeFalse();
        CellLines.OpensItsOwnLine([Run("ab")], Fill(6.0), new LineShare(3.0, 1.5)).ShouldBeTrue();

        // And it does not enter the question for a stretch whose first unit is not its last: the
        // skip stands at the far end of a line this one does not reach.
        CellLines.OpensItsOwnLine([Run("ab cd ef")], Fill(6.0), new LineShare(3.0, 1.5)).ShouldBeFalse();
    }

    [Fact]
    public void The_fill_leaves_room_on_the_last_line_for_the_skips_that_follow_the_stretch()
    {
        // FS-02 §17's skip belongs to the line it was reached on, so a skip after the stretch stands
        // on the line the stretch ENDS on — certainly, whatever the fill decides. A fill that did
        // not leave room for it would put that line's advance over the box by the skip's width, and
        // §8.2's edge rule would then draw the text outside the cell for §8.10 to clip: measured at
        // 23.59 pt in a 16.50 pt box on the engine's own probe.
        //
        // Six points of column: "cd ef" is 5 and fits, but with a 2 pt skip behind it the pair is 7
        // and does not — so the fill breaks once more and the last line is "ef" plus the skip.
        Texts(CellLines.Lines([Run("ab cd ef")], Fill(6.0), new LineShare(0.0, 2.0)))
            .ShouldBe([["ab cd "], ["ef"]]);

        // The reservation reaches the LAST line and no other: the same stretch with a 4 pt skip
        // breaks its first line no earlier — "ab cd " is 6 and still fits its own line whole.
        Texts(CellLines.Lines([Run("ab cd ef")], Fill(6.0), new LineShare(0.0, 4.0)))
            .ShouldBe([["ab cd "], ["ef"]]);

        // A stretch that fits whole loses that if the skip does not fit with it: 5 pt of text and
        // 1 pt of skip fit six, and 5 and 2 do not.
        Texts(CellLines.Lines([Run("ab cd")], Fill(6.0), new LineShare(0.0, 1.0))).ShouldBe([["ab cd"]]);
        Texts(CellLines.Lines([Run("ab cd")], Fill(6.0), new LineShare(0.0, 2.0))).ShouldBe([["ab "], ["cd"]]);
    }

    [Fact]
    public void Only_the_last_hard_segment_of_a_stretch_owes_the_skips_that_follow_it()
    {
        // The mirror of the consumed width's rule: a hard break ends the line it is on, so the skips
        // that follow the whole stretch stand on the line its LAST segment ends — the earlier ones
        // are divided as if nothing followed them.
        //
        // Segment 1 ("ab cd") fits its six points whole and is not moved by a 4 pt skip; segment 2
        // ("ef gh") owes it and breaks.
        Texts(CellLines.Lines([Run("ab cd\nef gh")], Fill(6.0), new LineShare(0.0, 4.0)))
            .ShouldBe([["ab cd"], ["ef "], ["gh"]]);

        // The control: with no skip behind it, segment 2 fits whole too.
        Texts(CellLines.Lines([Run("ab cd\nef gh")], Fill(6.0), LineShare.None))
            .ShouldBe([["ab cd"], ["ef gh"]]);
    }

    [Fact]
    public void A_stretch_that_fits_its_line_is_measured_once_and_not_once_per_unit()
    {
        // §8.5 step 2's sentence is "the longest prefix … whose shaped width ≤ …", and the longest
        // prefix of all is the whole stretch — so that is the question asked first. It is also the
        // case the ordinary wrapped cell takes, and each measurement is a real shaping (FS-06 §6):
        // walking to the answer a unit at a time cost `units − 1` shapings of a growing prefix where
        // one shaping of the stretch answers it.
        int fits = 0;
        Texts(CellLines.Lines([Run("ab cd ef")], Counting(8.0, () => fits++), LineShare.None))
            .ShouldBe([["ab cd ef"]]);
        fits.ShouldBe(1);

        // The stretch that does break pays one measurement more than the walk alone would: the
        // whole-stretch question, then the two prefixes the walk needs. That is the trade, stated.
        int breaks = 0;
        Texts(CellLines.Lines([Run("ab cd ef")], Counting(4.0, () => breaks++), LineShare.None))
            .ShouldBe([["ab "], ["cd "], ["ef"]]);
        breaks.ShouldBe(3);

        // And a stretch with nothing to choose among is not measured at all — one unit, no fill.
        int lone = 0;
        CellLines.Lines([Run("enormous")], Counting(1.0, () => lone++), LineShare.None).ShouldHaveSingleItem();
        lone.ShouldBe(0);
    }


    [Fact]
    public void The_flag_answers_whether_step_2_broke_a_segment_and_not_whether_the_cell_has_lines()
    {
        // FS-03 §8.5's closing paragraph asks whether the fill "broke one of step 1's segments into
        // more than one line". That is not the line count: step 1 raises it, the seam raises it, and
        // neither is a soft break. Every arm, over one measure of one point per character.

        // A cell that does not wrap was divided by no fill at all.
        Divides("ab cd ef", fill: null, LineShare.None).ShouldBeFalse();

        // Room for the whole stretch: the fill ran and chose nothing.
        Divides("ab cd ef", Fill(8.0), LineShare.None).ShouldBeFalse();

        // Room for two units of three: the fill broke, once.
        Divides("ab cd ef", Fill(6.0), LineShare.None).ShouldBeTrue();

        // Step 1 alone. Two lines out, and no fill chose either of them.
        Divides("ab" + HardBreak + "cd", Fill(6.0), LineShare.None).ShouldBeFalse();

        // Step 1 AND step 2 — the flag is the OR over the segments, so a division in the second half
        // is seen although the first half took none.
        Divides("ab" + HardBreak + "cd ef gh", Fill(6.0), LineShare.None).ShouldBeTrue();

        // A share that narrows the line is enough on its own to make the fill break.
        Divides("ab cd", Fill(6.0), LineShare.None).ShouldBeFalse();
        Divides("ab cd", Fill(6.0), new LineShare(3.0, 0.0)).ShouldBeTrue();
        Divides("ab cd", Fill(6.0), new LineShare(0.0, 2.0)).ShouldBeTrue();
    }

    [Fact]
    public void The_flag_is_false_for_the_lone_unit_this_type_never_measures()
    {
        // The other arm of §8.5's trigger — "placed a single break-unit alone and let it overflow" —
        // is deliberately NOT answered here, and this pins that it is not, so a later reading of the
        // flag as "the cell needed a break" fails a named test rather than quietly reporting half of
        // the section. An eight-character unit in one point of room is as overflowed as a unit gets.
        //
        // Why it is left out: this type returns before measuring a lone unit, which is what keeps the
        // ordinary one-word wrapped cell free of a shaping it does not need. The caller has the
        // finished width of that line anyway, at the size the page drew it at.
        int measured = 0;
        CellLines.Lines([Run("enormous")], Counting(1.0, () => measured++), LineShare.None, out bool divided)
            .ShouldHaveSingleItem();

        divided.ShouldBeFalse();
        measured.ShouldBe(0);
    }

    /// <summary>
    /// <see cref="Fill"/> with a counter on every call — so a test can read back how many shapings
    /// the division would have cost.
    /// </summary>
    /// <param name="availablePt">The width to fill to.</param>
    /// <param name="count">Called once per measurement.</param>
    /// <returns>The fill.</returns>
    private static LineFill Counting(double availablePt, Action count) =>
        new(
            availablePt,
            runs =>
            {
                count();
                return runs.Sum(static run => run.Text.Length);
            });

    /// <summary>
    /// A fill of a stated width whose measure charges one point per character — so a test states a
    /// width in characters and reads the division back in them, with no font in the way.
    /// </summary>
    private static LineFill Fill(double availablePt) =>
        new(availablePt, static runs => runs.Sum(static run => run.Text.Length));


    /// <summary>§8.5 step 1's break character as a string, for a test that builds one.</summary>
    private const string HardBreak = "\u000A";

    /// <summary>Whether step 2's fill divided one of step 1's segments — the flag, over one stretch.</summary>
    /// <param name="text">The stretch's text.</param>
    /// <param name="fill">The fill, or <see langword="null"/> for a cell that does not wrap.</param>
    /// <param name="share">What the lines it begins and ends on carry besides it.</param>
    /// <returns>The flag.</returns>
    private static bool Divides(string text, LineFill? fill, LineShare share)
    {
        CellLines.Lines([Run(text)], fill, share, out bool divided);
        return divided;
    }

    private static StyledRun Run(string text) => new(text, Calibri, 11.0, 0xFF, VertAlignKind.Baseline);

    private static StyledRun Other(string text) => new(text, Cambria, 11.0, 0xFF, VertAlignKind.Baseline);

    /// <summary>One line's text as the single string it draws — its runs' concatenation.</summary>
    private static string Drawn(List<StyledRun> line) => string.Concat(line.Select(static run => run.Text));

    /// <summary>Each line's run texts, in order — what a division comes to on the page.</summary>
    private static IReadOnlyList<IReadOnlyList<string>> Texts(List<List<StyledRun>> lines) =>
        [.. lines.Select(static line => (IReadOnlyList<string>)[.. line.Select(static run => run.Text)])];
}
