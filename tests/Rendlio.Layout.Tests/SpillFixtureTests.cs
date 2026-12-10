using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/spill</c> — FS-03 §8.8's direction table, its cell-by-cell admission walk,
/// the two edges that stop that walk, and the classes of cell the section never reaches.
/// </summary>
/// <remarks>
/// <para>
/// §8.8 step 3: "Allowed paint rect = the union of the own inner box and the admitted neighbours'
/// full widths". Every assertion below is about that rect, because it is the only thing §8.8
/// changes: the text is placed by §8.2 against the cell's own box either way, and what the section
/// decides is how much of it survives §8.10. So a clause that admitted one column too few or too
/// many shows here as a rect of a different width, and a clause that stopped admitting altogether
/// shows as a rect of the cell's own inner box.
/// </para>
/// <para>
/// <b>Every row of <c>Admission</c> and <c>Edges</c> carries text wider than any admitted set</b>, so
/// each of them owes a wrapper and the wrapper's rect names the columns its clause admitted.
/// <c>Directions</c> row 1 is the deliberate exception: its text fits the widened rect, so §8.10's
/// "cells whose content provably fits skip the clip" applies and the evidence that the cell spilled
/// is the <em>absence</em> of a wrapper that would otherwise be its own 53.25 pt box.
/// </para>
/// </remarks>
public sealed class SpillFixtureTests
{
    private const string Fixture = MergeSpillFixtures.Spill;

    private const double Eps = LayoutConstants.Eps;

    /// <summary>The <c>Directions</c> sheet's one page.</summary>
    private const int Directions = 0;

    /// <summary>The <c>Admission</c> sheet's one page.</summary>
    private const int Admission = 1;

    /// <summary>The <c>Edges</c> sheet's first strip — columns A–I.</summary>
    private const int EdgesFirstStrip = 2;

    /// <summary>The <c>Edges</c> sheet's second strip — column J alone.</summary>
    private const int EdgesSecondStrip = 3;

    [Fact]
    public void A_left_aligned_cell_spills_right_and_then_provably_fits()
    {
        // Row 1 of `Directions`: A holds the text, B and C hold nothing, D holds a value. §8.8 step
        // 1's `left-aligned → right` and step 2's walk therefore admit B and C, and step 3's rect
        // runs from A's inner left edge to D's left edge — the admitted neighbours' FULL widths, so
        // it passes C's own right inset.
        var run = MergeSpillRun.Of(Fixture);
        PageText anchor = run.Drawing(MergeSpillFixtures.SpillText);

        anchor.Page.ShouldBe(Directions);
        anchor.XPt.ShouldBe(MergeSpillRun.InnerLeft(0), Eps);
        anchor.AdvancePt.ShouldBeGreaterThan(MergeSpillRun.InnerWidth(1));

        // Nothing to clip: the block is inside the widened rect, so §8.10 skips the wrapper. Without
        // §8.8 the rect would be A's own inner box, which the block is wider than — so this row's
        // wrapper would exist and would be 53.25 pt wide.
        ClipsInRow(run, Directions, 0).ShouldBeEmpty();
        anchor.RightPt.ShouldBeLessThan(MergeSpillRun.ColumnLeft(3));
        anchor.RightPt.ShouldBeGreaterThan(MergeSpillRun.ColumnLeft(1));
    }

    [Fact]
    public void A_right_aligned_cell_spills_left()
    {
        // Row 3 of `Directions`: E holds the text right-aligned, D and C hold nothing, B holds a
        // value. §8.8 step 1's `right-aligned → left`. The rect runs from C's left edge — two full
        // neighbour widths — to E's own inner right edge, which the text is still wider than.
        var run = MergeSpillRun.Of(Fixture);
        PageClip clip = ClipInRow(run, Directions, 2);

        clip.XPt.ShouldBe(MergeSpillRun.ColumnLeft(2), Eps);
        clip.RightPt.ShouldBe(MergeSpillRun.InnerLeft(4) + MergeSpillRun.InnerWidth(1), Eps);
        clip.HeightPt.ShouldBe(MergeSpillFixtures.DefaultRowHeightPt, Eps);

        // "Vertically, text is always clipped to the cell rect" — the row, not the inner box.
        clip.YPt.ShouldBe(MergeSpillRun.RowTop(2), Eps);
    }

    [Fact]
    public void A_centred_cell_spills_both_ways()
    {
        // Row 5 of `Directions`: E holds the text centred, D and F hold nothing, C and G hold values.
        // §8.8 step 1's `center → both`. One full neighbour width on each side, and the text
        // overhangs both — so the wrapper is owed and cuts the block at both ends.
        var run = MergeSpillRun.Of(Fixture);
        PageClip clip = ClipInRow(run, Directions, 4);

        clip.XPt.ShouldBe(MergeSpillRun.ColumnLeft(3), Eps);
        clip.RightPt.ShouldBe(MergeSpillRun.ColumnLeft(6), Eps);

        // Centring is §8.2's and §8.8 moves no text: the block is still centred in E's own inner box,
        // which is what step 1's "half the overhang each side" comes to.
        PageText anchor = TextsInRow(run, Directions, 4)
            .Single(text => string.Equals(text.Text, MergeSpillFixtures.WideText, StringComparison.Ordinal));
        double centre = anchor.XPt + (anchor.AdvancePt / 2.0);
        centre.ShouldBe(MergeSpillRun.InnerLeft(4) + (MergeSpillRun.InnerWidth(1) / 2.0), Eps);
    }

    [Fact]
    public void A_number_never_spills_even_when_it_is_wider_than_its_own_box()
    {
        // Row 7 of `Directions`: A holds a fifteen-digit number and B and C hold nothing, so every
        // §8.8 clause but the first is satisfied. §8.8's first precondition — "FS-02-classified text
        // (never numbers/dates — §8.1 hash rule)" — excludes it, and the two admitting neighbours
        // stay empty however wide the number is drawn.
        //
        // **What the cell draws moved twice, and it is a `#` display again.** Its General display is
        // 58.228 pt in a 53.25 pt inner box — over by 4.978 pt across eleven advances. RE-1368's
        // hinting budget was `11 × 0.75 = 8.25 pt`, so §8.1 declined FS-02 §17 rule 4 and drew the
        // digits; RE-1435 bounded that budget by one whole advance of the display (OPEN-57's second
        // bound, 2.7769 pt here — the `.`), because 4.978 pt of leading clip removed the whole of the
        // `1` and the page read `.23457E+14`. So rule 4 applies again, and with it rule 4's silence.
        //
        // That costs this row the *stronger* witness it briefly carried — a number genuinely wider
        // than its box, beside two cells that would admit it, taking neither — because a hash display
        // fits its box by construction and so was never asking to spill. The strong witness is now
        // `HashHintingBudgetFixtureTests`
        // `.A_rescued_number_is_drawn_wider_than_its_box_and_still_takes_no_neighbour`, over a cell
        // the bound still rescues. What this row asserts is the precondition itself, which is a
        // statement about the FS-02 CLASS and not about the width: a numeric cell takes no neighbour
        // however it is drawn, and the two empty neighbours beside it stay empty.
        var run = MergeSpillRun.Of(Fixture);
        PageText number = TextsInRow(run, Directions, 6).ShouldHaveSingleItem();

        number.Text.ShouldNotBeEmpty();
        number.Text.ShouldAllBe(static character => character == '#');
        number.AdvancePt.ShouldBeLessThanOrEqualTo(MergeSpillRun.InnerWidth(1) + Eps);

        // Right-aligned by §8.2's `general` row over a number: its right edge is A's own inner right
        // edge. The hash display fits, so there is no overhang to cut and §8.10 needs no wrapper —
        // and B and C are untouched either way, which is the clause under test.
        number.RightPt.ShouldBe(MergeSpillRun.InnerLeft(0) + MergeSpillRun.InnerWidth(1), Eps);
        number.XPt.ShouldBeGreaterThanOrEqualTo(MergeSpillRun.InnerLeft(0) - Eps);

        // And no wrapper on the row at all, which is the geometric reading of "a hash display fits
        // its box by construction": §8.10 wraps a drawing whose ink leaves the allowed rect, and
        // rule 4's repeats are counted to fit it. The wrapper this row asserted while the budget
        // rescued the cell is the one the golden lost with it.
        ClipsInRow(run, Directions, 6).ShouldBeEmpty();
    }

    [Fact]
    public void A_style_only_neighbour_admits_and_a_valued_one_stops_the_walk()
    {
        // Row 1 of `Admission`: B is present in `sheetData` with an alignment xf and no value, so
        // §8.8 step 2's "style-only cells admit spill" lets the text into it; C holds a value and is
        // the first non-admitting cell. One column admitted.
        var run = MergeSpillRun.Of(Fixture);
        PageClip clip = ClipInRow(run, Admission, 0);

        clip.XPt.ShouldBe(MergeSpillRun.InnerLeft(0), Eps);
        clip.RightPt.ShouldBe(MergeSpillRun.ColumnLeft(2), Eps);
    }

    [Fact]
    public void A_merged_neighbour_stops_the_walk_although_it_holds_no_value()
    {
        // Row 3 of `Admission`: B and C hold nothing and admit; D is a member of D3:E3 and stops the
        // walk under step 2's "is not part of a merged range". The range holds no value of its own,
        // so the value clause cannot be what stopped it — and two columns admitted is a different
        // answer from row 1's one, so neither clause can pass by the other's number.
        var run = MergeSpillRun.Of(Fixture);
        PageClip clip = ClipInRow(run, Admission, 2);

        clip.XPt.ShouldBe(MergeSpillRun.InnerLeft(0), Eps);
        clip.RightPt.ShouldBe(MergeSpillRun.ColumnLeft(3), Eps);
    }

    [Fact]
    public void Two_spilling_cells_stop_at_each_other()
    {
        // Row 5 of `Admission`, and §8.8 step 5 in full: "Two spilling cells cannot collide: each
        // stops at the other (a spilling cell has a value, so it never admits spill)." A and D both
        // spill right; A is stopped by D's own value at D, and D runs on into E and F and is stopped
        // by G. Nothing enforces this — it falls out of the admission clause — so it is pinned here.
        var run = MergeSpillRun.Of(Fixture);
        IReadOnlyList<PageClip> row = ClipsInRow(run, Admission, 4);

        row.Count.ShouldBe(2);
        row[0].XPt.ShouldBe(MergeSpillRun.InnerLeft(0), Eps);
        row[0].RightPt.ShouldBe(MergeSpillRun.ColumnLeft(3), Eps);
        row[1].XPt.ShouldBe(MergeSpillRun.InnerLeft(3), Eps);
        row[1].RightPt.ShouldBe(MergeSpillRun.ColumnLeft(6), Eps);

        // They meet exactly: A's rect ends where D's cell begins, so no point of the page is inside
        // both. That is the property step 5 states, and it is not the same claim as the two widths.
        row[0].RightPt.ShouldBeLessThanOrEqualTo(row[1].XPt);
    }

    [Fact]
    public void A_hidden_column_blocks_nothing_and_contributes_no_width()
    {
        // Row 1 of `Edges`: B admits, C is hidden, D admits, E holds a value. §8.8 step 2's "width 0
        // blocks nothing — skip over it, it contributes 0 width", so the walk passes over C and the
        // rect reaches D's right edge. A hidden column that BLOCKED would end the rect at C's left
        // edge, which on this sheet is B's right edge — one column instead of two.
        var run = MergeSpillRun.Of(Fixture);
        PageClip clip = ClipInRow(run, EdgesFirstStrip, 0);

        clip.XPt.ShouldBe(MergeSpillRun.InnerLeft(0), Eps);

        // The page draws A, B, D, E … with C at zero extent, so D's left edge on the page is two
        // column widths in and not three.
        clip.RightPt.ShouldBe(MergeSpillRun.ColumnLeft(3), Eps);
    }

    [Fact]
    public void The_walk_stops_at_the_page_strip_edge()
    {
        // Row 3 of `Edges`: H holds the text and I holds nothing, so I admits; J holds nothing
        // either and would have admitted, but it is on the next strip. §8.8 step 2: "until the first
        // non-admitting cell or the edge of the page strip", and step 3: "Text never crosses a
        // page/strip boundary."
        var run = MergeSpillRun.Of(Fixture);
        PageClip clip = ClipInRow(run, EdgesFirstStrip, 2);

        // A, B, D, E, F, G, H, I are the eight columns of extent the first strip draws; C is hidden.
        clip.XPt.ShouldBe(MergeSpillRun.InnerLeft(6), Eps);
        clip.RightPt.ShouldBe(MergeSpillRun.ColumnLeft(8), Eps);

        // The proof that a strip is what cut it: the sheet has a second one, and it draws J.
        run.Run.Result.PageMaps[2].PageCount.ShouldBe(2);
        run.OnPage(EdgesSecondStrip).ShouldHaveSingleItem().Text.ShouldBe("widens the used range to J");
    }

    [Fact]
    public void A_cell_at_the_far_edge_of_a_strip_has_nowhere_to_spill()
    {
        // Row 5 of `Edges`, drawn on the second strip: J is that strip's only column, so the walk
        // finds no neighbour at all and the rect is the cell's own inner box. J is also the last
        // column §4.2's trimming kept, which is a different fact about the same geometry and is what
        // FS-03 OPEN-46 records — the rect below is what the entry is about, and neither moves the
        // other, because a report entry is not an op.
        var run = MergeSpillRun.Of(Fixture);
        PageClip clip = run.ClipsOn(EdgesSecondStrip).ShouldHaveSingleItem();

        clip.XPt.ShouldBe(MergeSpillRun.InnerLeft(0), Eps);
        clip.WidthPt.ShouldBe(MergeSpillRun.InnerWidth(1), Eps);
    }

    [Fact]
    public void A_wrapped_cell_never_spills()
    {
        // Row 7 of `Edges`: the same text as row 1, wrapped. §8.5 step 4 — "wrapped cells never
        // spill" — and §8.8's own `wrapText=0` precondition. So it is divided at the inner width and
        // stays inside its own column although B, D and E would have admitted it in row 1's terms.
        var run = MergeSpillRun.Of(Fixture);

        // It really wrapped, so the control is a control: several lines, each drawn whole at the
        // inner left edge rather than one line drawn past it. They are picked out as the ops at that
        // edge that are not the undivided string, which A1 of this same sheet draws.
        IReadOnlyList<PageText> lines =
        [
            .. run.OnPage(EdgesFirstStrip).Where(text =>
                Math.Abs(text.XPt - MergeSpillRun.InnerLeft(0)) <= Eps
                && !string.Equals(text.Text, MergeSpillFixtures.WideText, StringComparison.Ordinal)),
        ];
        lines.Count.ShouldBeGreaterThan(1);
        string.Concat(lines.Select(static line => line.Text)).ShouldBe(MergeSpillFixtures.WideText);

        // Not one of them reaches past the cell's own inner box — which is what "never spills" is,
        // measured rather than inferred: §8.8 admitted nothing, so the box is A's alone.
        lines.ShouldAllBe(line => line.AdvancePt <= MergeSpillRun.InnerWidth(1) + Eps);

        // And the cell owes no §8.10 wrapper, which is the stronger statement of the same thing:
        // the section only omits it where the block PROVABLY fits the allowed rect, and for a
        // wrapped cell that rect is its own inner box. §3.2 is why the block fits vertically — the
        // row states neither `@ht` nor `@customHeight`, so auto row height grew it to hold the
        // seven lines rather than letting them stand above a 15 pt cell rect and be cut at it.
        ClipsInRow(run, EdgesFirstStrip, 6).ShouldBeEmpty();
        lines.ShouldAllBe(line => line.BaselinePt > MergeSpillRun.RowTop(6));
    }

    [Fact]
    public void Every_cell_that_spilled_is_recorded_once_and_no_other_cell_is()
    {
        // FS-00 §3 R2's cadence for this section: the `rendered` occurrence is the overflow into a
        // neighbour, so it counts the cells §8.8 let out of their own box. Nine of them — three on
        // `Directions` (A1, E3, E5; the number of row 7 is not one, because §8.8's first
        // precondition excludes it, and A1 is one although it owes no wrapper, because it spilled
        // and then fitted), four on `Admission` (A1, A3, and both of row 5's), and two on the first
        // strip of `Edges` (A1, H3). The cells that overflow with nothing admitted are not
        // occurrences: J5 has no neighbour on its strip and the wrapped A7 never asked.
        var run = MergeSpillRun.Of(Fixture);
        FeatureEntry spill = run.Run.Feature(Features.F_LAY_Spill, FeatureStatus.Rendered);

        spill.Count.ShouldBe(9);
        spill.Locations.Select(static location => $"{location.Sheet}!{location.Ref}").ShouldBe(
            [
                "Admission!A1", "Admission!A3", "Admission!A5", "Admission!D5",
                "Directions!A1", "Directions!E3", "Directions!E5",
                "Edges!A1", "Edges!H3",
            ],
            "the nine are named, so a clause that stopped spilling and another that started cannot "
            + "make each other's count back up without moving this list.");
    }

    [Fact]
    public void The_cell_whose_walk_ran_out_of_columns_at_the_used_ranges_own_edge_is_the_one_approximation()
    {
        // FS-03 OPEN-46. `Edges` J5 is the shape the row asks about: column J is the last column
        // §4.2's trimming kept, J5's own text is wider than it, and the walk therefore has no
        // neighbour inside the range to ask. The clip is at an edge this engine derived rather than
        // at anything the workbook drew, so it is a recorded deviation and not silence.
        //
        // It is the ONLY one here, and each of the other three endings is why: A1 and H3 on `Edges`
        // stop at a valued neighbour and at the I|J page break respectively, every row of
        // `Directions` and `Admission` stops at a value or at a merged range, and A7 is wrapped and
        // never reaches §8.8 at all. That list is the guard — this arm firing on a page break inside
        // the range, or on a refusal, would show up as a second location rather than as nothing.
        var run = MergeSpillRun.Of(Fixture);
        FeatureEntry clipped = run.Run.Feature(Features.F_LAY_Spill, FeatureStatus.Approximated);

        clipped.Count.ShouldBe(1);
        ReportLocation only = clipped.Locations.ShouldHaveSingleItem();
        only.Sheet.ShouldBe("Edges");
        only.Ref.ShouldBe("J5");
        clipped.Detail.ShouldBe(CellContentLayout.SpillTrimEdgeApproximatedDetail);
    }

    [Fact]
    public void The_id_carries_those_two_statuses_and_no_third()
    {
        // FS-09 §6 keys an aggregate on id AND status, so §8.8's two answers are two entries under
        // one id: the overflow a neighbour took, and the overflow that ran out of range. A third
        // would mean some cell reached this section by a route neither test above describes.
        var run = MergeSpillRun.Of(Fixture);

        run.Run.Features
            .Where(entry => string.Equals(entry.Id, Features.F_LAY_Spill, StringComparison.Ordinal))
            .Select(static entry => entry.Status)
            .ShouldBe([FeatureStatus.Rendered, FeatureStatus.Approximated], ignoreOrder: true);
    }

    [Fact]
    public void The_fixture_raises_no_layout_warning_at_all()
    {
        // §8.8 has no W3xxx row in FS-03's table and none may be invented (FS-00 §15 rule 2). The
        // one merged range on `Admission` does not cross a page break either, so not even W3013.
        //
        // Nor does §8.1 raise one any more. Between RE-1368 and RE-1435 this workbook carried
        // exactly one code — W3022 at `Directions!A7`, the number the hinting budget drew clipped
        // rather than hashed — and OPEN-57's whole-advance bound sends that cell back to FS-02 §17
        // rule 4, whose own sentence keeps the report silent. So the sheet's warnings are still
        // accounted for one by one; there are none, which is asserted over the whole run rather than
        // over §8.8's codes, so an invented code anywhere in this path would red this row.
        var run = MergeSpillRun.Of(Fixture);

        run.Run.LayoutWarnings.ShouldBeEmpty();
        run.Run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();

        // And the id the rescue would have carried has no occurrence either — the entry and the code
        // are one arm's two writes (FS-03 §8.1), so a report carrying one without the other would be
        // the defect this asserts the absence of.
        run.Run.Report.Features
            .Any(static feature => string.Equals(feature.Id, Features.F_NUM_HashFill, StringComparison.Ordinal))
            .ShouldBeFalse();
    }

    /// <summary>
    /// The one §8.10 wrapper standing on a page's <paramref name="row"/>th drawn row, counting the
    /// rows from 0 down the page. Each sheet of this fixture states its content on every other row,
    /// so its first stated row is 0, its second is 2, and so on.
    /// </summary>
    private static PageClip ClipInRow(MergeSpillRun run, int page, int row) =>
        ClipsInRow(run, page, row).ToList().ShouldHaveSingleItem();

    /// <summary>Every §8.10 wrapper standing on that row, in emission order.</summary>
    /// <remarks>
    /// A wrapper's top edge is the cell rect's — §8.8 step 4's "vertically, text is always clipped to
    /// the cell rect" — so a rect belongs to the row whose top it sits on, exactly.
    /// </remarks>
    private static IReadOnlyList<PageClip> ClipsInRow(MergeSpillRun run, int page, int row) =>
        [.. run.ClipsOn(page).Where(clip => Math.Abs(clip.YPt - MergeSpillRun.RowTop(row)) <= Eps)];

    /// <summary>
    /// Every text op whose baseline stands inside that row. A baseline is inside its own row rather
    /// than on its edge (§8.3 puts it at the block top plus the ascent), so the band is half-open.
    /// </summary>
    private static IReadOnlyList<PageText> TextsInRow(MergeSpillRun run, int page, int row) =>
        [.. run.OnPage(page).Where(text =>
            text.BaselinePt > MergeSpillRun.RowTop(row) && text.BaselinePt <= MergeSpillRun.RowTop(row + 1))];
}
