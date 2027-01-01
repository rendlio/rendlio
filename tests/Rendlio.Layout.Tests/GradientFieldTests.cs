using System.Collections.Immutable;
using Rendlio.Ir;
using Rendlio.Model;
using EngineTransform = Rendlio.Layout.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>What colour a gradient has where no flat band can show it (FS-19 §4), at places read off Excel's page.</summary>
public sealed class GradientFieldTests
{
    private static readonly IrRect Box = new(10.0, 20.0, 80.0, 40.0);

    private static readonly ImmutableArray<GradientBandStop> Three =
    [
        new(0.0, new Rgba(0xFF0000FFu)), new(0.5, new Rgba(0xFFFF00FFu)), new(1.0, new Rgba(0x0000FFFFu)),
    ];

    /// <summary>Beyond a tile that ends inside the shape the colours of a straight gradient run back again.</summary>
    [Fact]
    public void A_straight_gradient_is_mirrored_beyond_its_tile()
    {
        GradientField field = Of(new GradientBandLayout.Linear(0.0, Scaled: false), new IrRect(50.0, 20.0, 40.0, 40.0));

        Share(field, 50.0, 40.0).ShouldBe(0.0, 0.002);
        Share(field, 80.0, 40.0).ShouldBe(0.75, 0.002);
        Share(field, 20.0, 40.0).ShouldBe(0.75, 0.002);
    }

    /// <summary>Rectangles about a point begin anew in the next tile.</summary>
    [Fact]
    public void Rectangles_are_laid_again_beside_their_tile()
    {
        GradientField field = Of(
            new GradientBandLayout.Concentric(new GradientInsets(0.5, 0.5, 0.5, 0.5)), new IrRect(50.0, 20.0, 40.0, 40.0));

        Share(field, 70.0, 40.0).ShouldBe(0.0, 0.002);
        Share(field, 85.0, 40.0).ShouldBe(0.75, 0.002);
        Share(field, 45.0, 40.0).ShouldBe(0.75, 0.002);
        Share(field, 30.0, 40.0).ShouldBe(0.0, 0.002);
    }

    /// <summary>The last colour of the circles is met in the corners, so none of them is cut off.</summary>
    [Fact]
    public void Circles_reach_the_corners_of_the_tile()
    {
        GradientField field = Of(new GradientBandLayout.Circular(), Box);

        Share(field, 50.0, 40.0).ShouldBe(0.0, 0.002);
        Share(field, 10.0, 20.0).ShouldBe(1.0, 0.002);
        Share(field, 90.0, 40.0).ShouldBe(40.0 / Math.Sqrt(2000.0), 0.002);
    }

    /// <summary>Along an outline a place's share is that of the way from the middle to the side behind it.</summary>
    [Fact]
    public void Contours_follow_the_outline()
    {
        // A diamond in the box: each side is one colour, where circles and rectangles have several.
        GradientField field = Of(
            new GradientBandLayout.Contoured([[(50, 20), (90, 40), (50, 60), (10, 40)]], 50.0, 40.0), Box);

        Share(field, 50.0, 40.0).ShouldBe(0.0, 0.002);
        Share(field, 60.0, 35.0).ShouldBe(0.5, 0.01);
        Share(field, 70.0, 30.0).ShouldBe(1.0, 0.01);
        Share(field, 30.0, 40.0).ShouldBe(0.5, 0.01);
    }

    /// <summary>Of two sides behind one another the farther one counts, as in Excel's stars and frames.</summary>
    [Fact]
    public void Of_two_sides_in_one_direction_the_farther_counts()
    {
        var rays = new OutlineRays(
            [[(-10, -10), (10, -10), (10, 10), (-10, 10)], [(-4, -4), (-4, 4), (4, 4), (4, -4)]], 0.0, 0.0);

        rays.Share(4.0, 0.0).ShouldBe(0.4, 0.001);
        rays.Share(0.0, -10.0).ShouldBe(1.0, 0.001);
        rays.Share(20.0, 0.0).ShouldBe(1.0);
    }

    [Fact]
    public void A_colour_between_a_clear_stop_and_an_opaque_one_is_half_clear()
    {
        var field = GradientField.Of(
            new BandedGradient(
                [new(0.0, new Rgba(0xFF000000u)), new(0.5, new Rgba(0xFF000080u)), new(1.0, new Rgba(0xFF0000FFu))],
                new GradientBandLayout.Linear(0.0, Scaled: false)),
            Box,
            Box,
            EngineTransform.Identity);

        (float r, _, _, float a) = field.At(70.0, 40.0, 0.1);
        a.ShouldBe(0.75f, 0.005f);
        (r / a).ShouldBe(255.0f, 0.5f);
    }

    /// <summary>A gradient turns with what takes it to the sheet.</summary>
    [Fact]
    public void A_field_is_turned_with_its_shape()
    {
        var field = GradientField.Of(
            new BandedGradient(Three, new GradientBandLayout.Linear(0.0, Scaled: false)),
            Box,
            Box,
            EngineTransform.Rotate(5_400_000, Box));

        // The box's left side is the top of the turned one, which stands from 0 to 80 down.
        Share(field, 50.0, 2.0).ShouldBe(0.025, 0.003);
        Share(field, 50.0, 78.0).ShouldBe(0.975, 0.003);
    }

    /// <summary>A place or an outline that is no number has a colour all the same, and nothing runs without end.</summary>
    [Fact]
    public void What_is_no_number_does_no_harm()
    {
        GradientField[] fields =
        [
            Of(new GradientBandLayout.Contoured([[(double.NaN, 0.0), (90.0, 40.0), (double.PositiveInfinity, 60.0)]], 50.0, 40.0), Box),
            Of(new GradientBandLayout.Contoured([[(50.0, 40.0), (50.0, 40.0)]], 50.0, 40.0), Box),
            Of(new GradientBandLayout.Linear(0.0, Scaled: false), new IrRect(10.0, 20.0, 1e-300, 40.0)),
            Of(new GradientBandLayout.Concentric(new GradientInsets(1e300, 0.0, 1e300, 0.0)), Box),
            Of(new GradientBandLayout.Circular(), new IrRect(1e300, 0.0, 1e300, 1e300)),
        ];

        foreach (GradientField field in fields)
        {
            foreach ((double x, double y) in ((double X, double Y)[])[(50.0, 40.0), (10.0, 20.0), (1e300, 0.0), (double.NaN, 0.0)])
            {
                (float r, float g, float b, float a) = field.At(x, y, 0.1);
                (r is >= 0.0f and <= 255.0f && g is >= 0.0f and <= 255.0f && b is >= 0.0f and <= 255.0f && a is >= 0.0f and <= 1.0f)
                    .ShouldBeTrue();
            }
        }
    }

    private static GradientField Of(GradientBandLayout layout, IrRect tile) =>
        GradientField.Of(new BandedGradient(Three, layout), Box, tile, EngineTransform.Identity);

    /// <summary>Where on the way from red over yellow to blue the colour of a place lies.</summary>
    private static double Share(GradientField field, double x, double y)
    {
        (float r, float g, float b, float a) = field.At(x, y, 0.1);
        a.ShouldBe(1.0f);
        return r > 254.9f ? g / 510.0 : 0.5 + (b / 510.0);
    }
}
