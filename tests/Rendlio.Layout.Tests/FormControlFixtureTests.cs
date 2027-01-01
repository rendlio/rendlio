using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/form-controls</c>: every form control, its state and its words stand where Excel's own PDF
/// export has them (FS-03 §14.4).
/// </summary>
public sealed class FormControlFixtureTests
{
    private const string Directory = "spec/fixtures/LAY/form-controls";

    /// <summary>How far a control may stand from Excel's: an anchor's offset inside a cell is not scaled as Excel does it.</summary>
    private const double Near = 0.75;

    /// <summary>A baseline depends on no offset of that kind.</summary>
    private const double Baseline = 0.15;

    private const uint Black = 0x000000FFu;
    private const uint White = 0xFFFFFFFFu;
    private const uint Grey = 0x808080FFu;

    private static readonly string[] Trees = ["Oak", "Larch", "Steel", "Glass and gypsum, in plates", "Fir", "Beech", "Ash"];

    /// <summary>What Excel shows in its lists and drop-downs, read by eye: they are pictures in its document.</summary>
    private static readonly Dictionary<string, string[]> Entries = new()
    {
        ["Built of"] = ["Larch"],
        ["Nothing chosen"] = [],
        ["Linked to 3"] = ["Steel"],
        ["One chosen"] = ["1,234.50 EUR", "2025-12-09", "TRUE", "#DIV/0!", "twolines"],
        ["Several chosen"] = Trees,
        ["Scrolled"] = Trees,
        ["Small drop-down"] = ["Larch"],
        ["Small list"] = Trees,
    };

    private static readonly ReportBuilder Report = new(LayoutEngineRun.Messages);

    private static readonly LayoutResult Ours = PrintedGridFixtureTests.Lay(File.ReadAllBytes(RepoPaths.File($"{Directory}/input.xlsx")), Report);

    [Fact]
    public void Every_word_stands_where_Excel_prints_it()
    {
        List<string> wrong = [];
        ForEachPage((page, excel, scale) =>
        {
            // One text for each piece that ends at a gap; Excel's pieces are lines.
            IrTextOp[] ours = [.. page.Ops.OfType<IrTextOp>()];
            foreach (JsonElement word in excel.GetProperty("words").EnumerateArray())
            {
                (double x, double y, string text) = (word[0].GetDouble(), word[1].GetDouble(), word[2].GetString()!);
                IrTextOp? first = ours.FirstOrDefault(op => Math.Abs(op.XPt - x) < Near && Math.Abs(op.YBaselinePt - y) < Baseline && op.Unicode.Length > 0 && op.Unicode[0] == text[0]);
                string line = string.Concat(ours.Where(op => first is not null && op.YBaselinePt == first.YBaselinePt && op.XPt >= first.XPt).OrderBy(static op => op.XPt).Select(static op => op.Unicode));
                if (first is null || !line.StartsWith(text, StringComparison.Ordinal))
                {
                    wrong.Add($"{text} at {x}, {y}: '{line}'");
                }
            }
        });
        wrong.ShouldBeEmpty();
    }

    /// <summary>A group box, a list, a scroll bar and what else has edges fills the place that Excel's picture of it has.</summary>
    [Fact]
    public void Every_control_fills_Excels_place()
    {
        int seen = 0;
        ForEachControl((name, page, place, state, _) =>
        {
            if (state is not null || name == "Label")
            {
                return;
            }

            seen++;
            IrRect[] own = [.. page.Ops.Select(Box).OfType<IrRect>().Where(box => Inside(box, place))];
            own.Min(static box => box.X).ShouldBe(place.X, Near, name);
            own.Min(static box => box.Y).ShouldBe(place.Y, Near, name);
            own.Max(static box => box.X + box.W).ShouldBe(place.X + place.W, Near, name);
            own.Max(static box => box.Y + box.H).ShouldBe(place.Y + place.H, Near, name);
        });
        seen.ShouldBe(16);
    }

    [Fact]
    public void Every_check_box_and_option_button_shows_Excels_state()
    {
        int seen = 0;
        ForEachControl((name, page, place, state, scale) =>
        {
            if (state is null)
            {
                return;
            }

            // A mark 45 dots across, 18 dots from the left and half way down.
            seen++;
            var mark = new IrRect(place.X + (2.16 * scale), place.Y + (place.H / 2.0) - (2.7 * scale), 5.4 * scale, 5.4 * scale);
            (IrRect Box, uint Colour)[] own = [.. page.Ops.Where(static op => Colour(op) is not null).Select(static op => (Box(op)!.Value, Colour(op)!.Value)).Where(op => Inside(op.Item1, mark))];
            string shown = own.Select(static op => op.Colour).ToArray() switch
            {
                [Black, White] => "off",
                [Black, White, Black] => "on",
                [Black, Grey] => "mixed",
                var other => string.Join(' ', other.Select(static colour => colour.ToString("x8", System.Globalization.CultureInfo.InvariantCulture))),
            };
            shown.ShouldBe(state, name);
            own[0].Box.X.ShouldBe(mark.X, Near, name);
            own[0].Box.Y.ShouldBe(mark.Y, Near, name);
            own[0].Box.W.ShouldBe(mark.W, 1e-6, name);
        });
        seen.ShouldBe(15);
    }

    [Fact]
    public void A_list_and_a_drop_down_show_the_entries_that_Excel_shows()
    {
        List<string> seen = [];
        ForEachControl((name, page, place, _, scale) =>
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

    /// <summary>The hidden check box and the button that is not set to print: nothing of them is there, and the report says so.</summary>
    [Fact]
    public void What_Excel_leaves_out_is_left_out_and_named()
    {
        Ours.Ir.Pages.SelectMany(static page => page.Ops).OfType<IrTextOp>()
            .ShouldNotContain(static op => op.Unicode.Contains("Nobody", StringComparison.Ordinal));

        CompatibilityReport built = LayoutReport.Seal(Report);
        FeatureEntry[] entries = [.. built.Features.Where(static entry => entry.Id == Features.F_LAY_FormControl)];
        entries.Single(static entry => entry.Status == FeatureStatus.Skipped).Locations
            .Select(static location => location.ObjectId).ShouldBe(["Hidden", "Not printed"], ignoreOrder: true);
        entries.Where(static entry => entry.Status != FeatureStatus.Skipped).Select(static entry => (entry.Status, entry.Count))
            .ShouldBe([(FeatureStatus.Rendered, 32)]);
    }

    private static void ForEachControl(Action<string, IrPage, IrRect, string?, double> look) => ForEachPage((page, excel, scale) =>
    {
        foreach (JsonProperty control in excel.GetProperty("controls").EnumerateObject())
        {
            double[] box = [.. control.Value.EnumerateArray().Take(4).Select(static edge => edge.GetDouble())];
            look(
                control.Name,
                page,
                new IrRect(box[0], box[1], box[2] - box[0], box[3] - box[1]),
                control.Value.GetArrayLength() > 4 ? control.Value[4].GetString() : null,
                scale);
        }
    });

    private static void ForEachPage(Action<IrPage, JsonElement, double> look)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.File($"{Directory}/excel.json")));
        JsonElement[] pages = [.. answers.RootElement.GetProperty("pages").EnumerateArray()];
        Ours.Ir.Pages.Count.ShouldBe(pages.Length);
        for (int at = 0; at < pages.Length; at++)
        {
            look(Ours.Ir.Pages[at], pages[at], at == 1 ? 0.6 : 1.0);
        }
    }

    private static bool Inside(IrRect box, IrRect place) =>
        box.X > place.X - Near && box.Y > place.Y - Near
        && box.X + box.W < place.X + place.W + Near && box.Y + box.H < place.Y + place.H + Near;

    private static uint? Colour(IrOp op) => op switch
    {
        IrFillRectOp fill => fill.Rgba,
        IrFillPathOp path => path.Rgba,
        _ => null,
    };

    private static IrRect? Box(IrOp op) => op switch
    {
        IrFillRectOp fill => fill.Rect,
        IrFillPathOp path => Bounds(path.Path),
        IrStrokePathOp path => Bounds(path.Path),
        _ => null,
    };

    private static IrRect Bounds(IReadOnlyList<IrPathSeg> path)
    {
        double[] x = [.. path.SelectMany(static seg => seg.Args.Where(static (_, at) => at % 2 == 0))];
        double[] y = [.. path.SelectMany(static seg => seg.Args.Where(static (_, at) => at % 2 == 1))];
        return new IrRect(x.Min(), y.Min(), x.Max() - x.Min(), y.Max() - y.Min());
    }
}
