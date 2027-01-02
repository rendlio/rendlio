using Rendlio.Ir;
using Rendlio.Model;
using Rendlio.Report;
using static Rendlio.Layout.Tests.ShapeTextMarkup;
using LayoutTransform = Rendlio.Layout.ShapeTransform;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeLine = Rendlio.Model.ShapeLine;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §7.5: a turned text is outlines, and each page is given the letters that it shows. What a page is given is held
/// here to the whole text, which a page without an end is given.
/// </summary>
public sealed class TurnedTextTests
{
    private static readonly IrRect TextRect = new(0.0, 0.0, 100.0, 50.0);

    private static readonly IrRect Everything = new(-1e5, -1e5, 2e5, 2e5);

    private static readonly IrRect Nowhere = new(5_000.0, 5_000.0, 500.0, 500.0);

    private static readonly FrameTransform AsItIs = new(0.0, 0.0, 1.0);

    /// <summary>
    /// A letter is on a page when its box is, and on none that it stays clear of. The l of the bundled face is one
    /// contour, so every page can be asked for the very letters whose boxes reach into it.
    /// </summary>
    /// <param name="turn">The turn in 60,000ths of a degree.</param>
    /// <param name="scale">The scale of the page.</param>
    [Theory]
    [InlineData(600_000L, 1.0)]
    [InlineData(5_400_000L, 1.0)]
    [InlineData(10_800_000L, 0.5)]
    [InlineData(17_000_000L, 2.0)]
    public void A_page_is_given_the_letters_that_it_shows(long turn, double scale)
    {
        const int letters = 400;
        TurnedText text = Turned(turn, Paragraph(null, Run(new string('l', letters))));
        List<IrPathSeg[]> whole = Contours(text.On(AsItIs, Everything));
        whole.Count.ShouldBe(letters);

        var page = new FrameTransform(50.4, 54.0, scale);
        int seen = 0;
        int pages = 0;
        for (int column = -30; column < 30; column++)
        {
            for (int row = -30; row < 30; row++)
            {
                var region = new IrRect(column * 97.0, row * 97.0, 97.0, 97.0);
                List<IrPathSeg[]> given = Contours(text.On(page, region));

                Same(given, [.. whole.Where(letter => Overlap(page.Map(Box(letter)), region))]);
                seen += given.Count;
                pages += given.Count > 0 ? 1 : 0;
            }
        }

        // Every letter is on a page, and one that the edge between two cuts is on both.
        seen.ShouldBeInRange(letters, letters + (4 * pages));
        pages.ShouldBeInRange(5, 60);
    }

    /// <summary>
    /// Letters of every shape, size and look in one body: none that reaches onto a page is left out there, each is as it is
    /// in the whole, and a page has far fewer than the text.
    /// </summary>
    [Fact]
    public void No_letter_that_reaches_onto_a_page_is_left_out()
    {
        TurnedText text = Turned(
            600_000,
            Paragraph(
                null,
                Run(string.Concat(Enumerable.Repeat("Ägyptisch, jfQ| ", 40)), Properties(underline: "sng")),
                Run(string.Concat(Enumerable.Repeat("gross Ö ", 20)), Properties(size: 6000)),
                Run(string.Concat(Enumerable.Repeat("klein ij ", 60)), Properties(size: 600, typeface: "Selawik") with { Italic = true })));
        List<IrPathSeg[]> whole = Contours(text.On(AsItIs, Everything));

        for (int at = 0; at < 40; at++)
        {
            var region = new IrRect(at * 90.0, at * 90.0 * Math.Tan(Math.PI / 18.0), 90.0, 60.0);
            List<IrPathSeg[]> given = Contours(text.On(AsItIs, region));

            given.ShouldNotBeEmpty();
            given.Count.ShouldBeLessThan(whole.Count / 5);
            int next = 0;
            foreach (IrPathSeg[] contour in whole)
            {
                bool there = next < given.Count && Same(given[next], contour);
                (there || !Overlap(Box(contour), region)).ShouldBeTrue($"{Box(contour)} on page {at}");
                next += there ? 1 : 0;
            }

            next.ShouldBe(given.Count, "nothing that the whole does not have, and in its order");
        }
    }

    /// <summary>
    /// How far a run reaches is known before any page is made: it decides which pages have the shape (§10.1). Each size and
    /// each face has letters of its own, and those that lean reach further.
    /// </summary>
    [Fact]
    public void The_ink_of_a_run_is_that_of_its_outlines()
    {
        TurnedText text = Turned(
            1_234_567,
            Paragraph(
                null,
                Run("AVij", Properties(size: 1100)),
                Run("AVij", Properties(size: 3000)),
                Run("AVij", Properties(size: 3000, underline: "sng", typeface: "Selawik") with { Italic = true })));

        IrRect[] ink = [.. text.Ink];
        IrRect[] drawn = [.. text.On(AsItIs, Everything).Cast<IrFillPathOp>().Select(static op => Box([.. op.Path]))];

        ink.Length.ShouldBe(4, "three runs and a rule");
        drawn.Length.ShouldBe(ink.Length);
        for (int at = 0; at < ink.Length; at++)
        {
            ink[at].X.ShouldBe(drawn[at].X, 1e-6);
            ink[at].Y.ShouldBe(drawn[at].Y, 1e-6);
            ink[at].W.ShouldBe(drawn[at].W, 1e-6);
            ink[at].H.ShouldBe(drawn[at].H, 1e-6);
        }
    }

    /// <summary>W4208 counts the runs of a text and not those that its pages show. Blanks have no ink and are none.</summary>
    [Fact]
    public void The_runs_are_counted_whatever_a_page_shows_of_them()
    {
        ShapeTextResult laid = Lay(600_000, Paragraph(null, Run("one"), Run("two", Properties(size: 2000))), Paragraph(null, Run("  ")));

        laid.OutlinedRuns.ShouldBe(2);
        TurnedText text = laid.Turned.ShouldNotBeNull();
        text.On(AsItIs, Nowhere).ShouldBeEmpty();
        text.On(AsItIs, Everything).Count.ShouldBe(2);

        Lay(600_000, Paragraph(null, Run("  "))).Turned.ShouldBeNull("no page shows anything of it");

        // Letters with a line around them are outlines at every turn, and their run is one of the runs as well.
        ModelShapeLine line = ModelShapeLine.Empty with { Width = 12_700, Fill = new ModelShapeFill.Solid(ShapeColor.Of(Rgba.Black)) };
        ShapeTextResult both = Lay(600_000, Paragraph(null, Run("one"), Run("two", Properties() with { Outline = line })));
        both.OutlinedRuns.ShouldBe(2);
        both.Turned.ShouldNotBeNull().Runs.ShouldBe(1);
        both.Letters.ShouldNotBeNull();
    }

    /// <summary>A page that has the shape and none of its letters gets no clip with nothing in it.</summary>
    [Fact]
    public void A_page_without_a_letter_of_it_gets_nothing()
    {
        const long quarter = 5_400_000;
        using var stage = ShapeTextStage.Create(new ReportBuilder(LayoutStageMessages.Messages));
        ShapeTextResult laid = Lay(
            stage,
            quarter,
            BodyProperties.Default with { Wrap = TextWrap.None, VerticalOverflow = TextOverflow.Clip },
            Paragraph(null, Run("down")));
        laid.Clip.ShouldNotBeNull();
        IrRect ink = laid.Turned.ShouldNotBeNull().Ink.ShouldHaveSingleItem();

        var plan = new ShapeFramePlan([new ShapeTextOp(laid.Ops, laid.Clip) { Turned = laid.Turned }]);

        plan.Ink.ShouldNotBeNull();
        plan.Paint(AsItIs, new IrRect(ink.X, ink.Y + ink.H, 50.0, 50.0)).ShouldBeEmpty();
        plan.Paint(AsItIs, new IrRect(ink.X, ink.Y, 50.0, 50.0)).Select(static op => op.GetType()).ShouldBe(
            [typeof(IrSaveOp), typeof(IrClipRectOp), typeof(IrFillPathOp), typeof(IrRestoreOp)]);
    }

    /// <summary>A line down a shape that cuts it at its ends is on no page that only the part behind the clip would reach.</summary>
    [Fact]
    public void The_ink_of_a_turned_text_ends_where_its_clip_cuts()
    {
        Reach(TextOverflow.Clip).ShouldBe(75.0, 1e-6, "the lower edge of the shape on its side");
        Reach(TextOverflow.Overflow).ShouldBeGreaterThan(500.0);

        static double Reach(TextOverflow along)
        {
            using var stage = ShapeTextStage.Create(new ReportBuilder(LayoutStageMessages.Messages));
            ShapeTextResult laid = Lay(
                stage,
                5_400_000,
                BodyProperties.Default with { Wrap = TextWrap.None, HorizontalOverflow = along },
                Paragraph(null, Run(new string('l', 400))));
            IrRect ink = new ShapeFramePlan([new ShapeTextOp(laid.Ops, laid.Clip) { Turned = laid.Turned }]).Ink.ShouldNotBeNull();
            return ink.Y + ink.H;
        }
    }

    /// <summary>
    /// FS-12 §6: the host is asked after every thousand letters, while they are measured and again for each page that has
    /// them. A page that a run stays clear of does not go over its letters.
    /// </summary>
    [Fact]
    public void Each_page_that_has_letters_asks_while_it_is_made()
    {
        int asked = 0;
        using var stage = ShapeTextStage.Create(new ReportBuilder(LayoutStageMessages.Messages));
        IrOp line = Lay(stage, 0, BodyProperties.Default with { Wrap = TextWrap.None }, Paragraph(null, Run(new string('i', 250))))
            .Ops.ShouldHaveSingleItem();

        var text = new TurnedText([.. Enumerable.Repeat(line, 12)], LayoutTransform.Rotate(600_000, TextRect), stage.Fonts, () => asked++);
        Since().ShouldBe(3, "3,000 letters are measured");

        text.On(AsItIs, Everything).Count.ShouldBe(12);
        Since().ShouldBe(3, "and drawn");

        text.On(AsItIs, Nowhere).ShouldBeEmpty();
        Since().ShouldBe(0);

        int Since()
        {
            int since = asked;
            asked = 0;
            return since;
        }
    }

    [Fact]
    public void Only_texts_and_their_rules_can_be_turned()
    {
        using var stage = ShapeTextStage.Create(new ReportBuilder(LayoutStageMessages.Messages));

        Should.Throw<InvalidOperationException>(() => new TurnedText([new IrSaveOp()], LayoutTransform.Identity, stage.Fonts, checkpoint: null));
        Should.Throw<ArgumentNullException>(() => new TurnedText(null!, LayoutTransform.Identity, stage.Fonts, checkpoint: null));
        Should.Throw<ArgumentNullException>(() => new TurnedText([], LayoutTransform.Identity, null!, checkpoint: null));
    }

    private static readonly ReportLocation Where = new("Sheet1", "A1", "Text Box 1");

    private static TurnedText Turned(long turn, params TextParagraph[] paragraphs) => Lay(turn, paragraphs).Turned.ShouldNotBeNull();

    private static ShapeTextResult Lay(long turn, params TextParagraph[] paragraphs)
    {
        using var stage = ShapeTextStage.Create(new ReportBuilder(LayoutStageMessages.Messages));
        return Lay(stage, turn, BodyProperties.Default with { Wrap = TextWrap.None }, paragraphs);
    }

    private static ShapeTextResult Lay(ShapeTextStage stage, long turn, BodyProperties properties, params TextParagraph[] paragraphs) =>
        stage.Layout.Lay(new ShapeTextSite(
            Body(properties, paragraphs),
            TextRect,
            LayoutTransform.Rotate(turn, TextRect),
            TextOrientation.Of(flipH: false, flipV: false, turn),
            FontColour: null,
            Where)
        {
            Letters = new LettersAsked(Adjusts: null, ThrownLetters.None, Governor: null),
        });

    /// <summary>The closed contours of the outlines, in order.</summary>
    private static List<IrPathSeg[]> Contours(List<IrOp> ops)
    {
        List<IrPathSeg[]> contours = [];
        foreach (IrFillPathOp op in ops.Cast<IrFillPathOp>())
        {
            op.Path.ShouldNotBeEmpty();
            int first = 0;
            for (int at = 0; at < op.Path.Count; at++)
            {
                if (op.Path[at].Cmd == 'Z')
                {
                    contours.Add([.. op.Path.Skip(first).Take(at + 1 - first)]);
                    first = at + 1;
                }
            }

            first.ShouldBe(op.Path.Count);
        }

        return contours;
    }

    private static IrRect Box(IrPathSeg[] path)
    {
        PathBounds.TryMeasure([.. path], out IrRect box).ShouldBeTrue();
        return box;
    }

    private static bool Overlap(IrRect one, IrRect other) =>
        one.X < other.X + other.W && other.X < one.X + one.W && one.Y < other.Y + other.H && other.Y < one.Y + one.H;

    private static void Same(List<IrPathSeg[]> given, IrPathSeg[][] expected)
    {
        given.Count.ShouldBe(expected.Length);
        for (int at = 0; at < expected.Length; at++)
        {
            Same(given[at], expected[at]).ShouldBeTrue();
        }
    }

    private static bool Same(IrPathSeg[] one, IrPathSeg[] other) =>
        one.Length == other.Length
        && one.Zip(other).All(static pair => pair.First.Cmd == pair.Second.Cmd && pair.First.Args.SequenceEqual(pair.Second.Args));
}
