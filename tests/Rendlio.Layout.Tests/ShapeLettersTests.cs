using Rendlio.Ir;
using Rendlio.Model;
using static Rendlio.Layout.Tests.PaintedShape;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeLine = Rendlio.Model.ShapeLine;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §7.7: letters that a warp bends or that have a fill, a line or effects of their own, and §6's rule of what the
/// effects of a shape show of its text. What they look like is <c>LAY/wordart</c>'s.
/// </summary>
public sealed class ShapeLettersTests
{
    private static readonly ModelShapeFill Red = new ModelShapeFill.Solid(ShapeColor.Of(new Rgba(0xFF00_00FFu)));
    private static readonly ShapeColor Black = ShapeColor.Of(Rgba.Black);

    /// <summary>
    /// Bent letters are outlines, and the text is there as well: where it would stand without the warp, and unseen. A
    /// level text in one colour is a text and nothing else.
    /// </summary>
    [Fact]
    public void Bent_letters_are_drawn_and_the_text_is_there_to_be_found()
    {
        ShapeTextOp level = Written(Body("Hop"));
        level.Letters.ShouldBeEmpty();
        IrTextOp seen = level.Ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        (seen.Rgba & 0xFFu).ShouldBe(0xFFu);

        ShapeTextOp bent = Written(Body("Hop", warp: "textPlain"));
        IrTextOp unseen = bent.Ops.OfType<IrTextOp>().ShouldHaveSingleItem();
        unseen.Rgba.ShouldBe(0u);
        (unseen.Unicode, unseen.XPt, unseen.YBaselinePt).ShouldBe((seen.Unicode, seen.XPt, seen.YBaselinePt));

        // The ink of the whole text has the whole box, whatever the size of the letters.
        IrRect ink = ShapeFramePlan.InkOf(bent.Letters).ShouldNotBeNull();
        ink.X.ShouldBe(Frame.X, 0.01);
        ink.Y.ShouldBe(Frame.Y, 0.01);
        ink.W.ShouldBe(Frame.W, 0.02);
        ink.H.ShouldBe(Frame.H, 0.02);
    }

    /// <summary>A line of letters along a path is never wider than the path: what is longer is made smaller as a whole.</summary>
    [Fact]
    public void A_text_that_is_longer_than_its_path_is_made_smaller()
    {
        double normal = Height("Hop");
        Height("Hop Hop").ShouldBe(normal, 0.2);
        Height("a text that is very much longer than the arch above this shape").ShouldBeLessThan(normal / 3.0);

        // How high the first letter is that stands upright, or nearly: the smallest of them all.
        static double Height(string text) => Written(Body(text, warp: "textArchUp")).Letters
            .OfType<ShapeFillOp>().ShouldHaveSingleItem().Segments
            .Aggregate(new List<List<double>>(), static (runs, segment) =>
            {
                if (segment.Cmd == 'M')
                {
                    runs.Add([]);
                }

                runs[^1].AddRange(segment.Args.Where(static (_, at) => at % 2 == 1));
                return runs;
            })
            .Max(static run => run.Max() - run.Min());
    }

    /// <summary>Letters with a line around them, and without a fill, are that line.</summary>
    [Fact]
    public void Letters_have_the_fill_and_the_line_of_their_run()
    {
        ModelShapeLine thin = ModelShapeLine.Empty with { Width = 12_700, Fill = Red };

        ShapeTextOp both = Written(Body("Hop", look: run => run with { Outline = thin }));
        both.Letters.Select(static op => op.GetType()).ShouldBe([typeof(ShapeFillOp), typeof(ShapeStrokeOp)]);
        ((ShapeStrokeOp)both.Letters[1]).Style.WidthPt.ShouldBe(1.0);
        both.Ops.OfType<IrTextOp>().ShouldHaveSingleItem().Rgba.ShouldBe(0u);

        ShapeTextOp hollow = Written(Body("Hop", look: run => run with { NonSolidFill = "noFill", Outline = thin }));
        hollow.Letters.ShouldHaveSingleItem().ShouldBeOfType<ShapeStrokeOp>();

        // The fill of a group is no fill for a text (measured).
        Written(Body("Hop", look: static run => run with { NonSolidFill = "grpFill", Outline = ModelShapeLine.Empty with { Fill = Red } }))
            .Letters.ShouldHaveSingleItem().ShouldBeOfType<ShapeStrokeOp>();
    }

    /// <summary>
    /// The effects of level letters are smaller than they are stated, and grow with the letters: by the height of the line
    /// above its baseline, in inches, to the power 0.7. Under a warp they are as large as stated.
    /// </summary>
    [Fact]
    public void The_shadow_of_level_letters_grows_with_them()
    {
        ShapeEffects away = ShapeEffects.None with { Shadow = new ShapeShadow(Black, 0, 127_000, 0) };

        double small = Away(20);
        double large = Away(40);
        small.ShouldBeInRange(3.0, 4.5);
        (large / small).ShouldBe(Math.Pow(2.0, 0.7), 0.05);
        Away(20, "textPlain").ShouldBe(10.0, 0.3);

        // How far the shadow is from the letters that throw it.
        double Away(int size, string? warp = null)
        {
            ShapeTextOp text = Written(Body("Hop", size, warp, run => run with { Effects = away }));
            text.Letters.Length.ShouldBe(2);
            double[] left = [.. text.Letters.Select(static op => ShapeFramePlan.InkOf([op]).ShouldNotBeNull().X)];
            return left[0] - left[1];
        }
    }

    /// <summary>
    /// The shadow of a shape is that of its text, too: of letters that stand out of a full face, and of all where the face
    /// lets it through. A glow is the shape's alone.
    /// </summary>
    [Fact]
    public void A_shape_throws_the_shadow_of_its_text()
    {
        ShapeEffects shadow = ShapeEffects.None with { Shadow = new ShapeShadow(Black, 0, 508_000, 5_400_000) };
        TextBody body = Body("Hop");
        TextBody tall = Body("Hop", size: 90);

        // Without a fill the shadow is the letters', 40 points below them.
        ShapePaintOp[] hollow = Painted(shadow, lined: false, content => content with { Fill = ModelShapeFill.Nothing, Text = body });
        hollow.Length.ShouldBe(2);
        IrRect ink = ShapeFramePlan.InkOf([hollow[0]]).ShouldNotBeNull();
        ink.H.ShouldBeLessThan(25.0);
        ink.Y.ShouldBeInRange(Frame.Y + 50.0, Frame.Y + 60.0);

        // Under a full face nothing shows of letters that stay on it; of those that do not, all does.
        Painted(shadow, lined: false, content => content with { Text = body }).Select(static op => op.GetType())
            .ShouldBe([typeof(ShapeFillOp), typeof(ShapeFillOp), typeof(ShapeTextOp)]);
        Painted(shadow, lined: false, content => content with { Text = tall }).Select(static op => op.GetType())
            .ShouldBe([typeof(ShapeFillOp), typeof(ShapeFillOp), typeof(ShapeFillOp), typeof(ShapeTextOp)]);

        ShapePaintOp[] glowing = Painted(
            ShapeEffects.None with { Glow = new ShapeGlow(Black, 63_500) }, lined: false, content => content with { Fill = ModelShapeFill.Nothing, Text = body });
        glowing.ShouldHaveSingleItem().ShouldBeOfType<ShapeTextOp>();
    }

    /// <summary>
    /// A reflection shows the text, and fades along the shape and its text together: letters that reach below the shape
    /// leave less of its strength at the edge that it is mirrored about.
    /// </summary>
    [Fact]
    public void A_reflection_shows_the_text_and_fades_along_both()
    {
        ShapeEffects mirror = ShapeEffects.None with
        {
            Reflection = new ShapeReflection(
                0, 100_000, 0, 0, 100_000, 0, 5_400_000, -100_000, RectangleAlignment.Bottom, RotatesWithShape: true),
        };

        byte bare = Pixel(Painted(mirror, lined: false)[0], 12.0, 71.0).A;
        bare.ShouldBeGreaterThan((byte)240);
        byte under = Pixel(Mirrored(Body("Hop", size: 90))[0], 12.0, 71.0).A;
        under.ShouldBeLessThan((byte)230);

        // The letters are red, and the face is blue: somewhere between the sides of the shape the mirror is red.
        ShapePaintOp lettered = Mirrored(Body("HHH", 40, look: static run => run with { Color = ShapeColor.Of(new Rgba(0xFF00_00FFu)) }))[0];
        Enumerable.Range(20, 80).Any(x => Pixel(lettered, x, 95.0) is { R: > 200, B: < 60 }).ShouldBeTrue();

        ShapePaintOp[] Mirrored(TextBody text) => Painted(mirror, lined: false, content => content with { Text = text });
    }

    private static ShapeTextOp Written(TextBody body) =>
        Painted(ShapeEffects.None, lined: false, content => content with { Text = body }).OfType<ShapeTextOp>().ShouldHaveSingleItem();

    private static TextBody Body(
        string text, int size = 20, string? warp = null, Func<TextRunProperties, TextRunProperties>? look = null)
    {
        TextRunProperties run = TextRunProperties.Inherited with { SizeHundredths = size * 100, Typeface = "Arial" };
        return new TextBody(
            BodyProperties.Default with
            {
                LeftInset = 0,
                TopInset = 0,
                RightInset = 0,
                BottomInset = 0,
                Wrap = TextWrap.None,
                Anchor = TextAnchor.Center,
                Warp = warp is null ? null : new ShapeGeometry.Preset(warp, []),
            },
            [new TextParagraph(Properties: null, [new TextRun.Text(text, look is null ? run : look(run))], EndProperties: null)]);
    }
}
