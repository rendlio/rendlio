using System.Text.Json;
using Rendlio.Ir;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/LAY/notes-at-end</c> and <c>LAY/notes-as-displayed</c>: the notes stand on the pages of a sheet and
/// behind them as in Excel's own PDF export (FS-03 §16), word by word and box by box.
/// </summary>
public sealed class NotesFixtureTests
{
    private const string AtEnd = "notes-at-end";
    private const string AsDisplayed = "notes-as-displayed";

    /// <summary>How far off a word or an edge may be, in printer pixels of 0.12 pt.</summary>
    private const double Near = 3.5;

    /// <summary>The offset of one pixel into a row is as wide as six of the printer, and Excel prints it as four.</summary>
    private const double NearOffset = 7.5;

    /// <summary>The header stands above this. Its place is not asked for: it is no matter of the notes.</summary>
    private const double HeaderEnds = 420.0;

    private static readonly Dictionary<string, Printed> Fixtures = new() { [AtEnd] = new Printed(AtEnd), [AsDisplayed] = new Printed(AsDisplayed) };

    public static TheoryData<string, string> Sheets
    {
        get
        {
            var all = new TheoryData<string, string>();
            foreach ((string name, Printed fixture) in Fixtures)
            {
                foreach (JsonProperty sheet in fixture.Excel.EnumerateObject())
                {
                    all.Add(name, sheet.Name);
                }
            }

            return all;
        }
    }

    /// <summary>
    /// Every page has the words of Excel's page and no other, each in its place, bold where Excel's is and in its colour:
    /// the header, which counts the pages of notes too, the cells and the notes.
    /// </summary>
    [Theory]
    [MemberData(nameof(Sheets))]
    public void Every_word_stands_where_Excel_prints_it(string fixture, string sheet)
    {
        (IrPage[] pages, JsonElement[] excel) = Fixtures[fixture].Sheet(sheet);

        pages.Length.ShouldBe(excel.Length);
        foreach ((IrPage page, JsonElement expected) in pages.Zip(excel))
        {
            List<Word> ours = Words(page, Fixtures[fixture].Ours.Ir.Fonts);
            foreach (JsonElement entry in expected.GetProperty("words").EnumerateArray())
            {
                Word word = Read(entry);
                bool header = word.Y < HeaderEnds;
                Word? found = ours.Where(one => one.Text == word.Text && one.Y < HeaderEnds == header)
                    .MinBy(one => Math.Abs(one.X - word.X) + Math.Abs(one.Y - word.Y));
                found.ShouldNotBeNull($"{word} is missing of {string.Join(' ', ours)}");
                if (!header)
                {
                    found.X.ShouldBe(word.X, Near, word.ToString());
                    found.Y.ShouldBe(word.Y, Near, word.ToString());
                }

                (found.IsBold, found.Colour).ShouldBe((word.IsBold, word.Colour), word.ToString());
                ours.Remove(found);
            }

            ours.ShouldBeEmpty();
        }

        static Word Read(JsonElement entry)
        {
            string[] look = [.. entry.EnumerateArray().Skip(3).Select(static one => one.GetString()!)];
            return new Word(
                entry[0].GetString()!,
                entry[1].GetDouble(),
                entry[2].GetDouble(),
                look.Contains("bold"),
                look.FirstOrDefault(static one => one.StartsWith('#')) ?? "#000000");
        }
    }

    /// <summary>The line to the cell, its arrow, the shadow, the fill and the outline of each box, in the order they are painted in.</summary>
    [Theory]
    [MemberData(nameof(Sheets))]
    public void Every_box_is_painted_as_Excel_paints_it(string fixture, string sheet)
    {
        (IrPage[] pages, JsonElement[] excel) = Fixtures[fixture].Sheet(sheet);

        foreach ((IrPage page, JsonElement expected) in pages.Zip(excel))
        {
            Shape[] theirs = [.. expected.GetProperty("shapes").EnumerateArray().Select(Read)];
            Shape[] ours = [.. Shapes(page)];

            ours.Select(static shape => shape.Kind).ShouldBe(theirs.Select(static shape => shape.Kind));
            foreach ((Shape shape, Shape their) in ours.Zip(theirs))
            {
                double near = sheet == "corners" ? NearOffset : Near;
                shape.At.Zip(their.At).ShouldAllBe(pair => Math.Abs(pair.First - pair.Second) <= near, $"{shape} is {their}");
                shape.WidthPt.ShouldBe(their.WidthPt, 0.03, shape.ToString());
                shape.Dash.ShouldBe(their.Dash, shape.ToString());

                // Excel's arrow is a picture, whose colour the PDF does not say.
                if (shape.Kind != "arrow")
                {
                    shape.Colour.ShouldBe(their.Colour, shape.ToString());
                }
            }
        }

        static Shape Read(JsonElement entry) => new(
            entry[0].GetString()!,
            [.. entry.EnumerateArray().Skip(1).Take(4).Select(static one => one.GetDouble())],
            entry.GetArrayLength() > 5 ? entry[5].GetString() : null,
            entry.GetArrayLength() > 6 ? entry[6].GetDouble() : 0.0,
            entry.GetArrayLength() > 7 ? string.Join(' ', entry[7].EnumerateArray().Select(static one => one.GetDouble())) : null);
    }

    /// <summary>The arrow is as black or as coloured as the line it ends.</summary>
    [Fact]
    public void An_arrow_has_the_colour_of_its_line()
    {
        Shape[] shapes = [.. Fixtures[AsDisplayed].Ours.Ir.Pages.SelectMany(Shapes)];
        (string? Line, string? Arrow)[] pairs =
        [
            .. shapes.Zip(shapes.Skip(1))
                .Where(static pair => pair.First.Kind == "line" && pair.Second.Kind == "arrow")
                .Select(static pair => (pair.First.Colour, pair.Second.Colour)),
        ];

        pairs.Length.ShouldBeGreaterThan(20);
        pairs.ShouldAllBe(static pair => pair.Line == pair.Arrow);
        pairs.Select(static pair => pair.Line).Distinct().ShouldBe(["#000000ff", "#0000ffff", "#008000ff"]);
    }

    /// <summary>
    /// The line and its arrow are cut where the cells of the page end. On the sheet "area" those are A1:C4, and the arrow
    /// of the second box, on the paper, is not seen.
    /// </summary>
    [Fact]
    public void A_line_ends_where_the_cells_of_the_page_end()
    {
        (IrPage[] pages, _) = Fixtures[AsDisplayed].Sheet("area");
        IReadOnlyList<IrOp> ops = pages[0].Ops;

        IrRect[] cuts = [.. Enumerable.Range(1, ops.Count - 1).Where(at => ops[at] is IrLineOp).Select(at => ops[at - 1].ShouldBeOfType<IrClipRectOp>().Rect)];

        cuts.Length.ShouldBe(2);
        foreach (IrRect cut in cuts)
        {
            Px(cut.X, cut.Y, cut.X + cut.W, cut.Y + cut.H).Select(static one => Math.Round(one)).ShouldBe([420.0, 450.0, 1722.0, 934.0]);
        }
    }

    /// <summary>Everything in the two workbooks is printed as in Excel, and the report says that and nothing else of the notes.</summary>
    [Theory]
    [InlineData(AtEnd, 12)]
    [InlineData(AsDisplayed, 17)]
    public void The_report_names_the_notes_as_printed_once_for_each_sheet_that_prints_any(string fixture, int sheets)
    {
        CompatibilityReport built = LayoutReport.Seal(Fixtures[fixture].Report);

        built.Feature(Features.F_LAY_CommentsPrint, FeatureStatus.Rendered).ShouldNotBeNull().Count.ShouldBe(sheets);
        built.Feature(Features.F_LAY_CommentsPrint, FeatureStatus.Approximated).ShouldBeNull();
        built.Feature(Features.F_LAY_CommentsPrint, FeatureStatus.Unsupported).ShouldBeNull();
        built.Warnings.ShouldNotContain(static warning => warning.Code == LayoutWarnings.CellCommentsNotSupported);
        built.Warnings.ShouldNotContain(static warning => warning.Code == LayoutWarnings.SheetHasNoPrintableContent);
    }

    /// <summary>The words of a page where their first letters begin. No word goes over from one run to the next.</summary>
    private static List<Word> Words(IrPage page, IReadOnlyList<IrFont> fonts)
    {
        List<Word> words = [];
        foreach (IrTextOp text in page.Ops.OfType<IrTextOp>())
        {
            text.Glyphs.Count.ShouldBe(text.Unicode.Length, "a letter of these texts is one glyph");
            bool bold = fonts.Single(font => font.Id == text.FontId).Weight >= 600;
            string colour = $"#{text.Rgba >> 8:x6}";
            double pen = text.XPt;
            int begin = -1;
            double at = 0.0;
            for (int index = 0; index <= text.Unicode.Length; index++)
            {
                bool blank = index == text.Unicode.Length || char.IsWhiteSpace(text.Unicode[index]);
                if (blank && begin >= 0)
                {
                    words.Add(new Word(text.Unicode[begin..index], at / PrintedGrid.PrinterPixelPt, text.YBaselinePt / PrintedGrid.PrinterPixelPt, bold, colour));
                    begin = -1;
                }
                else if (!blank && begin < 0)
                {
                    begin = index;
                    at = pen + text.Glyphs[index].DxPt;
                }

                pen += index < text.Glyphs.Count ? text.Glyphs[index].AdvPt : 0.0;
            }
        }

        return words;
    }

    /// <summary>What a page paints beside its letters: lines, arrows, fills and outlines.</summary>
    private static List<Shape> Shapes(IrPage page)
    {
        List<Shape> shapes = [];
        foreach (IrOp op in page.Ops)
        {
            switch (op)
            {
                case IrLineOp line when OnPaper([line.X1, line.X2], [line.Y1, line.Y2]):
                    shapes.Add(new Shape("line", Px(line.X1, line.Y1, line.X2, line.Y2), Colour(line.Rgba)));
                    break;

                case IrFillPathOp path:
                    (double[] x, double[] y) = Corners(path.Path);
                    if (OnPaper(x, y))
                    {
                        shapes.Add(new Shape("arrow", Px(x.Min(), y.Min(), x.Max(), y.Max()), Colour(path.Rgba)));
                    }

                    break;

                // Lower than this is the line under a text, and as large as the page is the paper.
                case IrFillRectOp { Rect.H: > 1.2 } fill when fill.Rect.W < page.WidthPt:
                    double[] at = Px(fill.Rect.X, fill.Rect.Y, fill.Rect.X + fill.Rect.W, fill.Rect.Y + fill.Rect.H);

                    // The shadow beside a box is an angle, which is written here as the bar below it and the one at its right.
                    if (shapes is [.., { Kind: "fill" } bar] && bar.Colour == Colour(fill.Rgba) && bar.At[2] == at[2] && Math.Abs(bar.At[1] - at[3]) < 0.01)
                    {
                        shapes[^1] = new Shape("angle", [bar.At[0], at[1], bar.At[2], bar.At[3]], bar.Colour);
                    }
                    else
                    {
                        shapes.Add(new Shape("fill", at, Colour(fill.Rgba)));
                    }

                    break;

                case IrStrokePathOp outline:
                    (x, y) = Corners(outline.Path);
                    shapes.Add(new Shape(
                        "outline",
                        Px(x.Min(), y.Min(), x.Max(), y.Max()),
                        Colour(outline.Rgba),
                        outline.WidthPt,
                        outline.Dash is { } dash ? string.Join(' ', dash) : null));
                    break;

                default:
                    break;
            }
        }

        return shapes;

        bool OnPaper(double[] x, double[] y) => x.Max() > 0.0 && x.Min() < page.WidthPt && y.Max() > 0.0 && y.Min() < page.HeightPt;
    }

    private static (double[] X, double[] Y) Corners(IReadOnlyList<IrPathSeg> path)
    {
        double[] numbers = [.. path.SelectMany(static segment => segment.Args)];
        return ([.. numbers.Where(static (_, at) => at % 2 == 0)], [.. numbers.Where(static (_, at) => at % 2 == 1)]);
    }

    private static double[] Px(params double[] points) => [.. points.Select(static point => point / PrintedGrid.PrinterPixelPt)];

    private static string Colour(uint rgba) => $"#{rgba:x8}";

    private sealed record Word(string Text, double X, double Y, bool IsBold, string Colour);

    private sealed record Shape(string Kind, double[] At, string? Colour, double WidthPt = 0.0, string? Dash = null)
    {
        public override string ToString() => $"{Kind} [{string.Join(' ', At.Select(static one => Math.Round(one, 1)))}] {Colour} {WidthPt} {Dash}";
    }

    /// <summary>One of the two workbooks: as it is laid out here, and what stands on Excel's pages.</summary>
    private sealed class Printed
    {
        internal Printed(string name)
        {
            string directory = $"spec/fixtures/LAY/{name}";
            Ours = PrintedGridFixtureTests.Lay(File.ReadAllBytes(RepoPaths.File($"{directory}/input.xlsx")), Report);
            Excel = JsonDocument.Parse(File.ReadAllBytes(RepoPaths.File($"{directory}/excel.json"))).RootElement.GetProperty("sheets");
        }

        internal ReportBuilder Report { get; } = new(LayoutEngineRun.Messages);

        internal LayoutResult Ours { get; }

        internal JsonElement Excel { get; }

        internal (IrPage[] Ours, JsonElement[] Excel) Sheet(string name)
        {
            int before = Ours.PageMaps.TakeWhile(map => map.SheetName != name).Sum(static map => map.PageCount);
            int own = Ours.PageMaps.Single(map => map.SheetName == name).PageCount;
            return ([.. Ours.Ir.Pages.Skip(before).Take(own)], [.. Excel.GetProperty(name).EnumerateArray()]);
        }
    }
}
