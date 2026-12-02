using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/assembly-order</c> — FS-03 §12's own fixture: the per-page op order, read
/// off a workbook authored to make every M1 layer non-empty at once.
/// </summary>
/// <remarks>
/// <para>
/// <b>The golden pins the bytes; this pins what they mean.</b> <see cref="LayGoldenTests"/> holds
/// <c>expected.ir.json</c> to the canonical IR of the committed workbook, which catches any change to
/// the op stream — and says nothing about which op belongs to which layer, so a golden regenerated
/// after a layer moved would be just as green. What is asserted here is §12's numbered list: the
/// frame, then the body layers in the order the section states, then the band outside the clip. Each
/// layer is found by its own evidence (a fill's colour, a gridline's colour, a border's, a text op's
/// string) rather than by an index, so an op added to any of them moves no assertion but a
/// <em>reordering</em> fails.
/// </para>
/// </remarks>
public sealed class AssemblyOrderFixtureTests
{
    /// <summary>A4 portrait's width in points (FS-03 §5.1).</summary>
    private const double PageWidthPt = 595.2756;

    /// <summary>A4 portrait's height in points.</summary>
    private const double PageHeightPt = 841.8898;

    /// <summary>The Normal left margin in points — 0.7 in, and the block's x origin (§6.5, no centering).</summary>
    private const double LeftMarginPt = 50.4;

    /// <summary>The Normal top margin in points — 0.75 in, and the block's y origin.</summary>
    private const double TopMarginPt = 54.0;

    [Fact]
    public void The_workbook_lays_out_as_one_page_of_one_sheet()
    {
        LayoutEngineRunResult run = Run();

        SheetPageMap map = run.Result.PageMaps.ShouldHaveSingleItem();
        map.SheetName.ShouldBe(AssemblyOrderFixtures.SheetName);
        map.Printed.ShouldBeTrue();
        map.PageCount.ShouldBe(1);

        IrPage page = run.Result.Ir.Pages.ShouldHaveSingleItem();
        page.WidthPt.ShouldBe(PageWidthPt, tolerance: LayoutConstants.Eps);
        page.HeightPt.ShouldBe(PageHeightPt, tolerance: LayoutConstants.Eps);
    }

    /// <summary>
    /// §12's frame: layer 1's explicit white <c>fillRect</c> over the whole page, then
    /// <c>save</c>/<c>clipRect(printable body)</c>, and the matching <c>restore</c> with the header
    /// and footer band after it.
    /// </summary>
    [Fact]
    public void The_page_opens_with_layer_1_and_the_body_clip_and_closes_it_before_layer_8()
    {
        IrPage page = Page();

        // "explicit white fillRect covering the page (never assumed)" — read against the page's own
        // size rather than against a transcription of A4, so the claim is coverage and not a number.
        IrFillRectOp background = page.Ops[0].ShouldBeOfType<IrFillRectOp>();
        background.Rgba.ShouldBe(Rgba.White.Value);
        background.Rect.X.ShouldBe(0.0);
        background.Rect.Y.ShouldBe(0.0);
        background.Rect.W.ShouldBe(page.WidthPt);
        background.Rect.H.ShouldBe(page.HeightPt);
        page.Ops[1].ShouldBeOfType<IrSaveOp>();
        IrRect clip = page.Ops[2].ShouldBeOfType<IrClipRectOp>().Rect;
        clip.X.ShouldBe(LeftMarginPt);
        clip.Y.ShouldBe(TopMarginPt);
        clip.W.ShouldBe(page.WidthPt - (2.0 * LeftMarginPt), tolerance: LayoutConstants.Eps);
        clip.H.ShouldBe(page.HeightPt - (2.0 * TopMarginPt), tolerance: LayoutConstants.Eps);

        // §12: "Layers 8–9 emit outside that clip." The band is everything after the restore that
        // returns the nesting to zero — §8.10's per-cell wrappers are inside it and are not it.
        IReadOnlyList<IrOp> band = page.OutsideTheBodyClip();
        band.ShouldNotBeEmpty();
        band.ShouldAllBe(static op => op is IrTextOp);
    }

    /// <summary>
    /// The body layers appear in §12's order — 2 gridlines, 3 cell fills, 5 borders, 6 content —
    /// with no op of one layer inside another's run.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Each layer is identified by evidence rather than by an index.</b> A gridline is a
    /// <c>line</c> in §7's colour, a border is a <c>line</c> in the workbook's own border colour, a
    /// cell fill is a <c>fillRect</c> in the workbook's fill colour, and layer 6 is the text and the
    /// outlines. The claim is then about <em>runs</em>: every op of one layer precedes every op of
    /// the next. Two ops swapped inside one layer are that layer's own ordering question, which its
    /// own fixture owns; two layers interleaved is this fixture's.
    /// </para>
    /// <para>
    /// Layers 4 and 7 have no workbook spelling — FS-04's geometry is still its own child's, and
    /// layer 7 draws only through a painter no run composes at this milestone — so what pins their
    /// <em>slots</em> is
    /// <c>LayoutEngineTests.The_body_layers_emit_in_section_12s_order_…</c>, over lists nothing has to
    /// declare.
    /// </para>
    /// </remarks>
    [Fact]
    public void The_body_layers_run_in_section_12s_order()
    {
        IReadOnlyList<IrOp> body = Page().InsideTheBodyClip();

        List<int> gridlines = [];
        List<int> fills = [];
        List<int> borders = [];
        List<int> content = [];

        for (int at = 0; at < body.Count; at++)
        {
            switch (body[at])
            {
                case IrLineOp line when line.Rgba == LayoutConstants.GridlineRgba.Value:
                    gridlines.Add(at);
                    break;

                case IrLineOp:
                    borders.Add(at);
                    break;

                case IrFillRectOp fill when fill.Rgba == AssemblyOrderFixtures.FillColor.Value:
                    fills.Add(at);
                    break;

                case IrTextOp or IrFillPathOp:
                    content.Add(at);
                    break;

                // §8.10's per-cell wrappers sit inside layer 6 and carry no layer of their own.
                case IrSaveOp or IrClipRectOp or IrRestoreOp:
                    break;

                default:
                    throw new InvalidOperationException(
                        $"assembly-order's page carries a {body[at].Op} op no layer of this fixture accounts for.");
            }
        }

        gridlines.ShouldNotBeEmpty("layer 2 — the sheet states printOptions/@gridLines");
        fills.ShouldNotBeEmpty("layer 3 — the sheet states three kinds of effective fill");
        borders.ShouldNotBeEmpty("layer 5 — the merged anchor states four thin sides");
        content.ShouldNotBeEmpty("layer 6 — the sheet states text and one angled run");

        gridlines[^1].ShouldBeLessThan(fills[0], "FS-03 §12: layer 3 follows layer 2");
        fills[^1].ShouldBeLessThan(borders[0], "FS-03 §12: layer 5 follows layer 3");
        borders[^1].ShouldBeLessThan(content[0], "FS-03 §12: layer 6 follows layer 5");
    }

    /// <summary>
    /// Layer 3's seven rects: the cell that states a fill on its own <c>@s</c>, §8.9's union drawn
    /// once, and every drawn row of the column that states one on <c>cols/col/@style</c> — including
    /// the row the sheet does not state at all.
    /// </summary>
    /// <remarks>
    /// <b>The union is one rect and not two.</b> §8.9's "the anchor's effective fill paints the whole
    /// union rect" and §12's "incl. merged-union fills" are the same sentence read from two sections,
    /// and a layer that painted each member's own rect would produce the same ink and a different op
    /// stream. Its width being the two columns' is what says which of the two happened.
    /// </remarks>
    [Fact]
    public void Layer_3_paints_every_effective_fill_once_row_major_over_the_slice()
    {
        IReadOnlyList<IrRect> fills =
        [
            .. Page().InsideTheBodyClip()
                .OfType<IrFillRectOp>()
                .Where(static op => op.Rgba == AssemblyOrderFixtures.FillColor.Value)
                .Select(static op => op.Rect),
        ];

        double column(int index) => LeftMarginPt + (index * AssemblyOrderFixtures.TenCharsPt);
        double row1 = TopMarginPt;
        double row2 = row1 + AssemblyOrderFixtures.ContentRowHeightPt;
        double row3 = row2 + AssemblyOrderFixtures.ContentRowHeightPt;
        double row4 = row3 + AssemblyOrderFixtures.ContentRowHeightPt;
        double row5 = row4 + AssemblyOrderFixtures.DefaultRowHeightPt;

        double styled = column(AssemblyOrderFixtures.StyledColumn - 1);
        double wide = AssemblyOrderFixtures.TenCharsPt;
        double tall = AssemblyOrderFixtures.ContentRowHeightPt;

        fills.ShouldBe(
        [
            // Row 1, in column order: B1's own @s, then the styled column.
            new IrRect(column(1), row1, wide, tall),
            new IrRect(styled, row1, wide, tall),

            // Row 2: §8.9's union across A2:B2 — one rect, two columns wide — then the styled column.
            new IrRect(column(0), row2, 2.0 * wide, tall),
            new IrRect(styled, row2, wide, tall),

            // Rows 3–5: the styled column alone. Row 4 states no cell of any kind, and row 5 is the
            // angled row, whose own cell states no fill.
            new IrRect(styled, row3, wide, tall),
            new IrRect(styled, row4, wide, AssemblyOrderFixtures.DefaultRowHeightPt),
            new IrRect(styled, row5, wide, AssemblyOrderFixtures.AngledRowHeightPt),
        ]);
    }

    /// <summary>
    /// §7's rule (b) and layer 3 name the same cells: no gridline is drawn on an edge either of whose
    /// cells layer 3 filled.
    /// </summary>
    /// <remarks>
    /// Both layers ask <see cref="SheetFills"/>, which is pure over (sheet, styles) — each builds its
    /// own instance, and two of them cannot disagree — so this cannot fail for a disagreement about
    /// <em>which</em> cells have a fill. What it can catch is a layer that placed its rect somewhere
    /// the suppression did not expect: a fill drawn at the wrong offset would sit over gridlines that
    /// are still there, and over an edge the suppression took out somewhere else.
    /// </remarks>
    [Fact]
    public void No_gridline_is_drawn_on_an_edge_layer_3_filled()
    {
        IReadOnlyList<IrOp> body = Page().InsideTheBodyClip();

        IReadOnlyList<IrRect> fills =
        [
            .. body.OfType<IrFillRectOp>()
                .Where(static op => op.Rgba == AssemblyOrderFixtures.FillColor.Value)
                .Select(static op => op.Rect),
        ];

        IReadOnlyList<IrLineOp> gridlines =
        [
            .. body.OfType<IrLineOp>().Where(static op => op.Rgba == LayoutConstants.GridlineRgba.Value),
        ];

        gridlines.ShouldNotBeEmpty();
        foreach (IrLineOp line in gridlines)
        {
            foreach (IrRect fill in fills)
            {
                Touches(line, fill).ShouldBeFalse(
                    $"a gridline at ({line.X1}, {line.Y1})–({line.X2}, {line.Y2}) runs along the edge of "
                    + $"the fill at ({fill.X}, {fill.Y}) {fill.W} × {fill.H}");
            }
        }
    }

    /// <summary>
    /// §8.10's wrapper is owed by the three cells whose content does not fit, and by no other — and
    /// it wraps a <c>fillPath</c> as readily as a <c>text</c> op, which is that section's scope
    /// paragraph's own claim ("it covers the cell's text runs <em>and</em> the <c>fillPath</c> ops of
    /// rotated text").
    /// </summary>
    /// <remarks>
    /// Four of the sheet's seven drawn cells fit and carry no wrapper, which is the other half of
    /// §8.10 — "cells whose content provably fits skip the clip (op-count economy)". A layer 6 that
    /// wrapped every cell would draw the same ink and would fail here.
    /// </remarks>
    [Fact]
    public void Layer_6_wraps_the_overflowing_cells_and_only_those()
    {
        IReadOnlyList<IrOp> body = Page().InsideTheBodyClip();

        List<(IrRect Clip, List<IrOp> Ops)> wrapped = [];
        int loose = 0;
        for (int at = 0; at < body.Count; at++)
        {
            if (body[at] is IrTextOp or IrFillPathOp)
            {
                loose++;
                continue;
            }

            if (body[at] is not IrSaveOp)
            {
                continue;
            }

            IrClipRectOp clip = body[at + 1].ShouldBeOfType<IrClipRectOp>();
            List<IrOp> inside = [];
            for (int op = at + 2; body[op] is not IrRestoreOp; op++)
            {
                inside.Add(body[op]);
                loose--;
            }

            wrapped.Add((clip.Rect, inside));
        }

        // E1's label in the narrow column, A3's text — B3 holds a value, so §8.8 admits nothing —
        // and E5's angled run, whose 45° box is wider than the column it sits in. In §12's row-major
        // order, which is the order they are read in here.
        wrapped.Select(static entry => entry.Ops.Count).ShouldBe([1, 1, 1]);
        wrapped[0].Ops[0].ShouldBeOfType<IrTextOp>().Unicode.ShouldBe(AssemblyOrderFixtures.EdgeText);
        wrapped[1].Ops[0].ShouldBeOfType<IrTextOp>().Unicode.ShouldBe(AssemblyOrderFixtures.OverflowingText);
        IrFillPathOp turned = wrapped[2].Ops[0].ShouldBeOfType<IrFillPathOp>();

        // A1, A2's merged anchor, B3 and A5 all fit, so they are drawn without one.
        loose.ShouldBe(4);

        // The angled cell's clip is §8.1's inner box of its own cell — §8.6 step 4's "no spill, no
        // overhang" — which is what the narrow column was chosen to make smaller than the turned box.
        wrapped[2].Clip.W.ShouldBe(
            AssemblyOrderFixtures.FourCharsPt - (2.0 * LayoutConstants.HorizontalTextInsetPt),
            tolerance: LayoutConstants.Eps);
        wrapped[2].Clip.H.ShouldBe(AssemblyOrderFixtures.AngledRowHeightPt, tolerance: LayoutConstants.Eps);

        (double MinX, double MaxX, double MinY, double MaxY) ink = Extent(turned);

        // Wider than the box, which is why the wrapper is owed at all — a fixture whose angled cell
        // fitted would assert nothing about §8.10's other kind of ink.
        ink.MaxX.ShouldBeGreaterThan(wrapped[2].Clip.X + wrapped[2].Clip.W);

        // And inside it vertically, which is what the fixed row height was chosen to guarantee: §3.2
        // is switched off for this row (`@customHeight`), so the height is the author's and it has to
        // be at least §8.6's h′ or the golden would be pinning ink the clip removed.
        ink.MinY.ShouldBeGreaterThanOrEqualTo(wrapped[2].Clip.Y - LayoutConstants.Eps);
        ink.MaxY.ShouldBeLessThanOrEqualTo(wrapped[2].Clip.Y + wrapped[2].Clip.H + LayoutConstants.Eps);
    }

    /// <summary>The bounding box of a flattened outline — FS-08 §3.1's path arguments are all points.</summary>
    private static (double MinX, double MaxX, double MinY, double MaxY) Extent(IrFillPathOp path)
    {
        double minX = double.MaxValue;
        double maxX = double.MinValue;
        double minY = double.MaxValue;
        double maxY = double.MinValue;

        foreach (IrPathSeg segment in path.Path)
        {
            for (int arg = 0; arg + 1 < segment.Args.Length; arg += 2)
            {
                minX = Math.Min(minX, segment.Args[arg]);
                maxX = Math.Max(maxX, segment.Args[arg]);
                minY = Math.Min(minY, segment.Args[arg + 1]);
                maxY = Math.Max(maxY, segment.Args[arg + 1]);
            }
        }

        return (minX, maxX, minY, maxY);
    }

    /// <summary>Layer 8 is the header and the footer, and nothing of layer 6 is in it.</summary>
    [Fact]
    public void Layer_8_carries_the_header_and_the_footer_outside_the_clip()
    {
        IReadOnlyList<IrTextOp> band = [.. Page().OutsideTheBodyClip().OfType<IrTextOp>()];

        // "&LAssembly&Corder" is two sections and "&Cpage &P" is one, with §11.2's &P expanded.
        band.Select(static op => op.Unicode).ShouldBe(["Assembly", "order", "page 1"]);
    }

    /// <summary>
    /// §12's layer 9: the same committed bytes laid out with the watermark on carry exactly one more
    /// op, and it is last — after the header and footer, outside the body clip.
    /// </summary>
    [Fact]
    public void Layer_9_appends_one_op_after_layer_8()
    {
        DocumentIr plain = Run().Result.Ir;
        DocumentIr marked = Run(new RenderOptions(
                deterministic: true,
                referenceDateTime: LayoutEngineRun.Options.ReferenceDateTime,
                culture: LayoutEngineRun.Options.Culture,
                inputFileName: LayoutEngineRun.Options.InputFileName,
                watermark: true))
            .Result.Ir;

        IrPage watermarked = marked.Pages.ShouldHaveSingleItem();
        watermarked.Ops.Count.ShouldBe(plain.Pages[0].Ops.Count + 1);
        watermarked.Ops[^1].ShouldBeOfType<IrFillPathOp>();

        // Everything before it is the unwatermarked page unchanged, compared through FS-08 §6's
        // canonical form rather than op by op: two runs build two op graphs, and a record whose
        // members include a list compares those by reference.
        DocumentIr trimmed = marked with
        {
            Pages = [watermarked with { Ops = [.. watermarked.Ops.Take(watermarked.Ops.Count - 1)] }],
        };

        IrJson.Write(trimmed).ShouldBe(IrJson.Write(plain));

        // And the extra op is outside the clip §12 closed, which is what makes it topmost rather
        // than confined to the printable body.
        watermarked.OutsideTheBodyClip()[^1].ShouldBeSameAs(watermarked.Ops[^1]);
    }

    /// <summary>
    /// The run's report: §8.6 step 5's <b>W3017</b> once for the sheet's one angled run, and no other
    /// layout warning — the fixture is about the order, so anything else it raised would be a
    /// property of the workbook nobody authored deliberately.
    /// </summary>
    [Fact]
    public void The_run_records_one_W3017_and_no_other_layout_warning()
    {
        LayoutEngineRunResult run = Run();

        run.Warning(LayoutWarnings.RotatedRunsOutlined).Message.ShouldContain("1 rotated text runs");
        run.LayoutWarnings.Count.ShouldBe(1);
    }

    /// <summary>Whether a gridline runs along one of a rect's four edges — §7's rule (b) in geometry.</summary>
    private static bool Touches(IrLineOp line, IrRect rect)
    {
        bool horizontal = Math.Abs(line.Y1 - line.Y2) <= LayoutConstants.Eps;
        if (horizontal)
        {
            return (Near(line.Y1, rect.Y) || Near(line.Y1, rect.Y + rect.H))
                && Math.Min(line.X1, line.X2) < rect.X + rect.W - LayoutConstants.Eps
                && Math.Max(line.X1, line.X2) > rect.X + LayoutConstants.Eps;
        }

        return (Near(line.X1, rect.X) || Near(line.X1, rect.X + rect.W))
            && Math.Min(line.Y1, line.Y2) < rect.Y + rect.H - LayoutConstants.Eps
            && Math.Max(line.Y1, line.Y2) > rect.Y + LayoutConstants.Eps;
    }

    private static bool Near(double left, double right) => Math.Abs(left - right) <= LayoutConstants.Eps;

    private static IrPage Page() => Run().Result.Ir.Pages.ShouldHaveSingleItem();

    private static LayoutEngineRunResult Run() => LayoutEngineRun.Layout(AssemblyOrderFixtures.AssemblyOrder);

    private static LayoutEngineRunResult Run(RenderOptions options) =>
        LayoutEngineRun.Layout(AssemblyOrderFixtures.AssemblyOrder, options);
}
