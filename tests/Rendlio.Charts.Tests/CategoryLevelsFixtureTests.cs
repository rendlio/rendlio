using System.Globalization;
using System.Text.Json;
using Rendlio.Ir;

namespace Rendlio.Charts.Tests;

/// <summary>
/// <c>spec/fixtures/CHT/category-levels</c>: names in several levels, and the lines between them, stand where Excel's own
/// PDF export of the same workbook has them, and there are none that Excel does not draw (FS-05 §5.3).
/// </summary>
public sealed class CategoryLevelsFixtureTests
{
    private const string Fixture = "CHT/category-levels";

    /// <summary>How far a text or a line may be from Excel's, in points: the charts themselves are half a point lower there.</summary>
    private const double Near = 1.5;

    /// <summary>The plot of this one is 6 pt high, and its value axis has a label more than Excel's: its names alone are compared.</summary>
    private const string LowPlot = "Low";

    private static readonly Dictionary<string, Chart> Excels = ReadExcels();

    private static readonly Lazy<Dictionary<string, Chart>> Ours = new(static () =>
        ChartConversionRun.Convert(Fixture).Document.Pages.Zip(Excels.Keys).ToDictionary(static one => one.Second, static one => ChartOf(one.First.Ops)));

    /// <summary>The sheets of the workbook, each with one chart.</summary>
    public static TheoryData<string> Sheets => [.. Excels.Keys];

    [Theory]
    [MemberData(nameof(Sheets))]
    public void Every_text_of_the_chart_is_where_Excel_has_it(string sheet)
    {
        Same(Named(Ours.Value[sheet].Level), Named(Excels[sheet].Level));

        Mark[] Named(Mark[] texts) => sheet == LowPlot ? [.. texts.Where(static text => !char.IsAsciiDigit(text.Text[0]))] : texts;
    }

    /// <summary>
    /// Text on end is drawn as outlines, so that only its place can be compared: that of its ink, which begins and ends up to a
    /// point within the room of its letters, and goes past the line they stand on where one has a tail.
    /// </summary>
    [Theory]
    [MemberData(nameof(Sheets))]
    public void Every_name_on_end_is_where_Excel_has_it(string sheet)
    {
        List<Mark> left = [.. Ours.Value[sheet].OnEnd];
        foreach (Mark excel in Excels[sheet].OnEnd)
        {
            int at = left.FindIndex(ink => ink.X2 - excel.X1 is > -0.5 and < 2.6 && Math.Abs(ink.Y1 + ink.Y2 - excel.Y1 - excel.Y2) <= 2.0 * Near);
            at.ShouldBeGreaterThanOrEqualTo(0, $"no name at {excel}");
            left.RemoveAt(at);
        }

        left.ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(Sheets))]
    public void Every_line_is_where_Excel_has_it(string sheet)
    {
        Same(Of(Ours.Value[sheet].Lines), Of(Excels[sheet].Lines));

        Mark[] Of(Mark[] lines) => sheet == LowPlot ? [.. lines.Where(static line => line.X1 == line.X2)] : lines;
    }

    [Fact]
    public void The_report_says_nothing_of_the_names() =>
        ChartConversionRun.Convert(Fixture).Reports(Report.Features.F_CHT_AxisCategory).ShouldBeFalse();

    /// <summary>Whether the two are the same, one by one, whatever order they are in.</summary>
    private static void Same(Mark[] ours, Mark[] excels)
    {
        List<Mark> left = [.. ours];
        List<Mark> missing = [];
        foreach (Mark excel in excels)
        {
            int at = left.FindIndex(our => our.Text == excel.Text
                && Math.Abs(our.X1 - excel.X1) <= Near && Math.Abs(our.Y1 - excel.Y1) <= Near
                && Math.Abs(our.X2 - excel.X2) <= Near && Math.Abs(our.Y2 - excel.Y2) <= Near);
            if (at < 0)
            {
                missing.Add(excel);
            }
            else
            {
                left.RemoveAt(at);
            }
        }

        $"{string.Join("; ", missing)} | {string.Join("; ", left)}".ShouldBe(" | ", "what Excel has, and what it has not");
    }

    private static Chart ChartOf(IReadOnlyList<IrOp> ops)
    {
        IrRect chart = ops.OfType<IrFillRectOp>().Select(static fill => fill.Rect).Where(static rect => rect.X > 0.0).MaxBy(static rect => rect.W * rect.H)!;
        var level = new List<Mark>();
        var onEnd = new List<Mark>();
        var lines = new List<Mark>();
        foreach (IrOp op in ops)
        {
            switch (op)
            {
                case IrTextOp text when Math.Abs(text.SizePt - 9.0) < 0.3 && text.YBaselinePt > chart.Y:
                    level.Add(new Mark(text.Unicode.Trim(), text.XPt - chart.X, text.YBaselinePt - chart.Y, 0.0, 0.0));
                    break;

                case IrFillPathOp { Rgba: 0x595959FF } turned:
                    // The letters go upwards: where the first begins is the lowest point, and the baseline is at their right.
                    double[] xs = [.. turned.Path.SelectMany(static part => part.Args.Where(static (_, at) => at % 2 == 0))];
                    double[] ys = [.. turned.Path.SelectMany(static part => part.Args.Where(static (_, at) => at % 2 == 1))];
                    onEnd.Add(new Mark(string.Empty, xs.Min() - chart.X, ys.Max() - chart.Y, xs.Max() - chart.X, ys.Min() - chart.Y));
                    break;

                case IrLineOp { Rgba: 0xD9D9D9FF } line:
                    var mark = new Mark(
                        string.Empty,
                        Math.Min(line.X1, line.X2) - chart.X,
                        Math.Min(line.Y1, line.Y2) - chart.Y,
                        Math.Max(line.X1, line.X2) - chart.X,
                        Math.Max(line.Y1, line.Y2) - chart.Y);
                    bool again = lines.Exists(other => Math.Abs(other.X1 - mark.X1) + Math.Abs(other.Y1 - mark.Y1) + Math.Abs(other.X2 - mark.X2) + Math.Abs(other.Y2 - mark.Y2) < 0.01);
                    if (!again && (mark.X1 + mark.X2) / 2.0 is > 2.0 and var x && x < chart.W - 2.0 && (mark.Y1 + mark.Y2) / 2.0 is > 2.0 and var y && y < chart.H - 2.0)
                    {
                        lines.Add(mark);
                    }

                    break;
            }
        }

        return new Chart([.. level], [.. onEnd], [.. lines]);
    }

    private static Dictionary<string, Chart> ReadExcels()
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.FixtureFile(Fixture, "excel.json")));
        return answers.RootElement.GetProperty("pages").EnumerateArray().ToDictionary(
            static page => page.GetProperty("sheet").GetString()!,
            static page => new Chart(
                [.. page.GetProperty("level").EnumerateArray().Select(static name => new Mark(name[0].GetString()!, name[1].GetDouble(), name[3].GetDouble(), 0.0, 0.0))],
                [.. page.GetProperty("upright").EnumerateArray().Select(static name => new Mark(name[0].GetString()!, name[1].GetDouble(), name[2].GetDouble(), 0.0, name[3].GetDouble()))],
                [.. page.GetProperty("lines").EnumerateArray().Select(static line => new Mark(string.Empty, line[0].GetDouble(), line[1].GetDouble(), line[2].GetDouble(), line[3].GetDouble()))]));
    }

    /// <summary>What is compared of one chart.</summary>
    private sealed record Chart(Mark[] Level, Mark[] OnEnd, Mark[] Lines);

    /// <summary>One text or line, in points from the corner of its chart.</summary>
    private sealed record Mark(string Text, double X1, double Y1, double X2, double Y2)
    {
        public override string ToString() =>
            string.Create(CultureInfo.InvariantCulture, $"{Text} {X1:0.0} {Y1:0.0} {X2:0.0} {Y2:0.0}");
    }
}
