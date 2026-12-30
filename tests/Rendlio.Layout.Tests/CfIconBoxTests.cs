using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §5.10's box: how large an icon is and where it stands. The numbers are read off Excel's own
/// export of <c>tools/oracle-probe/fs04-cf-paint-author.py</c> (build 16.0.20625).
/// </summary>
public sealed class CfIconBoxTests
{
    private static readonly IrRect Cell = new(100, 50, 60, 42);

    [Theory]
    [InlineData(6, 7, 0.36)]
    [InlineData(11, 12, 0.96)]
    [InlineData(24, 25, 2.52)]
    [InlineData(36, 37, 3.96)]
    public void The_side_and_the_leading_inset_follow_the_font(double font, double side, double lead)
    {
        IrRect box = CfIconBox.Of(Cell, CellAlignment.Default, alone: false, font);
        box.W.ShouldBe(side);
        box.H.ShouldBe(side);
        box.X.ShouldBe(100 + lead, 1e-9);
    }

    [Theory]
    [InlineData(VerticalAlignment.Top, 52.04)]
    [InlineData(VerticalAlignment.Center, 65.72)]
    [InlineData(VerticalAlignment.Bottom, 79.04)]
    [InlineData(VerticalAlignment.Justify, 79.04)]
    public void The_box_stands_where_the_alignment_of_the_cell_puts_it(VerticalAlignment vertical, double top) =>
        CfIconBox.Of(Cell, CellAlignment.Default with { Vertical = vertical }, alone: true, 11).Y.ShouldBe(top, 1e-9);

    [Theory]
    [InlineData(HorizontalAlignment.General, 0.96)]
    [InlineData(HorizontalAlignment.Left, 0.96)]
    [InlineData(HorizontalAlignment.Center, 23.52)]
    [InlineData(HorizontalAlignment.Right, 45.95)]
    [InlineData(HorizontalAlignment.CenterContinuous, 0.96)]
    [InlineData(HorizontalAlignment.Fill, 0.96)]
    [InlineData(HorizontalAlignment.Justify, 0.96)]
    [InlineData(HorizontalAlignment.Distributed, 0.96)]
    public void An_icon_without_its_value_stands_where_the_value_would(HorizontalAlignment horizontal, double left)
    {
        CellAlignment aligned = CellAlignment.Default with { Horizontal = horizontal, Indent = 2 };
        CfIconBox.Of(Cell, aligned, alone: true, 11).X.ShouldBe(100 + left, 1e-9);
        CfIconBox.Of(Cell, aligned, alone: false, 11).X.ShouldBe(100 + 0.96, 1e-9);
    }

    [Theory]
    [InlineData(HorizontalAlignment.Center)]
    [InlineData(HorizontalAlignment.Right)]
    public void An_icon_wider_than_its_column_is_cut_at_the_edges_it_reaches_over(HorizontalAlignment horizontal)
    {
        var narrow = new IrRect(100, 50, 8, 42);
        var spec = new IconSetSpec("3TrafficLights1", [], ShowValue: false, Reverse: false);
        var plan = new CfIconPlan(CfTestRules.Rule(CfRuleType.IconSet, "A1", "A1"), spec, 1, 0, "circle-red");

        IrRect shown = CfCellPaint.Icon(narrow, plan, CellAlignment.Default with { Horizontal = horizontal }, 11)[1]
            .ShouldBeOfType<IrClipRectOp>().Rect;
        shown.X.ShouldBe(100, 1e-9);
        (shown.X + shown.W).ShouldBe(horizontal == HorizontalAlignment.Center ? 107.52 : 105.95, 1e-9);
    }

    [Fact]
    public void A_row_too_low_for_the_icon_cuts_it_and_does_not_shrink_it()
    {
        var low = new IrRect(100, 50, 60, 9);
        CfRule rule = CfTestRules.Rule(CfRuleType.IconSet, "A1", "A1");
        var spec = new IconSetSpec("3TrafficLights1", [], ShowValue: true, Reverse: false);
        var plan = new CfIconPlan(rule, spec, 1, 0, "circle-red");

        CfCellPaint.Icon(Cell, plan, CellAlignment.Default, 11).ShouldAllBe(op => op is IrFillPathOp);

        IReadOnlyList<IrOp> cut = CfCellPaint.Icon(low, plan, CellAlignment.Default, 11);
        cut[0].ShouldBeOfType<IrSaveOp>();
        IrRect shown = cut[1].ShouldBeOfType<IrClipRectOp>().Rect;
        shown.Y.ShouldBe(50 - CfIconBox.ShownAbovePt, 1e-9);
        (shown.Y + shown.H).ShouldBe(50 + 9 - CfIconBox.BottomInsetPt(11), 1e-9);
        cut[^1].ShouldBeOfType<IrRestoreOp>();

        CfCellPaint.Icon(new IrRect(0, 0, 0, 15), plan, CellAlignment.Default, 11).ShouldBeEmpty();
    }
}
