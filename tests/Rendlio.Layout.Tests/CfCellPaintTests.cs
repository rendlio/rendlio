using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §7's paint order inside one cell — "background fill (base or CF-claimed) → data bar
/// (strips/fill, border, axis line) → icon FillPaths → TextRun ops (unless suppressed by
/// showValue=0)" — and the translation of §5.9's and §5.10's cell-local geometry into page
/// coordinates.
/// </summary>
/// <remarks>
/// <para><b>The order is normative and every pair of layers is separable.</b> A test that only
/// counted the ops would pass an implementation that emitted them backwards, so each assertion below
/// reads the ops as a sequence of <em>kinds</em> and, where two layers share a kind, by the rectangle
/// each one covers.</para>
/// <para><b>The plans come from parsed workbooks.</b> §5.9's geometry is
/// <see cref="CfDataBar.Build"/>'s and §5.10's is <see cref="CfIconAsset"/>'s; both are pinned by
/// their own tests in cell-local coordinates, so what is left for this class is the offset — which is
/// only checkable against a cell rectangle whose origin is not (0, 0).</para>
/// </remarks>
public sealed class CfCellPaintTests
{
    /// <summary>A cell somewhere on a page, deliberately off the origin so an unapplied offset shows.</summary>
    private static readonly IrRect Cell = new(72.0, 144.0, 60.0, 18.0);

    /// <summary>Its interior — FS-03 §8.1's inner box, inset by a grid border on every side.</summary>
    private static readonly IrRect Interior = new(72.75, 144.75, 58.5, 16.5);

    [Fact]
    public void The_three_layers_come_back_in_section_7s_order()
    {
        // The whole sentence, on one cell that carries all three: a CF-claimed fill, a data bar and
        // an icon. The flat reading is background, then every bar op, then every icon op — so an
        // implementation that drew the icon under the bar, or the bar under the background, fails on
        // the sequence rather than on a count.
        CfDataBarPlan bar = SpanningZeroBar();
        CfIconPlan icon = Icon();

        CfCellLayers layers = CfCellPaint.Build(
            Cell,
            Interior,
            Format(Rgba.FromRgb(0xEE, 0xEE, 0xEE)),
            new CfResolvedFacets(
                [bar.Rule, icon.Rule],
                [new CfFacetClaim(CfFacet.Fill, bar.Rule, DxfRecord.None, Rgba.FromRgb(0xEE, 0xEE, 0xEE))],
                bar,
                icon,
                SuppressTextOps: false),
            VerticalAlignment.Bottom);

        layers.Background.ShouldNotBeNull();
        layers.DataBar.ShouldNotBeEmpty();
        layers.Icon.ShouldNotBeEmpty();

        IReadOnlyList<IrOp> flat = layers.InPaintOrder;

        flat.Count.ShouldBe(1 + layers.DataBar.Count + layers.Icon.Count);
        flat[0].ShouldBeSameAs(layers.Background);
        flat.Skip(1).Take(layers.DataBar.Count).ShouldBe(layers.DataBar);
        flat.Skip(1 + layers.DataBar.Count).ShouldBe(layers.Icon);

        // And the ops are of the kinds §7's four items name, in that order: one fillRect for the
        // background, the bar's own mix, then fillPath per icon layer. The icon is never a fillRect,
        // which is what makes the boundary between the second and third groups readable.
        layers.Icon.ShouldAllBe(static op => op is IrFillPathOp);
    }

    [Fact]
    public void A_data_bar_draws_its_strips_then_its_border_then_its_axis()
    {
        // §7's second item spelled out — "strips/fill, then border, then axis line". The order is not
        // cosmetic: the outline is drawn over the strips so a band edge cannot show through it, and
        // the axis over both because a bar spanning zero starts at the axis and would otherwise be
        // buried by its own first strip.
        CfDataBarPlan plan = SpanningZeroBar();
        CfDataBarGeometry geometry = CfDataBar.Build(plan, Interior.W, Interior.H);

        geometry.Outline.ShouldNotBeNull();
        geometry.Axis.ShouldNotBeNull();

        IReadOnlyList<IrOp> ops = CfCellPaint
            .Build(Cell, Interior, Format(null), Facets(plan, icon: null), VerticalAlignment.Bottom)
            .DataBar;

        ops.Count.ShouldBe(geometry.Bands.Count + 2);
        ops.Take(geometry.Bands.Count).ShouldAllBe(static op => op is IrFillRectOp);
        ops[^2].ShouldBeOfType<IrStrokePathOp>();
        ops[^1].ShouldBeOfType<IrLineOp>();
    }

    [Fact]
    public void A_bar_with_no_border_and_no_axis_emits_its_strips_and_nothing_else()
    {
        // The control for the order above: with the two optional ops absent, the count is the strip
        // count exactly — so "the last two were the outline and the axis" is about those two members
        // and not about a fixed tail. §5.9's `none` branch states no Line for any value, and a bar
        // whose @border is clear draws no outline.
        CfDataBarPlan plan = PlainBar();
        CfDataBarGeometry geometry = CfDataBar.Build(plan, Interior.W, Interior.H);

        geometry.Outline.ShouldBeNull();
        geometry.Axis.ShouldBeNull();

        CfCellPaint.Build(Cell, Interior, Format(null), Facets(plan, icon: null), VerticalAlignment.Bottom)
            .DataBar
            .ShouldAllBe(static op => op is IrFillRectOp);

        CfCellPaint.Build(Cell, Interior, Format(null), Facets(plan, icon: null), VerticalAlignment.Bottom)
            .DataBar.Count.ShouldBe(geometry.Bands.Count);
    }

    [Fact]
    public void Every_bar_op_is_the_cell_local_geometry_moved_by_the_interiors_origin()
    {
        // The translation this type exists for. §5.9 states every x as a fraction of `usable` and
        // every y as an inset from the interior's edges (CfDataBarGeometry's own remarks), so the
        // paint site adds the interior's origin and nothing else — asserted against the geometry
        // rather than against literals, so a change to §5.9's arithmetic moves both sides together.
        CfDataBarPlan plan = SpanningZeroBar();
        CfDataBarGeometry geometry = CfDataBar.Build(plan, Interior.W, Interior.H);

        IReadOnlyList<IrOp> ops = CfCellPaint
            .Build(Cell, Interior, Format(null), Facets(plan, icon: null), VerticalAlignment.Bottom)
            .DataBar;

        double top = Interior.Y + geometry.Top;
        double bottom = Interior.Y + geometry.Bottom;

        for (int at = 0; at < geometry.Bands.Count; at++)
        {
            CfBarBand band = geometry.Bands[at];
            IrRect rect = ops[at].ShouldBeOfType<IrFillRectOp>().Rect;

            rect.X.ShouldBe(Interior.X + Math.Min(band.Left, band.Right), 1e-9);
            rect.W.ShouldBe(Math.Abs(band.Right - band.Left), 1e-9);
            rect.Y.ShouldBe(top, 1e-9);
            rect.H.ShouldBe(bottom - top, 1e-9);
        }

        // The strips tile [Start, End] exactly, which is §5.9's own claim about Bands — so the first
        // and last of them bound the bar and the outline drawn over them is that same rectangle.
        double left = Interior.X + geometry.Start;
        double right = Interior.X + geometry.End;

        IrPathSeg[] outline = [.. ops[^2].ShouldBeOfType<IrStrokePathOp>().Path];
        outline.Select(static segment => segment.Cmd).ShouldBe(['M', 'L', 'L', 'L', 'L', 'Z']);
        outline[0].Args.ShouldBe([left, top], 1e-9);
        outline[1].Args.ShouldBe([right, top], 1e-9);
        outline[2].Args.ShouldBe([right, bottom], 1e-9);
        outline[3].Args.ShouldBe([left, bottom], 1e-9);
        ops[^2].ShouldBeOfType<IrStrokePathOp>().WidthPt.ShouldBe(CfDataBar.BorderWidthPt);

        // The axis spans the band, not the cell: it is the bar's zero and the band's edges bound it.
        IrLineOp axis = ops[^1].ShouldBeOfType<IrLineOp>();
        CfBarAxis stated = geometry.Axis.ShouldNotBeNull();

        axis.X1.ShouldBe(Interior.X + stated.X, 1e-9);
        axis.X2.ShouldBe(axis.X1);
        axis.Y1.ShouldBe(top, 1e-9);
        axis.Y2.ShouldBe(bottom, 1e-9);
        axis.Rgba.ShouldBe(stated.Color.Value);
        axis.WidthPt.ShouldBe(CfDataBar.AxisWidthPt);
        axis.Dash.ShouldBe(CfDataBar.AxisDashPt);
    }

    [Fact]
    public void The_icon_is_placed_against_the_cell_box_and_not_the_interior()
    {
        // §5.10's box is measured from the CELL's leading edge and by its resolved @vertical, which is
        // what Open 7 measured — while §5.9's bar is measured against the interior. Passing one
        // rectangle for both would move the glyph by the border inset, which is 0.75 pt here and
        // therefore visible.
        CfIconPlan plan = Icon();

        Paths(CfCellPaint
                .Build(Cell, Interior, Format(null), Facets(bar: null, plan), VerticalAlignment.Bottom).Icon)
            .ShouldBe(Paths(plan.FillOps(Cell, VerticalAlignment.Bottom)));

        // Against the interior, which is the mistake this assertion exists to catch: the two
        // rectangles differ by 0.75 pt on every side, so a glyph placed against the wrong one is off
        // by that much and the paths differ.
        Paths(CfCellPaint
                .Build(Cell, Interior, Format(null), Facets(bar: null, plan), VerticalAlignment.Bottom).Icon)
            .ShouldNotBe(Paths(plan.FillOps(Interior, VerticalAlignment.Bottom)));

        // And the alignment is read rather than assumed: §5.10 follows the cell's own @vertical, so
        // two alignments place the same glyph in two boxes.
        Paths(CfCellPaint
                .Build(Cell, Interior, Format(null), Facets(bar: null, plan), VerticalAlignment.Top).Icon)
            .ShouldNotBe(Paths(plan.FillOps(Cell, VerticalAlignment.Bottom)));
    }

    [Fact]
    public void The_background_is_the_composed_fill_over_the_whole_cell_rectangle()
    {
        // §7's "base or CF-claimed" is one op, because §6 step 3 has already decided which of the two
        // the colour is — a consumer that emitted the base fill itself and then this would paint the
        // cell twice. And the CELL rectangle, not the interior: FS-03 §12 layer 3 fills a cell, and a
        // fill inset by the border width would leave a hairline of paper along every edge.
        var claimed = Rgba.FromRgb(0x12, 0x34, 0x56);

        IrFillRectOp op = CfCellPaint
            .Build(Cell, Interior, Format(claimed), CfResolvedFacets.None, VerticalAlignment.Bottom)
            .Background
            .ShouldNotBeNull();

        op.Rect.ShouldBe(Cell);
        op.Rgba.ShouldBe(claimed.Value);
    }

    [Fact]
    public void A_composed_fill_of_no_colour_paints_nothing()
    {
        // Null is a value and not an absence: a `patternType="none"` fill claimed by a rule CLEARS a
        // base fill (CfCellFormat.Fill's own remarks), which is what §6's "claimed facets replace"
        // means for the one facet whose value can be "no colour". So the op is absent rather than
        // white — painting white would hide whatever FS-03 §12's layer 1 page background put there.
        CfCellLayers layers = CfCellPaint.Build(
            Cell,
            Interior,
            Format(null),
            CfResolvedFacets.None,
            VerticalAlignment.Bottom);

        layers.Background.ShouldBeNull();
        layers.DataBar.ShouldBeEmpty();
        layers.Icon.ShouldBeEmpty();
        layers.SuppressTextOps.ShouldBeFalse();
        layers.InPaintOrder.ShouldBeEmpty();

        // Which is what CfCellLayers.None states, member for member. Not compared as records: the
        // two collection members make record equality REFERENCE equality (LayoutSeamRecordTests pins
        // that trap for SheetGrid), so two empty layers built independently would compare unequal.
        CfCellLayers.None.Background.ShouldBeNull();
        CfCellLayers.None.DataBar.ShouldBeEmpty();
        CfCellLayers.None.Icon.ShouldBeEmpty();
        CfCellLayers.None.SuppressTextOps.ShouldBeFalse();
    }

    [Fact]
    public void ShowValue_zero_travels_to_the_layers_and_suppresses_no_op_of_its_own()
    {
        // §7's fourth item is the cell's TEXT, which FS-03 §8 lays out and FS-06 shapes — so this
        // module's whole part in it is the flag. The three op groups are therefore identical either
        // way, and only SuppressTextOps moves: an implementation that dropped an op for a suppressed
        // cell would be deciding what text looks like from inside FS-04.
        CfDataBarPlan plan = PlainBar();

        CfCellLayers loud = CfCellPaint.Build(
            Cell,
            Interior,
            Format(null),
            Facets(plan, icon: null) with { SuppressTextOps = false },
            VerticalAlignment.Bottom);

        CfCellLayers quiet = CfCellPaint.Build(
            Cell,
            Interior,
            Format(null),
            Facets(plan, icon: null) with { SuppressTextOps = true },
            VerticalAlignment.Bottom);

        loud.SuppressTextOps.ShouldBeFalse();
        quiet.SuppressTextOps.ShouldBeTrue();
        quiet.DataBar.ShouldBe(loud.DataBar);
        Paths(quiet.Icon).ShouldBe(Paths(loud.Icon));
        quiet.Background.ShouldBe(loud.Background);
        quiet.DataBar.ShouldNotBeEmpty();
    }

    [Fact]
    public void A_short_row_inverts_the_band_and_the_rectangle_is_still_a_rectangle()
    {
        // §5.9 clamps nothing: an interior shorter than 1.5 pt puts Bottom above Top and the band
        // inverts. IrRect carries a width and a height rather than two corners and IrValidator
        // refuses a negative side, so the ordering happens at the paint site — a geometry §5.9 states
        // must not become an op the IR rejects.
        var thin = new IrRect(72.75, 144.75, 58.5, 1.0);
        CfDataBarGeometry geometry = CfDataBar.Build(PlainBar(), thin.W, thin.H);

        geometry.Bottom.ShouldBeLessThan(geometry.Top);

        foreach (IrOp op in CfCellPaint
            .Build(Cell, thin, Format(null), Facets(PlainBar(), icon: null), VerticalAlignment.Bottom)
            .DataBar)
        {
            IrRect rect = op.ShouldBeOfType<IrFillRectOp>().Rect;
            rect.W.ShouldBeGreaterThanOrEqualTo(0.0);
            rect.H.ShouldBeGreaterThanOrEqualTo(0.0);
        }
    }

    [Fact]
    public void A_mirrored_bar_is_mirrored_once()
    {
        // §5.9's `rightToLeft` bullet says "mirror all x within the cell", and CfDataBar.Build is
        // where it has happened — so nothing at the paint site may read Direction again. Asserted by
        // measuring: an RTL bar's ops are the mirrored geometry moved by the interior's origin, which
        // a second mirror would undo.
        CfDataBarPlan plan = PlainBar();
        CfDataBarPlan mirrored = plan with { Bar = plan.Bar with { Direction = DataBarDirection.RightToLeft } };

        CfDataBarGeometry geometry = CfDataBar.Build(mirrored, Interior.W, Interior.H);
        IReadOnlyList<IrOp> ops = CfCellPaint
            .Build(Cell, Interior, Format(null), Facets(mirrored, icon: null), VerticalAlignment.Bottom)
            .DataBar;

        // The mirror moved the bar off the leading edge, which is what makes the comparison below
        // able to fail: a bar still anchored at x = 0 would read the same either way.
        geometry.End.ShouldBe(Interior.W, 1e-9);
        geometry.Start.ShouldBeGreaterThan(0.0);

        ops[0].ShouldBeOfType<IrFillRectOp>().Rect.X.ShouldBe(
            Interior.X + Math.Min(geometry.Bands[0].Left, geometry.Bands[0].Right),
            1e-9);
    }

    [Fact]
    public void Build_refuses_a_null_record_and_a_rectangle_the_IR_would_reject()
    {
        Should.Throw<ArgumentNullException>(() => CfCellPaint.Build(
            Cell, Interior, null!, CfResolvedFacets.None, VerticalAlignment.Bottom))
            .ParamName.ShouldBe("composed");

        Should.Throw<ArgumentNullException>(() => CfCellPaint.Build(
            Cell, Interior, Format(null), null!, VerticalAlignment.Bottom))
            .ParamName.ShouldBe("resolved");

        // FS-08 §3 admits neither a non-finite corner nor a negative side, and CfDataBar.Build checks
        // only the two sides it is given — so a non-finite ORIGIN would otherwise leave every band
        // edge NaN with nothing having complained.
        foreach (IrRect bad in (IrRect[])
        [
            new(double.NaN, 0, 10, 10),
            new(0, double.PositiveInfinity, 10, 10),
            new(0, 0, double.NaN, 10),
            new(0, 0, 10, -1),
            new(0, 0, -1, 10),
        ])
        {
            Should.Throw<ArgumentOutOfRangeException>(() => CfCellPaint.Build(
                bad, Interior, Format(null), CfResolvedFacets.None, VerticalAlignment.Bottom))
                .ParamName.ShouldBe("cell");

            Should.Throw<ArgumentOutOfRangeException>(() => CfCellPaint.Build(
                Cell, bad, Format(null), CfResolvedFacets.None, VerticalAlignment.Bottom))
                .ParamName.ShouldBe("interior");
        }
    }

    /// <summary>
    /// Fill-path ops as comparable text — the colour, the winding rule and every path segment.
    /// </summary>
    /// <remarks>
    /// <b>Not record equality.</b> <see cref="IrFillPathOp.Path"/> is a collection, so the compiler
    /// generates <em>reference</em> equality for it — the trap <c>LayoutSeamRecordTests</c> pins for
    /// <see cref="SheetGrid"/> and FS-08 §6 carries for <c>DocumentIr</c>, answered the way that
    /// section answers it: compare the content, never the record.
    /// </remarks>
    private static IEnumerable<string> Paths(IEnumerable<IrFillPathOp> ops) => ops.Select(static op =>
        FormattableString.Invariant($"{op.Rgba:X8}/{op.FillRule}/")
        + string.Join(
            ' ',
            op.Path.Select(static segment => FormattableString.Invariant(
                $"{segment.Cmd}{string.Join(',', segment.Args.Select(static arg => arg.ToString("R", System.Globalization.CultureInfo.InvariantCulture)))}"))));

    /// <summary>A composed format whose only load-bearing member here is the fill.</summary>
    private static CfCellFormat Format(Rgba? fill) => new(
        Bold: false,
        Italic: false,
        Strike: false,
        Underline: UnderlineKind.None,
        FontColor: null,
        Fill: fill,
        Left: BorderEdge.None,
        Right: BorderEdge.None,
        Top: BorderEdge.None,
        Bottom: BorderEdge.None,
        NumberFormatCode: "General");

    private static CfResolvedFacets Facets(CfDataBarPlan? bar, CfIconPlan? icon)
    {
        CfRule?[] rules = [bar?.Rule, icon?.Rule];

        return new CfResolvedFacets(
            [.. rules.OfType<CfRule>()],
            [],
            bar,
            icon,
            SuppressTextOps: false);
    }

    /// <summary>
    /// <c>CF/data-bar-x14</c>'s <c>middle</c>-axis bar over a value below zero — the shape that draws
    /// all three of §5.9's op kinds, since <c>middle</c> always states a Line and that block states
    /// <c>@border</c>.
    /// </summary>
    private static CfDataBarPlan SpanningZeroBar()
    {
        CfDataBarPlan plan = PlainBar();

        return plan with
        {
            Bar = plan.Bar with
            {
                AxisPosition = DataBarAxisPosition.Middle,
                Border = true,
                BorderColor = Rgba.FromRgb(0x00, 0x00, 0x80),
                AxisColor = Rgba.FromRgb(0x40, 0x40, 0x40),
            },
            Value = -5.0,
            BarMin = -10.0,
            BarMax = 10.0,
        };
    }

    /// <summary>
    /// A <c>dataBar</c> plan off <c>CF/data-bar-classic</c>'s parse — §1's classic default column, so
    /// no border and no axis, which is the <c>none</c> branch every twinless bar renders through.
    /// </summary>
    private static CfDataBarPlan PlainBar()
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.DataBarClassic);
        CfRule rule = run.Rules.First(static candidate => candidate.Type == CfRuleType.DataBar);
        DataBarSpec bar = rule.DataBar.ShouldNotBeNull();

        return new CfDataBarPlan(rule, bar with { AxisPosition = DataBarAxisPosition.None }, 55.0, 10.0, 90.0);
    }

    /// <summary>An <c>iconSet</c> plan off <c>CF/icon-sets-all</c>'s parse.</summary>
    private static CfIconPlan Icon()
    {
        CfRunResult run = CfRun.Of(CfFixtureNames.IconSetsAll);
        CfRule rule = run.Rules.First(static candidate =>
            candidate.Type == CfRuleType.IconSet
            && candidate.IconSet is IconSetSpec set
            && CfIconSelection.Refusal(set) is null);

        IconSetSpec icons = rule.IconSet.ShouldNotBeNull();
        (int index, string iconId) = CfIconSelection.Select(icons, run.Evaluator.StatisticsFor(rule), 5.0);

        return new CfIconPlan(rule, icons, 5.0, index, iconId);
    }
}
