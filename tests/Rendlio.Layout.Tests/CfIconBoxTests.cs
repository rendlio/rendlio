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
        IrRect box = CfIconBox.Of(Cell, VerticalAlignment.Bottom, font);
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
        CfIconBox.Of(Cell, vertical, 11).Y.ShouldBe(top, 1e-9);

    [Fact]
    public void A_row_too_low_for_the_icon_cuts_it_and_does_not_shrink_it()
    {
        var low = new IrRect(100, 50, 60, 9);
        CfRule rule = CfTestRules.Rule(CfRuleType.IconSet, "A1", "A1");
        var spec = new IconSetSpec("3TrafficLights1", [], ShowValue: true, Reverse: false);
        var plan = new CfIconPlan(rule, spec, 1, 0, "circle-red");

        CfCellPaint.Icon(Cell, plan, VerticalAlignment.Bottom, 11).ShouldAllBe(op => op is IrFillPathOp);

        IReadOnlyList<IrOp> cut = CfCellPaint.Icon(low, plan, VerticalAlignment.Bottom, 11);
        cut[0].ShouldBeOfType<IrSaveOp>();
        IrRect shown = cut[1].ShouldBeOfType<IrClipRectOp>().Rect;
        shown.Y.ShouldBe(50 - CfIconBox.ShownAbovePt, 1e-9);
        (shown.Y + shown.H).ShouldBe(50 + 9 - CfIconBox.BottomInsetPt(11), 1e-9);
        cut[^1].ShouldBeOfType<IrRestoreOp>();

        CfCellPaint.Icon(new IrRect(0, 0, 0, 15), plan, VerticalAlignment.Bottom, 11).ShouldBeEmpty();
    }
}
