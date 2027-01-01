using System.Globalization;
using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/form-control-entries</c> and <c>form-control-entries-legacy</c>: lists and drop-downs whose
/// entries stand in the file and in no cell, and boxes that let the cells show through, against Excel's own PDF export
/// (FS-03 §14.4). The second workbook says the same in its legacy drawing alone.
/// </summary>
public sealed class FormControlEntriesFixtureTests
{
    /// <summary>
    /// How far a box may stand from Excel's: the offset of an anchor inside a cell, which Excel scales with the printed
    /// size of that cell, for every drawing alike.
    /// </summary>
    private const double Near = 0.75;

    private static readonly string[] Trees = ["Oak", "Larch", "Steel", "Glass and gypsum, in plates", "Fir", "Beech", "Ash", "Elm", "Yew", "Pine", "Birch", "Box"];

    /// <summary>What Excel shows in its lists and drop-downs, read by eye: they are pictures in its document.</summary>
    private static readonly Dictionary<string, string[]> Entries = new()
    {
        ["Chosen"] = ["Larch"],
        ["Linked to 3"] = ["Steel"],
        ["Nothing chosen"] = [],
        ["One chosen"] = Trees[..8],
        ["Several chosen"] = Trees[..5],
        ["Scrolled"] = Trees[3..11],
        ["Odd words"] = ["  two blanks before", "lineend", "A & B \"c\"", string.Join(' ', Enumerable.Repeat("long", 40))],
        ["Past the end"] = ["Fir"],
        ["An empty one"] = [],
        ["Twelve rows"] = Trees,
        ["Five rows"] = Trees[..5],
        ["No rows"] = [],
    };

    [Theory]
    [InlineData("form-control-entries")]
    [InlineData("form-control-entries-legacy")]
    public void A_list_and_a_drop_down_show_the_entries_that_Excel_shows(string fixture)
    {
        List<string> seen = [];
        ForEachControl(fixture, (name, page, place, _) =>
        {
            if (!Entries.TryGetValue(name, out string[]? entries))
            {
                return;
            }

            seen.Add(name);
            page.Ops.OfType<IrTextOp>()
                .Where(op => op.XPt > place.X - 1.0 && op.XPt < place.X + place.W && op.YBaselinePt > place.Y && op.YBaselinePt < place.Y + place.H)
                .GroupBy(static op => op.YBaselinePt)
                .Select(static row => string.Concat(row.OrderBy(static op => op.XPt).Select(static op => op.Unicode)))
                .ShouldBe(entries, name);
        });
        seen.ShouldBe(Entries.Keys, ignoreOrder: true);
    }

    /// <summary>The colour, the opacity and the width that Excel writes into its document, and nothing where it writes nothing.</summary>
    [Theory]
    [InlineData("form-control-entries")]
    [InlineData("form-control-entries-legacy")]
    public void A_fill_and_a_line_are_as_thick_and_as_thin_as_Excels(string fixture)
    {
        int seen = 0;
        ForEachControl(fixture, (name, page, place, look) =>
        {
            if (look is null)
            {
                return;
            }

            seen++;
            IrOp[] own = [.. page.Ops.Where(op => Box(op) is { } box && box.W > 0.9 * place.W && Same(box, place))];
            IrFillRectOp? fill = own.OfType<IrFillRectOp>().SingleOrDefault();
            IrStrokePathOp? line = own.OfType<IrStrokePathOp>().SingleOrDefault();
            SameColour(fill?.Rgba, look.Value.Fill).ShouldBeTrue(name + ": the fill");
            SameColour(line?.Rgba, look.Value.Line).ShouldBeTrue(name + ": the line");
            (line?.WidthPt ?? 0.0).ShouldBe(look.Value.Width, 0.005, name);
        });
        seen.ShouldBe(7);
    }

    [Theory]
    [InlineData("form-control-entries")]
    [InlineData("form-control-entries-legacy")]
    public void The_report_counts_them_as_drawn_and_names_nothing_else(string fixture)
    {
        CompatibilityReport built = LayoutReport.Seal(Laid(fixture).Report);
        FeatureEntry entry = built.Features.Where(static entry => entry.Id == Features.F_LAY_FormControl).ShouldHaveSingleItem();

        (entry.Status, entry.Count).ShouldBe((FeatureStatus.Rendered, 19));
        built.Features.ShouldNotContain(static other => other.Status == FeatureStatus.Unsupported);
        built.Warnings.ShouldNotContain(static warning => warning.Code == "W3023");
    }

    private static (LayoutResult Result, ReportBuilder Report) Laid(string fixture)
    {
        var report = new ReportBuilder(LayoutEngineRun.Messages);
        return (PrintedGridFixtureTests.Lay(File.ReadAllBytes(RepoPaths.File($"spec/fixtures/LAY/{fixture}/input.xlsx")), report), report);
    }

    private static void ForEachControl(string fixture, Action<string, IrPage, IrRect, (string? Fill, string? Line, double Width)?> look)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.File($"spec/fixtures/LAY/{fixture}/excel.json")));
        IrPage page = Laid(fixture).Result.Ir.Pages.ShouldHaveSingleItem();
        foreach (JsonProperty control in answers.RootElement.GetProperty("pages")[0].GetProperty("controls").EnumerateObject())
        {
            JsonElement[] told = [.. control.Value.EnumerateArray()];
            double[] box = [.. told[..4].Select(static edge => edge.GetDouble())];
            look(
                control.Name,
                page,
                new IrRect(box[0], box[1], box[2] - box[0], box[3] - box[1]),
                told.Length > 4 ? (told[4].GetString(), told[5].GetString(), told[6].ValueKind == JsonValueKind.Number ? told[6].GetDouble() : 0.0) : null);
        }
    }

    /// <summary>The same colour, and as much of it seen through, to one of its 255 steps.</summary>
    private static bool SameColour(uint? ours, string? excels)
    {
        uint? theirs = excels is null ? null : uint.Parse(excels, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        return ours >> 8 == theirs >> 8 && Math.Abs((int)((ours ?? 0) & 0xFF) - (int)((theirs ?? 0) & 0xFF)) < 2;
    }

    private static bool Same(IrRect box, IrRect place) =>
        Math.Abs(box.X + (box.W / 2.0) - place.X - (place.W / 2.0)) < Near && Math.Abs(box.Y + (box.H / 2.0) - place.Y - (place.H / 2.0)) < Near;

    private static IrRect? Box(IrOp op)
    {
        switch (op)
        {
            case IrFillRectOp fill:
                return fill.Rect;
            case IrStrokePathOp line:
                double[] x = [.. line.Path.SelectMany(static seg => seg.Args.Where(static (_, at) => at % 2 == 0))];
                double[] y = [.. line.Path.SelectMany(static seg => seg.Args.Where(static (_, at) => at % 2 == 1))];
                return new IrRect(x.Min(), y.Min(), x.Max() - x.Min(), y.Max() - y.Min());
            default:
                return null;
        }
    }
}
