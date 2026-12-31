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

        // The wrapper is there for the height of the row alone (§8.10); as wide as the three columns, it cuts nothing.
        PageClip clip = ClipInRow(run, Directions, 0);
        clip.XPt.ShouldBe(MergeSpillRun.ClipLeft(0), Eps);
        clip.RightPt.ShouldBe(MergeSpillRun.ClipRight(3), Eps);
        anchor.RightPt.ShouldBeLessThan(clip.RightPt);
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

        clip.XPt.ShouldBe(MergeSpillRun.ClipLeft(2), Eps);
        clip.RightPt.ShouldBe(MergeSpillRun.ClipRight(5), Eps);
        clip.HeightPt.ShouldBe(OnPaper.LinePt - (2.0 * MergeSpillRun.ClipInsetPt), Eps);

        // Four printer pixels inside the row, as at the sides (§8.10).
        clip.YPt.ShouldBe(MergeSpillRun.RowTop(2) + MergeSpillRun.ClipInsetPt, Eps);
    }

    [Fact]
    public void A_centred_cell_spills_both_ways()
    {
        // Row 5 of `Directions`: E holds the text centred, D and F hold nothing, C and G hold values.
        // §8.8 step 1's `center → both`. One full neighbour width on each side, and the text
        // overhangs both — so the wrapper is owed and cuts the block at both ends.
        var run = MergeSpillRun.Of(Fixture);
        PageClip clip = ClipInRow(run, Directions, 4);

        clip.XPt.ShouldBe(MergeSpillRun.ClipLeft(3), Eps);
        clip.RightPt.ShouldBe(MergeSpillRun.ClipRight(6), Eps);

        // Centring is §8.2's and §8.8 moves no text: the block is still centred in E's own inner box,
        // which is what step 1's "half the overhang each side" comes to.
        PageText anchor = TextsInRow(run, Directions, 4)
            .Single(text => string.Equals(text.Text, MergeSpillFixtures.WideText, StringComparison.Ordinal));
        double centre = anchor.XPt + (anchor.AdvancePt / 2.0);
        centre.ShouldBe(MergeSpillRun.InnerLeft(4) + (MergeSpillRun.InnerWidth(1) / 2.0) + OnPaper.CentredTextShiftPt, Eps);
    }

    [Fact]
    public void A_number_never_spills_even_when_it_is_wider_than_its_own_box()
    {
        // Row 7 of `Directions`: A holds a fifteen-digit number and B and C hold nothing, so every
        // §8.8 clause but the first is satisfied. §8.8's first precondition — "FS-02-classified text
        // (never numbers/dates — §8.1 hash rule)" — excludes it, and the two admitting neighbours
        // stay empty however wide the number is drawn.
        //
        // Too wide for its column, the number prints shorter (§8.1): Excel prints `1.2346E+14` too.
        var run = MergeSpillRun.Of(Fixture);
        PageText number = TextsInRow(run, Directions, 6).ShouldHaveSingleItem();

        number.Text.ShouldBe("1.2346E+14");
        number.AdvancePt.ShouldBeLessThanOrEqualTo(MergeSpillRun.InnerWidth(1) + Eps);
        ClipInRow(run, Directions, 6).RightPt.ShouldBe(MergeSpillRun.ClipRight(1), Eps);
    }

    [Fact]
    public void A_style_only_neighbour_admits_and_a_valued_one_stops_the_walk()
    {
        // Row 1 of `Admission`: B is present in `sheetData` with an alignment xf and no value, so
        // §8.8 step 2's "style-only cells admit spill" lets the text into it; C holds a value and is
        // the first non-admitting cell. One column admitted.
        var run = MergeSpillRun.Of(Fixture);
        PageClip clip = ClipInRow(run, Admission, 0);

        clip.XPt.ShouldBe(MergeSpillRun.ClipLeft(0), Eps);
        clip.RightPt.ShouldBe(MergeSpillRun.ClipRight(2), Eps);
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

        clip.XPt.ShouldBe(MergeSpillRun.ClipLeft(0), Eps);
        clip.RightPt.ShouldBe(MergeSpillRun.ClipRight(3), Eps);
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

        row.Count.ShouldBe(3, "the two and the value of G");
        row[0].XPt.ShouldBe(MergeSpillRun.ClipLeft(0), Eps);
        row[0].RightPt.ShouldBe(MergeSpillRun.ClipRight(3), Eps);
        row[1].XPt.ShouldBe(MergeSpillRun.ClipLeft(3), Eps);
        row[1].RightPt.ShouldBe(MergeSpillRun.ClipRight(6), Eps);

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

        clip.XPt.ShouldBe(MergeSpillRun.ClipLeft(0), Eps);

        // The page draws A, B, D, E … with C at zero extent, so D's left edge on the page is two
        // column widths in and not three.
        clip.RightPt.ShouldBe(MergeSpillRun.ClipRight(3), Eps);
    }

    [Fact]
    public void A_text_goes_on_on_the_next_page()
    {
        // Row 3 of `Edges`: H holds the text, and I, J and the columns behind them hold nothing. The first
        // strip ends with I. The text is cut there and goes on where the second one begins, as in Excel.
        var run = MergeSpillRun.Of(Fixture);
        PageClip clip = ClipInRow(run, EdgesFirstStrip, 2);

        // A, B, D, E, F, G, H, I are the eight columns of extent the first strip draws; C is hidden.
        clip.XPt.ShouldBe(MergeSpillRun.ClipLeft(6), Eps);
        clip.RightPt.ShouldBe(MergeSpillRun.ColumnLeft(8), Eps);

        // The second strip begins with J, two columns behind H.
        run.Run.Result.PageMaps[2].PageCount.ShouldBe(2);
        PageText rest = run.OnPage(EdgesSecondStrip).Single(static text => text.Text == MergeSpillFixtures.WideText);
        PageText begun = run.OnPage(EdgesFirstStrip).Single(text => text.Text == rest.Text && text.XPt > clip.XPt - 1.0 && text.BaselinePt == rest.BaselinePt);
        (begun.XPt - rest.XPt).ShouldBe(MergeSpillRun.ColumnLeft(8) - MergeSpillRun.ColumnLeft(0), Eps);
        run.ClipsOn(EdgesSecondStrip)[0].XPt.ShouldBe(MergeSpillRun.ColumnLeft(0), Eps);
    }

    [Fact]
    public void A_text_past_the_last_value_takes_the_columns_it_touches_into_the_range()
    {
        // Row 5 of `Edges`, drawn on the second strip: J holds the last value of the sheet, and its text runs on.
        // The range goes as far as the text does (§4.2), so nothing of it is clipped, as in Excel.
        var run = MergeSpillRun.Of(Fixture);

        PageText last = run.OnPage(EdgesSecondStrip).Single(static text => text.Text == "widens the used range to J");
        last.AdvancePt.ShouldBeGreaterThan(MergeSpillRun.InnerWidth(1));
        run.ClipsOn(EdgesSecondStrip).Where(clip => clip.YPt < last.BaselinePt && clip.YPt + clip.HeightPt > last.BaselinePt)
            .ShouldAllBe(clip => clip.RightPt > last.RightPt);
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
        // The blank a line ends in hangs over the edge (§8.5).
        double room = MergeSpillFixtures.TenCharsPt - OnPaper.TextInsetPt - OnPaper.WrappedRightPt;
        lines.ShouldAllBe(line => line.AdvancePt - (line.Text.EndsWith(' ') ? (21 * PrintedGrid.PrinterPixelPt) : 0.0) <= room);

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
        // neighbour, so it counts the cells §8.8 let out of their own box. Ten of them — three on
        // `Directions` (A1, E3, E5; the number of row 7 is not one, because §8.8's first
        // precondition excludes it, and A1 is one although it owes no wrapper, because it spilled
        // and then fitted), four on `Admission` (A1, A3, and both of row 5's), and three on
        // `Edges` (A1, H3, J5). The wrapped A7 never asked.
        var run = MergeSpillRun.Of(Fixture);
        FeatureEntry spill = run.Run.Feature(Features.F_LAY_Spill, FeatureStatus.Rendered);

        spill.Count.ShouldBe(10);
        spill.Locations.Select(static location => $"{location.Sheet}!{location.Ref}").ShouldBe(
            [
                "Admission!A1", "Admission!A3", "Admission!A5", "Admission!D5",
                "Directions!A1", "Directions!E3", "Directions!E5",
                "Edges!A1", "Edges!H3", "Edges!J5",
            ],
            "the ten are named, so a clause that stopped spilling and another that started cannot "
            + "make each other's count back up without moving this list.");
    }

    [Fact]
    public void The_fixture_raises_no_layout_warning_at_all()
    {
        // §8.8 has no W3xxx row in FS-03's table and none may be invented (FS-00 §15 rule 2). The
        // one merged range on `Admission` does not cross a page break either, so not even W3013.
        var run = MergeSpillRun.Of(Fixture);

        run.Run.LayoutWarnings.ShouldBeEmpty();
        run.Run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
    }

    /// <summary>
    /// The widest §8.10 wrapper on a page's <paramref name="row"/>th drawn row, counting the
    /// rows from 0 down the page. Each sheet of this fixture states its content on every other row,
    /// so its first stated row is 0, its second is 2, and so on. Every text of a row this low has one
    /// (§8.10), and the widest is that of the cell that runs over its neighbours.
    /// </summary>
    private static PageClip ClipInRow(MergeSpillRun run, int page, int row) =>
        ClipsInRow(run, page, row).MaxBy(static clip => clip.WidthPt).ShouldNotBeNull();

    /// <summary>Every §8.10 wrapper standing on that row, in emission order.</summary>
    /// <remarks>
    /// A wrapper's top edge is the cell rect's — §8.8 step 4's "vertically, text is always clipped to
    /// the cell rect" — so a rect belongs to the row whose top it sits on, exactly.
    /// </remarks>
    private static IReadOnlyList<PageClip> ClipsInRow(MergeSpillRun run, int page, int row) =>
        [.. run.ClipsOn(page).Where(clip => Math.Abs(clip.YPt - MergeSpillRun.RowTop(row) - MergeSpillRun.ClipInsetPt) <= Eps)];

    /// <summary>
    /// Every text op whose baseline stands inside that row. A baseline is inside its own row rather
    /// than on its edge (§8.3 puts it at the block top plus the ascent), so the band is half-open.
    /// </summary>
    private static IReadOnlyList<PageText> TextsInRow(MergeSpillRun run, int page, int row) =>
        [.. run.OnPage(page).Where(text =>
            text.BaselinePt > MergeSpillRun.RowTop(row) && text.BaselinePt <= MergeSpillRun.RowTop(row + 1))];
}
