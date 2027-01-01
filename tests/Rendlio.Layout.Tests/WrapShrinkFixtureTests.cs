using System.Globalization;
using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// The four committed FS-03 §8.5 / §8.7 fixtures measured end to end — committed bytes through the
/// real parse and the engine — against the numbers each section states.
/// </summary>
/// <remarks>
/// <para>
/// <b>Targeted assertions beside a golden, not instead of one.</b> Each fixture also commits an
/// <c>expected.ir.json</c>, and <c>WrapShrinkFixtureRegeneration</c> pins it byte for byte. A golden
/// catches every change and explains none: it would move identically for a shrink size that stopped
/// being quantized, a line division that stopped happening and a baseline that drifted by a
/// rounding. The assertions here name which of those it was.
/// </para>
/// <para>
/// <b>The sizes are outcomes, not inputs.</b> Nothing in the generator states 2.5, 1.5 or 1 pt — the
/// workbook states three column widths and one string, and §8.7's search chooses. So these numbers
/// are what this release's Carlito advances and this release's provisional OPEN-4 constants produce
/// together, and the README says so: when OPEN-4's rig reports, they move, and the fixture is
/// regenerated in the same change that moves <see cref="LayoutConstants.ShrinkToFitFloorPt"/>.
/// </para>
/// </remarks>
public sealed partial class WrapShrinkFixtureTests
{
    /// <summary>§8.1's inner widths of the three OPEN-4 columns: 23.88, 16.08 and 7.8 pt less 3.</summary>
    private static readonly double[] ShrinkInnerWidths = [20.88, 13.08, 4.8];

    [Fact]
    public void One_string_in_three_columns_takes_three_sizes_each_on_a_whole_percent()
    {
        // §8.7 steps 2 and 3 over the rig's own geometry. The narrower the box the smaller the size,
        // every size is a whole percent of the cell's own 11 pt — the step OPEN-4's rig run measured
        // — and none is below the floor.
        IReadOnlyList<IrTextOp> ops = Texts(WrapShrinkFixtures.ShrinkToFit, page: 0);

        ops.Count.ShouldBe(3);
        ops.ShouldAllBe(op => op.Unicode == WrapShrinkFixtures.ShrinkProbe);
        ops.Select(static op => op.SizePt).ShouldBe([2.75, 1.65, 1.0]);

        // Each size is either a whole percent of the cell's own 11 pt or exactly the floor, and the
        // two are different things: C1 is the floor cell (§8.7 step 4's W3011, asserted below), so a
        // rule that demanded a whole percent of every op would fail on the one cell the fixture
        // exists to produce.
        //
        // Read as a ratio to a whole number rather than with `%`. The remainder of an exact multiple
        // is not reliably zero in binary — 2.53 % 0.11 comes back as 0.10999999999999979, one ulp
        // short of the divisor rather than at zero — so a `%` test is a test of the representation.
        double step = LayoutConstants.ShrinkToFitQuantumFraction * 11.0;
        foreach (IrTextOp op in ops)
        {
            if (Math.Abs(op.SizePt - LayoutConstants.ShrinkToFitFloorPt) > LayoutConstants.Eps)
            {
                double steps = op.SizePt / step;
                Math.Abs(steps - Math.Round(steps)).ShouldBeLessThan(1e-6, $"{op.SizePt} pt");
            }

            op.SizePt.ShouldBeGreaterThanOrEqualTo(LayoutConstants.ShrinkToFitFloorPt);
        }

        // Every size is strictly below the 11 pt the workbook states, so all three were searched.
        ops.ShouldAllBe(op => op.SizePt < 11.0);
    }

    [Fact]
    public void The_two_columns_that_could_carry_the_text_do_and_the_third_is_clipped()
    {
        // §8.7 step 4's condition is the floor AND the text still too wide, so the two arms are told
        // apart by the clip: A1 and B1 fit at the size the search found, C1 does not fit even at the
        // floor. §8.10's wrapper is the observable difference.
        IReadOnlyList<IrTextOp> ops = Texts(WrapShrinkFixtures.ShrinkToFit, page: 0);

        for (int at = 0; at < 2; at++)
        {
            Advance(ops[at]).ShouldBeLessThanOrEqualTo(ShrinkInnerWidths[at] + LayoutConstants.Eps, $"column {at + 1}");
        }

        Advance(ops[2]).ShouldBeGreaterThan(ShrinkInnerWidths[2]);

        // One cell clip on the page, four printer pixels inside the third column on either side.
        IrRect clip = CellClips(WrapShrinkFixtures.ShrinkToFit, page: 0).ShouldHaveSingleItem();
        clip.W.ShouldBe(ShrinkInnerWidths[2] + 3.0 - 0.96, LayoutConstants.Eps);
    }

    [Fact]
    public void The_floor_cell_is_the_only_W3011_and_it_names_itself()
    {
        // §8.7 step 4's report, at its stated cardinality: one info warning for the one cell that
        // reached the floor without fitting, naming that cell — not one per shrunk cell.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(WrapShrinkFixtures.ShrinkToFit);

        run.WarningsBeyondMetricSubstitution.ShouldHaveSingleItem();
        ReportWarning warning = run.WarningsBeyondMetricSubstitution[0];
        warning.Code.ShouldBe(LayoutWarnings.ShrinkToFitFloorReached);
        warning.Severity.ShouldBe(WarningSeverity.Info);
        warning.Message.ShouldBe("Shrink-to-fit floor reached in C1; text clipped");

        // And the entry beside it: `approximated`, because the floor is this release's and not
        // Excel's (OPEN-4). FS-09 §6 aggregates by (id, status), so the cells that shrank cleanly
        // are on the `rendered` row and this one is on its own — two rows for one id, and the cell
        // that reached the floor is not counted among the faithful ones.
        Statuses(run, Features.F_LAY_Shrink).ShouldBe([FeatureStatus.Rendered, FeatureStatus.Approximated]);
    }

    [Fact]
    public void Section_8_7_sizes_the_widest_line_and_leaves_a_cell_it_excludes_alone()
    {
        // The Cases sheet, cell by cell: step 1's early exit, a text with a hard break in it, which
        // is one line because the cell does not wrap, and the precondition that takes a wrapped cell
        // out of the section entirely.
        IReadOnlyList<IrTextOp> ops = Texts(WrapShrinkFixtures.ShrinkToFit, page: 1);

        // A1 — short enough at 11 pt, so step 1 is satisfied and nothing is searched.
        ops[0].Unicode.ShouldBe(WrapShrinkFixtures.ShrinkFits);
        ops[0].SizePt.ShouldBe(11.0);

        // B1 — one line, sized down whole (Excel prints it so); the line feed in it prints nothing.
        IReadOnlyList<IrTextOp> shrunk = [.. ops.Skip(1).Take(3)];
        shrunk.Select(static op => op.Unicode).ShouldBe(["i", " ", "a much longer second line"]);
        Advance(shrunk[1]).ShouldBe(0.0);
        shrunk.ShouldAllBe(static op => op.SizePt < 11.0);
        shrunk.Sum(Advance).ShouldBeLessThanOrEqualTo(
            ContentGeometry.InnerWidth(WrapShrinkFixtures.TwentyCharsPt) + LayoutConstants.Eps);

        // C1 — shrinkToFit AND wrapText, which §8.7's preconditions exclude. It is drawn at its own
        // size, unshrunk, and it is §8.5 rather than §8.7 that makes it fit: the fill divides it
        // into pieces that are still 11 pt each, which is exactly what "the section left this cell
        // alone" looks like once the other section has been implemented.
        IReadOnlyList<IrTextOp> wrapped = [.. ops.Skip(4).Take(ops.Count - 5)];
        string.Concat(wrapped.Select(static op => op.Unicode)).ShouldBe(WrapShrinkFixtures.LongLine);
        wrapped.Count.ShouldBeGreaterThan(1);
        wrapped.ShouldAllBe(static op => op.SizePt == 11.0);
    }

    [Fact]
    public void A_shrink_to_fit_number_is_sized_down_rather_than_hashed()
    {
        // §8.1's "no shrink-that-fits" through a committed workbook: fifteen digits in the 30 px
        // column would be `#` repeats without §8.7, and are a small number with it. Selected as the
        // sheet's last op rather than by index, because C1 above it is now several ops and not one.
        IrTextOp number = Texts(WrapShrinkFixtures.ShrinkToFit, page: 1)[^1];

        number.Unicode.ShouldNotContain("#");
        number.SizePt.ShouldBeLessThan(11.0);
        Advance(number).ShouldBeLessThanOrEqualTo(ShrinkInnerWidths[0] + LayoutConstants.Eps);
    }

    [Fact]
    public void A_hard_break_divides_a_cell_that_wraps_and_is_nothing_in_another()
    {
        // FS-03 OPEN-7, as Excel prints it: A1 states no wrap and B1 states wrap, both carry "one" +
        // U+000A + "two", and A1 is one line and B1 two.
        IReadOnlyList<IrTextOp> ops = Texts(WrapShrinkFixtures.WrapHardLf, page: 0);

        // The words of A1 stand side by side, with a blank of no width between them.
        ops.Take(5).Select(static op => op.Unicode).ShouldBe(["one", " ", "two", "one", "two"]);
        Advance(ops[1]).ShouldBe(0.0);
        (ops[2].XPt - ops[0].XPt).ShouldBe(Advance(ops[0]), LayoutConstants.Eps);
        ops[2].YBaselinePt.ShouldBe(ops[0].YBaselinePt);
        (ops[4].YBaselinePt - ops[3].YBaselinePt).ShouldBe(OnPaper.LinePt, LayoutConstants.Eps);

        // Nothing on the page is clipped at all. A 60 pt row carries a two-line block at 11 pt with
        // room to spare, and C1's long line — the page's one wrapper before §8.5 step 2 landed — is
        // now divided by the fill into pieces that each fit their column and a block that fits the
        // row. The clipped arm this fixture used to carry moved to `wrap-greedy`, where FS-03's
        // fixture row puts it: "long unbreakable token overflows+clips".
        CellClips(WrapShrinkFixtures.WrapHardLf, page: 0).ShouldBeEmpty();
    }

    [Fact]
    public void A_break_the_text_opens_with_is_nothing_in_a_cell_that_does_not_wrap()
    {
        // D1 states no wrap, so its text stands on the first line, beside A1's.
        IReadOnlyList<IrTextOp> ops = Texts(WrapShrinkFixtures.WrapHardLf, page: 0);

        ops.Single(static op => op.Unicode == "second line only").YBaselinePt.ShouldBe(ops[0].YBaselinePt);
    }

    [Fact]
    public void The_long_wrapped_line_is_divided_by_the_fill_and_every_piece_fits_its_column()
    {
        // C1 asks to wrap and its text is far wider than the column, so §8.5 step 2 divides it: no
        // op of it is wider than the box it was filled to, and the concatenation is still the text
        // the cell stores — the fill chooses where to break, it does not edit what is written.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(WrapShrinkFixtures.WrapHardLf);
        IReadOnlyList<IrTextOp> ops = Texts(WrapShrinkFixtures.WrapHardLf, page: 0);
        double inner = ContentGeometry.InnerWidth(WrapShrinkFixtures.TwentyCharsPt);

        IReadOnlyList<IrTextOp> wrapped =
        [
            .. ops.Where(static op =>
                op.XPt >= 2 * WrapShrinkFixtures.TwentyCharsPt
                && op.XPt < 3 * WrapShrinkFixtures.TwentyCharsPt),
        ];
        wrapped.Count.ShouldBeGreaterThan(1);
        string.Concat(wrapped.Select(static op => op.Unicode)).ShouldBe(WrapShrinkFixtures.LongLine);
        wrapped.ShouldAllBe(op => Advance(op) <= inner + LayoutConstants.Eps);

        // Each piece is one line height below the last, and they all start at the same left edge —
        // §8.3's block of `lines × lineHeightPt` under §8.2's `general` rule for text.
        wrapped.Select(static op => op.XPt).Distinct().ShouldHaveSingleItem();
        wrapped.Select(static op => op.YBaselinePt).ShouldBeUnique();

        // One §8.5 row for the whole sheet and it is `rendered`. FS-09 §6 aggregates by (id, status),
        // so the four divided cells collapse into one row — where before there were two, because the
        // cell that could not be wrapped was on an `unsupported` row of its own.
        Statuses(run, Features.F_LAY_Wrap).ShouldBe([FeatureStatus.Rendered]);
        run.Report.Features
            .Single(static feature => string.Equals(feature.Id, Features.F_LAY_Wrap, StringComparison.Ordinal))
            .Detail.ShouldBeNull();

        // No W3xxx anywhere on the page: a faithfully wrapped cell raises none, and neither did the
        // release that could not wrap it.
        run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
    }

    [Fact]
    public void The_fill_divides_prose_into_lines_that_each_fit_the_column()
    {
        // §8.5 step 2 on the ordinary case: A1 asks to wrap, its prose has no hard break, and the
        // fill places the longest prefix of words that fits `wIn` on each line. Read back
        // as text rather than as a line count, because what the step decides is WHERE the breaks
        // fall — a count would pass for a division that broke in the wrong places.
        Column("A", row: 1).ShouldBe(
            ["wrap this line of text ", "over as many lines as it ", "takes"]);

        // The concatenation is still the stored string: the fill chooses break positions and never
        // edits, drops or reorders a character. Trailing spaces are inside the lines they end
        // because a space belongs to the word before it.
        string.Concat(Column("A", row: 1)).ShouldBe(WrapShrinkFixtures.GreedyProse);

        // Every line inside the box it was filled to, and every one on its own baseline, one line
        // height below the last — §8.3's block of `lines × lineHeightPt`.
        Cell("A", row: 1).ShouldAllBe(op => Advance(op) <= Greedy.Inner + LayoutConstants.Eps);
        Cell("A", row: 1).Select(static op => op.XPt).Distinct().ShouldHaveSingleItem();
        Pitches("A", row: 1).Distinct().Count().ShouldBe(1);
    }

    [Fact]
    public void A_hard_break_ends_its_line_and_each_half_is_then_filled_on_its_own()
    {
        // Step 1 before step 2, over one string. B1's LF ends line 1 with room to spare — "first
        // half of the text" is well inside `wIn` — and the second half fills the next one.
        // The first line carries no trailing space: the LF is dropped rather than shaped, and the
        // fill added nothing to a line step 1 had already closed.
        Column("B", row: 1).ShouldBe(
            ["first half of the text", "and the second half of it"]);

        Advance(Cell("B", row: 1)[0]).ShouldBeLessThan(Greedy.Inner);
        Cell("B", row: 1).ShouldAllBe(op => Advance(op) <= Greedy.Inner + LayoutConstants.Eps);
    }

    [Fact]
    public void A_word_wider_than_the_column_is_cut_where_the_line_is_full()
    {
        // §8.5 step 2's own sentence about C1, and the two lines are Excel's.
        Column("C", row: 1).ShouldBe(["unbreakabletokenwidert", "hanthiscolumnis"]);
        Cell("C", row: 1).ShouldAllBe(op => Advance(op) <= Greedy.Inner + LayoutConstants.Eps);
        CellClips(WrapShrinkFixtures.WrapGreedy, page: 0).ShouldBeEmpty();

        // Nothing deviated, so it is `rendered` and no W3xxx is owed.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(WrapShrinkFixtures.WrapGreedy);
        Statuses(run, Features.F_LAY_Wrap).ShouldBe([FeatureStatus.Rendered]);
        run.Report.Features
            .Single(static feature => string.Equals(feature.Id, Features.F_LAY_Wrap, StringComparison.Ordinal))
            .Detail.ShouldBeNull();
    }

    [Fact]
    public void A_line_ends_behind_a_hyphen_between_two_digits_and_not_behind_an_en_dash()
    {
        // Excel 16.0.20625 divides both cells of this very workbook so (31 December 2026).
        Column("B", row: 2).ShouldBe(["you can call us at 010-", "1234-5678 or at 010-", "9876-5432"]);
        Column("C", row: 2).ShouldBe(["for all the years ", "1990\u20132020 or so"]);
    }

    [Fact]
    public void Justify_and_distributed_reach_the_fill_without_stating_wrapText()
    {
        // §8.2: D1 is justified and D2 distributed; neither states `wrapText` nor a break, and both are divided exactly as
        // A1 is.
        Column("D", row: 1).ShouldBe(Column("A", row: 1));
        Column("D", row: 2).ShouldBe(Column("A", row: 1));

        LayoutEngineRunResult run = LayoutEngineRun.Layout(WrapShrinkFixtures.WrapGreedy);
        Statuses(run, Features.F_LAY_HalignJustify).ShouldBe([FeatureStatus.Rendered]);
        run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();

        // From edge to edge. Only the last line of what is justified stays as long as it is, and a word alone on a line of
        // what is distributed stands in the middle.
        double left = BodyLeft + (3 * WrapShrinkFixtures.TwentyCharsPt) + OnPaper.TextInsetPt;
        double right = BodyLeft + (4 * WrapShrinkFixtures.TwentyCharsPt) - OnPaper.WrappedRightPt;
        foreach (int row in (int[])[1, 2])
        {
            IReadOnlyList<IrTextOp> lines = Cell("D", row);
            foreach (IrTextOp line in lines.SkipLast(1))
            {
                line.XPt.ShouldBe(left, LayoutConstants.Eps, line.Unicode);
                EndPt(line).ShouldBe(right, 0.5, line.Unicode);
            }
        }

        IrTextOp last = Cell("D", row: 1)[^1];
        last.XPt.ShouldBe(left, LayoutConstants.Eps);
        EndPt(last).ShouldBe(left + EndPt(Cell("A", row: 1)[^1]) - Cell("A", row: 1)[^1].XPt, LayoutConstants.Eps);
        IrTextOp alone = Cell("D", row: 2)[^1];
        ((alone.XPt + EndPt(alone)) / 2.0).ShouldBe((left + right) / 2.0, 0.5);

        // The blank a line was divided at stands behind its end.
        static double EndPt(IrTextOp op) =>
            op.XPt + op.Glyphs.Take(op.Unicode.TrimEnd(' ').Length).Sum(static glyph => glyph.AdvPt);
    }

    [Fact]
    public void The_indent_narrows_the_width_the_fill_fills_to()
    {
        // §8.4: "Indent reduces `wIn` for wrapping and shrink-to-fit purposes". A2 carries A1's text
        // in A1's column under a four-unit indent, so it is divided in DIFFERENT places — the one
        // observation that separates `wIn − indentPt` from `wIn`. Same text, same column, same font.
        Column("A", row: 2).ShouldNotBe(Column("A", row: 1));
        string.Concat(Column("A", row: 2)).ShouldBe(WrapShrinkFixtures.GreedyProse);

        // Every line fits the narrowed width, and the block starts an indent to the right of A1's.
        double indented = Cell("A", row: 2)[0].XPt - Cell("A", row: 1)[0].XPt;
        indented.ShouldBeGreaterThan(0.0);
        Cell("A", row: 2).ShouldAllBe(op => Advance(op) <= Greedy.Inner - indented + LayoutConstants.Eps);

        // And the arithmetic is §8.4's own measured unit, not a number this fixture invented: one
        // unit is 3 × the advance of U+0020 in the WORKBOOK'S NORMAL font (OPEN-2, resolved), and a
        // space of Calibri 11 is 21 of the printer's pixels.
        indented.ShouldBe(
            WrapShrinkFixtures.GreedyIndent * LayoutConstants.IndentSpaceAdvances * 21 * PrintedGrid.PrinterPixelPt,
            tolerance: LayoutConstants.Eps);
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("el-GR")]
    public void The_fill_divides_the_same_way_under_a_real_foreign_culture(string culture)
    {
        // §8.5 step 2 is the first thing in this assembly that asks another one WHERE a line may
        // break, and a break class that moved with the ambient culture would move a line count,
        // which moves a row height (§3.2 step 3), which moves a page count. The project's other
        // culture-invariance suites cover sections that format numbers into ink; none of them
        // reaches a fixture whose golden records a DIVISION, because until step 2 there was none to
        // record. So all three §8.5 / §8.7 fixtures are laid out again — the committed bytes through
        // the real parse, the fill, FS-06's shaping and FS-08 §6's serializer — under real foreign
        // cultures, and held to the bytes committed from the invariant one.
        foreach (string fixture in WrapShrinkFixtures.All)
        {
            byte[] golden = File.ReadAllBytes(LayoutEngineRun.GoldenPath(fixture));

            InCulture(culture, () => LayoutEngineRun.Layout(fixture).Canonical)
                .ShouldBe(golden, $"{fixture} under {culture}");
        }

        // Named as well as byte-compared, and against the invariant run rather than a second
        // transcription of it: a golden says the document differs, not that the fill chose other
        // break positions. `tr-TR` earns the row — it is the culture whose case mapping sends `I`
        // to a dotless `ı`, and this prose is Latin text a class lookup could case.
        IReadOnlyList<string> invariant = Column("A", row: 1);
        invariant.Count.ShouldBeGreaterThan(1);
        InCulture(culture, () => Column("A", row: 1)).ShouldBe(invariant, culture);
    }

    [Fact]
    public void The_dictionary_script_cells_are_the_two_that_needed_a_break_and_not_the_two_that_did_not()
    {
        // FS-03 §8.5's closing paragraph, over the sheet that separates its two arms from its two
        // controls. UAX #14 gives Thai class SA and leaves its breaking to a dictionary this engine
        // does not have (FS-06 §12), so a run of it offers no interior opportunity — and the entry
        // that says so is recorded here, at step 2, because a report entry needs a location.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(WrapShrinkFixtures.WrapDictionaryScript);

        // ONE aggregate, `approximated`, and exactly the two cells that needed a break. FS-09 §6
        // aggregates by (id, status) and keeps every location, so this single assertion is what says
        // C1 and D1 recorded nothing: a trigger reading "the text carries the script" would add C1,
        // and one reading "the fill divided something" would add D1.
        FeatureEntry entry = run.Report.Features
            .Single(static feature => string.Equals(feature.Id, Features.F_TXT_Linebreak, StringComparison.Ordinal));

        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Count.ShouldBe(2);
        entry.Locations.Select(static location => location.Ref).ShouldBe(["A1", "B1"]);
        entry.Locations.Select(static location => location.Sheet).Distinct().ShouldBe(["Dictionary"]);

        // The detail names the script, which is the whole reason FS-06 §12 hands the question over
        // rather than answering it: the caller has the location and this front has the string.
        entry.Detail.ShouldBe(CellContentLayout.DictionaryScriptDetail(["Thai"]));

        // And no warning code beside it. FS-00 §8 closes the W5xxx set that would own this deviation
        // and FS-03 §16 has no row for it, so FS-00 §15 rule 2 bans inventing one — the occurrence is
        // the whole of what FS-00 §3 R2 asks for.
        run.Warnings.Select(static warning => warning.Code)
            .Where(static code => code.StartsWith("W3", StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    [Fact]
    public void A_dictionary_script_run_is_one_break_unit_and_is_cut_where_the_line_is_full()
    {
        // A1 — the second arm, and the cell the entry exists for. The run is one break unit however
        // long it grows, so §8.5 step 2 cuts it where the line is full. Excel divides it between two
        // of its words, a few letters earlier, and that is what the entry says.
        IReadOnlyList<IrTextOp> a1 = Dictionary("A");

        a1.Count.ShouldBe(2);
        string.Concat(a1.Select(static op => op.Unicode)).ShouldBe(WrapShrinkFixtures.DictionaryRun);
        a1.ShouldAllBe(op => Advance(op) <= DictionaryInner + LayoutConstants.Eps);
        CellClips(WrapShrinkFixtures.WrapDictionaryScript, page: 0).ShouldBeEmpty();
    }

    [Fact]
    public void The_spaced_dictionary_words_divide_at_the_spaces_and_nowhere_else()
    {
        // B1 — the first arm, and the tidy end of the same deviation. Every line fits, so nothing on
        // the page looks wrong; the division is still only at the spaces, because no opportunity
        // exists inside a word. That is what makes "a line overflowed" the wrong trigger.
        IReadOnlyList<IrTextOp> b1 = Dictionary("B");

        b1.Count.ShouldBeGreaterThan(1);
        string.Concat(b1.Select(static op => op.Unicode)).ShouldBe(WrapShrinkFixtures.DictionaryWords);
        b1.ShouldAllBe(op => Advance(op) <= DictionaryInner + LayoutConstants.Eps);

        // Each line ends at a space and never inside a word — read off the drawn text rather than
        // stated as a count, because WHERE the fill broke is the fact and a count is not.
        foreach (IrTextOp line in b1.Take(b1.Count - 1))
        {
            line.Unicode[^1].ShouldBe(' ');
        }
    }

    [Fact]
    public void The_two_controls_of_the_dictionary_sheet_are_each_half_of_the_trigger()
    {
        // C1 holds the script and needed no break: one word, narrower than the column, rendered
        // exactly where a dictionary would have left it. D1 needed one and took it: Latin prose the
        // fill divided three ways, carrying no dictionary script at all. Between them they pin both
        // halves of §8.5's conjunction, and the aggregate above is what says neither reported.
        IReadOnlyList<IrTextOp> c1 = Dictionary("C");
        c1.ShouldHaveSingleItem().Unicode.ShouldBe(WrapShrinkFixtures.DictionaryFits);
        Advance(c1[0]).ShouldBeLessThan(DictionaryInner);

        IReadOnlyList<IrTextOp> d1 = Dictionary("D");
        d1.Count.ShouldBeGreaterThan(1);
        string.Concat(d1.Select(static op => op.Unicode)).ShouldBe(WrapShrinkFixtures.GreedyProse);
        d1.ShouldAllBe(op => Advance(op) <= DictionaryInner + LayoutConstants.Eps);

        // §8.5's own row is untouched by any of it: one aggregate, `rendered`, no detail. The lone
        // over-wide unit is step 2's stated outcome and earns no entry of its own (FS-00 §3 R2), and
        // the new F-TXT-linebreak occurrence is a different feature on a different row.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(WrapShrinkFixtures.WrapDictionaryScript);

        Statuses(run, Features.F_LAY_Wrap).ShouldBe([FeatureStatus.Rendered]);
        run.Report.Features
            .Single(static feature => string.Equals(feature.Id, Features.F_LAY_Wrap, StringComparison.Ordinal))
            .Detail.ShouldBeNull();
    }

    /// <summary>Runs <paramref name="body"/> under a real named culture, then restores the previous one.</summary>
    /// <typeparam name="T">What the body produces.</typeparam>
    /// <param name="culture">The culture name.</param>
    /// <param name="body">The work to do under it.</param>
    /// <returns>What the body produced.</returns>
    /// <remarks>
    /// A private copy per file that needs one is this project's standing arrangement — see
    /// <c>AlignmentCultureInvarianceTests</c> and the others beside it.
    /// </remarks>
    private static T InCulture<T>(string culture, Func<T> body)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            // Under InvariantGlobalization setting the culture does nothing at all, and a test that
            // then compares two identical runs passes forever. All three locales separate fractions
            // with a comma.
            1.5.ToString(CultureInfo.CurrentCulture).ShouldBe("1,5", customMessage: culture);

            return body();
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }



    [Fact]
    public void The_dictionary_READMEs_word_table_is_the_text_the_workbook_holds()
    {
        // The README spells the four Thai words three ways — as characters, as a list of U+ code
        // points, and as a gloss — and the generator spells them a fourth, as escapes. Nothing else
        // in this suite reads that table, so a word edited in one place and not the other would leave
        // a fixture whose stated subject is not its content, with every assertion above still green.
        // A hand-transcribed oracle asserted by nothing is not an oracle.
        string readme = File.ReadAllText(
            LayoutRepoPaths.FixtureFile(WrapShrinkFixtures.WrapDictionaryScript, "README.md"));

        IReadOnlyList<Match> rows = [.. WordRow().Matches(readme).Cast<Match>()];
        rows.Count.ShouldBe(4, "the README's word table has one row per word");

        foreach (Match row in rows)
        {
            // Each row is internally honest: the characters in the first column ARE the code points
            // the second column lists. This is the half a reader checks by eye and cannot.
            string word = row.Groups["word"].Value;
            string stated = row.Groups["points"].Value.Trim();

            string.Join(
                ' ',
                word.Select(static character => "U+" + ((int)character).ToString("X4", CultureInfo.InvariantCulture)))
                .ShouldBe(stated, word);
        }

        // And the table as a whole is the workbook's own text: A1 is the four words run together,
        // B1 is the four with a space between each pair, and C1 is the first of them.
        IReadOnlyList<string> words = [.. rows.Select(static row => row.Groups["word"].Value)];

        string.Concat(words).ShouldBe(WrapShrinkFixtures.DictionaryRun);
        string.Join(' ', words).ShouldBe(WrapShrinkFixtures.DictionaryWords);
        words[0].ShouldBe(WrapShrinkFixtures.DictionaryFits);
    }

    /// <summary>§8.1's inner width of <c>LAY/wrap-dictionary-script</c>'s columns — 108.75 − 3.</summary>
    private static double DictionaryInner => ContentGeometry.InnerWidth(WrapShrinkFixtures.TwentyCharsPt);

    /// <summary>One <c>LAY/wrap-dictionary-script</c> cell's lines, in paint order.</summary>
    /// <param name="column">The column letter, <c>A</c> to <c>D</c>.</param>
    /// <returns>The ops the cell drew.</returns>
    /// <remarks>
    /// By where the op landed and not by index, for the reason <see cref="Cell"/> gives: how many ops
    /// a cell draws is exactly what §8.5 step 2 decides here.
    /// </remarks>
    private static IReadOnlyList<IrTextOp> Dictionary(string column)
    {
        double left = ((column[0] - 'A') * WrapShrinkFixtures.TwentyCharsPt) + BodyLeft;

        return
        [
            .. Texts(WrapShrinkFixtures.WrapDictionaryScript, page: 0)
                .Where(op => op.XPt >= left && op.XPt < left + WrapShrinkFixtures.TwentyCharsPt)
                .OrderBy(static op => op.YBaselinePt),
        ];
    }

    /// <summary>Numbers <c>LAY/wrap-greedy</c>'s geometry states, derived from what it declares.</summary>
    private static class Greedy
    {
        /// <summary>§8.1's inner width of one twenty-character column — 108.75 − 3.</summary>
        internal static double Inner => ContentGeometry.InnerWidth(WrapShrinkFixtures.TwentyCharsPt);
    }

    /// <summary>One <c>LAY/wrap-greedy</c> cell's text ops, in paint order.</summary>
    /// <param name="column">The column letter, <c>A</c> to <c>D</c>.</param>
    /// <param name="row">The 1-based row.</param>
    /// <returns>The ops the cell drew.</returns>
    /// <remarks>
    /// Selected by where the op landed rather than by index, because the number of ops a cell draws
    /// is exactly what §8.5 step 2 decides — an index would have to be recomputed by hand every time
    /// one of these assertions found a real change, which is the way a suite stops noticing.
    /// </remarks>
    private static IReadOnlyList<IrTextOp> Cell(string column, int row)
    {
        double left = ((column[0] - 'A') * WrapShrinkFixtures.TwentyCharsPt) + BodyLeft;
        double top = ((row - 1) * WrapShrinkFixtures.GreedyRowHeightPt) + BodyTop;

        return
        [
            .. Texts(WrapShrinkFixtures.WrapGreedy, page: 0)
                .Where(op =>
                    op.XPt >= left
                    && op.XPt < left + WrapShrinkFixtures.TwentyCharsPt
                    && op.YBaselinePt >= top
                    && op.YBaselinePt < top + WrapShrinkFixtures.GreedyRowHeightPt),
        ];
    }

    /// <summary>One <c>LAY/wrap-greedy</c> cell's lines, as the strings they draw.</summary>
    private static IReadOnlyList<string> Column(string column, int row) =>
        [.. Cell(column, row).Select(static op => op.Unicode)];

    /// <summary>The gaps between one cell's consecutive baselines — §8.3's line pitch.</summary>
    private static IEnumerable<double> Pitches(string column, int row)
    {
        IReadOnlyList<IrTextOp> ops = Cell(column, row);
        for (int at = 1; at < ops.Count; at++)
        {
            yield return Math.Round(ops[at].YBaselinePt - ops[at - 1].YBaselinePt, 6);
        }
    }

    /// <summary>
    /// The advance of U+0020 in <c>LAY/wrap-greedy</c>'s cell font at 11 pt, read off the page rather
    /// than restated: the space inside A1's first line is the same glyph §8.4's unit is two of.
    /// </summary>
    private static double SpaceAdvance()
    {
        IrTextOp line = Cell("A", row: 1)[0];
        int space = line.Unicode.IndexOf(' ', StringComparison.Ordinal);

        return line.Glyphs[space].AdvPt;
    }

    /// <summary>The page body's left edge — §5.4's Normal left margin, 0.7 in.</summary>
    private const double BodyLeft = 50.4 + OnPaper.InsetPt;

    /// <summary>The page body's top edge — §5.4's Normal top margin, 0.75 in.</summary>
    private const double BodyTop = 54.0 + OnPaper.InsetPt;

    /// <summary>One page's text ops, in paint order.</summary>
    private static IReadOnlyList<IrTextOp> Texts(string fixture, int page) =>
        [.. LayoutEngineRun.Layout(fixture).Result.Ir.Pages[page].Ops.OfType<IrTextOp>()];

    /// <summary>
    /// One page's <em>cell</em> clip rects — every <c>clipRect</c> but §12's page-body frame, which
    /// every page carries whatever its cells do.
    /// </summary>
    private static IReadOnlyList<IrRect> CellClips(string fixture, int page) =>
    [
        .. LayoutEngineRun.Layout(fixture).Result.Ir.Pages[page].Ops
            .OfType<IrClipRectOp>()
            .Select(static op => op.Rect)
            .Skip(1),
    ];

    /// <summary>An op's advance width — what the cell font made of its text at the size it drew.</summary>
    private static double Advance(IrTextOp op) => op.Glyphs.Sum(static glyph => glyph.AdvPt);


    /// <summary>
    /// One row of <c>LAY/wrap-dictionary-script</c>'s word table — the word, and the <c>U+</c> list
    /// beside it.
    /// </summary>
    /// <returns>The pattern.</returns>
    /// <remarks>
    /// The word column is matched as "no space and no pipe", which is what a Thai word is: the table
    /// is the only place in that README where a cell of non-ASCII characters is followed by a cell of
    /// nothing but <c>U+</c> codes, so the shape identifies the rows without the pattern having to
    /// count them.
    /// </remarks>
    [GeneratedRegex(
        @"^\| (?<word>[^ |]+) \| (?<points>(?:U\+[0-9A-F]{4} ?)+)\|",
        RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex WordRow();

    /// <summary>The statuses one feature id carries in a run's report, in the report's own order.</summary>
    private static IReadOnlyList<FeatureStatus> Statuses(LayoutEngineRunResult run, string id) =>
    [
        .. run.Report.Features
            .Where(feature => string.Equals(feature.Id, id, StringComparison.Ordinal))
            .Select(static feature => feature.Status),
    ];
}
