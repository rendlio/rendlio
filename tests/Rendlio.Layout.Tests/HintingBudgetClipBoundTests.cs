using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.1's hinting budget over the committed workbooks it actually reaches — the bound that
/// stops §8.10's clip from removing a glyph and printing a number the cell does not hold (OPEN-57).
/// </summary>
/// <remarks>
/// <para>
/// <b>Why these fixtures and not a synthetic sheet.</b> The defect was not a corner: the budget's
/// per-advance bound scales with <c>n</c> while the divergence it models is per advance, so at the
/// <b>default</b> 8.43-character width of every sheet no one sized it admitted an overhang of more
/// than one whole digit — and §8.10 cuts that off the <em>leading</em> side for the right alignment
/// §8.2's <c>general</c> row gives a numeric class. Measured at <c>0bfed5a13</c>, eleven cells over
/// seven <c>NUM</c> fixtures drew a different value from the one FS-02 produced: <c>8:42:27 AM</c>
/// printed as <c>:42:27 AM</c>, an ISO <c>2023-01-01</c> as <c>023-01-01</c>, <c>12,345,678</c> as
/// <c>2,345,678</c>. Each carried its W3022, so the report was honest and the page was not. The
/// fixtures are therefore the subject: what is asserted is what a reader of the page would see.
/// </para>
/// <para>
/// <b>The two lists are the measured population, between them.</b> <b>Eleven</b> committed workbooks
/// raised a W3022 at that commit — the whole of the arm's reach over <c>spec/fixtures</c>, taken from
/// a sweep of <em>every</em> committed workbook rather than from the section's prose. The scope is
/// stated and the cardinal is not, deliberately: a sibling landing a fixture moves the count and
/// would leave a number here that no gate reads. <see cref="Reached"/> is <b>nine</b> of the eleven and
/// <see cref="BestFit"/> is the other two, and the split is by outcome: those two kept every rescue
/// they had (<c>CHT/date-axis</c> and its byte-identical twin <c>LAY/hash-hinting-budget</c>, the one
/// column in this tree Excel itself AutoFitted, over by a pixel and a half), while the nine lost
/// sixteen rescues between them and kept seven. So <see cref="Reached"/> is not the population on its
/// own and does not claim to be; the two members together are. They are asserted by different shapes
/// because refs are what the nine are pinned by, and a count is what the two byte-identical
/// eighteens are.
/// </para>
/// <para>
/// <b>What the geometric assertion can and cannot say.</b> The IR records a text op's pen origin and
/// its glyph advances, not FS-02's classification of the cell behind it — so "every right-aligned
/// numeric op" is not a predicate this file can evaluate. What it evaluates instead is the whole of
/// each fixture's drawn text, which is a <em>stronger</em> claim over these workbooks and a measured
/// one: on every fixture in <see cref="NumericPages"/> no text op at all is clipped by as much as one
/// of its own advances. The committed workbooks where that is false — <c>LAY/center-continuous</c>,
/// <c>LAY/merged-layout</c> and <c>LAY/spill</c>'s long <b>text</b> strings, and
/// <c>NUM/bool-error</c>, <c>NUM/hash-fill</c> and <c>PARSE/cell-types-all</c>'s <b>booleans and
/// errors</b> — are cells §8.1 never reaches: FS-02 §17 rule 1 excludes text from the hash rule, and
/// §8.2 centres booleans and errors, so none of them is a budget decision. Only one of the six is in
/// this file's population at all, and <see cref="NumericPages"/> is where it is held out and why.
/// </para>
/// </remarks>
public sealed class HintingBudgetClipBoundTests
{
    /// <summary>
    /// <see cref="Reached"/>'s rows, once — the two theory sources over them differ only in which are
    /// held out, so a second literal list is a second thing to keep in step.
    /// </summary>
    private static readonly (string Fixture, string[] Rescued, int LeadingClipped)[] ReachedRows =
    [
        ("NUM/builtins", ["A44", "A57", "A58", "A60"], 3),
        ("NUM/date-tokens", ["A4"], 1),
        ("NUM/date1904", ["A3"], 1),
        ("NUM/subseconds", ["A4"], 1),
        ("NUM/cjk-era-detect", ["A1", "A14", "A16", "A2", "A3", "A4"], 6),
        ("NUM/general-11char", [], 0),
        ("NUM/grouping-scaling", [], 0),
        ("NUM/locale-lcid", [], 0),
        ("LAY/spill", [], 0),
    ];

    /// <summary>
    /// Nine of the eleven committed workbooks §8.1's budget rescued a cell in before this bound, and
    /// the cells it still rescues in each — the refs W3022 names, in report order.
    /// </summary>
    /// <remarks>
    /// The other two are <see cref="BestFit"/>'s. They carry eighteen rescues apiece and are
    /// byte-identical to one another, so their refs are read off the run rather than listed and
    /// <see cref="BestFit"/> holds the count instead — which is why the population is split across
    /// two members rather than stated by this one.
    /// </remarks>
    public static TheoryData<string, string[]> Reached
    {
        get
        {
            var data = new TheoryData<string, string[]>();
            foreach ((string fixture, string[] rescued, int _) in ReachedRows)
            {
                data.Add(fixture, rescued);
            }

            return data;
        }
    }

    /// <summary>
    /// The eleven cells whose page showed a different number from the one FS-02 produced, with what
    /// was drawn and what the clip left of it — the symptom, cell by cell.
    /// </summary>
    public static TheoryData<string, string, string, string> WrongNumbers => new()
    {
        { "NUM/builtins", "A20", "8:42:27 AM", ":42:27 AM" },
        { "NUM/builtins", "A23", "1/1/2023 8:42", "/1/2023 8:42" },
        { "NUM/builtins", "A61", "2023-01-01", "023-01-01" },
        { "NUM/date-tokens", "A1", "2023-01-01", "023-01-01" },
        { "NUM/date-tokens", "A11", "2023-01-01", "023-01-01" },
        { "NUM/date1904", "A1", "2027-01-02", "027-01-02" },
        { "NUM/cjk-era-detect", "A13", "2023-01-01", "023-01-01" },
        { "NUM/general-11char", "A6", "0.000012345", ".000012345" },
        { "NUM/grouping-scaling", "A4", "12,345,678", "2,345,678" },
        { "NUM/locale-lcid", "A11", "6:00:00 PM", ":00:00 PM" },
        { "LAY/spill", "A7", "1.23457E+14", ".23457E+14" },
    };

    /// <summary>The two byte-identical <c>@bestFit</c> workbooks, and the rescues each keeps.</summary>
    public static TheoryData<string, int> BestFit => new()
    {
        { "CHT/date-axis", 18 },
        { "LAY/hash-hinting-budget", 18 },
    };

    /// <summary>
    /// <see cref="Reached"/> without <c>LAY/spill</c>, for the assertion that reads <em>every</em>
    /// text op a fixture draws.
    /// </summary>
    /// <remarks>
    /// That workbook exists to test §8.8's spill walk, so its <c>Directions</c> sheet holds a
    /// sentence "far too wide for even the neighbours this cell was allowed" — a <b>text</b> cell
    /// deliberately 89.8 pt wider than the strip §8.10 admits it into. FS-02 §17 rule 1 excludes text
    /// from the hash rule, so no bound of §8.1's is about that op and a claim over all of the page's
    /// ink would be a claim about §8.8 instead. Its one numeric cell now hashes, which is
    /// <see cref="A_cell_whose_clip_would_have_removed_its_leading_glyph_hashes_instead"/>'s row: the
    /// fixture has no §8.1 geometry left to measure, which is the outcome and not a gap.
    /// </remarks>
    public static TheoryData<string, int> NumericPages
    {
        get
        {
            var data = new TheoryData<string, int>();
            foreach ((string fixture, string[] _, int clipped) in ReachedRows
                .Where(static row => !string.Equals(row.Fixture, Spill, StringComparison.Ordinal)))
            {
                data.Add(fixture, clipped);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(NumericPages))]
    public void No_drawn_text_loses_a_whole_advance_to_section_8_10s_clip(string fixture, int leadingClipped)
    {
        // OPEN-57's second bound, as the property a reader of the page cares about: a clip narrower
        // than every advance of the display it cuts cannot remove the whole of any of them, so the most
        // significant glyph of a right-aligned number is narrowed and never lost. Asserted over every
        // text op each fixture draws rather than over the rescued cells alone — a cell the trigger
        // never fired for is drawn inside its box and satisfies this trivially, which is the point:
        // the claim is about the page and not about the arm.
        IReadOnlyList<ClippedOp> clipped = [.. LeadingClipped(LayoutEngineRun.Layout(fixture))];

        foreach (ClippedOp op in clipped)
        {
            op.ClippedPt.ShouldBeLessThan(
                op.NarrowestAdvancePt,
                $"{fixture} drew \"{op.Unicode}\" with {op.ClippedPt} pt outside its clip, and its "
                + $"narrowest advance is {op.NarrowestAdvancePt} pt");

            // And the glyph the clip actually reaches keeps ink, which for a right-aligned number is
            // the leading one — the digit `023-01-01` was missing.
            op.ClippedPt.ShouldBeLessThan(op.LeadingAdvancePt, op.Unicode);
        }

        // Not vacuous, and exact: the count is measured per fixture, so a bound that loosened would
        // add an op here and one that tightened would remove one. A fixture with no rescue left has
        // none, which is the other half of the same statement.
        clipped.Count.ShouldBe(leadingClipped, fixture);
    }

    [Theory]
    [MemberData(nameof(Reached))]
    public void The_cells_the_budget_still_rescues_are_the_ones_it_can_clip_without_losing_a_glyph(
        string fixture,
        string[] rescued)
    {
        // The population, pinned by ref rather than by count: FS-03's W3022 row is worded "once per
        // cell it rescues", so the refs in the report are the cells §8.1 drew clipped and every other
        // cell of these workbooks either fits its box or hashes. A bound that moved in either
        // direction would move this list — tightened, it would drop a ref; loosened, it would add
        // back one of `WrongNumbers`' eleven.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);

        Refs(run).ShouldBe(rescued, fixture);

        // The feature entry moves with the warning, both once per rescued cell (FS-09 §6).
        if (rescued.Length == 0)
        {
            run.Report.Features
                .Any(static feature => string.Equals(feature.Id, Features.F_NUM_HashFill, StringComparison.Ordinal))
                .ShouldBeFalse(fixture);
        }
        else
        {
            run.Feature(Features.F_NUM_HashFill, FeatureStatus.Approximated).Count.ShouldBe(rescued.Length, fixture);
        }
    }

    [Theory]
    [MemberData(nameof(WrongNumbers))]
    public void A_cell_whose_clip_would_have_removed_its_leading_glyph_hashes_instead(
        string fixture,
        string cellRef,
        string display,
        string wasDrawnAs)
    {
        // The symptom, negated cell by cell. Before OPEN-57's second bound each of these was drawn
        // whole and clipped on the LEADING side, so the page showed `wasDrawnAs` — a different date,
        // a different time, a different number — with a W3022 in the report and no mark on the page.
        // FS-02 §17 rule 4 now wins, which is the outcome that at least announces itself.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);
        IReadOnlyList<string> drawn = [.. TextOps(run).Select(static op => op.Unicode)];

        drawn.ShouldNotContain(display, $"{fixture}!{cellRef}");
        drawn.ShouldNotContain(wasDrawnAs, $"{fixture}!{cellRef}");
        drawn.ShouldContain(
            candidate => candidate.Length > 0 && candidate.All(static character => character == '#'),
            $"{fixture}!{cellRef} should draw FS-02 §17 rule 4's hashes");

        // And rule 4's own sentence — "the compat report is unaffected" — so the cell that hashes
        // reports nothing, which is why the refs in the test above are the whole of the arm's record.
        Refs(run).ShouldNotContain(cellRef, $"{fixture}!{cellRef}");
    }

    [Theory]
    [MemberData(nameof(BestFit))]
    public void The_one_column_Excel_itself_fitted_keeps_every_rescue_it_had(string fixture, int rescues)
    {
        // The other side of the bound, and what says it discriminates rather than disables. These two
        // workbooks are the same bytes — the Excel-authored `<col width="10.07421875" bestFit="1">`
        // of `CHT/date-axis`, committed a second time as `LAY/hash-hinting-budget` — and their
        // eighteen dates are over by 1.08 pt on a 3.3677 pt narrowest advance, so the arm this
        // fixture exists for is untouched.
        LayoutEngineRunResult run = LayoutEngineRun.Layout(fixture);

        Refs(run).Count.ShouldBe(rescues, fixture);
        run.Feature(Features.F_NUM_HashFill, FeatureStatus.Approximated).Count.ShouldBe(rescues, fixture);
        TextOps(run).ShouldAllBe(static op => !op.Unicode.StartsWith('#'));
    }

    [Fact]
    public void A_rescued_cell_need_not_be_a_clipped_one_and_one_fixture_shows_why()
    {
        // The two theory sources count different things, and `NUM/builtins` is where the difference
        // is visible: four rescues, three clipped ops. `A44`'s accounting code `_(* #,##0.00_)` opens
        // with an FS-02 §17 **skip**, which moves the pen a `(`-width before any glyph is drawn — the
        // cell's `W` is over its box and the arm rescues it, but the clip falls inside that pen
        // movement and removes no ink at all. So the inequality holds in one direction only, and it
        // is asserted rather than left as the gap between two lists.
        foreach ((string fixture, string[] rescued, int clipped) in ReachedRows)
        {
            clipped.ShouldBeLessThanOrEqualTo(rescued.Length, fixture);
        }

        ReachedRows.Single(static row => string.Equals(row.Fixture, "NUM/builtins", StringComparison.Ordinal))
            .ShouldSatisfyAllConditions(
                row => row.Rescued.Length.ShouldBe(4),
                row => row.LeadingClipped.ShouldBe(3));
    }

    /// <summary>The one fixture <see cref="NumericPages"/> holds out, by the id both sources use.</summary>
    private const string Spill = "LAY/spill";

    /// <summary>The cells a run recorded a W3022 for, in report order.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The A1 references.</returns>
    private static IReadOnlyList<string> Refs(LayoutEngineRunResult run) =>
    [
        .. run.WarningsOf(LayoutWarnings.NumericDrawnInsideHintingBudget)
            .Select(static warning => warning.Location!.Ref!),
    ];

    /// <summary>Every text op of every page the run emitted, in page and paint order.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The ops.</returns>
    private static IReadOnlyList<IrTextOp> TextOps(LayoutEngineRunResult run) =>
        [.. run.Result.Ir.Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>()];

    /// <summary>
    /// Every text op whose pen origin is left of the clip §8.10 wrapped it in, with the two advances
    /// the bound is about.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <returns>One entry per clipped op, in page and paint order.</returns>
    /// <remarks>
    /// The clip is tracked through <c>save</c>/<c>restore</c> and intersected, which is what a
    /// renderer does with FS-08 §3's ops: a cell's own wrapper sits inside the page body's, and the
    /// narrower of the two is the edge the ink is actually cut at.
    /// </remarks>
    private static IEnumerable<ClippedOp> LeadingClipped(LayoutEngineRunResult run)
    {
        foreach (IrPage page in run.Result.Ir.Pages)
        {
            var enclosing = new Stack<IrRect?>();
            IrRect? clip = null;

            foreach (IrOp op in page.Ops)
            {
                switch (op)
                {
                    case IrSaveOp:
                        enclosing.Push(clip);
                        break;
                    case IrRestoreOp when enclosing.Count > 0:
                        clip = enclosing.Pop();
                        break;
                    case IrClipRectOp rect:
                        clip = clip is null ? rect.Rect : Intersect(clip.Value, rect.Rect);
                        break;
                    case IrTextOp text when clip is { } box && box.X - text.XPt > LayoutConstants.Eps:
                        yield return new ClippedOp(
                            text.Unicode,
                            box.X - text.XPt,
                            text.Glyphs[0].AdvPt,
                            text.Glyphs.Where(static glyph => glyph.AdvPt > 0.0)
                                .Select(static glyph => glyph.AdvPt)
                                .DefaultIfEmpty(0.0)
                                .Min());
                        break;
                    default:
                        break;
                }
            }
        }
    }

    /// <summary>The horizontal overlap of two rects, as a renderer's clip stack composes them.</summary>
    /// <param name="outer">The enclosing clip.</param>
    /// <param name="inner">The one being pushed inside it.</param>
    /// <returns>The intersection; the vertical extent is <paramref name="inner"/>'s, which nothing here reads.</returns>
    private static IrRect Intersect(IrRect outer, IrRect inner)
    {
        double left = Math.Max(outer.X, inner.X);
        double right = Math.Min(outer.X + outer.W, inner.X + inner.W);

        return new IrRect(left, inner.Y, Math.Max(0.0, right - left), inner.H);
    }

    /// <summary>One text op §8.10 cut on its leading edge.</summary>
    /// <param name="Unicode">What the op draws.</param>
    /// <param name="ClippedPt">How far left of the clip it starts, in points.</param>
    /// <param name="LeadingAdvancePt">Its first glyph's advance — the one a leading clip reaches.</param>
    /// <param name="NarrowestAdvancePt">The narrowest advance carrying extent — §8.1's second bound.</param>
    private readonly record struct ClippedOp(
        string Unicode,
        double ClippedPt,
        double LeadingAdvancePt,
        double NarrowestAdvancePt);
}
