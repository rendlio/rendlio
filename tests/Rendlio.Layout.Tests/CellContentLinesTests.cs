using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;
using static Rendlio.Layout.Tests.TestSheets;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.5 and §8.7 at the cell, through <see cref="CellContentLayout"/> itself: the line
/// division, the block §8.3 builds out of it, where each line lands, the size §8.7 chooses, and the
/// count §3.2 step 3 will read.
/// </summary>
/// <remarks>
/// <para>
/// <b>Directly and not through <see cref="LayoutEngine"/>, unlike its sibling class</b>
/// (<see cref="CellContentLayoutTests"/>, which asserts page-level facts and so has to go the long
/// way round). Two of the things this section decides are not observable in the IR at all —
/// <see cref="CellContent.LineCount"/>, which is the seam §3.2's auto-height sibling consumes, and
/// the cell-local geometry before §6.5's translation and §5.3's scale have moved it — so the pass
/// is driven at its own boundary, where four numbers are four numbers.
/// </para>
/// <para>
/// The cell rect is stated rather than measured: a <see cref="CellSite"/> takes the width and height
/// §2 and §3 resolved, so a case here can put a string in a box of any size without a grid that
/// produces one.
/// </para>
/// </remarks>
public sealed class CellContentLinesTests
{
    /// <summary>A cell wide enough for the two-line probes and narrow enough to overflow a long one.</summary>
    private const double WidthPt = 60.0;

    /// <summary>Four default rows, so a two-line block fits without §8.10's wrapper.</summary>
    private const double TallPt = 60.0;

    [Fact]
    public void A_hard_break_makes_two_lines_one_line_height_apart()
    {
        // §8.5 step 1 and §8.3 together: two lines, each shaped separately (step 3), stacked by the
        // cell font's line height with the first baseline at block top plus ascent.
        Laid laid = Lay(TestSheets.Text("A1", "one\ntwo"), Xf());

        laid.Content.LineCount.ShouldBe(2);
        laid.Texts.ShouldBe(["one", "two"]);
        (laid.Baselines[1] - laid.Baselines[0]).ShouldBe(laid.LineHeightPt, tolerance: 1e-9);
    }

    [Fact]
    public void The_block_is_lines_times_line_height_and_section_8_3_places_all_of_it()
    {
        // §8.3: "Content block height = lines × lineHeightPt". A two-line block bottom-aligned in a
        // 60 pt cell starts one line height higher than a one-line block does — which is the whole
        // observable difference between dividing the text and not.
        Laid two = Lay(TestSheets.Text("A1", "one\ntwo"), Bottom());
        Laid one = Lay(TestSheets.Text("A1", "one"), Bottom());

        (one.Baselines[0] - two.Baselines[0]).ShouldBe(two.LineHeightPt, tolerance: 1e-9);

        // And the last line of the two-line block sits where the single line does: both blocks end
        // at the inner box's bottom edge, which is what "bottom" means for a block of any height.
        two.Baselines[^1].ShouldBe(one.Baselines[0], tolerance: 1e-9);
    }

    [Fact]
    public void Each_line_is_aligned_on_its_own_against_the_same_box()
    {
        // §8.2's rules are per line once a cell has more than one: a right-aligned pair of lines of
        // different widths ends at one edge and starts at two, and a left-aligned pair does the
        // reverse. Nothing else in §8 makes those two facts differ.
        Laid right = Lay(TestSheets.Text("A1", "i\nmmmm"), Aligned(HorizontalAlignment.Right));

        right.Rights[0].ShouldBe(right.Rights[1], tolerance: 1e-9);
        right.Lefts[0].ShouldBeGreaterThan(right.Lefts[1]);

        Laid left = Lay(TestSheets.Text("A1", "i\nmmmm"), Aligned(HorizontalAlignment.Left));

        left.Lefts[0].ShouldBe(left.Lefts[1], tolerance: 1e-9);
        left.Rights[0].ShouldBeLessThan(left.Rights[1]);
    }

    [Fact]
    public void A_hard_break_divides_a_cell_that_never_asked_to_wrap()
    {
        // §8.5's closing paragraph, provisionally (OPEN-7): "Hard LF with wrapText=0: provisionally
        // still breaks lines". The alignment states no wrap and the cell is divided anyway — and it
        // is the same division a wrapText=1 cell of the same text gets.
        Laid off = Lay(TestSheets.Text("A1", "one\ntwo"), Xf());
        Laid on = Lay(TestSheets.Text("A1", "one\ntwo"), Wrapped());

        off.Content.LineCount.ShouldBe(2);
        off.Texts.ShouldBe(on.Texts);
        off.Baselines.ShouldBe(on.Baselines);
    }

    [Theory]
    [InlineData("\nafter", 2)]
    [InlineData("before\n", 2)]
    [InlineData("a\n\nb", 3)]
    public void Empty_lines_occupy_the_block_and_draw_nothing(string text, int lines)
    {
        // A line the division left empty is a line all the same: it takes its line height in §8.3's
        // block and puts no op on the page. A cell whose text is nothing but breaks therefore moves
        // the lines that do draw, which is the only way the empty ones are visible at all.
        Laid laid = Lay(TestSheets.Text("A1", text), Xf());

        laid.Content.LineCount.ShouldBe(lines);
        laid.Texts.Count.ShouldBeLessThan(lines);
    }

    [Fact]
    public void A_shrink_to_fit_cell_draws_at_a_size_its_widest_line_fits_at()
    {
        // §8.7 steps 1–3 at the cell. The text is far too wide for a 60 pt box at 11 pt, so the
        // search runs and the ops carry the size it chose — quantized to a whole percent of the
        // cell's own size, which is the step OPEN-4's rig run measured.
        Laid laid = Lay(TestSheets.Text("A1", "a string much too wide for sixty points"), Shrink());

        laid.Ops[0].SizePt.ShouldBeLessThan(LayoutEngineRun.NormalSizePt);
        // A ratio to a whole number and not `%`, for the reason ShrinkFitTests gives: the
        // remainder of an exact multiple is not reliably zero in binary.
        double steps = laid.Ops[0].SizePt / (LayoutConstants.ShrinkToFitQuantumFraction * LayoutEngineRun.NormalSizePt);
        Math.Abs(steps - Math.Round(steps)).ShouldBeLessThan(1e-6);
        laid.Widths[0].ShouldBeLessThanOrEqualTo(
            ContentGeometry.InnerWidth(WidthPt) + LayoutConstants.Eps);
    }

    [Fact]
    public void Shrink_to_fit_sizes_the_widest_line_and_leaves_the_others_at_that_size()
    {
        // §8.7: "Multi-line (hard LF) content shrinks so the WIDEST line fits." The short line is not
        // sized on its own — one cell has one size — so the test is that the wide line fits and the
        // narrow one shrank with it.
        Laid laid = Lay(TestSheets.Text("A1", "i\na string much too wide for sixty points"), Shrink());

        laid.Content.LineCount.ShouldBe(2);
        laid.Ops.Select(static op => op.SizePt).Distinct().ShouldHaveSingleItem()
            .ShouldBeLessThan(LayoutEngineRun.NormalSizePt);
        laid.Widths.Max().ShouldBeLessThanOrEqualTo(
            ContentGeometry.InnerWidth(WidthPt) + LayoutConstants.Eps);
    }

    [Fact]
    public void A_shrink_that_is_not_needed_leaves_the_cell_at_its_own_size()
    {
        // §8.7 step 1's early exit through the pass: the rule applied, the size did not move.
        Lay(TestSheets.Text("A1", "short"), Shrink()).Ops[0].SizePt.ShouldBe(LayoutEngineRun.NormalSizePt);
    }

    [Fact]
    public void Shrink_to_fit_is_not_applied_to_a_cell_section_8_7s_preconditions_exclude()
    {
        // "Applies when shrinkToFit=1, wrapText=0, rotation = 0" — all three, so a cell that states
        // shrink together with wrap or a rotation keeps its size. §8.7 excluding a cell is not this
        // module approximating one, so nothing is reported for it either (asserted in the sibling).
        CellContentLayout.ShrinkApplies(CellAlignment.Default with { ShrinkToFit = true }).ShouldBeTrue();
        CellContentLayout
            .ShrinkApplies(CellAlignment.Default with { ShrinkToFit = true, WrapText = true })
            .ShouldBeFalse();
        CellContentLayout
            .ShrinkApplies(CellAlignment.Default with { ShrinkToFit = true, TextRotation = 45 })
            .ShouldBeFalse();
        CellContentLayout.ShrinkApplies(CellAlignment.Default).ShouldBeFalse();

        Laid wrapped = Lay(
            TestSheets.Text("A1", "a string much too wide for sixty points"),
            Xf() with { Alignment = CellAlignment.Default with { ShrinkToFit = true, WrapText = true } });

        wrapped.Ops[0].SizePt.ShouldBe(LayoutEngineRun.NormalSizePt);
    }

    [Fact]
    public void Section_8_5s_trigger_is_wrapText_or_an_alignment_that_implies_it()
    {
        // §8.2's justify row: "wraps (implies wrap even if wrapText=0)", and distributed is "like
        // justify". The vertical values of the same names are §8.3's leading and imply nothing about
        // breaking a line, which is why only the horizontal axis is read.
        CellContentLayout.WrapApplies(CellAlignment.Default).ShouldBeFalse();
        CellContentLayout.WrapApplies(CellAlignment.Default with { WrapText = true }).ShouldBeTrue();
        CellContentLayout
            .WrapApplies(CellAlignment.Default with { Horizontal = HorizontalAlignment.Justify })
            .ShouldBeTrue();
        CellContentLayout
            .WrapApplies(CellAlignment.Default with { Horizontal = HorizontalAlignment.Distributed })
            .ShouldBeTrue();
        CellContentLayout
            .WrapApplies(CellAlignment.Default with { Vertical = VerticalAlignment.Justify })
            .ShouldBeFalse();
    }

    [Fact]
    public void A_wrapped_cell_never_spills_and_takes_section_8_10s_wrapper_instead()
    {
        // §8.5 step 4: "Wrapped cells never spill". The subject has to be a line the fill cannot
        // narrow, because every other one now fits: one break-unit wider than the box, which step 2
        // says "is placed alone and overflows (clipped by §8.10)". The allowed rect is the cell's
        // own inner box, so it is clipped rather than admitted into a neighbour — the same rect §8.8
        // would compute for it with no admitted neighbours.
        Laid laid = Lay(TestSheets.Text("A1", "astringmuchtoowideforsixtypoints"), Wrapped());

        laid.Content.LineCount.ShouldBe(1);
        laid.Content.Clip.ShouldNotBeNull();
        laid.Content.Clip!.Value.X.ShouldBe(LayoutConstants.HorizontalTextInsetPt);
        laid.Content.Clip!.Value.W.ShouldBe(ContentGeometry.InnerWidth(WidthPt));

        // And the control the section's other half needs: the same characters with the spaces put
        // back are divided instead, and no line of the division is wider than the box it fits in.
        Laid filled = Lay(TestSheets.Text("A1", "a string much too wide for sixty points"), Wrapped());

        filled.Content.LineCount.ShouldBeGreaterThan(1);
        filled.Content.Clip.ShouldBeNull();
    }

    [Fact]
    public void A_two_line_block_that_fits_its_cell_skips_the_clip_wrapper()
    {
        // §8.10's "provably fits" is a question about the block and not about any one line, so a
        // divided cell whose lines are all inside the box carries no wrapper — the op-count economy
        // the section asks for, kept across the division.
        Lay(TestSheets.Text("A1", "one\ntwo"), Xf()).Content.Clip.ShouldBeNull();

        // And the control: the same two lines in a cell too short for two of them is clipped.
        Lay(TestSheets.Text("A1", "one\ntwo"), Xf(), heightPt: 15.0).Content.Clip.ShouldNotBeNull();
    }

    /// <summary>One cell laid out, and the numbers the assertions above read off it.</summary>
    private sealed record Laid(CellContent Content, double LineHeightPt)
    {
        internal IReadOnlyList<IrTextOp> Ops => CellOps.Text(Content);

        internal IReadOnlyList<string> Texts => [.. Ops.Select(static op => op.Unicode)];

        internal IReadOnlyList<double> Baselines => [.. Ops.Select(static op => op.YBaselinePt)];

        internal IReadOnlyList<double> Lefts => [.. Ops.Select(static op => op.XPt)];

        internal IReadOnlyList<double> Widths =>
            [.. Ops.Select(static op => op.Glyphs.Sum(static glyph => glyph.AdvPt))];

        internal IReadOnlyList<double> Rights =>
            [.. Ops.Select(static op => op.XPt + op.Glyphs.Sum(static glyph => glyph.AdvPt))];
    }

    /// <summary>Lays one cell out at a stated rect, at the pass's own boundary.</summary>
    private static Laid Lay(Cell cell, CellFormat format, double heightPt = TallPt)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);

        StyleTable styles = Table(format);
        var fonts = new CellFonts(styles, text.Fonts, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt);
        var pass = new CellContentLayout(
            text.Shaper,
            fonts,
            new CellDisplayFormatter(styles, CultureSpec.EnUs, DateSystem.Date1900, report),
            styles,
            report);

        Sheet sheet = Of([PlainRow(1, cell)], columns: []);
        CellContent content = pass.Layout(new CellSite(
            sheet,
            sheet.Rows[0],
            cell,
            format,
            WidthPt,
            heightPt,
            FirstColumn: 1,
            LastColumn: 1,
            new SheetGrid([new ColMetric(1, WidthPt, Hidden: false)], [new RowMetric(1, heightPt, false, false)], WidthPt, heightPt, 7),
            new MergeIndex(sheet.Merges),
            ErrorDisplay.Displayed))!;

        content.ShouldNotBeNull();

        CellFont font = fonts.Of(format.FontId);
        FontMetrics metrics = fonts.MetricsOf(fonts.Resolve(font.Key, ReportLocation.ForSheet(sheet.Name)));

        return new Laid(content, metrics.LineHeightPt(font.SizePt));
    }

    private static CellFormat Xf() => TestSheets.Xf();

    private static CellFormat Wrapped() =>
        Xf() with { Alignment = CellAlignment.Default with { WrapText = true } };

    private static CellFormat Shrink() =>
        Xf() with { Alignment = CellAlignment.Default with { ShrinkToFit = true } };

    private static CellFormat Bottom() =>
        Xf() with { Alignment = CellAlignment.Default with { Vertical = VerticalAlignment.Bottom } };

    private static CellFormat Aligned(HorizontalAlignment horizontal) =>
        Xf() with { Alignment = CellAlignment.Default with { Horizontal = horizontal } };

    private static StyleTable Table(CellFormat format) => new(
        [format],
        namedFormats: [CellFormat.Default],
        namedStyles: [new NamedCellStyle("Normal", StyleXfId: 0, BuiltInId: StyleTable.NormalBuiltInId)],
        numberFormats: new Dictionary<int, string>(),
        fonts: [FontRecord.Default],
        fills: [Fill.None],
        borders: [BorderRecord.None],
        differentialFormats: [],
        tableStyleCount: 0,
        IndexedPalette.Default);
}
