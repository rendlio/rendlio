using System.Globalization;
using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/print-headings</c>: the printed row numbers and column letters stand where they stand in Excel's
/// own PDF export (FS-03 §7), and every sheet has as many pages.
/// </summary>
public sealed class PrintHeadingsFixtureTests
{
    private const string Directory = "spec/fixtures/LAY/print-headings";

    private static readonly ReportBuilder Report = new(LayoutEngineRun.Messages);

    private static readonly LayoutResult Ours = PrintedGridFixtureTests.Lay(File.ReadAllBytes(RepoPaths.File($"{Directory}/input.xlsx")), Report);

    private static readonly JsonElement Excel = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.File($"{Directory}/excel.json")))
        .RootElement.GetProperty("sheets");

    public static TheoryData<string> Sheets => [.. Excel.EnumerateObject().Select(static sheet => sheet.Name)];

    [Theory]
    [MemberData(nameof(Sheets))]
    public void Every_page_has_the_numbers_and_letters_that_Excel_prints(string sheet)
    {
        JsonElement[] expected = [.. Excel.GetProperty(sheet).EnumerateArray()];
        IrPage[] pages = Pages(sheet);

        pages.Length.ShouldBe(expected.Length);
        foreach ((IrPage page, JsonElement excel) in pages.Zip(expected))
        {
            if (sheet != "draft")
            {
                Compare(page, excel, isReadFromTheRight: sheet.StartsWith("right-to-left", StringComparison.Ordinal));
                continue;
            }

            // In a draft Excel leaves the numbers and every line out, and the letters stay (§5.5).
            excel.GetProperty("x").GetArrayLength().ShouldBe(0);
            page.Ops.OfType<IrLineOp>().ShouldBeEmpty();
            page.Ops.OfType<IrTextOp>().TakeWhile(static text => char.IsAsciiLetter(text.Unicode[0])).ShouldNotBeEmpty();
            page.Ops.OfType<IrTextOp>().Count(text => text.XPt < page.Ops.OfType<IrTextOp>().First().XPt - 20.0).ShouldBe(0);
        }
    }

    /// <summary>Column W is narrower than its letter, and row 2 lower than its number.</summary>
    [Theory]
    [InlineData("narrow", "W", "I")]
    [InlineData("low", "2", "1")]
    public void A_heading_that_is_larger_than_its_cell_is_cut_to_it(string sheet, string cut, string whole)
    {
        IrPage page = Pages(sheet).Single();

        ClipOf(page, cut).ShouldNotBeNull();
        ClipOf(page, whole).ShouldBeNull();
    }

    /// <summary>
    /// The rows a filter chooses among have blue numbers, whether it is the sheet's own or a table's, and the row it
    /// begins with is black as every other (17 sheets of the group <c>heads-filter</c> of <c>fs03-pages.py</c>).
    /// </summary>
    [Fact]
    public void The_numbers_of_the_rows_of_a_filter_are_blue()
    {
        CellRange own = new(new CellRef(1, 1), new CellRef(2, 4));
        CellRange other = new(new CellRef(3, 1), new CellRef(4, 2));
        LayoutResult filtered = PrintedGridFixtureTests.Lay(
            File.ReadAllBytes(RepoPaths.File($"{Directory}/input.xlsx")),
            change: sheet => sheet with { Filter = own, Tables = [new SheetTable("T", other, true, false, null) { Filter = other }] });

        IrTextOp[] headings = [.. filtered.Ir.Pages[0].Ops.OfType<IrTextOp>().Take(9)];

        headings.Select(static text => text.Unicode).ShouldBe(["A", "B", "C", "D", "1", "2", "3", "4", "5"]);
        headings.Where(static text => text.Rgba == Rgba.FromRgb(0x00, 0x00, 0xFF).Value).Select(static text => text.Unicode).ShouldBe(["2", "4"]);
        headings.Count(static text => text.Rgba == Rgba.Black.Value).ShouldBe(7);
    }

    [Fact]
    public void The_report_names_the_headings_as_drawn_once_for_each_sheet_that_prints()
    {
        CompatibilityReport built = LayoutReport.Seal(Report);

        built.Feature(Features.F_LAY_Headings, FeatureStatus.Rendered).ShouldNotBeNull()
            .Count.ShouldBe(Ours.PageMaps.Count(static map => map.PageCount > 0));
        built.Feature(Features.F_LAY_Headings, FeatureStatus.Unsupported).ShouldBeNull();
    }

    private static IrPage[] Pages(string sheet)
    {
        int before = Ours.PageMaps.TakeWhile(map => map.SheetName != sheet).Sum(static map => map.PageCount);
        return [.. Ours.Ir.Pages.Skip(before).Take(Ours.PageMaps.Single(map => map.SheetName == sheet).PageCount)];
    }

    /// <summary>The clip right before the first text that reads so: that of the heading, for the headings come first.</summary>
    private static IrClipRectOp? ClipOf(IrPage page, string text)
    {
        int at = page.Ops.ToList().FindIndex(op => op is IrTextOp drawn && drawn.Unicode == text);
        at.ShouldBeGreaterThan(0);
        return page.Ops[at - 1] as IrClipRectOp;
    }

    private static void Compare(IrPage page, JsonElement excel, bool isReadFromTheRight)
    {
        IrLineOp[] heavy = [.. page.Ops.OfType<IrLineOp>().Where(static line => line.WidthPt == LayoutConstants.BlockOutlineWidthPt)];
        int[] x = [.. heavy.Where(static line => line.X1 == line.X2).Select(static line => Px(line.X1)).Distinct().Order()];
        int[] y = [.. heavy.Where(static line => line.Y1 == line.Y2).Select(static line => Px(line.Y1)).Distinct().Order()];
        int[] excelX = Numbers(excel.GetProperty("x"));

        // Such a sheet begins at the right margin in Excel, with column A beside the numbers. Here it begins at the left.
        int shift = isReadFromTheRight ? excelX[^1] - x[^1] : 0;
        x = [.. x.Select(at => at + shift)];
        Near(x, excelX);
        Near(y, Numbers(excel.GetProperty("y")));

        List<(int Number, double X, double Y)> letters = [];
        List<(int Number, double X, double Y)> numbers = [];
        foreach (IrTextOp text in page.Ops.OfType<IrTextOp>())
        {
            double atX = (text.XPt / PrintedGrid.PrinterPixelPt) + shift;
            double atY = text.YBaselinePt / PrintedGrid.PrinterPixelPt;
            if (atY < y[1])
            {
                letters.Add((Column(text.Unicode), atX, atY));
            }
            else if (isReadFromTheRight ? atX > x[^2] : atX < x[1])
            {
                numbers.Add((int.Parse(text.Unicode, CultureInfo.InvariantCulture), atX, atY));
            }
        }

        letters.Select(static text => text.Number).ShouldBe(Runs(excel.GetProperty("columns")));
        numbers.Select(static text => text.Number).ShouldBe(Runs(excel.GetProperty("rows")));

        int[] letter = Numbers(excel.GetProperty("letter"));
        letters[0].Y.ShouldBe(letter[1], 2.0);
        if (!isReadFromTheRight)
        {
            letters[0].X.ShouldBe(letter[0], 3.0);
        }

        // A number stands as the cells beside it stand, and those are up to six pixels off Excel's at 150 %.
        int[] number = Numbers(excel.GetProperty("number"));
        numbers[0].X.ShouldBe(number[0], 3.0);
        numbers[0].Y.ShouldBe(number[1], 6.5);
    }

    private static void Near(int[] ours, int[] excel)
    {
        ours.Length.ShouldBe(excel.Length);
        ours.Zip(excel).ShouldAllBe(static pair => Math.Abs(pair.First - pair.Second) <= 1);
    }

    private static int Px(double points) => (int)Math.Round(points / PrintedGrid.PrinterPixelPt);

    private static int[] Numbers(JsonElement list) => [.. list.EnumerateArray().Select(static number => number.GetInt32())];

    private static int Column(string letters) => letters.Aggregate(0, static (column, letter) => (column * 26) + letter - 'A' + 1);

    /// <summary><c>1 9-12</c> as the five numbers it stands for.</summary>
    private static IEnumerable<int> Runs(JsonElement runs) => runs.GetString()!.Split(' ').SelectMany(static run =>
    {
        int[] ends = [.. run.Split('-').Select(static end => int.Parse(end, CultureInfo.InvariantCulture))];
        return Enumerable.Range(ends[0], ends[^1] - ends[0] + 1);
    });
}
