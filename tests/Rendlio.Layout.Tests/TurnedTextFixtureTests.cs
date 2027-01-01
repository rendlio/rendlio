using System.Globalization;
using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.2, §8.3, §8.6, §9.2 and §9.3 over Excel's own print: where the words of turned, stacked, justified, distributed
/// and repeated text stand, and what leans with a text at a slant.
/// </summary>
/// <remarks>
/// <c>spec/fixtures/LAY/turned-lines</c> and <c>spec/fixtures/LAY/spread-text</c> hold the workbooks and, in
/// <c>excel.json</c>, the places read off the PDF that Excel exported from them. Every word in them begins with the only
/// <c>l</c> it has, so the places of that letter are the places of the words; of stacked text it is every letter. All
/// places are in points from the corner of the first cell, whose row and column are grey for that purpose.
/// </remarks>
public sealed class TurnedTextFixtureTests
{
    private const string Turned = "LAY/turned-lines";
    private const string Spread = "LAY/spread-text";

    /// <summary>The advance of an <c>l</c> in the turned cells' font at their size, which has it in its middle.</summary>
    private const double AdvanceOfL = 470.0 / 2048.0 * 11.0;

    private static readonly uint[] Greys = [Rgba(0xE4E4E4), Rgba(0xD4D4D4)];
    private static readonly uint Blue = Rgba(0x0000FF);
    private static readonly uint White = Rgba(0xFFFFFF);

    /// <summary>
    /// How far a word or the end of a border may be from its place in Excel's print, in points. A text that keeps to an
    /// older rule is off by more than twice as much.
    /// </summary>
    private const double Tolerance = 1.1;

    /// <summary>The same for a sheet with a long text at 15 degrees: Excel sets turned letters closer, by up to 2 % (§8.6).</summary>
    private const double LongTolerance = 2.5;

    [Theory]
    [InlineData(Turned, "Wrapped", Tolerance)]
    [InlineData(Turned, "Stacked", Tolerance)]
    [InlineData(Turned, "Leaning", LongTolerance)]
    [InlineData(Turned, "Heads", Tolerance)]
    [InlineData(Turned, "Columns", Tolerance)]
    [InlineData(Spread, "Justified", Tolerance)]
    [InlineData(Spread, "Filled", Tolerance)]
    [InlineData(Spread, "Gaps", Tolerance)]
    [InlineData(Spread, "Pages", Tolerance)]
    [InlineData(Spread, "Pages 2", Tolerance)]
    [InlineData(Spread, "Pages 3", Tolerance)]
    public void Every_word_stands_where_Excel_prints_it(string fixture, string sheet, double tolerance)
    {
        (double X, double Y)[] excel = [.. Excel(fixture, sheet).GetProperty("letters").EnumerateArray().Select(Point)];
        List<(double X, double Y)> ours = Letters(Page(fixture, sheet), stacked: sheet is "Stacked" or "Columns");

        // Each of Excel's takes the nearest of ours, once.
        List<string> far = [];
        foreach ((double x, double y) in excel)
        {
            if (ours.Count == 0)
            {
                far.Add($"({x}, {y}) is not there");
                continue;
            }

            (double X, double Y) nearest = ours.MinBy(own => double.Hypot(own.X - x, own.Y - y));
            if (Math.Max(Math.Abs(nearest.X - x), Math.Abs(nearest.Y - y)) > tolerance)
            {
                far.Add($"({x}, {y}): the nearest is off by ({nearest.X - x:0.00}, {nearest.Y - y:0.00})");
            }

            ours.Remove(nearest);
        }

        far.ShouldBeEmpty();
        ours.ShouldBeEmpty("words that Excel does not print");
    }

    [Fact]
    public void Borders_lean_with_the_text_as_Excel_draws_them()
    {
        // A level or an upright line may be drawn in one stroke or cell by cell: without the seams it is the same line.
        double[][] excel = [.. Excel(Turned, "Leaning").GetProperty("borders").EnumerateArray()
            .Select(static line => (double[])[.. line.EnumerateArray().SelectMany(static end => new[] { Point(end).X, Point(end).Y })])];
        List<double[]> ours = Borders(Page(Turned, "Leaning"));

        foreach (double[] line in excel)
        {
            double[] nearest = ours.MinBy(own => own.Zip(line, static (one, other) => Math.Abs(one - other)).Max())!;
            nearest.Zip(line, static (one, other) => Math.Abs(one - other)).Max()
                .ShouldBeLessThan(Tolerance, $"[{string.Join(", ", line)}], the nearest is [{string.Join(", ", nearest.Select(static at => at.ToString("0.00", CultureInfo.InvariantCulture)))}]");
            ours.Remove(nearest);
        }

        ours.ShouldBeEmpty("lines that Excel does not draw");
    }

    [Fact]
    public void Fills_lean_with_the_text_as_Excel_paints_them()
    {
        // Three level lines through each row: which colour begins where.
        IrPage page = Page(Turned, "Leaning");
        foreach (JsonElement line in Excel(Turned, "Leaning").GetProperty("fills").EnumerateArray())
        {
            double y = line[0].GetDouble();
            (double X, string Colour)[] excel = [.. line[1].EnumerateArray().Select(static one => (one[0].GetDouble(), one[1].GetString()!))];
            (double X, string Colour)[] ours = Colours(page, y);

            ours.Select(static one => one.Colour).ShouldBe(excel.Select(static one => one.Colour), $"at {y}");
            for (int at = 0; at < excel.Length; at++)
            {
                ours[at].X.ShouldBe(excel[at].X, Tolerance, $"{excel[at].Colour} at {y}");
            }
        }
    }

    [Theory]
    [InlineData(Turned)]
    [InlineData(Spread)]
    public void Nothing_is_reported_of_what_stands_where_Excel_prints_it(string fixture)
    {
        // The East Asian letters of "Columns" are in no font of the package: another one draws them, and the report says so.
        LayoutEngineRun.Layout(fixture).Report.Features
            .Where(static feature => feature.Status is FeatureStatus.Approximated or FeatureStatus.Unsupported)
            .Select(static feature => feature.Id)
            .ShouldBe(fixture == Turned ? [Features.F_TXT_Cjk, Features.F_TXT_Shaping] : []);
    }

    private static JsonElement Excel(string fixture, string sheet)
    {
        using var answers = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.File($"spec/fixtures/{fixture}/excel.json")));
        return answers.RootElement.GetProperty("sheets").GetProperty(sheet).Clone();
    }

    private static (double X, double Y) Point(JsonElement pair) => (pair[0].GetDouble(), pair[1].GetDouble());

    private static IrPage Page(string fixture, string sheet) =>
        LayoutEngineRun.Layout(fixture).Result.Ir.Pages[Array.IndexOf(fixture == Turned
            ? ["Wrapped", "Stacked", "Leaning", "Heads", "Columns"]
            : ["Justified", "Filled", "Gaps", "Pages", "Pages 2", "Pages 3"], sheet)];

    private static uint Rgba(uint rgb) => (rgb << 8) | 0xFF;

    /// <summary>The corner of the first cell: every place counts from it.</summary>
    private static (double X, double Y) Corner(IrPage page)
    {
        IrRect[] ruler = [.. page.Ops.OfType<IrFillRectOp>().Where(static fill => Greys.Contains(fill.Rgba)).Select(static fill => fill.Rect)];
        return (ruler.Min(static box => box.X), ruler.Min(static box => box.Y));
    }

    private static List<(double X, double Y)> Letters(IrPage page, bool stacked)
    {
        (double left, double top) = Corner(page);
        List<(double X, double Y)> places = [];
        Stack<IrRect> clips = new([default]);

        // By glyph and not by character: two letters may share one.
        HashSet<(int Font, ushort Gid)> words =
            [.. page.Ops.OfType<IrTextOp>().Where(static text => text.Unicode[0] == 'l').Select(static text => (text.FontId, text.Glyphs[0].Gid))];
        foreach (IrOp op in page.Ops)
        {
            if (op is IrSaveOp)
            {
                clips.Push(clips.Peek());
            }
            else if (op is IrRestoreOp)
            {
                clips.Pop();
            }
            else if (op is IrClipRectOp own)
            {
                clips.Pop();
                clips.Push(own.Rect);
            }
            else if (op is IrTextOp { Unicode: not " " } text)
            {
                double x = text.XPt;
                foreach (IrGlyph glyph in text.Glyphs)
                {
                    if ((stacked || words.Contains((text.FontId, glyph.Gid))) && Written(clips.Peek(), x, text.YBaselinePt))
                    {
                        places.Add((x + (stacked ? glyph.AdvPt / 2.0 : 0.0) - left, text.YBaselinePt - top));
                    }

                    x += glyph.AdvPt;
                }
            }
            else if (op is IrFillPathOp path && path.Rgba == 0x000000FF)
            {
                places.AddRange(Stems(path).Where(stem => Written(clips.Peek(), stem.X, stem.Y)).Select(stem => (stem.X - left, stem.Y - top)));
            }
        }

        return places;
    }

    /// <summary>Excel does not write a letter that is cut off whole, above its cell or the page, below it or beside it.</summary>
    private static bool Written(IrRect clip, double x, double y) =>
        y > clip.Y + 1.0 && y < clip.Y + clip.H + 7.0 && x > clip.X - 1.0 && x < clip.X + clip.W;

    /// <summary>Where each <c>l</c> of a turned text begins: it is the one letter whose outline is a rectangle.</summary>
    private static IEnumerable<(double X, double Y)> Stems(IrFillPathOp op)
    {
        List<(double X, double Y)> contour = [];
        bool straight = true;
        foreach (IrPathSeg segment in op.Path)
        {
            switch (segment.Cmd)
            {
                case 'M':
                    contour = [(segment.Args[0], segment.Args[1])];
                    straight = true;
                    break;
                case 'L':
                    contour.Add((segment.Args[0], segment.Args[1]));
                    break;
                case 'Z':
                    (double X, double Y)[] corners = [.. contour.Distinct()];
                    if (straight && corners.Length == 4)
                    {
                        yield return Beginning(corners);
                    }

                    break;
                default:
                    straight = false;
                    break;
            }
        }
    }

    // The text runs across the long side of its stem, to the right or, at a right angle, up or down the page.
    private static (double X, double Y) Beginning((double X, double Y)[] corners)
    {
        (double X, double Y) one = corners[0];
        (double X, double Y)[] others = [.. corners[1..].OrderBy(corner => double.Hypot(corner.X - one.X, corner.Y - one.Y))];
        double width = double.Hypot(others[0].X - one.X, others[0].Y - one.Y);
        (double X, double Y) along = ((others[0].X - one.X) / width, (others[0].Y - one.Y) / width);
        (double X, double Y) up = (others[1].X - one.X, others[1].Y - one.Y);
        if (Math.Abs(along.X) < 1e-9 ? up.X * along.Y > 0.0 : along.X < 0.0)
        {
            along = (-along.X, -along.Y);
        }

        // Up from the baseline is a quarter turn against the clock from the way the text runs.
        (double X, double Y) foot = corners.MinBy(corner => (corner.X * along.X) + (corner.Y * along.Y) + ((corner.X * along.Y) - (corner.Y * along.X)));
        double before = (AdvanceOfL - width) / 2.0;
        return (foot.X - (before * along.X), foot.Y - (before * along.Y));
    }

    private static List<double[]> Borders(IrPage page)
    {
        (double left, double top) = Corner(page);
        List<double[]> leaning = [];
        List<(bool Level, double At, double Begin, double End)> straight = [];
        foreach (IrLineOp line in page.Ops.OfType<IrLineOp>().Where(static line => line.Rgba == Blue))
        {
            (double x1, double y1, double x2, double y2) = (line.X1 - left, line.Y1 - top, line.X2 - left, line.Y2 - top);
            if (Math.Min(Math.Abs(x1 - x2), Math.Abs(y1 - y2)) > 0.2)
            {
                leaning.Add(y1 > y2 ? [x1, y1, x2, y2] : [x2, y2, x1, y1]);
            }
            else if (Math.Abs(y1 - y2) <= 0.2)
            {
                straight.Add((true, y1, Math.Min(x1, x2), Math.Max(x1, x2)));
            }
            else
            {
                straight.Add((false, x1, Math.Min(y1, y2), Math.Max(y1, y2)));
            }
        }

        List<(bool Level, double At, double Begin, double End)> joined = [];
        foreach ((bool level, double at, double begin, double end) in straight.Order())
        {
            if (joined is [.., var last] && last.Level == level && Math.Abs(last.At - at) < 0.3 && begin < last.End + 0.3)
            {
                joined[^1] = last with { End = Math.Max(last.End, end) };
            }
            else
            {
                joined.Add((level, at, begin, end));
            }
        }

        leaning.AddRange(joined.Select(static line => line.Level
            ? (double[])[line.Begin, line.At, line.End, line.At]
            : [line.At, line.End, line.At, line.Begin]));
        return leaning;
    }

    private static (double X, string Colour)[] Colours(IrPage page, double y)
    {
        (double left, double top) = Corner(page);
        List<(double Low, double High, string Colour)> cuts = [];
        foreach (IrOp op in page.Ops)
        {
            (uint rgba, (double X, double Y)[] corners) = op switch
            {
                IrFillRectOp { Rect: IrRect box } fill =>
                    (fill.Rgba, [(box.X, box.Y), (box.X + box.W, box.Y), (box.X + box.W, box.Y + box.H), (box.X, box.Y + box.H)]),
                IrFillPathOp { Path.Count: <= 6 } path =>
                    (path.Rgba, [.. path.Path.Where(static segment => segment.Cmd != 'Z').Select(static segment => (segment.Args[0], segment.Args[1]))]),
                _ => (0u, Array.Empty<(double X, double Y)>()),
            };
            double[] sides =
            [
                .. corners.Zip(corners.Skip(1).Append(corners.FirstOrDefault()), (from, to) => (From: from, To: to))
                    .Where(side => side.From.Y <= y + top != side.To.Y <= y + top)
                    .Select(side => side.From.X + ((y + top - side.From.Y) / (side.To.Y - side.From.Y) * (side.To.X - side.From.X)) - left),
            ];
            if (sides.Length > 0 && !Greys.Contains(rgba) && rgba != White && rgba != 0x000000FF)
            {
                cuts.Add((sides.Min(), sides.Max(), (rgba >> 8).ToString("X6", CultureInfo.InvariantCulture)));
            }
        }

        double[] places = [.. cuts.SelectMany(static cut => new[] { cut.Low, cut.High }).Distinct().Order()];
        List<(double X, string Colour)> along = [];
        for (int at = 0; at < places.Length; at++)
        {
            double end = at + 1 < places.Length ? places[at + 1] : places[at] + 1.0;
            double middle = (places[at] + end) / 2.0;
            string colour = cuts.Where(cut => cut.Low <= middle && middle < cut.High).Select(static cut => cut.Colour).LastOrDefault(string.Empty);
            if (end - places[at] > 0.3 && (along.Count == 0 || along[^1].Colour != colour))
            {
                along.Add((places[at], colour));
            }
        }

        return [.. along];
    }
}
