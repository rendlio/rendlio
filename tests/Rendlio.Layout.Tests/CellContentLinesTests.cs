using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using static Rendlio.Layout.Tests.TestSheets;
using ModelValue = Rendlio.Model.CellValue;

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

    /// <summary>The number of a format with hyphens, whose dates have no room in <see cref="WidthPt"/>.</summary>
    private const int LongDateId = 164;

    [Fact]
    public void A_hard_break_makes_two_lines_one_printed_row_apart()
    {
        // §8.5 step 1 and §8.3 together: two lines, each shaped separately (step 3), as far apart as an
        // empty printed row of the font is high.
        Laid laid = Lay(TestSheets.Text("A1", "one\ntwo"), Wrapped());

        laid.Content.LineCount.ShouldBe(2);
        laid.Texts.ShouldBe(["one", "two"]);
        (laid.Baselines[1] - laid.Baselines[0]).ShouldBe(OnPaper.LinePt, tolerance: 1e-9);
    }

    [Fact]
    public void A_block_is_placed_whole_by_section_8_3()
    {
        // A two-line block bottom-aligned in a 60 pt cell starts one line higher than a one-line block.
        Laid two = Lay(TestSheets.Text("A1", "one\ntwo"), Bottom());
        Laid one = Lay(TestSheets.Text("A1", "one"), Bottom());

        (one.Baselines[0] - two.Baselines[0]).ShouldBe(OnPaper.LinePt, tolerance: 1e-9);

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

        // The space a line ends in does not count: the visible text stands against the edge (measured).
        Laid spaced = Lay(TestSheets.Text("A1", "wide words wrap"), Aligned(HorizontalAlignment.Right));

        spaced.Texts.ShouldBe(["wide words ", "wrap"]);
        double space = spaced.Ops[0].Glyphs[^1].AdvPt;
        (spaced.Rights[0] - space).ShouldBe(spaced.Rights[1], tolerance: 1e-9);
    }

    [Fact]
    public void A_hyphen_that_has_no_room_at_the_end_of_a_line_hangs_over_the_edge()
    {
        // Measured: the line is as wide as its letters and a little more, and it is set as if the hyphen were not there.
        double letter = Lay(TestSheets.Text("A1", "i"), Wrapped()).Widths[0];
        double box = ContentGeometry.InnerWidth(WidthPt);
        string full = new('i', (int)(box / letter));

        Laid hung = Lay(TestSheets.Text("A1", full + "-mm"), Aligned(HorizontalAlignment.Right));

        hung.Texts.ShouldBe([full + "-", "mm"]);
        (hung.Rights[0] - hung.Ops[0].Glyphs[^1].AdvPt).ShouldBe(hung.Rights[1], tolerance: 1e-9);

        // It is seen as far as Excel draws in a cell, four printer pixels before its edge, and no further.
        IrRect clip = hung.Content.Clip.ShouldNotBeNull();
        (clip.X + clip.W).ShouldBe(WidthPt - CellContentLayout.ClipInsetPt, tolerance: 1e-9);

        // With room for it, it is a letter like any other.
        Laid held = Lay(TestSheets.Text("A1", full[2..] + "-mm"), Aligned(HorizontalAlignment.Right));

        held.Texts.ShouldBe([full[2..] + "-", "mm"]);
        held.Rights[0].ShouldBe(held.Rights[1], tolerance: 1e-9);
        held.Content.Clip.ShouldBeNull();
    }

    /// <summary>The hyphen without room hangs in a run of its own too, whatever that run looks like (measured, bold and at 14 pt).</summary>
    [Theory]
    [InlineData(null, null)]
    [InlineData(null, true)]
    [InlineData(14.0, null)]
    public void A_hyphen_in_a_run_of_its_own_hangs_over_the_edge_too(double? sizePt, bool? bold)
    {
        string full = Full(ContentGeometry.InnerWidth(WidthPt));
        var look = new RunProperties(null, sizePt, bold, null, null, null, null, null, null);
        Cell cell = Rich(new RichRun(full, null), new RichRun("-", look), new RichRun("mm", null));

        Laid laid = Lay(cell, Aligned(HorizontalAlignment.Right));

        laid.Texts.ShouldBe([full, "-", "mm"]);
        laid.Content.LineCount.ShouldBe(2);
        laid.Rights[0].ShouldBe(laid.Rights[2], tolerance: 1e-9);
        laid.Lefts[1].ShouldBe(laid.Rights[0], tolerance: 1e-9);
    }

    [Fact]
    public void A_hyphen_without_room_stands_in_the_indent_of_its_edge()
    {
        // Measured: the indent takes its room from the letters, and the hyphen stands in it.
        CellFormat indented = Xf() with
        {
            Alignment = CellAlignment.Default with { Horizontal = HorizontalAlignment.Right, Indent = 1, WrapText = true },
        };
        double edge = Lay(TestSheets.Text("A1", "i"), indented).Rights[0];
        double indent = Lay(TestSheets.Text("A1", "i"), Aligned(HorizontalAlignment.Right)).Rights[0] - edge;
        indent.ShouldBeGreaterThan(5.0);
        string full = Full(ContentGeometry.InnerWidth(WidthPt) - indent);

        Laid laid = Lay(TestSheets.Text("A1", full + "-mm"), indented);

        laid.Texts.ShouldBe([full + "-", "mm"]);
        (laid.Rights[0] - laid.Ops[0].Glyphs[^1].AdvPt).ShouldBe(edge, tolerance: 1e-9);
        laid.Rights[1].ShouldBe(edge, tolerance: 1e-9);
        laid.Content.Clip.ShouldBeNull("the whole hyphen is inside the cell");
    }

    /// <summary>
    /// The hyphen ends a line of a text and never of a value: a negative number or a date that has no room in a cell
    /// that wraps prints as number signs on one line (measured).
    /// </summary>
    [Fact]
    public void A_hyphen_divides_a_text_and_no_value()
    {
        Laid text = Lay(TestSheets.Text("A1", "2026-12-31 to 2027-01-01"), Wrapped());
        text.Content.LineCount.ShouldBeGreaterThan(1);
        text.Texts.SkipLast(1).ShouldAllBe(static line => line.EndsWith(' ') || line.EndsWith('-'));
        text.Texts.ShouldContain(static line => line.EndsWith('-'));

        Laid date = Lay(Number("A1", 46387.0), Wrapped() with { NumberFormatId = LongDateId });
        date.Content.LineCount.ShouldBe(1);
        date.Texts.ShouldHaveSingleItem().ShouldMatch("^#+$");

        Laid number = Lay(Number("A1", -1234567890.5), Wrapped() with { NumberFormatId = 2 });
        number.Content.LineCount.ShouldBe(1);
        number.Texts.ShouldHaveSingleItem().ShouldMatch("^#+$");
    }

    [Theory]
    [InlineData("one\ntwo", "one two")]
    [InlineData("\none", " one")]
    public void A_hard_break_is_nothing_in_a_cell_that_does_not_wrap(string text, string drawn)
    {
        // Measured (§8.5, OPEN-7): it ends no line and moves nothing. In the text of the PDF it is a blank of no width.
        Laid laid = Lay(TestSheets.Text("A1", text), Xf());

        laid.Content.LineCount.ShouldBe(1);
        string.Concat(laid.Texts).ShouldBe(drawn);
        for (int op = 1; op < laid.Ops.Count; op++)
        {
            double before = laid.Texts[op - 1] == " " ? 0.0 : laid.Ops[op - 1].Glyphs.Sum(static glyph => glyph.AdvPt);
            (laid.Ops[op].XPt - laid.Ops[op - 1].XPt).ShouldBe(before, 1e-9);
        }
    }

    /// <summary>
    /// FS-06 §6.5 at the cell: a line feed that ends no line kerns the text it stands in, one that ends a line
    /// kerns nothing, and any other sign kerns the line it is on. It is the whole word that is narrower.
    /// </summary>
    [Fact]
    public void What_kerns_a_cell_kerns_the_line_it_stands_on()
    {
        const double Tolerance = 1e-9;
        double plain = WordsOf("AVx", Xf()).ShouldHaveSingleItem();
        double kerned = WordsOf("AVx\nx", Xf()).ShouldHaveSingleItem();
        kerned.ShouldBeLessThan(plain - 0.3);

        WordsOf("AVx\nAVx", Wrapped()).ShouldBe([plain, plain], Tolerance);
        WordsOf("AVx →\nAVx", Wrapped()).ShouldBe([kerned, plain], Tolerance);
        WordsOf("AVx\tx", Xf()).ShouldBe([kerned], Tolerance);

        // An alignment that wraps by itself wraps here too.
        CellFormat distributed = Xf() with
        {
            Alignment = CellAlignment.Default with { Horizontal = HorizontalAlignment.Distributed },
        };
        WordsOf("AVx\nAVx", distributed).ShouldBe([plain, plain], Tolerance);

        // It is the run the line feed stands in that is kerned, though the two look alike.
        Words(TestSheets.RichCell("A1", "AVx", "AVx\nx"), Xf()).ShouldBe([plain, kerned], Tolerance);
        Words(TestSheets.RichCell("A1", "AVx\nx", "AVx"), Xf()).ShouldBe([kerned, plain], Tolerance);

        static double[] WordsOf(string text, CellFormat format) => Words(TestSheets.Text("A1", text), format);

        static double[] Words(Cell cell, CellFormat format) =>
            [.. Lay(cell, format).Ops.Where(static op => op.Unicode.StartsWith("AVx", StringComparison.Ordinal))
                .Select(static op => op.Glyphs.Take(3).Sum(static glyph => glyph.AdvPt))];
    }

    /// <summary>FS-06 §6.5: Excel fills a line by the plain widths, so a sign that takes no room moves no word to another line.</summary>
    [Fact]
    public void A_line_is_filled_before_a_sign_kerns_it()
    {
        const string Mark = "\u000B";
        string first = "AVAVAVAV";
        while (Lines(first + " x") == 1)
        {
            first = "i" + first;
        }

        // Kerned, the first line has room for the last word: the pairs take more than the one i that was too many.
        (Width(first) - Width(first + Mark)).ShouldBeGreaterThan(Width("i"));
        Lines(first + " x" + Mark).ShouldBe(2);

        static int Lines(string text) => Lay(TestSheets.Text("A1", text), Wrapped()).Content.LineCount;

        static double Width(string text) => Lay(TestSheets.Text("A1", text), Xf()).Widths.Sum();
    }

    /// <summary>FS-06 §6.5: a sign moves the letters of its run together, and neither the text in its cell nor the run behind it.</summary>
    [Fact]
    public void A_sign_moves_no_text_in_its_cell()
    {
        const double Tolerance = 1e-9;
        const string Text = "AVAVAV";
        const string Kerned = Text + "\u000B";

        // Measured: a right-aligned text, a centred one and the next run begin where the plain widths put them.
        foreach (HorizontalAlignment edge in (HorizontalAlignment[])[HorizontalAlignment.Left, HorizontalAlignment.Center, HorizontalAlignment.Right])
        {
            CellFormat format = Xf() with { Alignment = CellAlignment.Default with { Horizontal = edge } };
            Laid plain = Lay(TestSheets.Text("A1", Text), format);
            Laid kerned = Lay(TestSheets.Text("A1", Kerned), format);

            kerned.Lefts[0].ShouldBe(plain.Lefts[0], Tolerance);
            kerned.Rights[0].ShouldBeLessThan(plain.Rights[0] - 1.0);
        }

        Behind(new RichRun(Kerned, null), new RichRun("x", null)).ShouldBe(Behind(new RichRun(Text, null), new RichRun("x", null)), Tolerance);

        // Behind a line feed in the same run the text goes on at once.
        Laid fed = Lay(TestSheets.Text("A1", Text + "\nx"), Xf());
        fed.Texts[^1].ShouldBe("x");
        fed.Lefts[^1].ShouldBe(fed.Rights[0], Tolerance);

        static double Behind(params RichRun[] runs) => Lay(Rich(runs), Xf()).Lefts[^1];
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
        Laid laid = Lay(TestSheets.Text("A1", text), Wrapped());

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
        // justify"; the vertical values of the same names wrap as well (measured).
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
            .ShouldBeTrue();
    }

    [Fact]
    public void A_wrapped_cell_divides_every_word_that_is_wider_than_its_box()
    {
        // §8.5 steps 2 and 4: a word wider than the box is cut wherever the line is full, so a wrapped
        // cell has no line that is wider than its box, and nothing of it is clipped at the side.
        Laid cut = Lay(TestSheets.Text("A1", "astringmuchtoowideforsixtypoints"), Wrapped());

        cut.Content.LineCount.ShouldBeGreaterThan(1);
        string.Concat(cut.Texts).ShouldBe("astringmuchtoowideforsixtypoints");
        cut.Widths.ShouldAllBe(width => width <= ContentGeometry.InnerWidth(WidthPt) + LayoutConstants.Eps);
        cut.Content.Clip.ShouldBeNull();

        // Between words it breaks at the spaces, and the space a line ends in may hang over the edge.
        Laid filled = Lay(TestSheets.Text("A1", "a string much too wide for sixty points"), Wrapped());

        filled.Content.LineCount.ShouldBeGreaterThan(1);
        filled.Texts.SkipLast(1).ShouldAllBe(line => line.EndsWith(' '));
    }

    [Fact]
    public void A_two_line_block_that_fits_its_cell_skips_the_clip_wrapper()
    {
        // §8.10's "provably fits" is a question about the block and not about any one line, so a
        // divided cell whose lines are all inside the box carries no wrapper — the op-count economy
        // the section asks for, kept across the division.
        Lay(TestSheets.Text("A1", "one\ntwo"), Wrapped()).Content.Clip.ShouldBeNull();

        // And the control: the same two lines in a cell too short for two of them is clipped.
        Lay(TestSheets.Text("A1", "one\ntwo"), Wrapped(), heightPt: 15.0).Content.Clip.ShouldNotBeNull();
    }

    /// <summary>One cell laid out, and the numbers the assertions above read off it.</summary>
    private sealed record Laid(CellContent Content)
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

        return new Laid(content);
    }

    /// <summary>As many narrow letters as a line of a width holds.</summary>
    private static string Full(double widthPt) =>
        new('i', (int)(widthPt / Lay(TestSheets.Text("A1", "i"), Wrapped()).Widths[0]));

    private static Cell Rich(params RichRun[] runs) =>
        TestSheets.Text("A1", string.Empty) with { Value = new ModelValue.Text(new RichText(runs)) };

    private static CellFormat Xf() => TestSheets.Xf();

    private static CellFormat Wrapped() =>
        Xf() with { Alignment = CellAlignment.Default with { WrapText = true } };

    private static CellFormat Shrink() =>
        Xf() with { Alignment = CellAlignment.Default with { ShrinkToFit = true } };

    private static CellFormat Bottom() =>
        Xf() with { Alignment = CellAlignment.Default with { Vertical = VerticalAlignment.Bottom, WrapText = true } };

    private static CellFormat Aligned(HorizontalAlignment horizontal) =>
        Xf() with { Alignment = CellAlignment.Default with { Horizontal = horizontal, WrapText = true } };

    private static StyleTable Table(CellFormat format) => new(
        [format],
        namedFormats: [CellFormat.Default],
        namedStyles: [new NamedCellStyle("Normal", StyleXfId: 0, BuiltInId: StyleTable.NormalBuiltInId)],
        numberFormats: new Dictionary<int, string> { [LongDateId] = "yyyy-mm-dd dddd" },
        fonts: [FontRecord.Default],
        fills: [Fill.None],
        borders: [BorderRecord.None],
        differentialFormats: [],
        tableStyleCount: 0,
        IndexedPalette.Default);
}
