using System.Globalization;
using Rendlio.Charts;
using Rendlio.Engine;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Recalc.Native.Tests;

/// <summary>
/// <c>spec/fixtures/REC/calculated-page</c>: a report whose program saved no results and does not say so, converted as
/// anybody converts it, and what it looks like then compared with Excel.
/// </summary>
/// <remarks>
/// <c>expected.tsv</c> is read off Excel by <c>tools/oracle-probe/fs11-calculated-page.ps1</c>: how high each row of the
/// first sheet and of the last one is, what each shape of the second and each chart of the fourth shows, with its labels,
/// and how far the last three print.
/// </remarks>
public sealed class CalculatedPageTests
{
    /// <summary>What two heights may differ by: Excel says them in pixels of the display, a page has the printer's.</summary>
    private const double RoundingPt = 1;

    private static string Input { get; } = Path.Combine(NativeShim.RepoRoot, "spec/fixtures/REC/calculated-page/input.xlsx");

    /// <summary>
    /// The rows are fitted to what the file holds, before anything is calculated (FS-03 §3.2). Each row has its name at
    /// its top, so what lies between two names is a height.
    /// </summary>
    [Fact]
    public void Every_row_is_as_high_as_in_Excel()
    {
        (CompatibilityReport report, DocumentIr ir) = Convert();
        string[] names = [.. Load().Workbook.Sheets[0].Rows.Select(static row => TextOf(row.Cells.Single(static cell => cell.Ref.Col1 == 1)))];
        var tops = ir.Pages[0].Ops.OfType<IrTextOp>().GroupBy(static op => op.Unicode)
            .ToDictionary(static same => same.Key, static same => same.MinBy(static op => op.XPt)!.YBaselinePt);

        double[] ours = [.. names.Zip(names.Skip(1), (one, next) => tops[next] - tops[one])];

        double[] excel = [.. Expected("row").Select(static height => double.Parse(height, CultureInfo.InvariantCulture))];
        excel.Length.ShouldBe(names.Length);
        string[] wrong =
        [
            .. ours.Select((height, at) => (Height: height, At: at)).Where(row => Math.Abs(row.Height - excel[row.At]) > RoundingPt)
                .Select(row => $"{names[row.At]}: Excel {excel[row.At]}, ours {row.Height}"),
        ];
        wrong.ShouldBeEmpty();

        // Nobody asked for it, and no formula is in the way.
        report.Formulas.RecalcMode.ShouldBe(RecalcMode.StrictV1);
        report.Warnings.Where(static one => one.Code.StartsWith("W6", StringComparison.Ordinal))
            .ShouldHaveSingleItem().Severity.ShouldBe(WarningSeverity.Info);
    }

    /// <summary>A shape that is linked to a cell shows what the cell shows, or what it was saved with (FS-19 §7.3).</summary>
    [Fact]
    public void Every_shape_shows_what_it_shows_in_Excel()
    {
        string[] ours =
        [
            .. Load().Workbook.Sheets[1].Drawings
                .Select(static frame => frame.Content is GroupContent group ? group.Members[0].Content : frame.Content)
                .Select(static content => string.Join("\\n", ((ShapeContent)content!).Text!.Paragraphs.Select(static paragraph =>
                    string.Concat(paragraph.Runs.Select(static run => run switch
                    {
                        TextRun.Text text => text.Characters,
                        TextRun.Field field => field.Characters,
                        _ => "\n",
                    })).Replace("\n", "\\n", StringComparison.Ordinal)))),
        ];

        ours.ShouldBe(Expected("shape"));
    }

    /// <summary>A chart shows the cells its references lead to, by whatever name, or what it was saved with (FS-11 §3.6).</summary>
    [Fact]
    public void Every_chart_shows_what_it_shows_in_Excel()
    {
        IReadOnlyDictionary<string, ChartSpace> charts = Load().Charts;

        string[] ours =
        [
            .. Enumerable.Range(1, charts.Count).Select(number => charts[$"xl/charts/chart{number}.xml"]).Select(static chart =>
            {
                ChartSeries series = chart.PlotArea.Plots[0].Series[0];
                int count = series.Values!.PtCount!.Value;
                string[] names = series.Categories is { } categories
                    ? [.. categories.Points.Select(static point => point.Text!)]
                    : [.. Enumerable.Range(1, count).Select(static number => number.ToString(CultureInfo.InvariantCulture))];
                string values = string.Join('|', series.Values.Points.Select(static point => point.Number!.Value.ToString(CultureInfo.InvariantCulture)));
                return $"{values}\t{string.Join('|', names)}\t{series.Name ?? "Series1"}\t{chart.Title!.Runs![0].Text}";
            }),
        ];

        ours.ShouldBe(Expected("chart"));
    }

    /// <summary>A label that takes its text from cells shows what they show now (FS-05 §4.8, FS-11 §3.6).</summary>
    [Fact]
    public void Every_label_shows_what_it_shows_in_Excel()
    {
        string[] ours =
        [
            .. Load().Charts.OrderBy(static part => part.Key.Length).ThenBy(static part => part.Key, StringComparer.Ordinal)
                .Select(static part => part.Value.PlotArea.Plots[0].Series[0]).Where(static series => series.Labels is not null)
                .Select(static series => string.Join('|', Enumerable.Range(0, series.Values!.PtCount!.Value).Select(at => LabelOf(series, at)))),
        ];

        ours.ShouldBe(Expected("label"));

        static string LabelOf(ChartSeries series, int at) =>
            series.LabelRange is { } list ? list.Points.Single(point => point.Idx == at).Text!
            : series.Labels!.Points.FirstOrDefault(point => point.Idx == at)?.Labels is not { } own
                ? series.Values!.Points[at].Number!.Value.ToString(CultureInfo.InvariantCulture)
            : own.Link is { } cells ? TextsOf(cells)
            : string.Concat(own.Runs!.Select(static run => run.Cells is { } cell ? TextsOf(cell) : run.Text));

        static string TextsOf(DataRef cells) => string.Join(' ', cells.Points.Select(static point => point.Text));
    }

    /// <summary>The rows that Excel's window shows are fitted before the calculation, and those below it afterwards (FS-03 §3.2).</summary>
    [Fact]
    public void Every_row_of_a_list_longer_than_the_window_is_as_high_as_in_Excel()
    {
        (_, DocumentIr ir) = Convert();
        double[] excel = [.. Expected("list").Select(static height => double.Parse(height, CultureInfo.InvariantCulture))];
        excel.Distinct().Count().ShouldBe(2);

        int asked = 0;
        foreach (IrPage page in ir.Pages)
        {
            var tops = page.Ops.OfType<IrTextOp>().Where(static op => op.Unicode.StartsWith("entry ", StringComparison.Ordinal))
                .ToDictionary(static op => int.Parse(op.Unicode["entry ".Length..], CultureInfo.InvariantCulture), static op => op.YBaselinePt);
            foreach ((int row, double top) in tops)
            {
                if (tops.TryGetValue(row + 1, out double next))
                {
                    (next - top).ShouldBe(excel[row - 1], RoundingPt, $"entry {row}");
                    asked++;
                }
            }
        }

        asked.ShouldBeGreaterThan(excel.Length - 3, "a page break hides the height of the row above it");
    }

    /// <summary>A print area that is a formula goes as far as the calculated cells say (FS-01 §4.6).</summary>
    [Fact]
    public void Every_print_area_ends_where_it_ends_in_Excel() =>
        Load().Workbook.DefinedNames.Where(static name => name.Name == DefinedName.PrintArea)
            .Select(static name => name.Areas.ShouldHaveSingleItem().Range)
            .Select(static range => $"{range.From.ToA1()}:{range.To.ToA1()}")
            .ShouldBe(Expected("area"));

    private static string[] Expected(string kind) =>
    [
        .. File.ReadLines(Path.Combine(Path.GetDirectoryName(Input)!, "expected.tsv"))
            .Select(static line => line.Split('\t'))
            .Where(parts => parts[0] == kind)
            .Select(static parts => string.Join('\t', parts.Skip(2))),
    ];

    private static string TextOf(Cell cell) => string.Concat(((CellValue.Text)cell.Value).Value.Runs.Select(static run => run.Text));

    private static LoadedWorkbook Load()
    {
        NativeShim.Require();
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        using var package = GuardedPackage.Open(Input, governor);
        return WorkbookLoading.Load(
            package,
            governor,
            new ReportBuilder(EngineWarnings.Messages),
            calculation: new WorkbookCalculationRequest(RecalcMode.Auto, NativeShim.ReferenceDate));
    }

    private static (CompatibilityReport Report, DocumentIr Ir) Convert()
    {
        NativeShim.Require();
        string ir = Path.Combine(Path.GetTempPath(), $"calculated-page-{Guid.NewGuid():N}.json");
        try
        {
            using var document = new MemoryStream();
            ConversionOutcome outcome = ConversionEngine.Convert(
                new ConversionRequest
                {
                    Input = new InputInfo(new string('0', 64), new FileInfo(Input).Length, "input.xlsx"),
                    Mode = ReportMode.Convert,
                    Options = new ConvertOptions { Deterministic = true, ReferenceDate = NativeShim.ReferenceDate },
                },
                WorkbookConversion.ForFile(Input, ConversionDestination.ToStream(document, ir)),
                static _ => { });
            outcome.Failure.ShouldBeNull();
            return (outcome.Report, IrJson.ReadUtf8(File.ReadAllBytes(ir)));
        }
        finally
        {
            File.Delete(ir);
        }
    }
}
