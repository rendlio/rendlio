using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>FS-03 §6.2's break reading, clause by clause, over <c>brk</c> records built by hand.</summary>
public sealed class ManualBreaksTests
{
    private const string Fs03 = "docs/FS/FS-03-layout-print.md";

    private static readonly PageBand Area = new(1, 40);

    [Fact]
    public void A_manual_break_is_the_position_after_which_the_page_ends()
    {
        // §6.2: @id is zero-based per ECMA-376 §18.3.1.3 — "breaks occur above the specified row" —
        // which is a break AFTER 1-based row @id. So id=10 puts row 10 on one page and 11 on the next.
        ManualBreaks.After([new PageBreak(Id: 10, Min: 0, Max: 16383, Manual: true)], Area).ShouldBe([10]);

        Section(RepoPaths.Text(Fs03), "### 6.2 ", "### 6.3 ")
            .ShouldContain("a break after 1-based row/column number `@id`");
    }

    [Fact]
    public void A_cached_break_is_not_honoured_whether_man_is_false_or_absent()
    {
        // "Only @man="1" breaks are honored (non-manual ones are Excel's cached auto-breaks; we
        // recompute our own)". The schema default of @man is false, so an absent attribute is cached.
        ManualBreaks.After(
        [
            new PageBreak(Id: 10, Min: 0, Max: 16383, Manual: false),
            new PageBreak(Id: 20, Min: 0, Max: 16383, Manual: null),
        ],
        Area).ShouldBeEmpty();
    }

    [Fact]
    public void A_break_at_or_outside_the_area_edges_is_a_no_op()
    {
        // "Breaks at or outside the print range edges are no-ops": after the last row (the edge),
        // after a row before the area (outside), after row 0 (above the first row — the edge), and
        // after a row past the area.
        var area = new PageBand(5, 40);

        ManualBreaks.After(
        [
            new PageBreak(Id: 40, Min: 0, Max: 16383, Manual: true),
            new PageBreak(Id: 4, Min: 0, Max: 16383, Manual: true),
            new PageBreak(Id: 0, Min: 0, Max: 16383, Manual: true),
            new PageBreak(Id: 60, Min: 0, Max: 16383, Manual: true),
            new PageBreak(Id: 5, Min: 0, Max: 16383, Manual: true),
            new PageBreak(Id: 39, Min: 0, Max: 16383, Manual: true),
        ],
        area).ShouldBe([5, 39]);
    }

    [Fact]
    public void Min_and_max_are_not_read_so_a_partial_span_is_a_full_break()
    {
        // "@min/@max spans are ignored — every break is treated as full-width/full-height".
        ManualBreaks.After([new PageBreak(Id: 10, Min: 3, Max: 4, Manual: true)], Area).ShouldBe([10]);
    }

    [Fact]
    public void A_break_with_no_id_states_no_position_and_is_dropped_which_is_OPEN_24()
    {
        ManualBreaks.After([new PageBreak(Id: null, Min: 0, Max: 16383, Manual: true)], Area).ShouldBeEmpty();
        RepoPaths.Text(Fs03).ShouldContain("| OPEN-24 |");
    }

    [Fact]
    public void Positions_come_out_ascending_and_deduplicated_whatever_the_document_order()
    {
        SortedSet<int> after = ManualBreaks.After(
        [
            new PageBreak(Id: 30, Min: 0, Max: 16383, Manual: true),
            new PageBreak(Id: 10, Min: 0, Max: 16383, Manual: true),
            new PageBreak(Id: 30, Min: 0, Max: 16383, Manual: true),
            new PageBreak(Id: 20, Min: 0, Max: 16383, Manual: true),
        ],
        Area);

        after.ShouldBe([10, 20, 30]);
    }

    [Fact]
    public void Ten_thousand_restatements_of_one_break_cost_one_entry()
    {
        // G1 criterion 3: the set is bounded by the distinct positions inside the area, not by the
        // element count — and the pass over the elements is the only cost proportional to them.
        PageBreak[] restated = [.. Enumerable.Repeat(new PageBreak(Id: 7, Min: 0, Max: 16383, Manual: true), 10_000)];
        PageBreak[] distinct = [.. Enumerable.Range(1, 10_000).Select(id => new PageBreak(id, 0, 16383, true))];

        ManualBreaks.After(restated, Area).ShouldBe([7]);
        ManualBreaks.After(distinct, new PageBand(1, 20_000)).Count.ShouldBe(10_000);
        ManualBreaks.After(distinct, Area).Count.ShouldBe(39);
    }

    [Fact]
    public void A_null_list_is_refused()
    {
        Should.Throw<ArgumentNullException>(() => ManualBreaks.After(null!, Area));
    }

    private static string Section(string document, string from, string to)
    {
        int start = document.IndexOf(from, StringComparison.Ordinal);
        start.ShouldBeGreaterThanOrEqualTo(0, from);
        int end = document.IndexOf(to, start, StringComparison.Ordinal);
        return end < 0 ? document[start..] : document[start..end];
    }
}
