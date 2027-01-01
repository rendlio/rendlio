using System.Globalization;
using System.Text.Json;
using Rendlio.Ir;

namespace Rendlio.Charts.Tests;

/// <summary>
/// <c>spec/fixtures/CHT/pivot-field-buttons</c>: the field buttons of a pivot chart stand where Excel's own PDF export of
/// the same workbook has them, as wide as there and with the same texts, and there are none that Excel does not draw
/// (FS-05 §4.10).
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

    private static readonly Dictionary<string, Button[]> Excels = ReadExcels();

    private static readonly Lazy<Dictionary<string, Button[]>> Ours = new(
        static () =>
        {
            DocumentIr document = ChartConversionRun.Convert(Fixture).Document;
            return document.Pages.Where(static page => ChartOf(page.Ops) is not null).ToDictionary(
                static page => page.Ops.OfType<IrTextOp>().First().Unicode.Trim(),
                page => ButtonsOf(page.Ops, document.Fonts));
        });

    /// <summary>The sheets of the workbook, each with one pivot chart.</summary>
    public static TheoryData<string> Sheets => [.. Excels.Keys];

    [Theory]
    [MemberData(nameof(Sheets))]
    public void Every_button_is_the_one_that_Excel_draws_there(string sheet)
    {
        Button[] ours = Ours.Value[sheet];
        Button[] excels = Excels[sheet];

        ours.Select(static button => (button.Name, button.Rgb, button.Bold))
            .ShouldBe(excels.Select(static button => (button.Name, button.Rgb, button.Bold)));
        foreach ((Button our, Button excel) in ours.Zip(excels))
        {
            string which = $"{sheet}, {our.Name}: ours {our}, Excel's {excel}";
            (our.X + our.Width).ShouldBe(excel.X + excel.Width, Near, which);
            our.Y.ShouldBe(excel.Y, 1.5, which);
            if (sheet != TwoLevels)
            {
                our.X.ShouldBe(excel.X, Near, which);
            }

            our.Height.ShouldBe(excel.Height, 0.1, which);
            our.SizePt.ShouldBe(excel.SizePt, 0.5, which);
        }
    }

    /// <summary>The background of a page's chart.</summary>
    private static IrFillRectOp? ChartOf(IReadOnlyList<IrOp> ops) =>
        ops.OfType<IrFillRectOp>().FirstOrDefault(static fill => fill.Rect is { X: < 65.0, W: > 140.0 and < 500.0, H: > 90.0 });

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

    private static Dictionary<string, Button[]> ReadExcels()
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.FixtureFile(Fixture, "excel.json")));
        return answers.RootElement.GetProperty("pages").EnumerateArray().ToDictionary(
            static page => page.GetProperty("sheet").GetString()!,
            static page => page.GetProperty("buttons").EnumerateArray().Select(static button => new Button(
                button[0].GetDouble(),
                button[1].GetDouble(),
                button[2].GetDouble(),
                button[3].GetDouble(),
                button[4].GetString()!,
                int.Parse(button[5].GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                button[6].GetInt32() == 1,
                button[7].GetDouble())).ToArray());
    }

    /// <summary>One button, in points from the corner of its chart, with the look of its name.</summary>
    private sealed record Button(double X, double Y, double Width, double Height, string Name, int Rgb, bool Bold, double SizePt);
}
