using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.2 and §8.6: at which side of its cell turned and stacked content stands. The cells of
/// <c>spec/fixtures/LAY/turned-cells</c> hold one value at eight angles, and Excel's own print of it says how far
/// the ink of each keeps from the four sides of its cell.
/// </summary>
public sealed class TurnedCellsTests
{
    private const string Fixture = "LAY/turned-cells";

    /// <summary>
    /// How far a gap may be from Excel's: Excel leaves two or three points more room round turned letters than
    /// this release. A value at the wrong side of its cell is 15 points off and more.
    /// </summary>
    private const double Tolerance = 3.25;

    /// <summary>The same for stacked letters, which Excel keeps five points further from an edge.</summary>
    private const double StackedTolerance = 6.0;

    [Theory]
    [InlineData("Kinds")]
    [InlineData("Hashes")]
    [InlineData("Filled")]
    public void Turned_content_stands_at_the_side_of_its_cell_where_Excel_prints_it(string sheet)
    {
        (int[] angles, JsonElement[][] excel) = Excel(sheet);
        IrRect[][][] ours = Ink(sheet, excel.Length, angles.Length);

        for (int row = 0; row < excel.Length; row++)
        {
            for (int column = 0; column < angles.Length; column++)
            {
                (IrRect cell, IrRect[] ink) = (ours[row][column][0], ours[row][column][1..]);
                double tolerance = angles[column] == 255 ? StackedTolerance : Tolerance;
                string where = $"{sheet}, row {row + 1}, {angles[column]} degrees";
                double[] gaps = [.. excel[row][column].EnumerateArray().Select(static gap => gap.GetDouble())];

                (ink.Min(static box => box.X) - cell.X).ShouldBe(gaps[0], tolerance, $"left of {where}");
                (cell.X + cell.W - ink.Max(static box => box.X + box.W)).ShouldBe(gaps[1], tolerance, $"right of {where}");

                // Upright and stacked text is held as glyphs, whose height is a matter of the font.
                if (angles[column] is not (0 or 255))
                {
                    (ink.Min(static box => box.Y) - cell.Y).ShouldBe(gaps[2], tolerance, $"above {where}");
                    (cell.Y + cell.H - ink.Max(static box => box.Y + box.H)).ShouldBe(gaps[3], tolerance, $"below {where}");
                }
            }
        }
    }

    [Fact]
    public void The_lines_of_a_turned_block_stand_flush_where_Excel_sets_them()
    {
        (int[] angles, JsonElement[][] excel) = Excel("Lines");
        IrRect[][][] ours = Ink("Lines", excel.Length, angles.Length);

        for (int row = 0; row < excel.Length; row++)
        {
            for (int column = 0; column < angles.Length; column++)
            {
                IrRect[] lines = [.. ours[row][column][1..].OrderBy(static box => box.H)];
                lines.Length.ShouldBe(2);
                double head = lines[0].Y - lines[1].Y;
                double foot = lines[1].Y + lines[1].H - lines[0].Y - lines[0].H;

                (head < foot - 8 ? "head" : foot < head - 8 ? "foot" : "middle")
                    .ShouldBe(excel[row][column].GetString(), $"row {row + 1}, {angles[column]} degrees");
            }
        }
    }

    [Fact]
    public void Nothing_is_reported_of_what_stands_where_Excel_prints_it()
    {
        // But for the two columns of slanted lines, which Excel sets side by side along the row.
        FeatureEntry lines = LayoutEngineRun.Layout(Fixture).Report.Features
            .Where(static feature => feature.Status == FeatureStatus.Approximated).ShouldHaveSingleItem();

        lines.Id.ShouldBe(Features.F_LAY_Wrap);
        lines.Count.ShouldBe(16);
        lines.Locations.ShouldAllBe(static at => at.Sheet == "Lines");
    }

    private static (int[] Angles, JsonElement[][] Rows) Excel(string sheet)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.File($"spec/fixtures/{Fixture}/excel.json")));
        JsonElement table = answers.RootElement.GetProperty("sheets").GetProperty(sheet).Clone();
        return (
            [.. table.GetProperty("angles").EnumerateArray().Select(static angle => angle.GetInt32())],
            [.. table.GetProperty("rows").EnumerateArray().Select(static row => row.EnumerateArray().ToArray())]);
    }

    /// <summary>Every cell of a sheet, row by row: its own rectangle, and behind it one for each run drawn in it.</summary>
    private static IrRect[][][] Ink(string sheet, int rows, int columns)
    {
        IrPage page = LayoutEngineRun.Layout(Fixture).Result.Ir.Pages[Array.IndexOf(["Kinds", "Hashes", "Filled", "Lines"], sheet)];
        IrLineOp[] grid = [.. page.Ops.OfType<IrLineOp>().Where(static line => line.WidthPt == LayoutConstants.GridlineWidthPt)];
        double[] lefts = [.. grid.Where(static line => line.X1 == line.X2).Select(static line => line.X1).Distinct().Order()];
        double[] tops = [.. grid.Where(static line => line.Y1 == line.Y2).Select(static line => line.Y1).Distinct().Order()];
        IrRect[] runs = [.. page.Ops.Select(static op => op switch
        {
            IrTextOp text => new IrRect(text.XPt, text.YBaselinePt, text.Glyphs.Sum(static glyph => glyph.AdvPt), 0.0),
            IrFillPathOp path when PathBounds.TryMeasure([.. path.Path], out IrRect bounds) => bounds,
            _ => new IrRect(0.0, 0.0, 0.0, 0.0),
        }).Where(static box => box.W > 0.0)];

        return [.. Enumerable.Range(0, rows).Select(row => Enumerable.Range(0, columns).Select(column =>
        {
            var cell = new IrRect(lefts[column], tops[row], lefts[column + 1] - lefts[column], tops[row + 1] - tops[row]);
            return (IrRect[])[cell, .. runs.Where(box =>
                box.X + (box.W / 2) > cell.X && box.X + (box.W / 2) < cell.X + cell.W
                && box.Y + (box.H / 2) > cell.Y && box.Y + (box.H / 2) < cell.Y + cell.H)];
        }).ToArray())];
    }
}
