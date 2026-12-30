using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>The ops of one data bar: their order, their place on the page and what the print scale reaches.</summary>
public sealed class CfCellPaintTests
{
    private static readonly IrRect Cell = new(72, 144, 60, 18);

    private static DataBarSpec Spec { get; } = new(
        new Cfvo(CfvoType.Min, null, Gte: true, Formula: null),
        new Cfvo(CfvoType.Max, null, Gte: true, Formula: null),
        Rgba.FromRgb(0, 0, 255),
        MinLength: 0,
        MaxLength: 100,
        ShowValue: true,
        Gradient: true,
        Border: true,
        BorderColor: Rgba.FromRgb(255, 0, 0),
        NegativeFill: null,
        NegativeBorderColor: null,
        AxisColor: Rgba.Black,
        DataBarDirection.Context,
        DataBarAxisPosition.Automatic,
        NegativeSameAsPositive: true,
        NegativeBorderSameAsPositive: true);

    [Theory]
    [InlineData(1.0)]
    [InlineData(0.5)]
    public void The_outline_lies_over_the_strips_and_the_axis_over_both(double scale)
    {
        IReadOnlyList<IrOp> ops = CfCellPaint.DataBar(Cell, Plan(Spec, 100), scale);

        int outline = ops.TakeWhile(static op => op is IrFillRectOp).Count();
        outline.ShouldBeGreaterThan(1);
        ops[outline].ShouldBeOfType<IrStrokePathOp>().WidthPt.ShouldBe(CfDataBar.BorderWidthPt);
        ops.Skip(outline + 1).ShouldAllBe(op => op is IrLineOp);

        // The frame round the bar does not take part in the print scale, and the line does.
        IrFillRectOp first = ops[0].ShouldBeOfType<IrFillRectOp>();
        first.Rect.Y.ShouldBe(144 + CfDataBar.InsetPt);
        first.Rect.H.ShouldBe(18 - CfDataBar.InsetPt - CfDataBar.BottomInsetPt, 1e-9);
        ops.OfType<IrLineOp>().ShouldAllBe(line => line.WidthPt == scale * CfDataBar.AxisWidthPt && line.X1 == 102);
        IrProbe.Validate(ops).ShouldBeEmpty();
    }

    [Fact]
    public void A_strip_runs_under_the_next_one_and_no_further()
    {
        IrFillRectOp[] strips = [.. CfCellPaint.DataBar(Cell, Plan(Spec with { Border = false }, 100)).OfType<IrFillRectOp>()];
        strips.Length.ShouldBeGreaterThan(10);
        for (int at = 1; at < strips.Length; at++)
        {
            double end = strips[at - 1].Rect.X + strips[at - 1].Rect.W;
            end.ShouldBeGreaterThan(strips[at].Rect.X);
            end.ShouldBeLessThanOrEqualTo(strips[at].Rect.X + strips[at].Rect.W + 1e-9);
        }
    }

    [Fact]
    public void The_dashes_of_an_axis_go_on_from_cell_to_cell()
    {
        // The dashes begin at 0.48 pt and whole periods of 3.84 from the top of the paper, whatever the
        // rows are: over two cells that meet at 162, the ink is the same as over one.
        HashSet<int> one = Ink(144, 40);
        HashSet<int> two = [.. Ink(144, 18), .. Ink(162, 22)];
        one.Except(two).Concat(two.Except(one)).Count().ShouldBeLessThan(6);

        // The dash of the period that begins at 153.6 pt runs from 154.08 to 156.96.
        one.ShouldContain(15_420);
        one.ShouldContain(15_680);
        one.ShouldNotContain(15_400);
        one.ShouldNotContain(15_710);
    }

    /// <summary>The hundredths of a point down the page at which an axis over a cell has ink.</summary>
    private static HashSet<int> Ink(double top, double height)
    {
        HashSet<int> ink = [];
        foreach (IrLineOp line in CfCellPaint.DataBar(new IrRect(72, top, 60, height), Plan(Spec, 0)).OfType<IrLineOp>())
        {
            for (int at = (int)Math.Ceiling(line.Y1 * 100); at < line.Y2 * 100; at++)
            {
                if (line.Dash is null || ((at / 100d) - line.Y1) % 3.84 < 2.88)
                {
                    ink.Add(at);
                }
            }
        }

        return ink;
    }

    private static CfDataBarPlan Plan(DataBarSpec spec, double value) => new(CfTestRules.DataBar(spec), spec, value, -100, 100);
}
