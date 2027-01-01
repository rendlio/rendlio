using System.Globalization;
using System.Text.Json;
using Rendlio.Ir;

namespace Rendlio.Charts.Tests;

/// <summary>
/// <c>spec/fixtures/CHT/pivot-field-buttons</c>: the field buttons of a pivot chart stand where Excel's own PDF export of
/// the same workbook has them, as wide as there and with the same texts, and there are none that Excel does not draw
/// (FS-05 §4.10). Its legend has all the names that it has there.
/// </summary>
public sealed class PivotButtonsFixtureTests
{
    private const string Fixture = "CHT/pivot-field-buttons";

    /// <summary>
    /// How far a box may be from Excel's, in points: over a legend it begins where the legend does, and that is as wide as
    /// its widest text.
    /// </summary>
    private const double Near = 2.25;

    /// <summary>
    /// Excel writes both levels of the category names into the legend of this one, and this engine the inner one: only where
    /// its buttons end is alike.
    /// </summary>
    private const string TwoLevels = "PieTwo";

    /// <summary>
    /// Under the legend of this one, which has not room for all of its names, Excel leaves the height of one more row free,
    /// and this engine does not: its buttons stand that much lower.
    /// </summary>
    private const string RowFree = "LegendTwo";

    /// <summary>The height of a row of names in points.</summary>
    private const double NamesPt = 17.0;

    private static readonly Dictionary<string, Chart> Excels = ReadExcels();

    private static readonly Lazy<Dictionary<string, Chart>> Ours = new(
        static () =>
        {
            DocumentIr document = ChartConversionRun.Convert(Fixture).Document;
            return document.Pages.Where(static page => ChartOf(page.Ops) is not null).ToDictionary(
                static page => page.Ops.OfType<IrTextOp>().First().Unicode.Trim(),
                page => new Chart(ButtonsOf(page.Ops, document.Fonts), LegendOf(page.Ops)));
        });

    /// <summary>The sheets of the workbook, each with one pivot chart.</summary>
    public static TheoryData<string> Sheets => [.. Excels.Keys];

    /// <summary>Those whose legend is too high for what the buttons leave of the chart, and not for the chart.</summary>
    public static TheoryData<string> Legends => [.. Excels.Where(static chart => chart.Value.Legend.Length > 0).Select(static chart => chart.Key)];

    [Theory]
    [MemberData(nameof(Sheets))]
    public void Every_button_is_the_one_that_Excel_draws_there(string sheet)
    {
        Button[] ours = Ours.Value[sheet].Buttons;
        Button[] excels = Excels[sheet].Buttons;

        ours.Select(static button => (button.Name, button.Rgb, button.Bold))
            .ShouldBe(excels.Select(static button => (button.Name, button.Rgb, button.Bold)));
        foreach ((Button our, Button excel) in ours.Zip(excels))
        {
            string which = $"{sheet}, {our.Name}: ours {our}, Excel's {excel}";
            (our.X + our.Width).ShouldBe(excel.X + excel.Width, Near, which);
            double lower = sheet == RowFree && our.Name is "Kind" or "Ship" or "Values" ? NamesPt : 0.0;
            our.Y.ShouldBe(excel.Y + lower, 1.5, which);
            if (sheet != TwoLevels)
            {
                our.X.ShouldBe(excel.X, Near, which);
            }

            our.Height.ShouldBe(excel.Height, 0.1, which);
            our.SizePt.ShouldBe(excel.SizePt, 0.5, which);
        }
    }

    [Theory]
    [MemberData(nameof(Legends))]
    public void The_rows_of_buttons_take_no_name_from_the_legend(string sheet) => Ours.Value[sheet].Legend.ShouldBe(Excels[sheet].Legend);

    /// <summary>The background of a page's chart.</summary>
    private static IrFillRectOp? ChartOf(IReadOnlyList<IrOp> ops) =>
        ops.OfType<IrFillRectOp>().FirstOrDefault(static fill => fill.Rect is { X: > 0.0 and < 65.0, W: > 140.0 and < 560.0, H: > 90.0 });

    /// <summary>The buttons of a page of ours, from the corner of its chart: row by row, each from left to right.</summary>
    private static Button[] ButtonsOf(IReadOnlyList<IrOp> ops, IReadOnlyList<IrFont> fonts)
    {
        IrRect chart = ChartOf(ops)!.Rect;
        var buttons = new List<Button>();
        for (int at = 0; at < ops.Count - 1; at++)
        {
            if (ops[at] is IrFillRectOp { Rgba: 0xFFFFFFFF, Rect.H: > 13.0 and < 15.0 } fill && ops[at + 1] is IrStrokePathOp)
            {
                IrTextOp text = ops[at + 2].ShouldBeOfType<IrTextOp>();
                buttons.Add(new Button(
                    fill.Rect.X - chart.X,
                    fill.Rect.Y - chart.Y,
                    fill.Rect.W,
                    fill.Rect.H,
                    text.Unicode.Trim(),
                    (int)(text.Rgba >> 8),
                    fonts[text.FontId].Weight >= 600,
                    text.SizePt));
            }
        }

        return [.. buttons.OrderBy(static button => Math.Round(button.Y)).ThenBy(static button => button.X)];
    }

    /// <summary>The names in a page's legend, by the alphabet: no other text of the workbook has the names of two fields in it.</summary>
    private static string[] LegendOf(IReadOnlyList<IrOp> ops) =>
        [.. ops.OfType<IrTextOp>().Select(static text => text.Unicode.Trim()).Where(static text => text.Contains(" - ", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)];

    private static Dictionary<string, Chart> ReadExcels()
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.FixtureFile(Fixture, "excel.json")));
        return answers.RootElement.GetProperty("pages").EnumerateArray().ToDictionary(
            static page => page.GetProperty("sheet").GetString()!,
            static page => new Chart(
                [.. page.GetProperty("buttons").EnumerateArray().Select(static button => new Button(
                    button[0].GetDouble(),
                    button[1].GetDouble(),
                    button[2].GetDouble(),
                    button[3].GetDouble(),
                    button[4].GetString()!,
                    int.Parse(button[5].GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                    button[6].GetInt32() == 1,
                    button[7].GetDouble()))],
                page.TryGetProperty("legend", out JsonElement legend)
                    ? [.. legend.EnumerateArray().Select(static name => name.GetString()!)]
                    : []));
    }

    /// <summary>What is asked of one chart: its buttons, and on a sheet that asks for them the names in its legend.</summary>
    private sealed record Chart(Button[] Buttons, string[] Legend);

    /// <summary>One button, in points from the corner of its chart, with the look of its name.</summary>
    private sealed record Button(double X, double Y, double Width, double Height, string Name, int Rgb, bool Bold, double SizePt);
}
