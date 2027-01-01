using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.NumberFormats;
using Rendlio.Report;
using Rendlio.Text;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>LAY/rotation-stacked</c> measured end to end — committed bytes through the real parse and the
/// engine — against FS-03 §8.6's stacked paragraph and FS-06 §8's decoration contract.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read off the emitted page wherever it can be.</b> The subject of §8.6's stacked paragraph is
/// an op sequence — "one per cluster, <c>dxPt/dyPt</c> positioning" — and the subject of FS-06 §8 is
/// where a rectangle sits relative to the run before it, so almost everything here is an assertion
/// about the golden's ops in the golden's own order. The exception is the report.
/// </para>
/// <para>
/// <b>Relationships rather than transcribed coordinates.</b> The pitch is asserted against FS-06
/// §5's line height of the face the run really resolved to, the accounting span against the inner
/// width this workbook really produced, and the three edges against each other — so a change to
/// Carlito's metrics or to the MDW calibration moves the numbers and leaves the claims standing. What
/// a transcribed constant would pin is the run that wrote it.
/// </para>
/// </remarks>
public sealed class StackedFixtureTests
{
    /// <summary>The <c>Decorated</c> sheet's <c>wIn</c>: a 20-character column less two insets.</summary>
    private const double DecoratedInnerWidthPt = StackedFixtures.TwentyCharsPt - (2.0 * OnPaper.TextInsetPt);

    /// <summary>What a column of letters keeps free on its right: four printer pixels less than on its left (§8.6).</summary>
    private const double StackedRightPt = OnPaper.TextInsetPt - (4 * PrintedGrid.PrinterPixelPt);

    [Fact]
    public void A_stacked_cell_draws_one_upright_op_per_grapheme_cluster_at_one_line_height_of_pitch()
    {
        // §8.6: "split into grapheme clusters (UAX #29); shape each cluster; stack top→bottom …
        // vertical pitch = lineHeight; emitted as ordinary upright `text` ops (one per cluster)".
        // A1 is four one-code-unit clusters, so the count is unambiguous and the pitch is read three
        // times over — which is what tells FS-06 §9's `k × pitch` from an accumulation of pitches.
        IReadOnlyList<IrTextOp> stack = Cell(page: 0, cell: 0);

        stack.Count.ShouldBe(StackedFixtures.Stack.Length);
        string.Concat(stack.Select(static op => op.Unicode)).ShouldBe(StackedFixtures.Stack);

        // Upright, and at the cell font's own size: the stack turns nothing.
        stack.ShouldAllBe(op => op.SizePt == LayoutEngineRun.NormalSizePt);

        double pitch = LineHeightPt();
        for (int index = 1; index < stack.Count; index++)
        {
            (stack[index].YBaselinePt - stack[index - 1].YBaselinePt).ShouldBe(pitch, 1e-9, $"cluster {index}");
        }

        // And FS-06 §9's formula, evaluated from the top baseline the page really drew: every
        // baseline is `first + k × pitch`, which is where an accumulation would have drifted.
        for (int index = 0; index < stack.Count; index++)
        {
            stack[index].YBaselinePt.ShouldBe(stack[0].YBaselinePt + (index * pitch), 1e-12, $"k = {index}");
        }
    }

    [Fact]
    public void Each_cluster_is_centred_on_the_stack_axis_by_its_own_shaped_advance()
    {
        // §8.6: every cluster's centre is the same x, and a narrower cluster starts further right — which is the thing a
        // left-packed stack would get wrong while still drawing one op per cluster at the right pitch.
        IReadOnlyList<IrTextOp> stack = Cell(page: 0, cell: 0);

        IReadOnlyList<double> advances = [.. stack.Select(Advance)];
        advances.Distinct().Count().ShouldBeGreaterThan(1, "the subject needs clusters of different widths");

        double axis = stack[0].XPt + (advances[0] / 2.0);
        for (int index = 0; index < stack.Count; index++)
        {
            (stack[index].XPt + (advances[index] / 2.0)).ShouldBe(axis, 1e-9, $"cluster {index}");
        }

        // The column stands where §8.2 puts stacked text that states no alignment: in the middle of what is free.
        axis.ShouldBe(StackedCellLeftPt(0) + ((StackedFixtures.DefaultColumnWidthPt + OnPaper.TextInsetPt - StackedRightPt) / 2.0), 1e-9);
    }

    [Fact]
    public void The_split_is_on_grapheme_clusters_and_not_on_code_units()
    {
        // The only cell in the workbook whose op count says WHICH segmentation ran. `e` + U+0301 +
        // `x` is three code units and two grapheme clusters: a split on code units, code points or
        // characters draws three ops and puts the combining acute on a baseline of its own, one
        // pitch below the letter it belongs to.
        IReadOnlyList<IrTextOp> stack = Cell(page: 0, cell: 3);

        StackedFixtures.Combining.Length.ShouldBe(3, "the subject is three code units");
        stack.Count.ShouldBe(2);
        stack[0].Unicode.ShouldBe(StackedFixtures.Combining[..2]);
        stack[1].Unicode.ShouldBe(StackedFixtures.Combining[2..]);

        // And the mark really was drawn — this is Carlito, and a fixture whose claim rested on a
        // .notdef would be pinning the segmentation of a glyph nobody can see.
        LayoutEngineRun.Layout(StackedFixtures.RotationStacked)
            .WarningsBeyondMetricSubstitution
            .ShouldBeEmpty();
    }

    [Fact]
    public void Section_8_2_places_the_column_whatever_its_indent_is()
    {
        // A column of letters is as wide as a line of its font, and stands against an edge as a line would. A1 states no
        // alignment, B1 `center`, C1 `right`.
        double half = OnPaper.LinePt / 2.0;
        double middle = (StackedFixtures.DefaultColumnWidthPt + OnPaper.TextInsetPt - StackedRightPt) / 2.0;
        Axis(cell: 0).ShouldBe(middle, 1e-9);
        Axis(cell: 1).ShouldBe(middle, 1e-9);
        Axis(cell: 2).ShouldBe(StackedFixtures.DefaultColumnWidthPt - StackedRightPt - half, 1e-9);

        // C2 states `left` with `indent="2"`: §8.4 moves it down and not to the side.
        Axis(cell: 6).ShouldBe(OnPaper.TextInsetPt + half, 1e-9);

        static double Axis(int cell)
        {
            IrTextOp letter = Cell(page: 0, cell)[0];
            return letter.XPt + (Advance(letter) / 2.0) - StackedCellLeftPt(cell % 4);
        }
    }

    [Fact]
    public void Section_8_3_places_the_stack_top_centre_and_bottom_in_the_cell()
    {
        // The block §8.3 places is `clusters × lineHeight` tall. Read through the three vertical
        // values on one row. The one at the top has an indent, which moves it down.
        double top = Cell(page: 0, cell: 6)[0].YBaselinePt - IndentPt;
        double centre = Cell(page: 0, cell: 4)[0].YBaselinePt;
        double bottom = Cell(page: 0, cell: 5)[0].YBaselinePt;

        top.ShouldBeLessThan(centre);
        centre.ShouldBeLessThan(bottom);

        // And exactly: a stack is as high as the lines before its last letter, the ascent and the descent of that one, and
        // six printer pixels at either end; §8.3 halves what is left of the row for `center` and spends it all for `bottom`.
        FontMetrics carlito = FontMeasurement.ReadMetrics(LayoutEngineRun.NormalFace);
        double letterPt = (carlito.Ascent + carlito.Descent) * ExcelFont.EmPx(LayoutEngineRun.NormalSizePt, PrintedGrid.PrinterDpi) * PrintedGrid.PrinterPixelPt;
        double blockHeight = ((StackedFixtures.Stack.Length - 1) * LineHeightPt()) + letterPt + (12 * PrintedGrid.PrinterPixelPt);
        double slack = OnPaper.Row(StackedFixtures.FixedRowHeightPt) - blockHeight;

        (centre - top).ShouldBe(slack / 2.0, 1e-9);
        (bottom - top).ShouldBe(slack, 1e-9);
    }

    [Fact]
    public void An_underline_is_a_fill_rect_after_the_run_it_crosses_spanning_that_run()
    {
        // FS-06 §8's first sentence, on a page: "all decorations are emitted as `FillRect` ops AFTER
        // the corresponding `TextRun` (paint order: line over glyph descenders)". The IR paints in
        // list order (FS-08 §3.1), so `after` is an assertion about the index.
        IReadOnlyList<IrOp> ops = BodyOps(page: 1);

        IrTextOp text = ops[0].ShouldBeOfType<IrTextOp>();
        IrFillRectOp rule = ops[1].ShouldBeOfType<IrFillRectOp>();

        text.Unicode.ShouldBe(StackedFixtures.Stack);

        // Span `wRun`, at the run's own origin — the four ordinary kinds measure from the run and
        // not from the cell.
        rule.Rect.X.ShouldBe(text.XPt, 1e-9);
        rule.Rect.W.ShouldBe(Advance(text), 1e-9);

        // Below the baseline, and the run's own colour (§8's last sentence).
        rule.Rect.Y.ShouldBeGreaterThan(text.YBaselinePt);
        rule.Rgba.ShouldBe(text.Rgba);
        rule.Rect.H.ShouldBeGreaterThan(0.0);
    }

    [Fact]
    public void An_accounting_underline_spans_the_cell_content_box_that_section_8_1_and_section_8_4_compute()
    {
        // The DoD's own case. FS-06 §8's span table gives the two accounting kinds "full cell content
        // width (cell inner rect minus FS-03 text insets and indent)" and says outright that the span
        // is an input to that front — every term of it is FS-03's. B1 states `singleAccounting`,
        // `left` and `indent="2"`, so the box is `wIn − indent` wide and starts one indent inside the
        // inset.
        IReadOnlyList<IrOp> ops = BodyOps(page: 1);

        IrTextOp text = ops[2].ShouldBeOfType<IrTextOp>();
        IrFillRectOp rule = ops[3].ShouldBeOfType<IrFillRectOp>();

        // §8.4's indent, against Excel's own unit and not against ContentGeometry.Indent again.
        rule.Rect.X.ShouldBe(DecoratedCellLeftPt(1) + OnPaper.TextInsetPt + IndentPt, 1e-9);

        // It ends where a text on the right ends, and six printer pixels further (measured).
        rule.Rect.W.ShouldBe(StackedFixtures.TwentyCharsPt - (2.0 * OnPaper.TextInsetPt) + 0.72 - IndentPt, 1e-9);

        // Which is emphatically NOT the run's advance — that is what separates this kind from the
        // four that span `wRun`, and a span quietly defaulted to the run would pass every other
        // assertion in this file.
        rule.Rect.W.ShouldBeGreaterThan(Advance(text) * 2.0);
        rule.Rect.X.ShouldBe(text.XPt, 1e-9, "a left-aligned indented run starts at the content box's left edge");

        // And it sits below the ordinary underline of the same face at the same size — §8's
        // accounting `y` is `yB + pos + t` where the plain one is `yB + pos`.
        IrFillRectOp plain = ops[1].ShouldBeOfType<IrFillRectOp>();
        rule.Rect.Y.ShouldBeGreaterThan(plain.Rect.Y);
        rule.Rect.H.ShouldBe(plain.Rect.H, 1e-9);
    }

    [Fact]
    public void A_strikethrough_crosses_the_glyphs_rather_than_sitting_under_them()
    {
        // §8: "Strikethrough: y = yB − StrikePos × sizePt", so it is the one rule above the baseline.
        IReadOnlyList<IrOp> ops = BodyOps(page: 1);

        IrTextOp text = ops[4].ShouldBeOfType<IrTextOp>();
        IrFillRectOp rule = ops[5].ShouldBeOfType<IrFillRectOp>();

        rule.Rect.Y.ShouldBeLessThan(text.YBaselinePt);
        rule.Rect.W.ShouldBe(Advance(text), 1e-9);

        // §8's stated asymmetry, on this face at this size: only `t` has the 0.5 pt floor, and the
        // strike's height is `StrikeThickness × sizePt` with none — so the two heights differ here,
        // which is what a "fix" that floored both would erase.
        IrFillRectOp underline = ops[1].ShouldBeOfType<IrFillRectOp>();
        rule.Rect.H.ShouldNotBe(underline.Rect.H);
    }

    [Fact]
    public void A_stacked_cell_draws_no_line_under_its_letters()
    {
        // Its font is underlined. Excel prints the letters alone.
        IReadOnlyList<IrOp> stacked = [.. BodyOps(page: 1).Skip(6).Take(StackedFixtures.Stack.Length)];

        stacked.Select(static op => op.ShouldBeOfType<IrTextOp>().Unicode)
            .ShouldBe(StackedFixtures.Stack.Select(static letter => letter.ToString()));
    }

    [Fact]
    public void A_wrapped_cell_draws_one_rule_per_line_spanning_that_line()
    {
        // §8.5 divides the cell into lines and each line is a `TextRun`, so §8's "after the
        // corresponding `TextRun`" makes one rule per line at that line's own baseline and width.
        // A rule spanning the widest line, or one rule for the cell, would put a rule under a line
        // it does not belong to.
        IReadOnlyList<IrOp> ops = BodyOps(page: 1);
        IReadOnlyList<IrOp> wrapped = [.. ops.Skip(6 + StackedFixtures.Stack.Length)];

        wrapped.Count.ShouldBe(4, "two lines, each with its rule");

        IrTextOp first = wrapped[0].ShouldBeOfType<IrTextOp>();
        IrFillRectOp firstRule = wrapped[1].ShouldBeOfType<IrFillRectOp>();
        IrTextOp second = wrapped[2].ShouldBeOfType<IrTextOp>();
        IrFillRectOp secondRule = wrapped[3].ShouldBeOfType<IrFillRectOp>();

        string.Concat(first.Unicode, second.Unicode).ShouldBe(StackedFixtures.WrappedLine);
        second.YBaselinePt.ShouldBeGreaterThan(first.YBaselinePt);

        firstRule.Rect.W.ShouldBe(Advance(first), 1e-9);
        secondRule.Rect.W.ShouldBe(Advance(second), 1e-9);
        secondRule.Rect.W.ShouldBeLessThan(firstRule.Rect.W);

        // Each under its own line, one line height apart — the same offset from two baselines.
        (firstRule.Rect.Y - first.YBaselinePt).ShouldBe(secondRule.Rect.Y - second.YBaselinePt, 1e-9);

        // Both lines fit `wIn`, so §8.5 step 4 held and §8.10 owes no wrapper — which is what makes
        // the rule widths above a statement about the division rather than about a clip.
        firstRule.Rect.W.ShouldBeLessThan(DecoratedInnerWidthPt);
    }

    [Fact]
    public void The_report_names_the_cells_that_drew_and_raises_no_layout_warning()
    {
        LayoutEngineRunResult run = LayoutEngineRun.Layout(StackedFixtures.RotationStacked);

        // §8.6's own id, once per stacked cell: seven on the `Stacked` sheet and D1 on `Decorated`.
        FeatureEntry stacked = run.Feature(Features.F_LAY_Stacked, FeatureStatus.Rendered);
        stacked.Count.ShouldBe(8);
        run.Feature(Features.F_TXT_Vertical, FeatureStatus.Rendered).Count.ShouldBe(8);

        // FS-06 §8's two ids are the decorator's and are recorded once per cell that drew a rule of
        // that kind — three underlined cells and one struck one, and the two are independent. The stacked cell's font is
        // underlined too, and as in Excel no line is drawn for it.
        run.Feature(Features.F_TXT_Underline, FeatureStatus.Rendered).Count.ShouldBe(3);
        run.Feature(Features.F_TXT_Strike, FeatureStatus.Rendered).Count.ShouldBe(1);

        // Nothing this front decides is approximated: every stacked cell here is one plain run, so
        // FS-06 §9's one-font signature costs none of them anything, and §8.5 divided the wrapped
        // cell into lines that fit. The scope is FS-03's own ids and FS-06 §8/§9's, deliberately —
        // every LAY fixture declares Calibri and so carries FS-06 §1's and §3's two `approximated`
        // substitution entries, which are the resolver's and say nothing about this section.
        IReadOnlyList<string> mine =
        [
            Features.F_LAY_Stacked,
            Features.F_LAY_Halign,
            Features.F_LAY_Valign,
            Features.F_LAY_Indent,
            Features.F_LAY_Wrap,
            Features.F_TXT_Underline,
            Features.F_TXT_Strike,
            Features.F_TXT_Vertical,
        ];

        run.Report.Features
            .Where(entry => mine.Contains(entry.Id, StringComparer.Ordinal))
            .Where(static entry => entry.Status != FeatureStatus.Rendered)
            .Select(static entry => entry.Detail)
            .ShouldBe([CellContentLayout.AccountingUnderlineDetail], "the two accounting underlines do not stand where Excel has them");

        // And nothing was recorded under the angled arm's id: 255 is not an angle, so a stacked cell
        // filed under `F-LAY-rotation` would be this pass claiming a decision it did not make.
        run.Mentions(Features.F_LAY_Rotation).ShouldBeFalse();

        // And no W3xxx at all: §16's table has no row for a stacked cell or for a decoration, and
        // this release invents none. The one W5002 every LAY fixture's Calibri earns is FS-06 §3's.
        run.LayoutWarnings.ShouldBeEmpty();
        run.WarningsBeyondMetricSubstitution.ShouldBeEmpty();
    }

    /// <summary>The x of the leftmost cell rect on both sheets — §6.5's placement of the body block.</summary>
    /// <remarks>
    /// Read off the page rather than recomputed from the margins, so the assertions above are about
    /// what §8 did inside a cell and not about where §6.5 put the block.
    /// </remarks>
    private static double PageOriginXPt =>
        LayoutEngineRun.Layout(StackedFixtures.RotationStacked).Result.Ir.Pages[0].Ops
            .OfType<IrClipRectOp>()
            .First()
            .Rect.X + OnPaper.InsetPt;

    /// <summary>The left edge of the <c>Stacked</c> sheet's <paramref name="column"/>th cell rect.</summary>
    /// <remarks>That sheet states no <c>cols</c> span, so every column is §2.3's absence-path default.</remarks>
    private static double StackedCellLeftPt(int column) =>
        PageOriginXPt + (column * StackedFixtures.DefaultColumnWidthPt);

    /// <summary>The left edge of the <c>Decorated</c> sheet's <paramref name="column"/>th cell rect.</summary>
    private static double DecoratedCellLeftPt(int column) =>
        PageOriginXPt + (column * StackedFixtures.TwentyCharsPt);

    /// <summary>
    /// §8.4's indent of two units, as Excel prints it: three spaces of Calibri 11 each, 21 printer pixels wide.
    /// </summary>
    private const double IndentPt = 2 * 3 * 21 * PrintedGrid.PrinterPixelPt;

    /// <summary>FS-06 §5's line height of the one face this workbook resolves to, at 11 pt.</summary>
    /// <remarks>
    /// Read off the stack the page really drew — consecutive baselines of A1 — so the pitch every
    /// other assertion is stated in is the engine's own number rather than a second reading of
    /// FS-06 §5.
    /// </remarks>
    private static double LineHeightPt()
    {
        IReadOnlyList<IrTextOp> stack = Cell(page: 0, cell: 0);
        return stack[1].YBaselinePt - stack[0].YBaselinePt;
    }

    /// <summary>
    /// One cell's text ops on a page of the <c>Stacked</c> sheet, by the order the cells were
    /// written: A1, B1, C1, D1, A2, B2, C2.
    /// </summary>
    /// <remarks>
    /// §12 walks the page row-major and each cell's ops are consecutive, so grouping by the
    /// <em>ranges</em> of x each cell occupies would be a second reading of the placement under test.
    /// The cells are cut by their cluster counts instead, which the declaration states.
    /// </remarks>
    private static IReadOnlyList<IrTextOp> Cell(int page, int cell)
    {
        IReadOnlyList<int> counts = [4, 4, 4, 2, 4, 4, 4];
        IReadOnlyList<IrTextOp> ops = [.. BodyOps(page).OfType<IrTextOp>()];

        int start = 0;
        for (int index = 0; index < cell; index++)
        {
            start += counts[index];
        }

        return [.. ops.Skip(start).Take(counts[cell])];
    }

    /// <summary>
    /// One page's layer-6 ops in paint order — everything inside §12's body clip frame, which is
    /// where a decoration's position relative to its run can be read.
    /// </summary>
    private static IReadOnlyList<IrOp> BodyOps(int page)
    {
        IReadOnlyList<IrOp> ops = LayoutEngineRun.Layout(StackedFixtures.RotationStacked).Result.Ir.Pages[page].Ops;

        int open = 0;
        while (ops[open] is not IrClipRectOp)
        {
            open++;
        }

        return [.. ops.Skip(open + 1).Where(static op => op is IrTextOp or IrFillRectOp)];
    }

    /// <summary>An op's advance width — what the cell font made of its text at the size it drew.</summary>
    private static double Advance(IrTextOp op) => op.Glyphs.Sum(static glyph => glyph.AdvPt);

    /// <summary>
    /// Lays named cells of the fixture out directly, through the pass the page walk uses, so a test
    /// can read what <see cref="CellContent"/> carries beyond the IR.
    /// </summary>
    /// <param name="fixture">The <c>AREA/name</c> id.</param>
    /// <param name="sheetName">The sheet the cells are on.</param>
    /// <param name="a1Refs">The cells, in the order the answers come back.</param>
    /// <returns>What the pass produced for each, index-aligned with <paramref name="a1Refs"/>.</returns>
    private static IReadOnlyList<CellContent> LayoutCells(
        string fixture,
        string sheetName,
        params string[] a1Refs)
    {
        LayoutFixtureRunResult parse = LayoutFixtureRun.Read(fixture);
        Sheet sheet = parse.Workbook.Sheets.Single(candidate =>
            string.Equals(candidate.Name, sheetName, StringComparison.Ordinal));

        var report = new ReportBuilder(LayoutEngineRun.Messages);
        using var text = TextStage.Create(report);

        SheetGrid grid = SheetGridBuilder.Build(
            sheet,
            Extent(sheet),
            LayoutEngineRun.NormalFace,
            LayoutEngineRun.NormalSizePt,
            report);

        var pass = new CellContentLayout(
            text.Shaper,
            new CellFonts(parse.Styles, text.Fonts, LayoutEngineRun.NormalFace, LayoutEngineRun.NormalSizePt),
            new CellDisplayFormatter(parse.Styles, CultureSpec.EnUs, parse.Workbook.DateSystem, report),
            parse.Styles,
            report);

        return [.. a1Refs.Select(Layout)];

        CellContent Layout(string a1)
        {
            CellRef reference = TestSheets.Ref(a1);
            Row row = sheet.Rows.Single(candidate => candidate.Index1 == reference.Row1);
            Cell cell = row.Cells.Single(candidate => candidate.Ref.Col1 == reference.Col1);

            return pass.Layout(new CellSite(
                sheet,
                row,
                cell,
                parse.Styles.Resolve(StyleTable.StyleIndexFor(cell, row, sheet.Columns)),
                CellContentLayout.ColumnWidth(grid, reference.Col1),
                row.HeightPt!.Value,
                grid.Cols[0].Index,
                grid.Cols[^1].Index,
                grid,
                MergeIndex.Empty,
                ErrorDisplay.Displayed))
                .ShouldNotBeNull(a1);
        }
    }

    /// <summary>The rectangle a sheet's own cells address — the range these single-page sheets fill.</summary>
    private static CellRange Extent(Sheet sheet)
    {
        int lastRow = sheet.Rows[^1].Index1;
        int lastColumn = sheet.Rows.Max(static row => row.Cells.Max(static cell => cell.Ref.Col1));

        return new CellRange(new CellRef(1, 1), new CellRef(lastRow, lastColumn));
    }
}
