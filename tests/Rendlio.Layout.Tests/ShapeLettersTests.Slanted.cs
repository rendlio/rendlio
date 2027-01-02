using Rendlio.Ir;
using Rendlio.Model;
using static Rendlio.Layout.Tests.PaintedShape;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeTransform = Rendlio.Model.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <content>FS-19 §7.5: slanted letters that are drawn as outlines, where their font has no slanted face.</content>
public sealed partial class ShapeLettersTests
{
    /// <summary>
    /// A letter that is drawn as an outline leans: by the italic of its font where there is one (Arial), by what every other
    /// text leans where a face stands for the font and has none (Segoe UI), and by 0.34, as in Excel, where the font itself has
    /// none (Selawik). It is the same with a look of its own, along a path, and without a look in a turned text box.
    /// </summary>
    /// <param name="family">The font.</param>
    /// <param name="lean">How far it leans, as a share of its height.</param>
    [Theory]
    [InlineData("Arial", 0.195)]
    [InlineData("Segoe UI", SyntheticStyleGeometry.ObliqueShear)]
    [InlineData("Selawik", 0.34)]
    public void Slanted_letters_lean_where_they_are_outlines(string family, double lean)
    {
        Lean(family, fill: Red).ShouldBe(lean, 0.004);
        Lean(family, fill: Red, warp: "textArchUp").ShouldBe(lean, 0.004);
        Lean(family, rotation: 1_800_000).ShouldBe(lean, 0.004);
        Lean(family, vertical: TextVertical.Vertical).ShouldBe(lean, 0.004);
        Lean(family, rotation: 1_800_000, vertical: TextVertical.Vertical270, fill: Red).ShouldBe(lean, 0.004);
    }

    /// <summary>Between the paths of a warp the slant is drawn out with the letters, which fill the box from the first foot to the last head.</summary>
    [Fact]
    public void Slanted_letters_lean_between_the_paths_of_a_warp()
    {
        IrRect upright = ShapeFramePlan.InkOf(Written(Slanted("Selawik", italic: false, Red, warp: null, "llllll")).Letters).ShouldNotBeNull();
        double across = 0.34 * upright.H;

        Lean("Selawik", fill: Red, warp: "textPlain", text: "llllll").ShouldBe(across * Frame.W / (upright.W + across) / Frame.H, 0.01);
    }

    /// <summary>
    /// The shadow of a text that is written as text leans as far as that, and not as an outline does; where the text box is
    /// turned both are outlines.
    /// </summary>
    /// <param name="rotation">How far the box is turned.</param>
    /// <param name="lean">How far the shadow leans.</param>
    [Theory]
    [InlineData(0, SyntheticStyleGeometry.ObliqueShear)]
    [InlineData(1_800_000, 0.34)]
    public void The_shadow_of_a_slanted_text_leans_as_the_text_does(int rotation, double lean)
    {
        Tangent(Side(italic: false), Side(italic: true)).ShouldBe(lean, 0.004);

        (double X, double Y) Side(bool italic) => LongestSide(
            Painted(
                    ShapeEffects.None with { Shadow = new ShapeShadow(Black, 0, 508_000, 5_400_000) },
                    lined: false,
                    content => content with
                    {
                        Fill = ModelShapeFill.Nothing,
                        Text = Slanted("Selawik", italic, fill: null, warp: null),
                        Transform = ModelShapeTransform.Empty with { Rotation = rotation },
                    })
                .OfType<ShapeFillOp>().ShouldHaveSingleItem().Segments);
    }

    /// <summary>How far an l leans against the upright one that stands in its place, as a share of its height.</summary>
    private static double Lean(
        string family,
        int rotation = 0,
        TextVertical vertical = TextVertical.Horizontal,
        ModelShapeFill? fill = null,
        string? warp = null,
        string text = "l")
    {
        return Tangent(Side(italic: false), Side(italic: true));

        (double X, double Y) Side(bool italic)
        {
            ShapeTextOp drawn = Painted(
                    ShapeEffects.None,
                    lined: false,
                    content => content with
                    {
                        Text = Standing(Slanted(family, italic, fill, warp, text), vertical, TextWrap.None),
                        Transform = ModelShapeTransform.Empty with { Rotation = rotation },
                    })
                .OfType<ShapeTextOp>().ShouldHaveSingleItem();
            return LongestSide(fill is null
                ? drawn.Turned.ShouldNotBeNull().On(new FrameTransform(0.0, 0.0, 1.0), new IrRect(-1e5, -1e5, 2e5, 2e5))
                    .ShouldHaveSingleItem().ShouldBeOfType<IrFillPathOp>().Path
                : drawn.Letters.OfType<ShapeFillOp>().ShouldHaveSingleItem().Segments);
        }
    }

    private static TextBody Slanted(string family, bool italic, ModelShapeFill? fill, string? warp, string text = "l") =>
        Body(text, size: 30, warp, run => run with { Typeface = family, Italic = italic, Fill = fill });

    /// <summary>The tangent of the angle from one side to another, clockwise.</summary>
    private static double Tangent((double X, double Y) from, (double X, double Y) to) =>
        ((from.X * to.Y) - (from.Y * to.X)) / ((from.X * to.X) + (from.Y * to.Y));

    private static (double X, double Y) LongestSide(IEnumerable<IrPathSeg> segments)
    {
        (double X, double Y) at = default;
        (double X, double Y) longest = default;
        foreach (IrPathSeg segment in segments.Where(static segment => segment.Args.Length >= 2))
        {
            (double X, double Y) to = (segment.Args[^2], segment.Args[^1]);
            (double X, double Y) side = (to.X - at.X, to.Y - at.Y);
            if (segment.Cmd != 'M' && Math.Abs(side.X) + Math.Abs(side.Y) > Math.Abs(longest.X) + Math.Abs(longest.Y))
            {
                longest = side;
            }

            at = to;
        }

        return longest;
    }
}
