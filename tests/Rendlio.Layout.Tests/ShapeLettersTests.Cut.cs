using Rendlio.Ir;
using Rendlio.Model;
using static Rendlio.Layout.Tests.PaintedShape;
using ModelShapeFill = Rendlio.Model.ShapeFill;

namespace Rendlio.Layout.Tests;

/// <content>Texts that their frame cuts, or that are made smaller to fit it. All measured on 1 January 2027, Excel 16.0 build 20625.</content>
public sealed partial class ShapeLettersTests
{
    /// <summary>
    /// The shadow of a shape shows what prints of its text. Where the frame cuts the text, as it does in a text box that Excel
    /// makes, nothing of what is cut away is in it; where it does not, the shadow shows the whole line.
    /// </summary>
    /// <param name="filled">Whether the shape has a fill.</param>
    /// <param name="overflow">What becomes of text that is longer than its frame.</param>
    /// <param name="shown">Whether the shadow goes on beside the frame.</param>
    [Theory]
    [InlineData(true, TextOverflow.Clip, false)]
    [InlineData(false, TextOverflow.Clip, false)]
    [InlineData(true, TextOverflow.Overflow, true)]
    [InlineData(false, TextOverflow.Overflow, true)]
    public void The_shadow_of_a_text_ends_where_its_frame_cuts_it(bool filled, TextOverflow overflow, bool shown)
    {
        // Six points to the right, without a blur: the last of the shadow stands six points beside the frame.
        ShapeEffects shadow = ShapeEffects.None with { Shadow = new ShapeShadow(Black, 0, 76_200, 0) };

        ShapePaintOp[] across = Thrown(Body("a line that is much longer than its frame"));
        ShapePaintOp[] down = Thrown(Body("Hop", size: 90), direction: 5_400_000);

        double right = Frame.X + Frame.W;
        double bottom = Frame.Y + Frame.H;
        Inked(across, Enumerable.Range(0, 120).Select(at => (right + 8.0 + (at / 4.0), Frame.Y + 14.0))).ShouldBe(shown);
        Inked(down, Enumerable.Range(0, 400).Select(at => (Frame.X + (at / 4.0), bottom + 8.0))).ShouldBe(shown);

        ShapePaintOp[] Thrown(TextBody body, int direction = 0) => Painted(
            shadow with { Shadow = shadow.Shadow! with { Direction = direction } },
            lined: false,
            content => content with
            {
                Fill = filled ? content.Fill : ModelShapeFill.Nothing,
                Text = body with { Properties = body.Properties with { HorizontalOverflow = overflow, VerticalOverflow = overflow, Anchor = TextAnchor.Top } },
            });

        static bool Inked(ShapePaintOp[] ops, IEnumerable<(double X, double Y)> places) => places.Any(place => ops
            .Where(static op => op is not ShapeTextOp)
            .Any(op => op switch
            {
                ShapePictureOp => Pixel(op, place.X, place.Y).A > 0,
                ShapeFillOp fill => Covers(fill, place),
                _ => false,
            }));

        // By the crossings to the left of a place, each side of a curve as its chord.
        static bool Covers(ShapeFillOp fill, (double X, double Y) place)
        {
            int winding = 0;
            (double X, double Y) start = default;
            (double X, double Y) pen = default;
            foreach (IrPathSeg segment in fill.Segments)
            {
                (double X, double Y) to = segment.Cmd == 'Z' ? start : (segment.Args[^2], segment.Args[^1]);
                if (segment.Cmd == 'M')
                {
                    start = to;
                }
                else if (pen.Y <= place.Y != to.Y <= place.Y
                    && pen.X + ((place.Y - pen.Y) / (to.Y - pen.Y) * (to.X - pen.X)) < place.X)
                {
                    winding += to.Y > pen.Y ? 1 : -1;
                }

                pen = to;
            }

            return winding != 0;
        }
    }

    /// <summary>
    /// A text that Excel has made smaller to fit its frame has that size on a path too, and its lines stand as much closer
    /// together as the frame says.
    /// </summary>
    [Fact]
    public void A_text_on_a_path_has_the_size_and_the_spacing_that_fit_its_frame()
    {
        (double high, double apart) = Lines(fit: null);
        (double smaller, double closer) = Lines(new TextAutofit(TextAutofitKind.Normal, 50_000, null));
        (double same, double closest) = Lines(new TextAutofit(TextAutofitKind.Normal, 50_000, 20_000));

        smaller.ShouldBe(high / 2.0, 0.05);
        closer.ShouldBe(apart / 2.0, 0.05);
        same.ShouldBe(smaller, 0.05);
        closest.ShouldBe(closer * 0.8, 0.05);

        // Two letters one above the other at the top of an arch, where both stand upright.
        static (double High, double Apart) Lines(TextAutofit? fit)
        {
            TextBody body = Lined(Body("H", size: 16, warp: "textArchUp"), TextAlignment.Center, "H", "H");
            IrRect[] ink = InkOfEach(body with { Properties = body.Properties with { Autofit = fit } });
            return (ink[1].H, ink[1].Y + ink[1].H - ink[0].Y - ink[0].H);
        }
    }

    /// <summary>The letters of a field count as those of a text do, and have their look.</summary>
    [Fact]
    public void A_field_has_the_look_of_its_run()
    {
        TextBody body = Body("Hop", look: static run => run with { Outline = Rendlio.Model.ShapeLine.Empty with { Width = 12_700, Fill = Red } });
        var run = (TextRun.Text)body.Paragraphs[0].Runs[0];
        TextBody field = body with
        {
            Paragraphs = [body.Paragraphs[0] with { Runs = [new TextRun.Field("TxLink", run.Characters, run.Properties)] }],
        };

        ShapeTextLayout.LooksOf(field, ThrownLetters.None).ShouldBe(ShapeTextLayout.LooksOf(body, ThrownLetters.None));
        Written(field).Letters.Select(static op => op.GetType()).ShouldBe([typeof(ShapeFillOp), typeof(ShapeStrokeOp)]);
    }
}
