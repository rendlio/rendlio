using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.PaintedShape;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeLine = Rendlio.Model.ShapeLine;

namespace Rendlio.Layout.Tests;

/// <content>What the shadow and the reflection of a shape show of a text that its frame cuts, and how often the letters of a text count that stands on many pages.</content>
public sealed partial class ShapeLettersTests
{
    private const string LongLine = "a line that is much longer than its frame";

    private static readonly ShapeReflection WholeMirror = new(
        0, 100_000, 0, 0, 100_000, 0, 5_400_000, -100_000, RectangleAlignment.Bottom, RotatesWithShape: true);

    /// <summary>
    /// Letters are cut at their frame before their shape throws them, whatever they are drawn with: the shadow of each look
    /// stands as far beside the frame as it is moved, and no farther.
    /// </summary>
    /// <param name="look">What the letters are drawn with.</param>
    [Theory]
    [InlineData("colour")]
    [InlineData("line")]
    [InlineData("gradient")]
    [InlineData("pattern")]
    [InlineData("pattern along the line")]
    [InlineData("glow")]
    [InlineData("shadow")]
    public void Letters_are_cut_before_their_shape_throws_them(string look)
    {
        var dots = new ModelShapeFill.Pattern("pct50", ShapeColor.Of(Rgba.Black), ShapeColor.Of(Rgba.White));
        Looks(out _, out TextRunProperties dressed);
        TextBody body = Body(LongLine, look: run => look switch
        {
            "line" => run with { Outline = ModelShapeLine.Empty with { Width = 25_400, Fill = Red } },
            "gradient" => run with { Fill = dressed.Fill },
            "pattern" => run with { Fill = dots },
            "pattern along the line" => run with { Outline = ModelShapeLine.Empty with { Width = 25_400, Fill = dots } },
            "glow" => run with { Effects = ShapeEffects.None with { Glow = new ShapeGlow(Black, 63_500) } },
            "shadow" => run with { Effects = ShapeEffects.None with { Shadow = new ShapeShadow(Black, 0, 76_200, 0) } },
            _ => run,
        });

        // A pixel of a shadow that is a picture is a third of a point wide.
        double right = Frame.X + Frame.W;
        IrRect cut = ThrownInk(body, TextOverflow.Clip, TextOverflow.Clip);
        (cut.X + cut.W).ShouldBe(right + 6.0, 0.5);
        IrRect whole = ThrownInk(body, TextOverflow.Overflow, TextOverflow.Overflow);
        (whole.X + whole.W).ShouldBeGreaterThan(right + 100.0);

        // Nothing is cut above, where the line around a letter stands out of it by half its width.
        cut.Y.ShouldBe(whole.Y, 0.5);
    }

    /// <summary>A frame may cut a text across and not down, or the other way round, and the shadow goes by it. A turned text has its ends below.</summary>
    /// <param name="ends">What becomes of a line that is too long.</param>
    /// <param name="lines">What becomes of a line that stands below the frame.</param>
    /// <param name="vertical">How the text is turned.</param>
    /// <param name="cutAcross">Whether the shadow is no wider than the frame.</param>
    /// <param name="cutDown">Whether it is no higher.</param>
    [Theory]
    [InlineData(TextOverflow.Clip, TextOverflow.Overflow, TextVertical.Horizontal, true, false)]
    [InlineData(TextOverflow.Overflow, TextOverflow.Clip, TextVertical.Horizontal, false, true)]
    [InlineData(TextOverflow.Clip, TextOverflow.Overflow, TextVertical.Vertical, false, true)]
    [InlineData(TextOverflow.Overflow, TextOverflow.Clip, TextVertical.Vertical, true, false)]
    public void A_shadow_is_cut_where_its_text_is(
        TextOverflow ends, TextOverflow lines, TextVertical vertical, bool cutAcross, bool cutDown)
    {
        // The letters are higher than either side of the frame, and their line is longer.
        TextBody body = Body("HHHH", size: 160);
        body = body with { Properties = body.Properties with { Vertical = vertical } };

        IrRect ink = ThrownInk(body, ends, lines);

        (ink.W <= Frame.W + 0.01).ShouldBe(cutAcross);
        (ink.H <= Frame.H + 0.01).ShouldBe(cutDown);
    }

    /// <summary>
    /// A letter that stands in its frame whole is in the shadow with its own curves, and one that stands beside it is not there
    /// at all. A full face with a cut text throws no more than itself.
    /// </summary>
    [Fact]
    public void A_letter_that_is_not_cut_keeps_its_curves()
    {
        TextBody rings = Body(new string('o', 30), size: 23);
        ShapePaintOp[] hollow = Thrown(rings, TextOverflow.Clip, TextOverflow.Clip);
        IrPathSeg[][] letters = Runs(hollow[0].ShouldBeOfType<ShapeFillOp>().Segments);

        // Eight letters of two outlines each, and the outer one of the last is cut.
        letters.Length.ShouldBe(16);
        letters.Count(static run => run.Any(static segment => segment.Cmd is 'C' or 'Q')).ShouldBe(15);

        foreach (TextBody cut in (TextBody[])[rings, Body("o", size: 90)])
        {
            Thrown(cut, TextOverflow.Clip, TextOverflow.Clip, filled: true).Select(static op => op.GetType())
                .ShouldBe([typeof(ShapeFillOp), typeof(ShapeFillOp), typeof(ShapeTextOp)]);
        }
    }

    /// <summary>A bent text is not cut at its frame, and a full face throws those of its letters that stand beyond it.</summary>
    [Fact]
    public void A_bent_text_throws_all_of_its_letters()
    {
        ShapePaintOp[] bent = Thrown(Body("Hop", size: 40, warp: "textArchUp"), TextOverflow.Clip, TextOverflow.Clip, filled: true);

        bent.Select(static op => op.GetType()).ShouldBe([typeof(ShapeFillOp), typeof(ShapeFillOp), typeof(ShapeFillOp), typeof(ShapeTextOp)]);
        bent[3].ShouldBeOfType<ShapeTextOp>().Clip.ShouldBeNull();
        ShapeFramePlan.InkOf([bent[1]]).ShouldNotBeNull().Y.ShouldBeLessThan(Frame.Y - 10.0);
    }

    /// <summary>
    /// A reflection shows what prints of the letters, too. Where the frame cuts the lines below, it fades along the frame and the
    /// ink of the letters, those included that are cut away; where it does not, along the whole lines and a part of
    /// their height more.
    /// </summary>
    /// <param name="ends">What becomes of a line that is too long, which says nothing here.</param>
    /// <param name="lines">What becomes of a text that is higher than its frame.</param>
    /// <param name="strength">How much of it is left 5 points below the frame, out of 255.</param>
    /// <param name="above">Whether it shows something above the lower edge of the frame.</param>
    [Theory]
    [InlineData(TextOverflow.Clip, TextOverflow.Clip, 204, false)]
    [InlineData(TextOverflow.Overflow, TextOverflow.Clip, 204, false)]
    [InlineData(TextOverflow.Clip, TextOverflow.Overflow, 133, true)]
    [InlineData(TextOverflow.Overflow, TextOverflow.Overflow, 133, true)]
    public void A_reflection_of_a_cut_text_fades_along_all_of_its_letters(TextOverflow ends, TextOverflow lines, int strength, bool above)
    {
        // The H of 60 points stands from 35.0 to 76.3 in a frame from 20 to 70.
        TextBody body = Body("H", size: 60);
        ShapePaintOp mirrored = Painted(ShapeEffects.None with { Reflection = WholeMirror }, lined: false, content => content with
        {
            Fill = ModelShapeFill.Nothing,
            Text = body with { Properties = body.Properties with { HorizontalOverflow = ends, VerticalOverflow = lines, Anchor = TextAnchor.Top } },
        })[0];

        ((int)Pixel(mirrored, 17.5, Frame.Y + Frame.H + 5.0).A).ShouldBeInRange(strength - 3, strength + 3);
        (Pixel(mirrored, 17.5, Frame.Y + Frame.H - 2.0).A > 0).ShouldBe(above);
    }

    /// <summary>A page is given the letters of a shadow that it shows, and not those of all pages.</summary>
    /// <param name="lined">Whether the letters are drawn as their line alone.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_page_has_the_letters_of_a_shadow_that_it_shows(bool lined)
    {
        TextBody body = Body(LongLine, look: run => lined
            ? run with { NonSolidFill = "grpFill", Outline = ModelShapeLine.Empty with { Width = 12_700, Fill = Red } }
            : run);
        var plan = new ShapeFramePlan([Thrown(body, TextOverflow.Overflow, TextOverflow.Overflow)[0]]);

        int all = On(new IrRect(-1_000.0, -1_000.0, 3_000.0, 3_000.0));
        all.ShouldBeGreaterThan(LongLine.Count(static letter => letter != ' '));
        On(new IrRect(0.0, 0.0, 60.0, 200.0)).ShouldBeInRange(3, all / 3);
        On(new IrRect(0.0, 300.0, 600.0, 200.0)).ShouldBe(0);

        // Nor those that only touch it: a page that ends where the letters begin, or above them.
        IrRect ink = plan.Ink.ShouldNotBeNull();
        (double left, double top) = (ink.X - (lined ? 4.5 : 0.0), ink.Y - (lined ? 4.5 : 0.0));
        On(new IrRect(left - 50.0, 0.0, 50.0, 200.0)).ShouldBe(0);
        On(new IrRect(left - 50.0, 0.0, 50.01, 200.0)).ShouldBe(1);
        On(new IrRect(0.0, top - 50.0, 600.0, 50.0)).ShouldBe(0);
        On(new IrRect(0.0, top - 50.0, 600.0, 50.01)).ShouldBeGreaterThan(0);

        int On(IrRect page) => plan.Paint(new FrameTransform(0.0, 0.0, 1.0), page).Sum(static op => Runs(
            op switch { IrFillPathOp fill => fill.Path, IrStrokePathOp stroke => stroke.Path, _ => [] }).Length);
    }

    /// <summary>
    /// A letter that many pages show counts for each of them: each has it whole. So a title in rows that two pages repeat may be half
    /// as long as another, and one that is refused takes nothing from those behind it.
    /// </summary>
    [Fact]
    public void Letters_count_on_every_page_that_shows_them()
    {
        Looks(out _, out TextRunProperties dressed);
        PictureSources workbook = TestPictures.None;
        var sheet = new IrRect(0.0, 0.0, 1_000.0, 1_000.0);

        // Forty letters that are seen and blanks behind them count 23 each.
        Of(2_200, 1).ShouldBeEmpty();
        Of(2_200, 2).ShouldHaveSingleItem().ShouldContain("more than 100,000 looks on all pages together");
        Of(1_000, 2).ShouldBeEmpty();
        Of(140, 1).ShouldBeEmpty();
        Of(140, 1).ShouldHaveSingleItem();

        string[] Of(int letters, int pages)
        {
            var report = new ReportBuilder(LayoutStageMessages.Messages);
            TextBody body = Body(new string('H', 40) + new string(' ', letters - 40), look: _ => dressed);
            ShapeTextOp text = Painted(
                ShapeEffects.None,
                lined: false,
                content => content with { Text = body },
                workbook with { Windows = new Lazy<SheetWindows>(() => new SheetWindows([.. Enumerable.Repeat(sheet, pages)])) },
                reports: report).OfType<ShapeTextOp>().ShouldHaveSingleItem();
            string[] said = Said(report);
            text.Letters.IsEmpty.ShouldBe(said.Length > 0);
            return said;
        }
    }

    /// <summary>
    /// How often the looks of letters count: by the pages that show a letter, and by the root of its size where it is
    /// larger than ten inches. An ordinary one counts once, also where a page ends in it or nobody prints it.
    /// </summary>
    /// <param name="high">How high the letter is.</param>
    /// <param name="pages">How many pages of 500 points stand one below the other.</param>
    /// <param name="spread">How often it counts.</param>
    [Theory]
    [InlineData(100.0, 1, 1.0)]
    [InlineData(100.0, 0, 1.0)]
    [InlineData(720.0, 1, 1.0)]
    [InlineData(1_000.0, 2, 2.357)]
    [InlineData(2_880.0, 1, 2.0)]
    [InlineData(5_000.0, 10, 26.35)]
    public void A_letter_counts_by_its_pages_and_its_size(double high, int pages, double spread)
    {
        var windows = new SheetWindows([.. Enumerable.Range(0, pages).Select(static page => new IrRect(0.0, page * 500.0, 500.0, 500.0))]);

        new LetterPages(windows, thrown: null).Spread(Standing(high), governor: null).ShouldBe(spread, 0.01);

        // One letter, given at a tenth of its size.
        static LaidLetters Standing(double high) => new(
            [
                new LetterGroup(
                    new LetterLook(0xFFu, Fill: null, Line: null, Effects: null),
                    [
                        new IrPathSeg('M', [1.0, 0.0]),
                        new IrPathSeg('L', [3.0, 0.0]),
                        new IrPathSeg('L', [3.0, high / 10.0]),
                        new IrPathSeg('Z', []),
                    ],
                    new IrRect(0.0, 0.0, 4.0, high / 10.0),
                    default,
                    Written: false),
            ],
            new Layout.ShapeTransform(10.0, 0.0, 0.0, 10.0, 0.0, 0.0),
            Thrown: false,
            default);
    }

    /// <summary>Letters without a shape of their own weigh by what they are drawn with: a gradient on many pages is not made up for by plain letters on one.</summary>
    [Fact]
    public void A_text_counts_by_the_average_of_its_letters()
    {
        Looks(out _, out TextRunProperties dressed);
        var windows = new SheetWindows([.. Enumerable.Repeat(new IrRect(0.0, 0.0, 100.0, 100.0), 9), new IrRect(0.0, 100.0, 100.0, 100.0)]);
        LetterGroup plain = At(150.0, fill: null);

        Of(plain).ShouldBe(1.0, 1e-9);
        Of(At(50.0, fill: null)).ShouldBe(9.0, 1e-9);
        Of(plain, At(50.0, fill: null)).ShouldBe(5.0, 1e-9);

        // Two looks and eleven.
        Of(plain, At(50.0, dressed.Fill)).ShouldBe(((2.0 * 1.0) + (11.0 * 9.0)) / 13.0, 1e-9);

        double Of(params LetterGroup[] groups) => new LetterPages(windows, thrown: null).Spread(
            new LaidLetters(groups, Layout.ShapeTransform.Identity, Thrown: false, default), governor: null);

        static LetterGroup At(double top, ModelShapeFill? fill) => new(
            new LetterLook(0xFFu, fill, Line: null, Effects: null),
            [new IrPathSeg('M', [10.0, top]), new IrPathSeg('L', [20.0, top]), new IrPathSeg('L', [20.0, top + 10.0]), new IrPathSeg('Z', [])],
            default,
            default,
            Written: false);
    }

    /// <summary>What the shadow of a text covers whose shape has no fill.</summary>
    private static IrRect ThrownInk(TextBody body, TextOverflow across, TextOverflow down) =>
        ShapeFramePlan.InkOf([.. Thrown(body, across, down).Where(static op => op is not ShapeTextOp)]).ShouldNotBeNull();

    /// <summary>A shape that throws a sharp shadow six points to the right, with this text at its upper left corner.</summary>
    private static ShapePaintOp[] Thrown(TextBody body, TextOverflow across, TextOverflow down, bool filled = false) => Painted(
        ShapeEffects.None with { Shadow = new ShapeShadow(Black, 0, 76_200, 0) },
        lined: false,
        content => content with
        {
            Fill = filled ? content.Fill : ModelShapeFill.Nothing,
            Text = body with { Properties = body.Properties with { HorizontalOverflow = across, VerticalOverflow = down, Anchor = TextAnchor.Top } },
        });

    /// <summary>The single outlines of a path.</summary>
    private static IrPathSeg[][] Runs(IEnumerable<IrPathSeg> path)
    {
        List<List<IrPathSeg>> runs = [];
        foreach (IrPathSeg segment in path)
        {
            if (segment.Cmd == 'M')
            {
                runs.Add([]);
            }

            runs[^1].Add(segment);
        }

        return [.. runs.Select(static run => run.ToArray())];
    }
}
