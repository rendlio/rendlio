using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §5.10's rendering paragraph: the box a CF icon is drawn into, at the row heights and the
/// vertical alignments the Open 7 probe measured.
/// </summary>
/// <remarks>
/// <para>The numbers here are the probe's readings (<c>docs/internal/oracle-probes/FS-04-open-1-8.md</c>
/// §8), transcribed from §5.10 rather than derived: 12 pt wide unclamped, <c>min(12, h − 0.72)</c>
/// tall, 0.9 pt leading inset, and a <c>bottom</c> glyph whose bottom edge sits 1.08 pt above the
/// cell's. The row heights are the probe's own four — 9, 12, 15 and 60 pt — because those are the
/// ones the readings exist for.</para>
/// <para>Compared within <see cref="LayoutConstants.Eps"/>: <c>9 − 0.72</c> is not 8.28 in binary,
/// and a test that asserted the decimal exactly would be asserting IEEE-754 rather than §5.10.</para>
/// </remarks>
public sealed class CfIconBoxTests
{
    /// <summary>The cell the assertions place the box in — off the origin, so a dropped term shows.</summary>
    private static IrRect Cell(double height) => new(100, 50, 48, height);

    [Theory]
    [InlineData(9)]
    [InlineData(12)]
    [InlineData(15)]
    [InlineData(60)]
    public void The_box_is_twelve_points_wide_at_every_row_height(double height)
    {
        // §5.10: "The glyph is drawn into a box 12 pt wide and min(12 pt, cellHeight − 0.72 pt)
        // tall. It is not a square: the width does not clamp". The two short rows are where the
        // pre-probe reading — a square whose side clamped — would narrow it.
        foreach (VerticalAlignment vertical in Enum.GetValues<VerticalAlignment>())
        {
            CfIconBox.Of(Cell(height), vertical).W.ShouldBe(12.0, vertical.ToString());
        }
    }

    [Theory]
    [InlineData(9, 8.28)]
    [InlineData(12, 11.28)]
    [InlineData(12.72, 12)]
    [InlineData(15, 12)]
    [InlineData(60, 12)]
    public void The_height_is_the_lower_of_twelve_points_and_the_row_less_the_clamp(
        double height,
        double expected)
    {
        // §5.10's clamp, at the four probed heights and at 12.72 — the height where it stops being
        // active, which is where a clamp constant of 1.5 rather than 0.72 would still be biting.
        CfIconBox.Of(Cell(height), VerticalAlignment.Bottom).H
            .ShouldBe(expected, LayoutConstants.Eps);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(12)]
    [InlineData(15)]
    [InlineData(60)]
    public void The_leading_inset_is_nine_tenths_of_a_point(double height)
    {
        CfIconBox.Of(Cell(height), VerticalAlignment.Bottom).X.ShouldBe(100 + 0.9, LayoutConstants.Eps);
    }

    [Theory]
    [InlineData(15)]
    [InlineData(60)]
    public void A_bottom_aligned_box_sits_1_08_pt_above_the_cells_bottom_edge(double height)
    {
        // §5.10: "`bottom` — the cell default … puts the glyph's bottom edge 1.08 pt above the
        // cell's bottom edge". Asserted at the two heights where the box fits, so this is the inset
        // and not the overhang below.
        IrRect box = CfIconBox.Of(Cell(height), VerticalAlignment.Bottom);

        (box.Y + box.H).ShouldBe(50 + height - 1.08, LayoutConstants.Eps);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(12)]
    [InlineData(12.72)]
    public void A_short_row_overhangs_the_cells_top_edge_by_0_36_pt_and_is_not_clipped(double height)
    {
        // §5.10, measured: "wherever the clamp is active — cellHeight < 12.72 pt — the glyph's top
        // edge lands exactly 0.36 pt above the cell's top edge … Render it unclipped and let it
        // overhang." Both of the probe's heights, and the boundary 12.72 where the clamp stops and
        // the overhang does not.
        IrRect box = CfIconBox.Of(Cell(height), VerticalAlignment.Bottom);

        box.Y.ShouldBe(50 - 0.36, LayoutConstants.Eps);
        box.Y.ShouldBeLessThan(50);
    }

    [Theory]
    [InlineData(12.8, 0.28)]
    [InlineData(13.0, 0.08)]
    [InlineData(13.08, 0)]
    public void Between_12_72_and_13_08_the_overhang_is_13_08_less_the_row(double height, double overhang)
    {
        // §5.10's other sentence about the same arithmetic: "between 12.72 and 13.08 pt it overhangs
        // by 13.08 pt − cellHeight". The clamp is inactive across all three, so this is the 1.08 pt
        // inset and the 12 pt box failing to fit — one formula covering both sentences.
        CfIconBox.Of(Cell(height), VerticalAlignment.Bottom).Y
            .ShouldBe(50 - overhang, LayoutConstants.Eps);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(15)]
    [InlineData(60)]
    public void A_top_aligned_box_sits_2_03_pt_below_the_cells_top_edge(double height)
    {
        // §5.10: "`top` puts its top edge 2.03 pt below the cell's top." Stated for every height
        // because the inset is, and taken with the row below it that is the whole of Open 19's
        // documented fallback: place by the alignment's stated inset, unclipped.
        CfIconBox.Of(Cell(height), VerticalAlignment.Top).Y.ShouldBe(50 + 2.03, LayoutConstants.Eps);
    }

    [Theory]
    [InlineData(VerticalAlignment.Top, 9, 8.28)]
    [InlineData(VerticalAlignment.Top, 12, 11.28)]
    [InlineData(VerticalAlignment.Center, 9, 8.28)]
    [InlineData(VerticalAlignment.Center, 12, 11.28)]
    public void The_clamp_is_the_rows_and_not_the_alignments(
        VerticalAlignment vertical,
        double height,
        double expected)
    {
        // §5.10 states one height for the box — `min(12 pt, cellHeight − 0.72 pt)` — and no
        // alignment changes it. The clamp theory above varies the height under `bottom` alone and
        // the two inset assertions read only the box's top edge, so between them the height of a
        // `top`- or `center`-aligned box in a clamped row is asserted by nothing: a placement that
        // shortened the box to keep it inside a short cell would pass every one of them.
        CfIconBox.Of(Cell(height), vertical).H.ShouldBe(expected, LayoutConstants.Eps);
    }

    [Fact]
    public void Open_19s_fallback_lets_top_overhang_the_bottom_edge_and_leaves_centre_fitting()
    {
        // FS-04 Open 19, whose documented fallback §5.10 states and which is in force until the
        // probe runs: "place the box by whatever inset the alignment states above and draw it
        // unclipped". The row spells out what that comes to in a clamped row — "`top` an overhang
        // of 1.31 pt past the bottom edge and … `center` fitting with 0.36 pt to spare" — and those
        // two numbers are the fallback's whole observable, so they are asserted here rather than
        // left to be recomputed by whoever answers the row. The 9 pt row is the probe's own
        // shortest band.
        //
        // Neither number is a measurement: when the probe lands, this test is the one that has to
        // change, and it says so out loud rather than reading like Excel's answer.
        IrRect top = CfIconBox.Of(Cell(9), VerticalAlignment.Top);
        (top.Y + top.H - (50 + 9)).ShouldBe(1.31, LayoutConstants.Eps);

        IrRect centre = CfIconBox.Of(Cell(9), VerticalAlignment.Center);
        (centre.Y - 50).ShouldBe(0.36, LayoutConstants.Eps);
        (50 + 9 - (centre.Y + centre.H)).ShouldBe(0.36, LayoutConstants.Eps);
    }

    [Theory]
    [InlineData(VerticalAlignment.Justify)]
    [InlineData(VerticalAlignment.Distributed)]
    public void Justify_and_distributed_place_the_box_where_top_does(VerticalAlignment vertical)
    {
        // §5.10 names three alignments and FS-03 §8.2 supplies the other two: both are M4 there and
        // "rendered as `top`" until then, so the cell's rendered vertical alignment is `top` and the
        // glyph sits where that cell's text does. Asserted against the `top` box itself, so the two
        // cannot drift apart.
        CfIconBox.Of(Cell(60), vertical).ShouldBe(CfIconBox.Of(Cell(60), VerticalAlignment.Top));
    }

    [Fact]
    public void A_centre_aligned_box_is_centred_in_the_cell()
    {
        // §5.10: "`center` centres it in the cell." At 60 pt — the probe's own tall band, and the
        // only height at which it varied the alignment.
        IrRect box = CfIconBox.Of(Cell(60), VerticalAlignment.Center);

        (box.Y - 50).ShouldBe(50 + 60 - (box.Y + box.H), LayoutConstants.Eps);
        box.Y.ShouldBe(50 + 24, LayoutConstants.Eps);
    }

    [Fact]
    public void The_three_alignments_differ_from_one_another_in_a_tall_row()
    {
        // The control the three assertions above need: a 60 pt row where nothing clamps and nothing
        // overhangs, so a placement that had collapsed to one alignment for all three would still
        // pass each of them separately and fail here.
        double[] tops =
        [
            CfIconBox.Of(Cell(60), VerticalAlignment.Top).Y,
            CfIconBox.Of(Cell(60), VerticalAlignment.Center).Y,
            CfIconBox.Of(Cell(60), VerticalAlignment.Bottom).Y,
        ];

        tops.Distinct().Count().ShouldBe(3);
        tops.ShouldBe(tops.Order());
    }

    [Fact]
    public void A_row_shorter_than_the_clamp_gives_an_empty_box_rather_than_a_negative_one()
    {
        // Geometry and not a reading of Excel: a rectangle has no negative extent, and a row under
        // 0.72 pt is the only input that would ask for one. FS-03 excludes hidden rows from
        // rendering so no conversion reaches it, and the floor is what keeps a caller who does from
        // handing CfIcon.ToFillPathOps a rectangle it refuses.
        CfIconBox.Of(Cell(0.5), VerticalAlignment.Bottom).H.ShouldBe(0);
        CfIconBox.Of(Cell(0), VerticalAlignment.Center).H.ShouldBe(0);
    }

    [Fact]
    public void The_text_shift_is_the_box_width_plus_the_gap()
    {
        // §5.10: "left-aligned text shifts right by the box width + 1.5 pt". A function of the
        // width and not of the cell, because the width does not clamp — a row too short for the
        // glyph still holds the text out by the full 13.5 pt.
        CfIconBox.TextShiftPt.ShouldBe(CfIconBox.SidePt + CfIconBox.TextGapPt);
        CfIconBox.TextShiftPt.ShouldBe(13.5);
    }

    [Fact]
    public void A_malformed_cell_or_alignment_is_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(
            () => CfIconBox.Of(new IrRect(0, 0, -1, 15), VerticalAlignment.Bottom));
        Should.Throw<ArgumentOutOfRangeException>(
            () => CfIconBox.Of(new IrRect(0, 0, 48, double.NaN), VerticalAlignment.Bottom));
        Should.Throw<ArgumentOutOfRangeException>(
            () => CfIconBox.Of(new IrRect(double.PositiveInfinity, 0, 48, 15), VerticalAlignment.Bottom));
        Should.Throw<ArgumentOutOfRangeException>(
            () => CfIconBox.Of(Cell(15), (VerticalAlignment)99));
    }

    [Theory]
    [InlineData(double.NaN, 50, 48, 15)]
    [InlineData(double.PositiveInfinity, 50, 48, 15)]
    [InlineData(double.NegativeInfinity, 50, 48, 15)]
    [InlineData(100, double.NaN, 48, 15)]
    [InlineData(100, double.PositiveInfinity, 48, 15)]
    [InlineData(100, double.NegativeInfinity, 48, 15)]
    [InlineData(100, 50, -1, 15)]
    [InlineData(100, 50, double.PositiveInfinity, 15)]
    [InlineData(100, 50, 48, -1)]
    [InlineData(100, 50, 48, double.PositiveInfinity)]
    public void Every_corner_and_side_the_contract_names_is_refused_one_at_a_time(
        double x,
        double y,
        double w,
        double h)
    {
        // Of's <exception> claims "a non-finite corner or a negative or non-finite side", and the
        // assertion above reaches three of those shapes: X non-finite, W negative, H non-finite.
        // The other three are what these rows add, and each arrives alone so a failing row names
        // the guard it falsified. Measured: with `IsFinite(cell.Y)`, `ThrowIfNegative(cell.H)` and
        // `IsFinite(cell.W)` deleted together, all 30 assemblies stayed green.
        //
        // Why the two unbounded rows are +∞ and not NaN. .NET's `double.NaN` carries the sign bit —
        // `double.IsNegative(double.NaN)` is true — so a NaN side is refused by the negativity
        // guard before the finiteness one is reached, and a NaN row would still pass with
        // `IsFinite` gone. Only +∞ separates the two.
        //
        // One alignment is enough: every guard runs before the switch on `vertical`, which is what
        // makes a malformed cell a refusal rather than an answer that depends on where it would
        // have been drawn.
        Should.Throw<ArgumentOutOfRangeException>(
            () => CfIconBox.Of(new IrRect(x, y, w, h), VerticalAlignment.Bottom));
    }

    [Fact]
    public void The_two_members_the_paint_site_calls_refuse_the_same_cell()
    {
        // BoxIn is what FS-03 §8's text placement measures its shift against and FillOps is the one
        // call §12's layer 6 makes, and both document Of's contract by forwarding to it. A forward
        // that widened — a reimplementation, or a try/catch swallowing the guard — would leave a
        // NaN box on the paint path with Of itself still correct, which is a shape no assertion on
        // Of can see.
        CfIconPlan plan = new(RuleOf(), IconsOf(), Value: 50, Index: 1, IconId: "circle-yellow");
        IrRect malformed = new(100, double.NaN, 48, 15);

        Should.Throw<ArgumentOutOfRangeException>(
            () => CfIconPlan.BoxIn(malformed, VerticalAlignment.Bottom));
        Should.Throw<ArgumentOutOfRangeException>(
            () => plan.FillOps(malformed, VerticalAlignment.Bottom));
        Should.Throw<ArgumentOutOfRangeException>(
            () => CfIconPlan.BoxIn(Cell(15), (VerticalAlignment)99));
        Should.Throw<ArgumentOutOfRangeException>(
            () => plan.FillOps(Cell(15), (VerticalAlignment)99));
    }

    [Fact]
    public void The_plan_places_and_draws_the_glyph_it_selected()
    {
        // The one call FS-03 §12's layer 6 makes, end to end: the plan's own glyph, placed in the
        // box §5.10 gives the cell. The path coordinates land inside that box because the asset
        // authors every glyph in a 1×1 view box — which is CfIconAsset's rule, asserted here from
        // the paint site's side.
        CfIconPlan plan = new(RuleOf(), IconsOf(), Value: 50, Index: 1, IconId: "circle-yellow");
        IrRect box = CfIconPlan.BoxIn(Cell(15), VerticalAlignment.Bottom);

        IReadOnlyList<IrFillPathOp> ops = plan.FillOps(Cell(15), VerticalAlignment.Bottom);
        ops.ShouldNotBeEmpty();

        foreach (IrFillPathOp op in ops)
        {
            foreach (IrPathSeg segment in op.Path)
            {
                for (int at = 0; at < segment.Args.Length; at++)
                {
                    double lower = (at % 2) == 0 ? box.X : box.Y;
                    double upper = lower + ((at % 2) == 0 ? box.W : box.H);

                    segment.Args[at].ShouldBeGreaterThanOrEqualTo(lower - LayoutConstants.Eps);
                    segment.Args[at].ShouldBeLessThanOrEqualTo(upper + LayoutConstants.Eps);
                }
            }
        }
    }

    [Fact]
    public void The_drawn_glyph_moves_with_the_cells_vertical_alignment()
    {
        // The containment check above cannot see this. It builds its expected box with the same
        // alignment it draws under, so a FillOps that ignored the argument and always placed by one
        // of the five would still land inside — at 15 pt the `bottom` and `top` boxes are 0.11 pt
        // apart and a glyph that does not touch its own view box's edges stays within both. What
        // separates them is that the ops MOVE: the three alignments put the same glyph at three
        // heights, offset by exactly the difference between their boxes and identical across x.
        CfIconPlan plan = new(RuleOf(), IconsOf(), Value: 50, Index: 1, IconId: "circle-yellow");
        IrRect cell = Cell(60);
        VerticalAlignment[] alignments =
            [VerticalAlignment.Top, VerticalAlignment.Center, VerticalAlignment.Bottom];

        double[] drawn = [.. alignments.Select(v => plan.FillOps(cell, v)[0].Path[0].Args[1])];

        // Distinct and ascending, like the boxes they are placed in — a placement collapsed onto one
        // alignment gives three equal values, and one that mixed them up gives an unsorted three.
        drawn.Distinct().Count().ShouldBe(3);
        drawn.ShouldBe(drawn.Order());

        // And it is the box's own offset, not merely some difference: the glyph sits at the same
        // place within whichever box §5.10 gave the cell, so the three offsets are one number.
        double[] offsets = [.. alignments.Select((v, at) => drawn[at] - CfIconBox.Of(cell, v).Y)];

        foreach (double offset in offsets)
        {
            offset.ShouldBe(offsets[0], LayoutConstants.Eps);
        }
    }

    private static CfRule RuleOf() => new(
        Priority: 1,
        Type: CfRuleType.IconSet,
        StopIfTrue: false,
        DxfId: null,
        Ranges: [new CellRange(new CellRef(1, 1), new CellRef(1, 1))],
        Operator: null,
        Text: null,
        TimePeriod: null,
        Rank: null,
        Percent: false,
        Bottom: false,
        AboveAverage: false,
        EqualAverage: false,
        StdDev: null,
        Operands: [],
        ColorScale: null,
        DataBar: null,
        IconSet: IconsOf(),
        TwinId: null);

    private static IconSetSpec IconsOf() => new(
        "3TrafficLights1",
        [
            new Cfvo(CfvoType.Percent, 0, true, null),
            new Cfvo(CfvoType.Num, 33, true, null),
            new Cfvo(CfvoType.Num, 67, true, null),
        ],
        ShowValue: true,
        Reverse: false);
}
