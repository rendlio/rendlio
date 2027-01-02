using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.1, §8.2, §8.5, §8.7 and §8.8: a text that is centred across columns, and which texts go on on the next page. A
/// row of <c>spec/fixtures/LAY/center-across</c> holds one text, and Excel's own print of it says what is seen of each, and
/// from where to where.
/// </summary>
public sealed class CenterAcrossTests
{
    private const string Fixture = "LAY/center-across";

    /// <summary>
    /// How far either end of a line may be from Excel's: here the room of the last letter counts, there its ink. A word on
    /// another line, a text cut at its columns and a number in the middle of them are five points off and more.
    /// </summary>
    private const double Tolerance = 1.3;

    private static readonly string[] Sheets =
        ["Wrap", "Shrink", "RunsOver", "Numbers", "Hidden", "Rows", "Value", "Empty", "Cell", "Stopped", "StoppedToo", "Back", "Above", "Below", "BelowNot", "Wrapped", "Free", "Between"];

    /// <summary>Every line of every page of a sheet.</summary>
    /// <param name="sheet">
    /// <c>Wrap</c>: divided in the width of all its columns. <c>Shrink</c>: shrunk to it. <c>RunsOver</c>: over the empty cells
    /// at both ends. <c>Numbers</c>: a filled one from end to end, and hashes in the first column. <c>Hidden</c>: a hidden column
    /// is passed over. <c>Rows</c>: as high as the lines. The rest: what goes on on the page behind, and on the one before.
    /// </param>
    [Theory]
    [InlineData("Wrap")]
    [InlineData("Shrink")]
    [InlineData("RunsOver")]
    [InlineData("Numbers")]
    [InlineData("Hidden")]
    [InlineData("Rows")]
    [InlineData("Value")]
    [InlineData("Empty")]
    [InlineData("Cell")]
    [InlineData("Stopped")]
    [InlineData("StoppedToo")]
    [InlineData("Back")]
    [InlineData("Above")]
    [InlineData("Below")]
    [InlineData("BelowNot")]
    [InlineData("Wrapped")]
    [InlineData("Free")]
    [InlineData("Between")]
    public void A_text_centred_across_columns_shows_the_same_letters_in_the_same_place_as_in_Excel(string sheet)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.File($"spec/fixtures/{Fixture}/excel.json")));
        JsonElement sheets = answers.RootElement.GetProperty("sheets");
        int first = Sheets.TakeWhile(name => name != sheet).Sum(name => sheets.GetProperty(name).GetArrayLength());
        IReadOnlyList<IrPage> pages = LayoutEngineRun.Layout(Fixture).Result.Ir.Pages;

        int at = first;
        foreach (JsonElement excel in sheets.GetProperty(sheet).EnumerateArray())
        {
            string page = $"{sheet}, page {at - first + 1}";
            Line[] ours = Lines(pages[at++]);
            Line[] theirs = [.. excel.EnumerateArray().Select(static line => new Line(
                line[0].GetString()!, line[1].GetDouble(), line[2].GetDouble(), line[3].GetDouble()))];

            ours.Select(static line => line.Text).ShouldBe(theirs.Select(static line => line.Text), page);
            foreach ((Line own, Line expected) in ours.Zip(theirs))
            {
                string where = $"{page}, {expected.Text}";
                own.LeftPt.ShouldBe(expected.LeftPt, Tolerance, $"left end, {where}");
                own.RightPt.ShouldBe(expected.RightPt, Tolerance, $"right end, {where}");
                own.BaselinePt.ShouldBe(expected.BaselinePt, 0.3, $"baseline, {where}");
            }
        }
    }

    [Fact]
    public void Nothing_is_reported_of_what_stands_where_Excel_prints_it()
    {
        LayoutEngineRun.Layout(Fixture).Report.Features
            .ShouldNotContain(static feature => feature.Status == FeatureStatus.Approximated);
    }

    /// <summary>What is seen on a page, one line for each baseline. A text of one letter is a mark and is left out.</summary>
    private static Line[] Lines(IrPage page)
    {
        List<Line> runs = [];
        Stack<IrRect> clips = new([new IrRect(0.0, 0.0, page.WidthPt, page.HeightPt)]);
        foreach (IrOp op in page.Ops)
        {
            switch (op)
            {
                case IrSaveOp:
                    clips.Push(clips.Peek());
                    break;

                case IrRestoreOp:
                    clips.Pop();
                    break;

                case IrClipRectOp clip:
                    IrRect outer = clips.Pop();
                    double left = Math.Max(outer.X, clip.Rect.X);
                    double top = Math.Max(outer.Y, clip.Rect.Y);
                    clips.Push(new IrRect(
                        left,
                        top,
                        Math.Min(outer.X + outer.W, clip.Rect.X + clip.Rect.W) - left,
                        Math.Min(outer.Y + outer.H, clip.Rect.Y + clip.Rect.H) - top));
                    break;

                case IrTextOp text when text.Unicode.Trim() is { } letters && (letters.Length > 1 || letters is "#" or "7" or "$"):
                    IrRect seen = clips.Peek();
                    int blanks = text.Unicode.Length - text.Unicode.TrimEnd().Length;
                    var run = new Line(
                        string.Concat(letters.Where(static letter => !char.IsWhiteSpace(letter))),
                        Math.Max(text.XPt, seen.X),
                        Math.Min(text.XPt + text.Glyphs.SkipLast(blanks).Sum(static glyph => glyph.AdvPt), seen.X + seen.W),
                        text.YBaselinePt);
                    if (run.RightPt > run.LeftPt && run.BaselinePt > seen.Y)
                    {
                        runs.Add(run);
                    }

                    break;

                default:
                    break;
            }
        }

        return
        [
            .. runs.GroupBy(static run => Math.Round(run.BaselinePt, 1)).OrderBy(static line => line.Key).Select(static line => new Line(
                string.Concat(line.OrderBy(static run => run.LeftPt).Select(static run => run.Text)),
                line.Min(static run => run.LeftPt),
                line.Max(static run => run.RightPt),
                line.Key)),
        ];
    }

    private sealed record Line(string Text, double LeftPt, double RightPt, double BaselinePt);
}
