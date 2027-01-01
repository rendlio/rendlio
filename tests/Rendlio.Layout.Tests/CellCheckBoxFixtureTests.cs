using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/cell-check-boxes</c>: every check box in a cell stands where Excel's own PDF export has it, as
/// large and ticked or not (FS-03 §8.11).
/// </summary>
public sealed class CellCheckBoxFixtureTests
{
    private const string Directory = "spec/fixtures/LAY/cell-check-boxes";

    /// <summary>Three dots of Excel's printer.</summary>
    private const double Near = 0.36;

    private static readonly ReportBuilder Report = new(LayoutEngineRun.Messages);

    private static readonly LayoutResult Ours = PrintedGridFixtureTests.Lay(File.ReadAllBytes(RepoPaths.File($"{Directory}/input.xlsx")), Report);

    [Fact]
    public void Every_check_box_stands_where_Excel_prints_it()
    {
        List<string> wrong = [];
        int seen = 0;
        ForEachPage((at, page, excel) =>
        {
            Box[] ours = [.. Boxes(page)];
            JsonElement[] theirs = [.. excel.GetProperty("boxes").EnumerateArray()];
            ours.Length.ShouldBe(theirs.Length, $"page {at + 1}");
            seen += ours.Length;
            foreach (JsonElement box in theirs)
            {
                (double x, double foot, double size, bool ticked) = (box[0].GetDouble(), box[1].GetDouble(), box[2].GetDouble(), box[3].GetBoolean());
                if (!ours.Any(own => Math.Abs(own.Left - x) < Near && Math.Abs(own.Foot - foot) < Near && Math.Abs(own.Size - size) < 0.1 && own.Ticked == ticked))
                {
                    wrong.Add($"page {at + 1}: {(ticked ? "ticked" : "empty")}, {size} pt at {x}, {foot}");
                }
            }
        });
        wrong.ShouldBeEmpty();
        seen.ShouldBe(364);
    }

    /// <summary>A number, a text, an error and a cell without a check box keep their characters; a TRUE that has one shows none.</summary>
    [Fact]
    public void Every_other_value_prints_as_ever()
    {
        ForEachPage((at, page, excel) => page.Ops.OfType<IrTextOp>().Select(static op => op.Unicode).Order(StringComparer.Ordinal)
            .ShouldBe(excel.GetProperty("words").EnumerateArray().Select(static word => word[2].GetString()!).Order(StringComparer.Ordinal), $"page {at + 1}"));
    }

    /// <summary>The colour is that of the font, and of the rule that changes it.</summary>
    [Fact]
    public void A_check_box_has_the_colour_of_the_font()
    {
        uint[] colours = [.. Boxes(Ours.Ir.Pages[1]).Select(static box => box.Colour)];

        colours.Distinct().ShouldBe([0xFF0000FFu, 0x000000FFu, 0x0000C0FFu], ignoreOrder: true);
        colours.Count(static colour => colour == 0xFF0000FFu).ShouldBe(2);
        colours.Count(static colour => colour == 0x0000C0FFu).ShouldBe(1);
    }

    /// <summary>In a row that is too low for them the five boxes are cut at its edges, and no other box is cut.</summary>
    [Fact]
    public void A_check_box_ends_at_the_edges_of_its_cell()
    {
        IReadOnlyList<IrOp> ops = Ours.Ir.Pages[1].Ops;
        IrRect[] cuts =
        [
            .. ops.Zip(ops.Skip(1)).Where(static pair => pair is (IrClipRectOp, IrFillPathOp { FillRule: IrFillRule.Evenodd }))
                .Select(static pair => ((IrClipRectOp)pair.First).Rect),
        ];

        cuts.Length.ShouldBe(5);
        cuts.ShouldAllBe(static cut => Math.Abs(cut.H - 8.0) < 0.2);
    }

    [Fact]
    public void The_report_counts_them_as_drawn_and_names_nothing_else()
    {
        CompatibilityReport built = LayoutReport.Seal(Report);
        FeatureEntry entry = built.Features.Where(static entry => entry.Id == Features.F_LAY_CellCheckbox).ShouldHaveSingleItem();
        (entry.Status, entry.Count).ShouldBe((FeatureStatus.Rendered, 364));
        built.Warnings.ShouldNotContain(static warning => warning.Code == "W1009");
        built.Features.ShouldNotContain(static other => other.Status == FeatureStatus.Unsupported);
    }

    private static void ForEachPage(Action<int, IrPage, JsonElement> look)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.File($"{Directory}/excel.json")));
        JsonElement[] pages = [.. answers.RootElement.GetProperty("pages").EnumerateArray()];
        Ours.Ir.Pages.Count.ShouldBe(pages.Length);
        for (int at = 0; at < pages.Length; at++)
        {
            look(at, Ours.Ir.Pages[at], pages[at]);
        }
    }

    /// <summary>A box is one filled path with a hole: a smaller square in an empty one, a tick in the other.</summary>
    private static IEnumerable<Box> Boxes(IrPage page) =>
        from op in page.Ops.OfType<IrFillPathOp>()
        where op.FillRule == IrFillRule.Evenodd
        let x = op.Path.SelectMany(static seg => seg.Args.Where(static (_, at) => at % 2 == 0)).ToArray()
        let y = op.Path.SelectMany(static seg => seg.Args.Where(static (_, at) => at % 2 == 1)).ToArray()
        select new Box(x.Min(), y.Max(), x.Max() - x.Min(), op.Path.Count(static seg => seg.Cmd == 'C') != 8, op.Rgba);

    private sealed record Box(double Left, double Foot, double Size, bool Ticked, uint Colour);
}
