using System.Collections.Immutable;
using System.Security.Cryptography;
using Rendlio.Ir;
using Rendlio.Model;
using static Rendlio.Layout.Tests.PaintedShape;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeLine = Rendlio.Model.ShapeLine;
using ModelShapeTransform = Rendlio.Model.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §7.7: letters that a warp bends or that have a fill, a line or effects of their own, and §6's rule of what the
/// effects of a shape show of its text. What they look like is <c>LAY/wordart</c>'s.
/// </summary>
public sealed partial class ShapeLettersTests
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

    /// <summary>Two lines between two pairs of paths: the one with the least room is as wide as its paths, the other stands where it is aligned.</summary>
    /// <param name="alignment">The alignment of both.</param>
    /// <param name="share">How much of the room that is left lies before the short one.</param>
    [Theory]
    [InlineData(TextAlignment.Left, 0.0)]
    [InlineData(TextAlignment.Center, 0.5)]
    [InlineData(TextAlignment.Right, 1.0)]
    public void A_short_line_between_its_own_paths_stands_where_it_is_aligned(TextAlignment alignment, double share)
    {
        IrRect[] ink = InkOfEach(Lined(Body("Hop", warp: "textDeflateInflate"), alignment, "Hop Hop Hop", "HopH"));
        TextBody three = Lined(Body("Hop"), alignment, "Hop Hop Hop", "Hop Hop Hop", "Hop Hop Hop");
        var curved = new ShapeGeometry.Preset("textDeflateInflateDeflate", [new GeometryGuide("adj", "val 3000")]);
        IrRect longer = InkOfEach(three with { Properties = three.Properties with { Warp = curved } })[1];

        ink.Length.ShouldBe(2);
        ink[0].X.ShouldBe(Frame.X, 0.1);
        ink[0].W.ShouldBe(Frame.W, 0.2);
        ink[1].W.ShouldBeInRange(30.0, 60.0);
        ((ink[1].X - Frame.X) / (Frame.W - ink[1].W)).ShouldBe(share, 0.03);

        // The two paths in the middle are longer than those around them, and leave room to a line that is as wide as the others.
        longer.W.ShouldBeLessThan(Frame.W - 2.0);
        ((longer.X - Frame.X) / (Frame.W - longer.W)).ShouldBe(share, 0.1);
    }

    /// <summary>The lines in the middle of <c>textButton</c> stand about its level path together, and a single one stands on it.</summary>
    [Fact]
    public void The_middle_lines_of_a_button_stand_about_their_path()
    {
        double middle = Frame.Y + (Frame.H / 2.0);

        IrRect[] two = InkOfEach(Lined(Body("H", size: 8, warp: "textButton"), TextAlignment.Center, "H", "H", "H", "H", "H", "H"));
        two.Length.ShouldBe(6);
        ((two[2].Y + two[3].Y + two[3].H) / 2.0).ShouldBe(middle, 0.2);

        IrRect[] one = InkOfEach(Lined(Body("H", size: 8, warp: "textButton"), TextAlignment.Center, "H", "H", "H"));
        (one[1].Y + (one[1].H / 2.0)).ShouldBeInRange(middle - 2.0, middle - 0.8);
    }

    /// <summary>A stacked text lies on its side between its paths: what was the left side of a letter is below.</summary>
    [Fact]
    public void A_stacked_text_lies_on_its_side_between_its_paths()
    {
        EmptyCorner(vertical: null).ShouldBe((true, false), "an L has nothing at the top on the right");
        EmptyCorner(TextVertical.WordArtVertical).ShouldBe((false, false), "and one that lies, nothing at the top on the left");

        static (bool Right, bool Below) EmptyCorner(TextVertical? vertical)
        {
            TextBody body = Body("L", warp: "textPlain");
            (double X, double Y)[] corners = Points(body with { Properties = body.Properties with { Vertical = vertical } });
            (bool Right, bool Below)[] all = [(false, false), (true, false), (false, true), (true, true)];
            return all.Where(at => !corners.Any(corner =>
                    Math.Abs(corner.X - (at.Right ? Frame.X + Frame.W : Frame.X)) < 0.5
                    && Math.Abs(corner.Y - (at.Below ? Frame.Y + Frame.H : Frame.Y)) < 0.5))
                .ShouldHaveSingleItem();
        }
    }

    /// <summary>A mark without a width stands on a path with the letter before it, and turns with it.</summary>
    [Fact]
    public void A_mark_stands_on_a_path_with_its_letter()
    {
        ModelShapeLine thin = ModelShapeLine.Empty with { Width = 12_700, Fill = Red };
        (double X, double Y)[] level = Marked(warp: null);
        (double X, double Y)[] top = Marked(warp: "textArchUp");

        // At the top of an arch a letter stands upright: letter and mark are where they were to each other.
        top.Length.ShouldBe(level.Length);
        (double dx, double dy) = (top[0].X - level[0].X, top[0].Y - level[0].Y);
        for (int at = 0; at < top.Length; at++)
        {
            (top[at].X - level[at].X).ShouldBe(dx, 0.1);
            (top[at].Y - level[at].Y).ShouldBe(dy, 0.1);
        }

        (double X, double Y)[] Marked(string? warp) =>
            Points(Lined(Body("x", size: 40, warp, run => run with { Outline = thin }), TextAlignment.Center, "x\u0301"));
    }

    /// <summary>The line under a text on a path is bent as the path is: no side of it is longer than a few points.</summary>
    [Fact]
    public void An_underline_follows_the_path()
    {
        ImmutableArray<IrPathSeg> path = Written(Body("ooo ooo", warp: "textArchUp", look: static run => run with { Underline = "sng" })).Letters
            .OfType<ShapeFillOp>().ShouldHaveSingleItem().Segments;
        List<List<IrPathSeg>> runs = [];
        foreach (IrPathSeg segment in path)
        {
            if (segment.Cmd == 'M')
            {
                runs.Add([]);
            }

            runs[^1].Add(segment);
        }

        // The letters are round, and the rule has straight sides alone.
        double[][] rule =
        [
            .. runs.Where(static run => run.TrueForAll(static segment => segment.Cmd is 'M' or 'L' or 'Z')).ShouldHaveSingleItem()
                .Where(static segment => segment.Cmd != 'Z').Select(static segment => segment.Args),
        ];
        rule.Length.ShouldBeGreaterThan(40);
        rule.Zip(rule.Skip(1), static (from, to) => Math.Sqrt(Math.Pow(to[0] - from[0], 2.0) + Math.Pow(to[1] - from[1], 2.0)))
            .ShouldAllBe(static side => side < 3.0);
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
    /// The mark of a list has the look of the letters behind it, and their gradient begins at the mark (measured). The shadow
    /// of a shape without a fill has it, too.
    /// </summary>
    /// <param name="numbered">Whether the list is numbered.</param>
    /// <param name="alignment">The alignment of the paragraph.</param>
    [Theory]
    [InlineData(false, TextAlignment.Left)]
    [InlineData(true, TextAlignment.Left)]
    [InlineData(false, TextAlignment.Center)]
    public void The_mark_of_a_list_has_the_look_of_its_letters(bool numbered, TextAlignment alignment)
    {
        ModelShapeLine thin = ModelShapeLine.Empty with { Width = 12_700, Fill = Red };
        var fading = new ModelShapeFill.Gradient(
            [new GradientStopEntry(0, ShapeColor.Of(Rgba.Black)), new GradientStopEntry(100_000, ShapeColor.Of(Rgba.White))],
            new GradientShading.Linear(0, Scaled: false),
            RotateWithShape: true,
            TileRect: null);

        ShapeTextOp plain = Written(Listed(static run => run));
        plain.Letters.ShouldBeEmpty();
        IrTextOp[] words = [.. plain.Ops.OfType<IrTextOp>()];
        words.Length.ShouldBe(2);
        (double mark, double text) = (words[0].XPt, words[1].XPt);
        mark.ShouldBeLessThan(text - 10.0);

        ShapeTextOp lined = Written(Listed(run => run with { Outline = thin }));
        lined.Ops.OfType<IrTextOp>().ShouldAllBe(static op => op.Rgba == 0u);
        foreach (ShapePaintOp op in lined.Letters)
        {
            ShapeFramePlan.InkOf([op]).ShouldNotBeNull().X.ShouldBeInRange(mark - 1.0, mark + 4.0);
        }

        // The darkest of the gradient lies on the mark, and the first letter is a quarter of the way into it at least.
        ShapePaintOp[] shaded = [.. Written(Listed(run => run with { Fill = fading })).Letters];
        ShapeFramePlan.InkOf(shaded).ShouldNotBeNull().X.ShouldBeInRange(mark, mark + 4.0);
        Darkest(shaded, mark, text - 1.0).ShouldBeLessThan(40u);
        Darkest(shaded, text, text + 15.0).ShouldBeGreaterThan(60u);

        ShapePaintOp thrown = Painted(
            ShapeEffects.None with { Shadow = new ShapeShadow(Black, 0, 508_000, 5_400_000) },
            lined: false,
            content => content with { Fill = ModelShapeFill.Nothing, Text = Listed(static run => run) })[0];
        ShapeFramePlan.InkOf([thrown]).ShouldNotBeNull().X.ShouldBeInRange(mark, mark + 4.0);

        TextBody Listed(Func<TextRunProperties, TextRunProperties> look)
        {
            TextBody body = Lined(Body("Hop", look: look), alignment, "Hop");
            TextParagraph item = body.Paragraphs[0];
            return body with
            {
                Paragraphs =
                [
                    item with
                    {
                        Properties = item.Properties! with
                        {
                            MarginLeft = 254_000,
                            Indent = -254_000,
                            Bullet = numbered ? new TextBullet.AutoNumber("arabicPeriod", null) : new TextBullet.Character("\u2022"),
                        },
                    },
                ],
            };
        }

        static uint Darkest(ShapePaintOp[] ops, double from, double to) => ops.OfType<ShapeFillOp>()
            .Where(op => ShapeFramePlan.InkOf([op]) is { } ink && ink.X < to && ink.X + ink.W > from)
            .Min(static op => op.Rgba >> 24);
    }

    /// <summary>
    /// The shadow inside letters is one of their fill and their line together, and lies on both (measured): that of a shape lies
    /// under its line.
    /// </summary>
    [Fact]
    public void The_shadow_inside_letters_lies_on_their_line()
    {
        ModelShapeLine thick = ModelShapeLine.Empty with { Width = 25_400, Fill = Red };
        ShapeEffects inside = ShapeEffects.None with { InnerShadow = new ShapeShadow(Black, 0, 50_800, 5_400_000) };

        ShapeTextOp text = Written(Body("H", 60, "textPlain", run => run with { Outline = thick, Effects = inside }));

        text.Letters.Select(static op => op.GetType()).ShouldBe([typeof(ShapeFillOp), typeof(ShapeStrokeOp), typeof(ShapePictureOp)]);

        // The line reaches a point beyond the letter, and the shadow begins there: it is four points wide.
        double bottom = Frame.Y + Frame.H;
        Pixel(text.Letters[2], Frame.X + 5.0, bottom + 0.5).A.ShouldBe((byte)255);
        Pixel(text.Letters[2], Frame.X + 5.0, bottom - 2.5).A.ShouldBe((byte)255);
        Pixel(text.Letters[2], Frame.X + 5.0, bottom - 4.0).A.ShouldBe((byte)0);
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

    /// <summary>The gradients and the effects of letters turn with them, also where they state that they do not (measured).</summary>
    [Fact]
    public void What_letters_look_like_turns_with_them()
    {
        Turned(rotates: false).ShouldBe(Turned(rotates: true));
        Turned(rotates: true).Distinct().Count().ShouldBeGreaterThan(3);

        static string[] Turned(bool rotates)
        {
            var fading = new ModelShapeFill.Gradient(
                [new GradientStopEntry(0, ShapeColor.Of(Rgba.Black)), new GradientStopEntry(100_000, ShapeColor.Of(Rgba.White))],
                new GradientShading.Linear(0, Scaled: false),
                rotates,
                TileRect: null);
            ShapeEffects looks = ShapeEffects.None with
            {
                Shadow = new ShapeShadow(Black, 0, 127_000, 0) { RotatesWithShape = rotates },
                Reflection = new ShapeReflection(
                    0, 100_000, 0, 0, 100_000, 127_000, 0, -100_000, RectangleAlignment.Bottom, RotatesWithShape: rotates),
            };
            TextBody body = Body("Hop", look: run => run with { Fill = fading, Outline = ModelShapeLine.Empty with { Width = 25_400, Fill = fading }, Effects = looks });
            ShapeTextOp text = Painted(
                    ShapeEffects.None,
                    lined: false,
                    content => content with { Text = body, Transform = ModelShapeTransform.Empty with { Rotation = 3_600_000 } })
                .OfType<ShapeTextOp>().ShouldHaveSingleItem();
            return
            [
                .. text.Letters.Select(static op => $"{op.GetType().Name} {ShapeFramePlan.InkOf([op])} " + op switch
                {
                    ShapeFillOp fill => $"{fill.Rgba:X8}",
                    ShapePictureOp { Picture: PictureFramePlan plan } => Convert.ToHexString(SHA256.HashData(plan.Image.Bytes.ToArray())),
                    _ => string.Empty,
                }),
            ];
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

    /// <summary>The same body with these lines, each a paragraph of its own.</summary>
    private static TextBody Lined(TextBody body, TextAlignment alignment, params string[] lines)
    {
        var run = (TextRun.Text)body.Paragraphs[0].Runs[0];
        return body with
        {
            Paragraphs =
            [
                .. lines.Select(line => new TextParagraph(
                    ParagraphProperties.Inherited with { Alignment = alignment }, [run with { Characters = line }], EndProperties: null)),
            ],
        };
    }

    /// <summary>What the letters of each line cover.</summary>
    private static IrRect[] InkOfEach(TextBody body) =>
        [.. Written(body).Letters.Select(static op => ShapeFramePlan.InkOf([op]).ShouldNotBeNull())];

    /// <summary>The corners of the letters of a body, in their order.</summary>
    private static (double X, double Y)[] Points(TextBody body) =>
    [
        .. Written(body).Letters.OfType<ShapeFillOp>().ShouldHaveSingleItem().Segments
            .Where(static segment => segment.Args.Length >= 2)
            .Select(static segment => (segment.Args[^2], segment.Args[^1])),
    ];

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
