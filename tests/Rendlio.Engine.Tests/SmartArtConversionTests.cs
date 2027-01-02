using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Rendlio.Ir;
using Rendlio.Layout;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Engine.Tests;

/// <summary>
/// FS-19 §9.4 through a conversion: a SmartArt diagram is drawn from the finished drawing the file brings,
/// where Excel's own page has it. The workbook is <c>LAY/smartart</c>, five diagrams that Excel laid out,
/// saved and printed, and what these tests change in it.
/// </summary>
/// <remarks>
/// The numbers were read out of Excel's PDF (16.0.20625), in points on the page. Excel lays its text out in
/// Arial and this engine in the face that has Arial's widths, so the texts can be compared as well.
/// </remarks>
public sealed class SmartArtConversionTests
{
    private const string Fixture = "LAY/smartart";

    private const uint Blue = 0x4472_C4FFu;
    private const uint Teal = 0x28A0_A0FFu;
    private const uint Orange = 0xED7D_31FFu;
    private const uint Green = 0x5A8C_28FFu;
    private const uint Ground = 0xFFF0_C0FFu;
    private const uint Red = 0xC000_00FFu;
    private const uint Ink = 0x2030_40FFu;

    [Fact]
    public void The_shapes_stand_where_Excel_lays_them_out()
    {
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx"));
        IReadOnlyList<IrPage> pages = Pages(run);
        pages.Count.ShouldBe(5);

        // Row: a background as large as the frame, three boxes and an arrow between each two.
        Boxes(pages[0], Ground).ShouldMatch((60, 72, 360, 120));
        Boxes(pages[0], Blue).ShouldMatch((60.32, 72, 94.57, 120), (192.71, 72, 94.57, 120), (325.11, 72, 94.57, 120));
        Boxes(pages[0], Orange).ShouldMatch((154.89, 78, 37.82, 108), (287.29, 78, 37.82, 108));
        Words(pages[0]).ShouldMatch(("Plan", 91.56, 136.94), ("Build ", 222.17, 128.66), ("with care", 208.01, 145.22), ("Check", 349.80, 136.94));

        // Tree: the lines are freeforms whose points are in EMU (§2.3 rule 3).
        Boxes(pages[1], Teal).ShouldMatch((187.09, 103.22, 105.82, 52.91));
        Boxes(pages[1], Blue).ShouldMatch((60.10, 187.87, 105.82, 52.91), (187.09, 187.87, 105.82, 52.91), (314.07, 187.87, 105.82, 52.91));
        Boxes(pages[1], Ink).ShouldMatch((113.02, 156.13, 126.98, 31.74), (240, 156.13, 0, 31.74), (240, 156.13, 126.98, 31.74));
        Words(pages[1]).ShouldMatch(("Head", 220.94, 134.62), ("North", 93.55, 219.29), ("South", 219.14, 219.29), ("West", 348.91, 219.29));

        // Turned: the shapes lie a quarter turn round and their texts are upright, in a box of their own.
        Boxes(pages[2], Blue).ShouldMatch((60.15, 72, 99.90, 140), (160.05, 72, 99.90, 140), (259.95, 72, 99.90, 140));
        Words(pages[2]).ShouldMatch(("Up", 99.84, 159.43), ("And", 195.82, 159.43), ("Away", 290.69, 159.43));

        // Group: the diagram was laid out for the size the group gives it.
        Boxes(pages[3], Blue).ShouldMatch((60.04, 74.40, 79.97, 115.20), (171.99, 74.40, 79.97, 115.20));
        Boxes(pages[3], Orange).ShouldMatch((140.01, 103.20, 31.98, 57.60));
        Boxes(pages[3], Green).ShouldMatch((264, 102, 36, 60));
        Words(pages[3]).ShouldMatch(("One", 84.91, 136.94), ("Two", 197.38, 136.94));
    }

    /// <summary>The background is under the shapes and the outline of the whole is over them.</summary>
    [Fact]
    public void The_outline_of_a_diagram_is_drawn_last()
    {
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx"));

        uint[] colours = [.. Pages(run)[0].Ops.Select(static op => Painted(op)?.Colour).OfType<uint>().Where(static colour => colour is Ground or Blue or Red)];
        colours.First(static colour => colour != Blue).ShouldBe(Ground);
        colours[^1].ShouldBe(Red);
        colours.Count(static colour => colour == Blue).ShouldBe(3);
    }

    /// <summary>
    /// A diagram is never drawn as if that were all: Excel lays it out anew for the page, so each one is
    /// <c>approximated</c> and says so, in a group under its own name. Both verbs say the same.
    /// </summary>
    [Fact]
    public void Every_diagram_is_reported_as_approximated()
    {
        string input = Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx");
        using ConversionRunResult run = ConversionRun.Run(path: input);

        FeatureEntry entry = run.Report.Features.Single(static feature => feature.Id == Features.F_LAY_Smartart);
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Count.ShouldBe(5);
        entry.Detail.ShouldNotBeNull().ShouldContain("lays a diagram out anew");
        entry.Locations.Select(static where => (where.Sheet, where.ObjectId)).ShouldBe(
            [("Row", "Steps"), ("Tree", "People"), ("Turned", "Tags"), ("Group", "Inner"), ("Pictures", "Photos")],
            ignoreOrder: true);
        run.Outcome.ExitCode.ShouldBe(1);

        // The group round one of them is drawn as it is: what its diagram lacks is the diagram's.
        run.Report.Features.ShouldNotContain(static feature =>
            feature.Id == Features.F_LAY_GroupShape && feature.Status != FeatureStatus.Rendered);
    }

    /// <summary>
    /// The scene of a diagram stands in its style, which the finished drawing does not name: a shape of it with an
    /// <c>a:sp3d</c> may be turned in space or lit in Excel, and the report says that it is not here. An empty one states nothing.
    /// </summary>
    /// <param name="body">What the first box has besides its fill.</param>
    /// <param name="reported">Whether the report names it.</param>
    [Theory]
    [InlineData("<a:sp3d prstMaterial=\"metal\"><a:bevelT w=\"88900\" h=\"88900\"/></a:sp3d>", true)]
    [InlineData("<a:sp3d z=\"190500\" extrusionH=\"12700\"/>", true)]
    [InlineData("<a:sp3d/>", false)]
    public void The_scene_of_a_diagram_is_reported_as_missing(string body, bool reported)
    {
        using var directory = new OutputDirectory();
        string input = Changed(directory, ("xl/diagrams/drawing1.xml", text => Once(text, "^(.*?)(</dsp:spPr>)", "$1" + body + "$2")));
        using ConversionRunResult run = ConversionRun.Run(path: input);

        run.Report.Warnings.Count(static warning => warning.Code == ShapeWarnings.EffectsNotRendered).ShouldBe(reported ? 1 : 0);
    }

    /// <summary>
    /// A diagram in a group that has no box there, or one without an area, is left out under its own name, and the shape
    /// beside it is drawn.
    /// </summary>
    /// <param name="pattern">What to look for in the group's drawing.</param>
    /// <param name="replacement">What to put there.</param>
    [Theory]
    [InlineData("<xdr:xfrm>.*?</xdr:xfrm>", "<xdr:xfrm/>")]
    [InlineData("<a:ext cx=\"4064000\" cy=\"1524000\"/>", "<a:ext cx=\"0\" cy=\"1524000\"/>")]
    public void A_diagram_without_a_box_in_its_group_is_skipped(string pattern, string replacement)
    {
        using var directory = new OutputDirectory();
        string input = Changed(directory, ("xl/drawings/drawing4.xml", text => Once(text, pattern, replacement)));
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: input);
        IrPage page = Pages(run)[3];

        Boxes(page, Blue).ShouldBeEmpty();
        Boxes(page, Green).ShouldMatch((264, 102, 36, 60));
        run.Report.Features.Single(static feature => feature.Id == Features.F_LAY_Smartart && feature.Status == FeatureStatus.Skipped)
            .Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("Inner");
    }

    /// <summary>
    /// Paper is not the screen: a frame between cells prints some hundredths larger or smaller than it was
    /// laid out for. The drawing is scaled by the side its shapes fill and stays in the middle, and the points
    /// of its freeforms with it. Excel's own answers for the same two frames.
    /// </summary>
    [Fact]
    public void A_frame_that_prints_a_little_larger_takes_its_shapes_along()
    {
        using var directory = new OutputDirectory();
        string input = Changed(directory, ("xl/drawings/drawing1.xml", Resize(1.04, 1.04)), ("xl/drawings/drawing2.xml", Resize(1.05, 1.03)));
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: input);
        IReadOnlyList<IrPage> pages = Pages(run);

        Boxes(pages[0], Blue).ShouldMatch((60.33, 72, 98.35, 124.80), (198.02, 72, 98.36, 124.80), (335.72, 72, 98.35, 124.80));
        Boxes(pages[1], Teal).ShouldMatch((193.44, 102.77, 111.11, 55.56));
        Boxes(pages[1], Ink).ShouldMatch((115.67, 158.33, 133.33, 33.34), (249, 158.33, 0, 33.34), (249, 158.33, 133.33, 33.34));
        Words(pages[1]).ShouldMatch(("Head", 229.92, 135.50), ("North", 96.22, 224.40), ("South", 228.12, 224.40), ("West", 364.25, 224.40));
    }

    /// <summary>
    /// The size a drawing was made for is that of its shapes as they lie on the page, a quarter turn round; and what a
    /// frame has more on the one side than on the other is left free on both sides of the shapes.
    /// </summary>
    [Fact]
    public void Turned_shapes_and_free_room_count_as_they_lie_on_the_page()
    {
        using var directory = new OutputDirectory();
        string input = Changed(directory, ("xl/drawings/drawing1.xml", Resize(1.06, 1.0)), ("xl/drawings/drawing3.xml", Resize(1.05, 1.0)));
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: input);
        IReadOnlyList<IrPage> pages = Pages(run);

        // 360 pt became 381.6, and the middle of the row is the middle of that.
        (double x, _, double width, _) = Boxes(pages[0], Blue)[1];
        (x + (width / 2.0)).ShouldBe(60.0 + (381.6 / 2.0), 0.1);

        // As high as before, so nothing grows, and the 15 pt more of width are free on both sides.
        Boxes(pages[2], Blue).ShouldMatch((67.65, 72, 99.90, 140), (167.55, 72, 99.90, 140), (267.45, 72, 99.90, 140));
    }

    /// <summary>Where a page break cuts a diagram, each page has the texts of the shapes that show there (§10.1).</summary>
    [Fact]
    public void A_diagram_over_a_page_break_has_each_text_once()
    {
        using var directory = new OutputDirectory();
        string input = Changed(directory, ("xl/drawings/drawing1.xml", static text => Once(text, "<xdr:pos x=\"304800\"", "<xdr:pos x=\"3365500\"")));
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: input);
        IReadOnlyList<IrPage> pages = Pages(run);

        // The break goes through the second box, behind its letters. Excel's two pages have the same.
        pages.Count.ShouldBe(6);
        Boxes(pages[0], Blue).Count.ShouldBe(3);
        Words(pages[0]).Select(static word => word.Text).ShouldBe(["Plan", "Build ", "with care"]);
        Words(pages[1]).Select(static word => word.Text).ShouldBe(["Check"]);
    }

    /// <summary>The pictures of a diagram's shapes are named by the drawing they stand in, not by the sheet's.</summary>
    [Fact]
    public void A_diagram_brings_its_pictures()
    {
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx"));

        Pages(run)[4].Ops.OfType<IrImageOp>().ShouldNotBeEmpty();
        run.Report.Warnings.Select(static warning => warning.Code).ShouldNotContain(ShapeWarnings.PictureFillNotRendered);
    }

    /// <summary>
    /// A drawing that was made for a much larger frame is not pressed into this one: it is drawn as it
    /// stands, and the entry says that it reaches out.
    /// </summary>
    [Fact]
    public void A_drawing_made_for_another_size_is_drawn_as_it_stands_and_named()
    {
        using var directory = new OutputDirectory();
        string input = Changed(directory, ("xl/drawings/drawing1.xml", Resize(0.6, 0.6)), ("xl/drawings/drawing2.xml", Resize(0.6, 0.6)));
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: input);

        Boxes(Pages(run)[1], Teal).ShouldMatch((187.09, 103.22, 105.82, 52.91));
        FeatureEntry entry = run.Report.Features.Single(static feature => feature.Id == Features.F_LAY_Smartart);
        entry.Count.ShouldBe(5);
        entry.Detail.ShouldNotBeNull().ShouldContain("made for a frame of another size");
        Diagnosed(input).ShouldBe(run.Report.Features.Single(static feature => feature.Id == Features.F_LAY_Smartart).Status);
    }

    /// <summary>
    /// Without a finished drawing nothing can be drawn, and the report says so: where the data name none,
    /// where the drawing part's relationships have none under that name, and where it holds no shape.
    /// </summary>
    /// <param name="part">The part to change.</param>
    /// <param name="pattern">What to look for in it.</param>
    /// <param name="replacement">What to put there.</param>
    [Theory]
    [InlineData("xl/diagrams/data2.xml", "<dgm:extLst>.*?</dgm:extLst>", "")]
    [InlineData("xl/drawings/_rels/drawing2.xml.rels", "(Id=\")(rId\\d+)(\" Type=\"[^\"]*diagramDrawing\")", "$1gone$3")]
    [InlineData("xl/diagrams/drawing2.xml", "<dsp:sp .*</dsp:sp>", "")]
    [InlineData("xl/diagrams/drawing2.xml", "<dsp:spTree>.*</dsp:spTree>", "")]
    public void A_diagram_without_a_finished_drawing_is_not_drawn_and_named(string part, string pattern, string replacement)
    {
        using var directory = new OutputDirectory();
        string input = Changed(directory, (part, text => Once(text, pattern, replacement)));
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: input);

        Boxes(Pages(run)[1], Teal).ShouldBeEmpty();
        FeatureEntry lost = run.Report.Features.Single(static feature =>
            feature.Id == Features.F_LAY_Smartart && feature.Status == FeatureStatus.Unsupported);
        lost.Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("People");
        run.Outcome.ExitCode.ShouldBe(2);
    }

    /// <summary>A drawing part that is no XML is one part lost, not the workbook.</summary>
    [Fact]
    public void A_drawing_part_that_does_not_parse_costs_its_diagram_alone()
    {
        using var directory = new OutputDirectory();
        string input = Changed(directory, ("xl/diagrams/drawing2.xml", static text => text.Replace("</dsp:drawing>", string.Empty, StringComparison.Ordinal)));
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: input);

        Boxes(Pages(run)[2], Blue).Count.ShouldBe(3);
        run.Report.Warnings.Select(static warning => warning.Code).ShouldContain(ParseWarnings.MalformedOptionalPart);
        run.Outcome.ExitCode.ShouldBe(2);
    }

    /// <summary>
    /// Shapes of no size, of a size below nothing and of one that no page has room for are drawn or left out like
    /// any other shape's; the scale of the diagram is taken from its shapes, and none of these gives it one.
    /// </summary>
    /// <param name="x">Every shape's <c>a:off/@x</c>.</param>
    /// <param name="size">Every shape's width and height.</param>
    [Theory]
    [InlineData("2286000", "0")]
    [InlineData("0", "0")]
    [InlineData("0", "-1200000")]
    [InlineData("-9223372036854775808", "9223372036854775807")]
    [InlineData("1", "100000000000000000000000")]
    public void A_drawing_whose_shapes_have_no_usable_size_is_no_fault(string x, string size)
    {
        using var directory = new OutputDirectory();
        string input = Changed(directory, ("xl/diagrams/drawing2.xml", text => Regex.Replace(
            text,
            """<a:off x="-?\d+" y="-?\d+"/><a:ext cx="\d+" cy="\d+"/>""",
            $"<a:off x=\"{x}\" y=\"{x}\"/><a:ext cx=\"{size}\" cy=\"{size}\"/>")));
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: input);

        run.Outcome.ExitCode.ShouldBeInRange(1, 2);
        Boxes(Pages(run)[2], Blue).Count.ShouldBe(3);
    }

    /// <summary>A diagram that Excel does not show is a skipped one, drawing or not.</summary>
    [Fact]
    public void A_hidden_diagram_is_skipped()
    {
        using var directory = new OutputDirectory();
        string input = Changed(directory, ("xl/drawings/drawing2.xml", static text => Once(text, "name=\"People\"", "name=\"People\" hidden=\"1\"")));
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: input);

        Pages(run).SelectMany(static page => Boxes(page, Teal)).ShouldBeEmpty();
        run.Report.Features.Single(static feature => feature.Id == Features.F_LAY_Smartart && feature.Status == FeatureStatus.Skipped)
            .Locations.ShouldHaveSingleItem().ObjectId.ShouldBe("People");
    }

    /// <summary>
    /// The group round a diagram may be turned or mirrored: the diagram moves with its middle and stays
    /// upright, as a chart does. Read off Excel's page of the same workbook.
    /// </summary>
    [Fact]
    public void A_diagram_in_a_mirrored_group_changes_its_place_and_nothing_else()
    {
        using var directory = new OutputDirectory();
        string input = Changed(directory, ("xl/drawings/drawing4.xml", static text => Once(text, "(<xdr:grpSpPr[^>]*>\\s*<a:xfrm)", "$1 flipH=\"1\"")));
        using ConversionRunResult run = ConversionRun.Run(emitIr: true, path: input);
        IrPage page = Pages(run)[3];

        Boxes(page, Green).ShouldMatch((60, 102, 36, 60));
        Boxes(page, Blue).ShouldMatch((108.04, 74.40, 79.97, 115.20), (219.99, 74.40, 79.97, 115.20));
        Words(page).Select(static word => word.Text).ShouldBe(["One", "Two"]);
    }

    private static IReadOnlyList<IrPage> Pages(ConversionRunResult run) =>
        IrJson.ReadUtf8(File.ReadAllBytes(run.Output.PathTo(ConversionRun.IrName))).Pages;

    /// <summary>The boxes painted in one colour, in the order they are painted.</summary>
    private static List<(double X, double Y, double W, double H)> Boxes(IrPage page, uint colour) =>
        [.. page.Ops.Select(Painted).Where(painted => painted?.Colour == colour).Select(static painted => painted!.Value.Box)];

    private static List<(string Text, double X, double Baseline)> Words(IrPage page) =>
        [.. page.Ops.OfType<IrTextOp>().Where(static op => op.Unicode != "1" && op.Unicode.Trim().Length > 0).Select(static op => (op.Unicode, op.XPt, op.YBaselinePt))];

    private static (uint Colour, (double X, double Y, double W, double H) Box)? Painted(IrOp op) => op switch
    {
        IrFillRectOp rect => (rect.Rgba, (rect.Rect.X, rect.Rect.Y, rect.Rect.W, rect.Rect.H)),
        IrFillPathOp fill => (fill.Rgba, Bounds(fill.Path)),
        IrStrokePathOp stroke => (stroke.Rgba, Bounds(stroke.Path)),
        _ => null,
    };

    private static (double X, double Y, double W, double H) Bounds(IEnumerable<IrPathSeg> path)
    {
        (double X, double Y)[] points =
        [
            .. path.SelectMany(static segment => Enumerable.Range(0, segment.Args.Length / 2)
                .Select(at => (segment.Args[at * 2], segment.Args[(at * 2) + 1]))),
        ];

        double left = points.Min(static point => point.X);
        double top = points.Min(static point => point.Y);
        return (left, top, points.Max(static point => point.X) - left, points.Max(static point => point.Y) - top);
    }

    private static FeatureStatus Diagnosed(string input)
    {
        return ConversionEngine.Convert(
            ConversionRun.Request(input, ConversionRun.Options()) with { Mode = ReportMode.Diagnose },
            WorkbookInspection.ForFile(input, RecalcEngineSources.None),
            static _ => { }).Report.Features.Single(static feature => feature.Id == Features.F_LAY_Smartart).Status;
    }

    /// <summary>A change that gives the one absolute anchor of a drawing another size.</summary>
    private static Func<string, string> Resize(double across, double down) => text => Regex.Replace(
        text,
        "(<xdr:pos[^>]*/><xdr:ext cx=\")(\\d+)(\" cy=\")(\\d+)",
        match => match.Groups[1].Value
            + Math.Round(long.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture) * across).ToString(CultureInfo.InvariantCulture)
            + match.Groups[3].Value
            + Math.Round(long.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture) * down).ToString(CultureInfo.InvariantCulture));

    private static string Once(string text, string pattern, string replacement)
    {
        Regex.Count(text, pattern, RegexOptions.Singleline).ShouldBe(1, pattern);
        return Regex.Replace(text, pattern, replacement, RegexOptions.Singleline);
    }

    /// <summary>A copy of the workbook with some of its parts changed.</summary>
    private static string Changed(OutputDirectory directory, params (string Part, Func<string, string> Change)[] changes)
    {
        string path = directory.PathTo("input.xlsx");
        File.Copy(Path.Combine(RepoPaths.Fixture(Fixture), "input.xlsx"), path);
        File.SetAttributes(path, FileAttributes.Normal);
        using ZipArchive package = ZipFile.Open(path, ZipArchiveMode.Update);
        foreach ((string part, Func<string, string> change) in changes)
        {
            ZipArchiveEntry entry = package.GetEntry(part).ShouldNotBeNull(part);
            string before;
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
            {
                before = reader.ReadToEnd();
            }

            string after = change(before);
            after.ShouldNotBe(before, part);
            entry.Delete();
            using Stream stream = package.CreateEntry(part).Open();
            stream.Write(Encoding.UTF8.GetBytes(after));
        }

        return path;
    }
}

/// <summary>Comparisons with numbers read off a page of Excel's.</summary>
internal static class ExcelPageAssertions
{
    /// <summary>How far a side of a box may stand from where Excel has it.</summary>
    private const double Near = 0.15;

    /// <summary>
    /// The same for the first letter of a line in the middle of its box: Excel rounds each letter to the 600 dots
    /// an inch of its export, and half of a line of them is on the left.
    /// </summary>
    private const double NearText = 0.25;

    internal static void ShouldMatch(this IReadOnlyList<(double X, double Y, double W, double H)> actual, params (double X, double Y, double W, double H)[] expected)
    {
        actual.Count.ShouldBe(expected.Length);
        for (int at = 0; at < expected.Length; at++)
        {
            actual[at].X.ShouldBe(expected[at].X, Near, $"left of box {at}");
            actual[at].Y.ShouldBe(expected[at].Y, Near, $"top of box {at}");
            actual[at].W.ShouldBe(expected[at].W, Near, $"width of box {at}");
            actual[at].H.ShouldBe(expected[at].H, Near, $"height of box {at}");
        }
    }

    internal static void ShouldMatch(this IReadOnlyList<(string Text, double X, double Baseline)> actual, params (string Text, double X, double Baseline)[] expected)
    {
        actual.Select(static word => word.Text).ShouldBe(expected.Select(static word => word.Text));
        for (int at = 0; at < expected.Length; at++)
        {
            actual[at].X.ShouldBe(expected[at].X, NearText, expected[at].Text);
            actual[at].Baseline.ShouldBe(expected[at].Baseline, NearText, expected[at].Text);
        }
    }
}
