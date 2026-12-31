using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// <c>LAY/grouped-chart</c> and <c>LAY/slicer-flagged</c> through a conversion: a chart that is a member of a
/// group (FS-19 §9.3), and a slicer, whose own text box in the file is never drawn (FS-03 §14). And
/// <c>CHT/chartex</c>, whose charts are of the newer kinds and have such a text box too (FS-05 §1).
/// </summary>
public sealed class GroupedChartConversionTests
{
    /// <summary>A chart's own background, and the box beside it.</summary>
    private const uint Chart = 0xE0F0_FFFFu;

    private const uint Box = 0x00A0_00FFu;

    /// <summary>The columns of every chart: 1, 2 and 3 high.</summary>
    private const uint Column = 0xC000_00FFu;

    /// <summary>
    /// Every chart stands where Excel's PDF has it, in points on the page: in the box its group maps it to,
    /// with its own width and height, and with its columns rising from left to right whatever turns or
    /// mirrors the group.
    /// </summary>
    [Fact]
    public void A_chart_in_a_group_stands_where_Excel_has_it_and_is_never_turned()
    {
        using ConversionRunResult run = Convert("LAY/grouped-chart", out DocumentIr ir);
        IReadOnlyList<IrOp> page = ir.Pages.ShouldHaveSingleItem().Ops;

        // Stretched, Quarter turn, Mirrored, Own turn.
        (double, double, double, double)[] charts = [.. Filled(page, Chart)];
        charts.ShouldBe([(56, 66, 221, 166), (316, 46, 426, 146), (96, 236, 206, 336), (296, 236, 406, 336)]);
        Filled(page, Box).ShouldBe([(236, 66, 281, 166), (321, 161, 421, 191), (56, 236, 86, 336), (416, 236, 446, 336)]);

        (double Left, double Top, double Right, double Bottom)[] columns = [.. Filled(page, Column)];
        columns.Length.ShouldBe(12);
        foreach ((double left, double top, double right, double bottom) in charts)
        {
            double[] tops =
            [
                .. columns
                    .Where(one => one.Left > left && one.Right < right && one.Top > top && one.Bottom < bottom)
                    .OrderBy(static one => one.Left)
                    .Select(static one => one.Top),
            ];

            tops.Length.ShouldBe(3);
            tops.ShouldBeInOrder(SortDirection.Descending);
        }

        run.Outcome.ExitCode.ShouldBeLessThan(2);
        run.Report.Warnings.ShouldNotContain(static warning => warning.Code == "W4021");
    }

    /// <summary>
    /// Nothing is drawn in a slicer's place, and the report names it by the choice's own frame. The sentence
    /// that the file holds for programs that know no slicer is on no page.
    /// </summary>
    [Fact]
    public void A_slicer_is_named_and_the_sentence_beside_it_is_not_printed()
    {
        using ConversionRunResult run = Convert("LAY/slicer-flagged", out DocumentIr ir);

        string printed = string.Concat(ir.Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>().Select(static op => op.Unicode));
        printed.ShouldContain("North");
        printed.ShouldNotContain("This shape");

        FeatureEntry slicer = run.Report.Features.Single(static entry => entry.Id == Features.F_LAY_Slicer);
        slicer.Status.ShouldBe(FeatureStatus.Unsupported);
        slicer.Count.ShouldBe(1);
        ReportLocation where = slicer.Locations.ShouldHaveSingleItem();
        (where.Sheet, where.Ref, where.ObjectId).ShouldBe(("Sales", "E2", "Region"));

        run.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Shape || entry.Id == Features.F_LAY_Textbox);
        run.Outcome.ExitCode.ShouldBe(2);
    }

    /// <summary>
    /// A treemap and a sunburst that Excel saved are two charts in the report and nothing else: no frame that
    /// is no chart, and no shape. The sentence that the file holds in their place is on no page.
    /// </summary>
    [Fact]
    public void A_newer_kind_of_chart_is_reported_once_and_as_a_chart()
    {
        using ConversionRunResult run = Convert("CHT/chartex", out DocumentIr ir);

        FeatureEntry chart = run.Report.Features.Single(static entry => entry.Status == FeatureStatus.Unsupported);
        (chart.Id, chart.Count).ShouldBe((Features.F_CHT_Other, 2));
        run.Report.Features.ShouldNotContain(static entry => entry.Id == Features.F_LAY_Shape || entry.Id == Features.F_LAY_Textbox);
        run.Outcome.ExitCode.ShouldBe(2);

        string printed = string.Concat(ir.Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>().Select(static op => op.Unicode));
        printed.ShouldNotBeEmpty();
        printed.ShouldNotContain("This chart");
    }

    private static ConversionRunResult Convert(string fixture, out DocumentIr ir)
    {
        ConversionRunResult run = ConversionRun.Run(emitIr: true, path: Path.Combine(RepoPaths.Fixture(fixture), "input.xlsx"));
        ir = IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName)));
        return run;
    }

    /// <summary>The boxes filled in one colour, in the order they are painted, to a whole point.</summary>
    private static IEnumerable<(double Left, double Top, double Right, double Bottom)> Filled(IEnumerable<IrOp> ops, uint rgba)
    {
        foreach (IrOp op in ops)
        {
            IrRect? box = op switch
            {
                IrFillRectOp rect when rect.Rgba == rgba => rect.Rect,
                IrFillPathOp path when path.Rgba == rgba => Bounds(path.Path),
                _ => null,
            };

            if (box is IrRect found)
            {
                yield return (Math.Round(found.X), Math.Round(found.Y), Math.Round(found.X + found.W), Math.Round(found.Y + found.H));
            }
        }
    }

    private static IrRect Bounds(IEnumerable<IrPathSeg> path)
    {
        (double X, double Y)[] points =
        [
            .. path.SelectMany(static segment => Enumerable.Range(0, segment.Args.Length / 2)
                .Select(at => (segment.Args[at * 2], segment.Args[(at * 2) + 1]))),
        ];

        double left = points.Min(static point => point.X);
        double top = points.Min(static point => point.Y);
        return new IrRect(left, top, points.Max(static point => point.X) - left, points.Max(static point => point.Y) - top);
    }
}
