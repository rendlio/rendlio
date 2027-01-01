using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Charts.Tests;

/// <summary>
/// The negative bars that <c>c:invertIfNegative</c> turns (FS-05 §3.1, §7.1): which of them, and what edge they have.
/// Test workbook: <c>CHT/rich-fills</c>, third page.
/// </summary>
public sealed partial class ChartRendererTests
{
    /// <summary>
    /// A point with a <c>c:dPt</c> says for itself whether it is turned, whatever its series says and whatever else
    /// the element states; one that leaves it out goes by the program that saved the workbook (measured).
    /// </summary>
    [Theory]
    [InlineData(true, null, false, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, null, false, true)]
    [InlineData(false, true, false, true)]
    [InlineData(null, false, false, false)]
    [InlineData(true, null, true, false)]
    [InlineData(false, true, true, true)]
    [InlineData(null, null, true, false)]
    public void A_point_says_for_itself_whether_it_is_turned(bool? series, bool? point, bool excel2007, bool turned)
    {
        foreach (FillStyle? fill in (FillStyle?[])[null, Solid(FillGold), Banded(Down, RedGoldBlue)])
        {
            DataPoint own = new(0, fill, null, null, null) { InvertIfNegative = point };
            ChartSpace chart = OneBar(Solid(FillRed), -10.0, invert: false);
            ChartPlot plot = chart.PlotArea.Plots[0];
            chart = chart with
            {
                LastEditedByExcel2007 = excel2007,
                PlotArea = chart.PlotArea with
                {
                    Plots = [plot with { Series = [plot.Series[0] with { InvertIfNegative = series, Points = [own] }] }],
                },
            };

            using var one = new ChartRendererTests();
            IrRect bar = one.Bar(Solid(FillRed), -10.0).Bar;
            Rgba foot = At(one.Paint(chart), bar, 0.5, 0.01);
            if (fill is { Kind: FillKind.Gradient })
            {
                foot.ShouldBeNear(turned ? FillBlue : FillRed, 10);
            }
            else
            {
                foot.ShouldBe(turned ? Rgba.White : fill is null ? FillRed : FillGold);
            }
        }
    }

    /// <summary>
    /// A hollow bar is never without an edge: the outline it states, and the theme's dk1 where that has no colour or
    /// is none, at the width that is stated or 0.75 pt, whatever the theme's first line is (measured).
    /// </summary>
    /// <param name="line">What the file states: nothing, a width alone, <c>a:noFill</c>, or a colour.</param>
    /// <param name="width">The width it states.</param>
    /// <param name="drawn">The width that is drawn.</param>
    [Theory]
    [InlineData("nothing", null, 0.75)]
    [InlineData("width", 3.0, 3.0)]
    [InlineData("none", null, 0.75)]
    [InlineData("none", 3.0, 3.0)]
    [InlineData("colour", 3.0, 3.0)]
    [InlineData("colour", null, 0.75)]
    public void A_hollow_bar_has_an_edge_whatever_it_states(string line, double? width, double drawn)
    {
        LineStyle? stated = line switch
        {
            "nothing" => null,
            "width" => new LineStyle(null, width, false, false, false) { FillUnstated = true },
            "none" => new LineStyle(null, width, true, false, false),
            _ => new LineStyle(FillGold, width, false, false, false),
        };

        // The theme of 2023, whose first line is 1 pt, with a green dk1.
        ResolvedTheme excel = ChartDefaults.ExcelTheme;
        var theme = new ResolvedTheme([FillGreen, .. excel.Slots.Skip(1)], excel.MajorLatinTypeface, excel.MinorLatinTypeface, excel.FormatScheme);

        // Stated by the series, and by a point of its own against the series.
        ChartSpace chart = OneBar(Solid(FillRed), -10.0, invert: true);
        ChartPlot plot = chart.PlotArea.Plots[0];
        var other = new LineStyle(FillBlue, 5.0, false, false, false);
        foreach (ChartSeries one in (ChartSeries[])
            [
                plot.Series[0] with { Line = stated },
                plot.Series[0] with { Line = stated, Points = [new DataPoint(0, Solid(FillRed), null, null, null)] },
                plot.Series[0] with { Line = stated is null ? null : other, Points = [new DataPoint(0, null, stated, null, null)] },
            ])
        {
            using var each = new ChartRendererTests();
            IrStrokePathOp edge = ChartRenderer.Plan(
                    chart with { PlotArea = chart.PlotArea with { Plots = [plot with { Series = [one] }] } },
                    new IrRect(10.0, 20.0, 360.0, 240.0),
                    each.Context() with { Theme = theme },
                    ReportLocation.ForObject("Sheet1", "Chart 1"))
                .ShouldNotBeNull()
                .Paint(new ChartFrameTransform(0.0, 0.0, 1.0), new IrRect(0.0, 0.0, 400.0, 300.0))
                .OfType<IrStrokePathOp>()
                .Single(static op => op.Rgba == FillGreen.Value || op.Rgba == FillGold.Value || op.Rgba == FillBlue.Value);

            edge.Rgba.ShouldBe(line == "colour" ? FillGold.Value : FillGreen.Value);
            edge.WidthPt.ShouldBe(drawn);
        }
    }

    /// <summary>A bar without a fill stays without one under nought, and keeps the outline it states.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_bar_without_a_fill_is_not_hollow_but_nothing(bool outlined)
    {
        LineStyle? line = outlined ? new LineStyle(FillGold, 3.0, false, false, false) : null;
        ChartSpace chart = OneBar(new FillStyle(FillKind.None, null, null, false, false), -10.0, invert: true);
        ChartPlot plot = chart.PlotArea.Plots[0];
        IReadOnlyList<IrOp> ops = Paint(chart with
        {
            PlotArea = chart.PlotArea with { Plots = [plot with { Series = [plot.Series[0] with { Line = line }] }] },
        });

        using var other = new ChartRendererTests();
        IrRect bar = other.Bar(Solid(FillRed), -10.0).Bar;
        ops.OfType<IrFillRectOp>().ShouldNotContain(op => op.Rect == bar);
        ops.OfType<IrStrokePathOp>().Count(static op => op.Rgba == FillGold.Value).ShouldBe(outlined ? 1 : 0);
        ops.OfType<IrStrokePathOp>().ShouldNotContain(static op => op.Rgba == Rgba.Black.Value);
    }

    /// <summary>A gradient, a pattern and a picture that are turned have the outline they state, and none that they do not.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_turned_fill_keeps_its_outline(bool outlined)
    {
        LineStyle? line = outlined ? new LineStyle(FillGreen, 3.0, false, false, false) : null;
        foreach (FillStyle fill in (FillStyle[])[Banded(Down, RedGoldBlue), Hatched("cross", FillRed, FillGold), Pictured()])
        {
            using var one = new ChartRendererTests();
            ChartSpace chart = OneBar(fill, -10.0, invert: true);
            ChartPlot plot = chart.PlotArea.Plots[0];
            IrStrokePathOp[] edges =
            [
                .. one.PaintWithPictures(chart with
                {
                    PlotArea = chart.PlotArea with { Plots = [plot with { Series = [plot.Series[0] with { Line = line }] }] },
                }).OfType<IrStrokePathOp>().Where(static op => op.Rgba == FillGreen.Value || op.Rgba == Rgba.Black.Value),
            ];

            edges.Select(static op => op.WidthPt).ShouldBe(outlined ? [3.0] : []);
        }
    }

    /// <summary>
    /// Excel lays a picture that a crop adds room to otherwise than we do where there is more than one of it, which is
    /// said; a crop that cuts is exact, and so is one that adds room to a picture that is stretched.
    /// </summary>
    [Theory]
    [InlineData("stretch", -10_000, false)]
    [InlineData("stack", -10_000, true)]
    [InlineData("tile", -10_000, true)]
    [InlineData("stack", 10_000, false)]
    [InlineData("tile", 10_000, false)]
    public void Repeated_pictures_with_added_room_are_reported(string how, int side, bool reported)
    {
        foreach (PictureCrop crop in (PictureCrop[])[new(side, 0, 0, 0), new(0, side, 0, 0), new(0, 0, side, 0), new(0, 0, 0, side)])
        {
            using var one = new ChartRendererTests();
            (IReadOnlyList<IrOp> ops, _) = one.Bar(Pictured(picture => picture with
            {
                Crop = crop,
                Format = how == "stack" ? how : null,
                Tile = how == "tile" ? new ChartPictureTile(0.0, 0.0, 1.0, 1.0, null) : null,
            }));

            Placed(ops).ShouldNotBeEmpty();
            one.Report().Warnings.Any(static warning => warning.Code == ChartWarnings.FillApproximatedAsSolid).ShouldBe(reported);
        }
    }
}
