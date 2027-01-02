using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.PaintedShape;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeLine = Rendlio.Model.ShapeLine;

namespace Rendlio.Layout.Tests;

/// <content>On how many pages a letter is drawn, and how many dashes around letters are.</content>
public sealed partial class ShapeLettersTests
{
    /// <summary>A hundred pages that repeat a column of 100 points, and one page that lies 5,000 points to the right of it.</summary>
    private static readonly SheetWindows Repeating = new(
        [.. Enumerable.Repeat(new IrRect(0.0, 0.0, 100.0, 500.0), 100), new IrRect(5_000.0, 0.0, 500.0, 500.0)]);

    /// <summary>
    /// Letters that stand together in a column that every page repeats are on all of them, wherever the rest of their line is:
    /// one letter far away does not spread them over the sheet.
    /// </summary>
    [Fact]
    public void Letters_in_a_repeated_column_count_on_every_page_whatever_stands_far_away()
    {
        LetterGroup crowded = Standing(Enumerable.Range(0, 20).Select(static at => 4.0 + (4.0 * at)));
        LetterGroup one = Standing([5_200.0]);
        LetterGroup both = crowded with { Outline = [.. crowded.Outline, .. one.Outline] };

        Spread(crowded).ShouldBe(100.0, 1e-9);
        Spread(one).ShouldBe(1.0, 1e-9);
        Spread(both).ShouldBe(((20.0 * 100.0) + 1.0) / 21.0, 1e-9);
    }

    /// <summary>
    /// A page has a letter also where it shows no more of it than its line, whose pointed corners stand out by five widths. So
    /// it counts there; and where the line has no colour, it does not.
    /// </summary>
    /// <param name="away">How far beside the column the letter begins, in points.</param>
    /// <param name="width">How wide its line is, in EMU.</param>
    /// <param name="drawn">Whether the line has a colour.</param>
    /// <param name="pages">How many pages draw the letter.</param>
    [Theory]
    [InlineData(20.0, 50_800, true, 1)]
    [InlineData(20.0, 50_801, true, 100)]
    [InlineData(20.0, 50_801, false, 1)]
    [InlineData(0.5, 0, true, 100)]
    [InlineData(1.0, 0, true, 1)]
    public void A_letter_counts_where_its_line_reaches(double away, long width, bool drawn, int pages)
    {
        LetterGroup letter = Standing([100.0 + away]);
        ModelShapeLine line = ModelShapeLine.Empty with { Width = width, Fill = drawn ? Red : ModelShapeFill.Nothing };

        Spread(letter with { Look = letter.Look with { Line = line } }).ShouldBe(pages, 1e-9);
    }

    /// <summary>
    /// A shadow without a blur is the letters again, and so they count on the pages that it is moved to, if those are more: the shadow
    /// of their run, that of their shape, and the one the shape throws of the other. One with a blur, or one that is smaller, is a
    /// single picture.
    /// </summary>
    /// <param name="own">How far the shadow of the run moves them to the left, in points.</param>
    /// <param name="thrown">How far that of their shape does.</param>
    /// <param name="blur">The blur of the run's, in EMU.</param>
    /// <param name="size">How large that is, in thousandths of a percent.</param>
    /// <param name="pages">How many pages draw them.</param>
    [Theory]
    [InlineData(0, null, 0, 100_000, 1)]
    [InlineData(5_150, null, 0, 100_000, 100)]
    [InlineData(5_150, null, 12_700, 100_000, 1)]
    [InlineData(5_150, null, 0, 99_000, 1)]
    [InlineData(0, 5_150, 0, 100_000, 100)]
    [InlineData(2_000, 3_150, 0, 100_000, 100)]
    [InlineData(2_000, 3_050, 0, 100_000, 1)]
    public void Letters_count_where_a_sharp_shadow_has_them_again(int own, int? thrown, int blur, int size, int pages)
    {
        LetterGroup letter = Standing([5_200.0]);
        var shadow = new ShapeShadow(Black, blur, own * 12_700L, 180 * 60_000, size, size);

        Spread(letter with { Look = letter.Look with { Effects = ShapeEffects.None with { Shadow = shadow } } }, thrown is { } by ? (-by, 0.0) : null)
            .ShouldBe(pages, 1e-9);
    }

    /// <summary>The shadow of a shape is moved by its own distance, and if it does not turn with the shape, by that on the sheet.</summary>
    /// <param name="rotation">How the shape is turned, in degrees.</param>
    /// <param name="turns">Whether its shadow turns with it.</param>
    /// <param name="blur">The shadow's blur, in EMU.</param>
    /// <param name="letters">How many letters there are; nine stand within the shape, and a full face hides their shadow.</param>
    /// <param name="filled">Whether the shape has a full face.</param>
    /// <param name="outlined">Whether the letters are drawn as outlines.</param>
    [Theory]
    [InlineData(0, true, 0, 40, false, false)]
    [InlineData(180, true, 0, 40, false, true)]
    [InlineData(180, false, 0, 40, false, false)]
    [InlineData(0, true, 12_700, 40, false, true)]
    [InlineData(0, true, 0, 40, true, false)]
    [InlineData(0, true, 0, 9, true, true)]
    public void Letters_whose_shape_throws_them_into_a_repeated_column_count_there(
        int rotation, bool turns, int blur, int letters, bool filled, bool outlined)
    {
        // Letters with a gradient, eleven looks each; their shadow lies a thousand points to the left, where 1,200 pages are.
        Looks(out _, out TextRunProperties dressed);
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeTextOp text = Painted(
            ShapeEffects.None with { Shadow = new ShapeShadow(Black, blur, 1_000 * 12_700L, 180 * 60_000, RotatesWithShape: turns) },
            lined: false,
            content => content with
            {
                Transform = Model.ShapeTransform.Empty with { Rotation = rotation * 60_000 },
                Fill = filled ? Blue : ModelShapeFill.Nothing,
                Text = Body(new string('H', letters), size: 10, look: run => run with { Fill = dressed.Fill }),
            },
            On(Enumerable.Repeat(new IrRect(-2_000.0, 0.0, 1_500.0, 500.0), 1_200)),
            reports: report).OfType<ShapeTextOp>().ShouldHaveSingleItem();

        text.Letters.IsEmpty.ShouldBe(!outlined);
        Said(report).Length.ShouldBe(outlined ? 0 : 1);
    }

    /// <summary>
    /// An effect of letters, the shadow of their shape and a gradient along their line are painted, and each dash of the line is an
    /// outline for it: a few letters can have more of them than memory holds. Those of a workbook are counted together, and the line
    /// that has too many is drawn without them and reported. A dashed line in one colour is written as it is.
    /// </summary>
    /// <param name="look">What shows the letters.</param>
    /// <param name="letters">How many there are; each has some 5,000 dashes.</param>
    /// <param name="dashed">Whether their line keeps its dashes.</param>
    [Theory]
    [InlineData("nothing", 60, true)]
    [InlineData("the shadow of the shape", 60, false)]
    [InlineData("the shadow of the shape", 4, true)]
    [InlineData("a glow", 60, false)]
    [InlineData("a glow", 4, true)]
    [InlineData("a gradient", 60, false)]
    [InlineData("a gradient", 4, true)]
    public void Dashes_around_letters_count_where_they_are_painted(string look, int letters, bool dashed)
    {
        ModelShapeFill? along = Dressed().Fill;
        TextBody body = Dotted(letters, run => look switch
        {
            "a glow" => run with { Effects = ShapeEffects.None with { Glow = new ShapeGlow(Black, 63_500) } },
            "a gradient" => run with { Outline = run.Outline! with { Fill = along } },
            _ => run,
        });
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapePaintOp[] painted = Painted(
            look == "the shadow of the shape" ? ShapeEffects.None with { Shadow = new ShapeShadow(Black, 0, 76_200, 0) } : ShapeEffects.None,
            lined: false,
            content => content with { Fill = ModelShapeFill.Nothing, Text = body },
            On([]),
            reports: report);

        string[] said = DashesSaid(report, out string? detail);
        said.Length.ShouldBe(dashed ? 0 : 1);
        (detail is null).ShouldBe(dashed);
        if (!dashed)
        {
            said[0].ShouldContain("the line around letters drawn without its dashes");
            detail.ShouldNotBeNull().ShouldContain("more than 100,000 corners and dashes on all pages of this workbook together");
        }

        if (look != "a gradient")
        {
            ShapeStrokeOp line = painted.OfType<ShapeTextOp>().ShouldHaveSingleItem().Letters.OfType<ShapeStrokeOp>().ShouldHaveSingleItem();
            line.Style.DashPt.IsEmpty.ShouldBe(!dashed);
        }
    }

    /// <summary>
    /// Where a frame cuts its text, each dash in the shadow of its shape is an outline of its own on every page that has it,
    /// so that they count on all of them. A shadow with a blur is one picture for all pages, and letters that are not cut keep their line.
    /// </summary>
    /// <param name="overflow">What becomes of a text that is too long.</param>
    /// <param name="letters">How many letters it has; twenty of them are longer than the frame.</param>
    /// <param name="blur">The blur of the shadow, in EMU.</param>
    /// <param name="pages">How many pages show the text.</param>
    /// <param name="dashed">Whether the line around the letters keeps its dashes.</param>
    [Theory]
    [InlineData(TextOverflow.Clip, 12, 0, 1, true)]
    [InlineData(TextOverflow.Clip, 12, 0, 50, false)]
    [InlineData(TextOverflow.Clip, 12, 12_700, 50, true)]
    [InlineData(TextOverflow.Overflow, 12, 0, 50, true)]
    [InlineData(TextOverflow.Clip, 4, 0, 50, true)]
    public void Dashes_in_the_shadow_of_a_cut_text_count_on_every_page(TextOverflow overflow, int letters, int blur, int pages, bool dashed)
    {
        TextBody body = Dotted(letters, static run => run);
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapePaintOp[] painted = Painted(
            ShapeEffects.None with { Shadow = new ShapeShadow(Black, blur, 76_200, 0) },
            lined: false,
            content => content with
            {
                Fill = ModelShapeFill.Nothing,
                Text = body with { Properties = body.Properties with { HorizontalOverflow = overflow, VerticalOverflow = overflow, Anchor = TextAnchor.Top } },
            },
            On(Enumerable.Repeat(new IrRect(0.0, 0.0, 500.0, 500.0), pages)),
            reports: report);

        DashesSaid(report, out _).Length.ShouldBe(dashed ? 0 : 1);
        painted.OfType<ShapeTextOp>().ShouldHaveSingleItem().Letters.OfType<ShapeStrokeOp>().ShouldHaveSingleItem()
            .Style.DashPt.IsEmpty.ShouldBe(!dashed);
    }

    /// <summary>
    /// A compound line around letters has its strips on every page that shows them. Where they are too many it is a single line with its
    /// dashes; and without them where an effect shows the letters, and the dashes alone are too many as well.
    /// </summary>
    /// <param name="letters">How many letters there are; each has some 5,000 dashes.</param>
    /// <param name="pages">How many pages show them.</param>
    /// <param name="glows">Whether they have a glow.</param>
    /// <param name="stripped">Whether the line has its strips.</param>
    /// <param name="dashed">Whether it has its dashes.</param>
    /// <param name="entries">How often the report says that it has not.</param>
    [Theory]
    [InlineData(4, 1, false, true, true, 0)]
    [InlineData(12, 1, true, true, true, 0)]
    [InlineData(4, 50, false, false, true, 1)]
    [InlineData(4, 50, true, false, true, 1)]
    [InlineData(60, 1, true, false, false, 2)]
    public void Strips_around_letters_count_on_every_page(int letters, int pages, bool glows, bool stripped, bool dashed, int entries)
    {
        TextBody body = Dotted(letters, run => run with
        {
            Outline = run.Outline! with { Compound = LineCompound.DoubleLine },
            Effects = glows ? ShapeEffects.None with { Glow = new ShapeGlow(Black, 63_500) } : null,
        });
        var report = new ReportBuilder(LayoutStageMessages.Messages);
        ShapeStrokeOp line = Painted(
            ShapeEffects.None,
            lined: false,
            content => content with { Text = body },
            On(Enumerable.Repeat(new IrRect(0.0, 0.0, 500.0, 500.0), pages)),
            reports: report).OfType<ShapeTextOp>().ShouldHaveSingleItem().Letters.OfType<ShapeStrokeOp>().ShouldHaveSingleItem();

        line.Style.Bands.IsEmpty.ShouldBe(!stripped);
        line.Style.DashPt.IsEmpty.ShouldBe(!dashed);
        DashesSaid(report, out _).Length.ShouldBe(entries);
    }

    /// <summary>The dashes of compound lines and of those around letters are counted together.</summary>
    [Fact]
    public void Dashes_around_letters_leave_room_for_those_of_other_lines()
    {
        PictureSources workbook = On([]);
        ShapeEffects glowing = ShapeEffects.None with { Glow = new ShapeGlow(Black, 63_500) };
        TextBody body = Dotted(12, run => run with { Effects = glowing });

        Of().ShouldBeEmpty();
        Of().ShouldHaveSingleItem();

        string[] Of()
        {
            var report = new ReportBuilder(LayoutStageMessages.Messages);
            Painted(ShapeEffects.None, lined: false, content => content with { Text = body }, workbook, reports: report);
            return DashesSaid(report, out _);
        }
    }

    private static double Spread(LetterGroup group, (double X, double Y)? thrown = null) => new LetterPages(Repeating, thrown).Spread(
        new LaidLetters([group], Layout.ShapeTransform.Identity, Thrown: thrown is not null, default), governor: null);

    /// <summary>Letters two points wide and ten high, each at its place across the sheet.</summary>
    private static LetterGroup Standing(IEnumerable<double> places) => new(
        new LetterLook(0xFFu, Fill: null, Line: null, Effects: null),
        [
            .. places.SelectMany(static x => (IrPathSeg[])
                [new IrPathSeg('M', [x, 100.0]), new IrPathSeg('L', [x + 2.0, 100.0]), new IrPathSeg('L', [x + 2.0, 110.0]), new IrPathSeg('Z', [])]),
        ],
        default,
        default,
        Written: false);

    private static PictureSources On(IEnumerable<IrRect> pages) =>
        TestPictures.None with { Windows = new Lazy<SheetWindows>(() => new SheetWindows([.. pages])) };

    private static TextRunProperties Dressed()
    {
        Looks(out _, out TextRunProperties dressed);
        return dressed;
    }

    /// <summary>Letters with a dotted line whose dots are some thousandths of a point long.</summary>
    private static TextBody Dotted(int letters, Func<TextRunProperties, TextRunProperties> look) => Body(
        new string('H', letters),
        size: 18,
        look: run => look(run with { Outline = ModelShapeLine.Empty with { Width = 76, Fill = Red, Dash = new LineDash.Preset("sysDot") } }));

    private static string[] DashesSaid(ReportBuilder report, out string? detail)
    {
        CompatibilityReport written = LayoutReport.Seal(report);
        detail = written.Features.SingleOrDefault(static entry => entry.Detail?.Contains("corners and dashes", StringComparison.Ordinal) == true)?.Detail;
        return [.. written.Warnings.Where(static warning => warning.Code == ShapeWarnings.LineApproximated).Select(static warning => warning.Message)];
    }
}
