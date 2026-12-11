using System.Collections.Immutable;
using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="GradientBands"/>, FS-19 §4's banding helper: how many bands, what colour each is, which
/// way they run — read off ECMA-376 Part 1 §20.1.8.41's own definition of <c>@ang</c> rather than off
/// intuition — that they partition the outline, that the focus band is the <c>a:fillToRect</c>, and
/// the rectangle-target case FS-01 §6.5's M4 cell gradients will call it with.
/// </summary>
public sealed class GradientBandsTests
{
    /// <summary>A coordinate that is the same point, after the arithmetic a band boundary takes.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>The frame every outline below is evaluated in: 100 × 50 pt.</summary>
    private static readonly IrRect Box = new(0.0, 0.0, 100.0, 50.0);

    /// <summary>Opaque black at 0 and opaque white at 1.</summary>
    private static readonly ImmutableArray<GradientBandStop> BlackToWhite =
        [new GradientBandStop(0.0, Rgba.Black), new GradientBandStop(1.0, Rgba.White)];

    [Theory]
    [InlineData(0)]
    [InlineData(1800000)]
    [InlineData(5400000)]
    [InlineData(8100000)]
    [InlineData(19000000)]
    public void A_two_stop_gradient_over_a_rectangle_is_exactly_32_bands_every_one_with_ink(int angle)
    {
        // FS-08 §3.2's "≤ 32" and FS-01 §6.5's "32 equal bands": the helper always cuts the colour
        // band into the count asked for, and over a rectangle that spans its own gradient rectangle
        // every one of them reaches the outline whatever the angle.
        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Linear(angle, Scaled: false)),
            Box,
            Outline("rect"),
            GradientBands.MaxCount);

        bands.Length.ShouldBe(32);
        bands.Count(static band => !band.IsEmpty).ShouldBe(32);
    }

    [Fact]
    public void Band_k_of_black_to_white_is_255_times_its_centre_rounded_half_away_from_zero()
    {
        // FS-01 §6.5's "per-channel sRGB interpolation between stops", at each band's centre, with
        // OPEN-29 (j)'s rounding: the WI's own figure, round(255 · (k + 0.5) / n).
        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Linear(0.0, Scaled: false)),
            Box,
            Outline("rect"),
            GradientBands.MaxCount);

        for (int k = 0; k < bands.Length; k++)
        {
            byte expected = (byte)Math.Round(255.0 * (k + 0.5) / 32.0, MidpointRounding.AwayFromZero);

            bands[k].Color.R.ShouldBe(expected, $"band {k}");
            bands[k].Color.G.ShouldBe(expected, $"band {k}");
            bands[k].Color.B.ShouldBe(expected, $"band {k}");
            bands[k].Color.A.ShouldBe((byte)0xFF, $"band {k}");
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5400000)]
    [InlineData(1800000)]
    [InlineData(13500000)]
    public void Each_band_lies_between_two_lines_of_constant_colour_as_section_20_1_8_41_defines_them(int angle)
    {
        // §20.1.8.41: "let its value be x measured clockwise. Then ( -sin x, cos x ) is a vector
        // parallel to the line of constant color". So a line of constant colour is {p : p · n = c}
        // with n the vector at right angles to (−sin x, cos x) — n = (cos x, sin x) — and every
        // vertex of band k must lie between the k-th and (k+1)-th of 32 equal steps of p · n across
        // the box. The direction is taken from the definition, not from what 0° and 90° "look like".
        // The cast picks DegreeTrig's 60000ths-of-a-degree overload; the int one is whole degrees.
        double cos = DegreeTrig.Cos((double)angle);
        double sin = DegreeTrig.Sin((double)angle);
        (double X, double Y) constant = (-sin, cos);
        ((constant.X * cos) + (constant.Y * sin)).ShouldBe(0.0, 1e-15, "n is at right angles to the stated line");

        double[] corners = [0.0, 100.0 * cos, 50.0 * sin, (100.0 * cos) + (50.0 * sin)];
        double first = corners.Min();
        double step = (corners.Max() - first) / 32.0;

        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Linear(angle, Scaled: false)),
            Box,
            Outline("rect"),
            GradientBands.MaxCount);

        for (int k = 0; k < bands.Length; k++)
        {
            foreach ((double x, double y) in bands[k].Polygons.SelectMany(static polygon => polygon))
            {
                double along = (x * cos) + (y * sin);
                along.ShouldBeGreaterThanOrEqualTo(first + (k * step) - 1e-9, $"band {k}");
                along.ShouldBeLessThanOrEqualTo(first + ((k + 1) * step) + 1e-9, $"band {k}");
            }
        }

        // And band 0 holds the first stop: the colour band begins where p · n is smallest.
        bands[0].Color.ShouldBe(Shade(0));
    }

    [Fact]
    public void Ninety_degrees_gives_horizontal_strips_from_the_top_and_zero_degrees_vertical_strips_from_the_left()
    {
        // The two readings the test above derives, stated as the shapes they are on this box: at 90°
        // n = (0, 1), so every strip spans the full width and is 50/32 tall, the first at the top
        // (+y is down, FS-00 §6); at 0°, n = (1, 0), full height and 100/32 wide, the first at the left.
        ImmutableArray<GradientBand> down = Band(5400000);
        ImmutableArray<GradientBand> across = Band(0);

        for (int k = 0; k < 32; k++)
        {
            Extent(down[k]).ShouldBe((0.0, k * 50.0 / 32.0, 100.0, (k + 1) * 50.0 / 32.0), Tolerant);
            Extent(across[k]).ShouldBe((k * 100.0 / 32.0, 0.0, (k + 1) * 100.0 / 32.0, 50.0), Tolerant);
        }

        static ImmutableArray<GradientBand> Band(int angle) => GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Linear(angle, Scaled: false)),
            Box,
            Outline("rect"),
            GradientBands.MaxCount);
    }

    [Fact]
    public void Unscaled_45_degrees_keeps_the_line_of_constant_colour_parallel_to_1_minus_1()
    {
        // §20.1.8.41's own example for @scaled false: "a 45-degree gradient angle always give a
        // gradient band whose line of constant color is parallel to the vector (1, -1)" — on a box
        // that is twice as wide as it is tall. So p · (1, 1) is what is constant along a boundary.
        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Linear(2700000, Scaled: false)),
            Box,
            Outline("rect"),
            GradientBands.MaxCount);

        double step = 150.0 / 32.0;
        for (int k = 0; k < 32; k++)
        {
            foreach ((double x, double y) in bands[k].Polygons.SelectMany(static polygon => polygon))
            {
                (x + y).ShouldBeInRange((k * step) - 1e-9, ((k + 1) * step) + 1e-9, $"band {k}");
            }
        }
    }

    [Fact]
    public void Scaled_45_degrees_runs_along_the_w_h_vector_from_the_top_left_corner_to_the_bottom_right()
    {
        // §20.1.8.41 for @scaled true: "the vector becomes ( w cos x, h sin x ) … if the gradient
        // angle is 45 degrees, the gradient vector is ( w, h ), which goes from top-left to
        // bottom-right of the fill region". Bands are perpendicular to that vector (OPEN-39 (a)), so
        // p · (100, 50) is what is constant along a boundary and the colour band runs from the
        // top-left corner, at 0, to the bottom-right one, at 100² + 50².
        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Linear(2700000, Scaled: true)),
            Box,
            Outline("rect"),
            GradientBands.MaxCount);

        double step = ((100.0 * 100.0) + (50.0 * 50.0)) / 32.0;
        for (int k = 0; k < 32; k++)
        {
            foreach ((double x, double y) in bands[k].Polygons.SelectMany(static polygon => polygon))
            {
                ((100.0 * x) + (50.0 * y)).ShouldBeInRange((k * step) - 1e-6, ((k + 1) * step) + 1e-6, $"band {k}");
            }
        }

        // The arm OPEN-39 (a) exists to separate: under the reading where the whole field is
        // stretched, the top-right and bottom-left corners sit on one line of constant colour. Here
        // they do not: p · (100, 50) is 10000 at the first and 2500 at the second, bands 25 and 6.
        Holding(bands, 100.0, 0.0).ShouldBe(25);
        Holding(bands, 0.0, 50.0).ShouldBe(6);
    }

    [Theory]
    [InlineData("rect", 0)]
    [InlineData("rect", 3300000)]
    [InlineData("ellipse", 0)]
    [InlineData("ellipse", 5400000)]
    [InlineData("ellipse", 7700000)]
    [InlineData("donut", 0)]
    [InlineData("donut", 2700000)]
    [InlineData("star5", 0)]
    [InlineData("star5", 16200000)]
    public void The_clipped_bands_partition_the_outline(string preset, int angle)
    {
        // The bands share their boundaries exactly and the end bands are unbounded, so what they
        // clip out of the flattened outline sums back to the flattened outline's own area — the
        // donut's hole included, because its counter-wound run is clipped like the ring and
        // subtracts inside every band it crosses.
        ImmutableArray<ImmutableArray<(double X, double Y)>> outline = Outline(preset);

        double whole = outline.Sum(static polygon => PolygonClip.SignedArea(polygon));
        double banded = GradientBands.Band(
                new BandedGradient(BlackToWhite, new GradientBandLayout.Linear(angle, Scaled: false)),
                Box,
                outline,
                GradientBands.MaxCount)
            .SelectMany(static band => band.Polygons)
            .Sum(static polygon => PolygonClip.SignedArea(polygon));

        banded.ShouldBe(whole, 1e-6, preset);
    }

    [Theory]
    [InlineData("rect")]
    [InlineData("ellipse")]
    [InlineData("donut")]
    [InlineData("star5")]
    public void The_banded_area_is_the_shapes_own_area_within_the_flattening_tolerance_times_its_perimeter(string preset)
    {
        // The WI's figure. A chord lies within BezierFlattening.TolerancePt of the curve it replaces,
        // so the flattened outline's area is within that times the perimeter of the true one; and
        // the bands partition the flattened outline, as the test above holds. rect and star5 have no
        // curve, so for them the bound is a far looser statement of an exact equality.
        ImmutableArray<ImmutableArray<(double X, double Y)>> outline = Outline(preset);

        double banded = Math.Abs(GradientBands.Band(
                new BandedGradient(BlackToWhite, new GradientBandLayout.Linear(1800000, Scaled: false)),
                Box,
                outline,
                GradientBands.MaxCount)
            .SelectMany(static band => band.Polygons)
            .Sum(static polygon => PolygonClip.SignedArea(polygon)));

        (double area, double perimeter) = preset switch
        {
            "rect" => (100.0 * 50.0, 300.0),
            "ellipse" => (Math.PI * 50.0 * 25.0, EllipsePerimeter(50.0, 25.0)),
            "donut" => (
                (Math.PI * 50.0 * 25.0) - (Math.PI * (50.0 - DonutRing) * (25.0 - DonutRing)),
                EllipsePerimeter(50.0, 25.0) + EllipsePerimeter(50.0 - DonutRing, 25.0 - DonutRing)),
            _ => (Math.Abs(outline.Sum(static polygon => PolygonClip.SignedArea(polygon))), 0.0),
        };

        banded.ShouldBe(area, (BezierFlattening.TolerancePt * perimeter) + 1e-6, preset);
    }

    [Fact]
    public void A_donuts_hole_stays_unpainted_inside_the_band_that_crosses_it()
    {
        // FS-19 OPEN-32: the hole is a counter-wound run, and a band carries both runs to the
        // nonzero rule together. At 0° the centre of a 100 × 50 donut is in the middle band.
        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Linear(0.0, Scaled: false)),
            Box,
            Outline("donut"),
            GradientBands.MaxCount);

        GradientBand middle = bands[16];
        middle.Polygons.Length.ShouldBeGreaterThanOrEqualTo(2, "the ring's piece and the hole's");

        PolygonClipTests.Winding(middle.Polygons, 50.5, 25.0).ShouldBe(0, "the hole's centre");
        PolygonClipTests.Winding(middle.Polygons, 50.5, 2.0).ShouldNotBe(0, "the ring above the hole");
    }

    [Fact]
    public void The_innermost_concentric_band_is_the_fillToRect_in_the_first_stops_colour()
    {
        // §20.1.8.31: the focus is "the "focus" rectangle for the center shade", its edges percentage
        // insets of the tile; the centre shade is where the colour band begins (OPEN-39 (c)). The
        // first band is that rectangle exactly, and the bands after it ring outward.
        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Concentric(new GradientInsets(0.25, 0.2, 0.25, 0.4))),
            Box,
            Outline("rect"),
            GradientBands.MaxCount);

        bands.Length.ShouldBe(32);
        bands[0].Color.ShouldBe(Rgba.Black, "position 0 is the focus");
        bands[0].Polygons.ShouldHaveSingleItem();
        Extent(bands[0]).ShouldBe((25.0, 10.0, 75.0, 30.0), Tolerant);
        PolygonClip.SignedArea(bands[0].Polygons[0]).ShouldBe(50.0 * 20.0, Tolerance);

        // The last band reaches the box's own edge, and every band in between is a ring: none of
        // them covers the focus.
        Extent(bands[31]).ShouldBe((0.0, 0.0, 100.0, 50.0), Tolerant);
        foreach (GradientBand ring in bands.Skip(1))
        {
            PolygonClipTests.Winding(ring.Polygons, 50.0, 20.0).ShouldBe(0);
        }

        bands.SelectMany(static band => band.Polygons)
            .Sum(static polygon => PolygonClip.SignedArea(polygon))
            .ShouldBe(5000.0, 1e-6, "the focus and the rings tile the box");
    }

    [Fact]
    public void A_point_focus_has_no_band_of_its_own_and_the_rings_carry_the_whole_box()
    {
        // §20.1.8.31's own example: l = t = r = b = 50 % "is a single point in the center of the
        // shape". A point has no area, so the focus band is dropped and 31 rings remain.
        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Concentric(new GradientInsets(0.5, 0.5, 0.5, 0.5))),
            Box,
            Outline("rect"),
            GradientBands.MaxCount);

        bands[0].IsEmpty.ShouldBeTrue();
        bands.Skip(1).Count(static band => !band.IsEmpty).ShouldBe(31);
        bands.SelectMany(static band => band.Polygons)
            .Sum(static polygon => PolygonClip.SignedArea(polygon))
            .ShouldBe(5000.0, 1e-6);
    }

    [Fact]
    public void Alpha_is_interpolated_with_the_colour_channels()
    {
        // A shape's stops carry a:alpha (FS-19 §4), and the bands carry it through: the same
        // expression as the colour channels, half away from zero.
        ImmutableArray<GradientBandStop> fading =
            [new GradientBandStop(0.0, new Rgba(0x4472C400u)), new GradientBandStop(1.0, new Rgba(0x4472C4FFu))];

        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(fading, new GradientBandLayout.Linear(0.0, Scaled: false)),
            Box,
            Outline("rect"),
            GradientBands.MaxCount);

        for (int k = 0; k < 32; k++)
        {
            bands[k].Color.A.ShouldBe((byte)Math.Round(255.0 * (k + 0.5) / 32.0, MidpointRounding.AwayFromZero));
            (bands[k].Color.Value & 0xFFFF_FF00u).ShouldBe(0x4472C400u, "the colour itself does not move");
        }
    }

    [Fact]
    public void A_rectangle_target_is_the_trivial_case_FS_01s_cell_gradients_will_call()
    {
        // FS-01 §6.5's M4 construction over a cell: the cell rectangle is both the rectangle the
        // gradient is laid over and the one polygon it fills. Linear bands are then rectangles of
        // four corners each, and concentric ones rectangles less rectangles — no curve, no clip
        // residue, and the cell exactly covered either way.
        var cell = new IrRect(10.0, 20.0, 64.0, 15.0);
        ImmutableArray<ImmutableArray<(double X, double Y)>> target =
            [[(10.0, 20.0), (74.0, 20.0), (74.0, 35.0), (10.0, 35.0)]];

        ImmutableArray<GradientBand> linear = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Linear(0.0, Scaled: false)),
            cell,
            target,
            GradientBands.MaxCount);

        foreach (GradientBand band in linear)
        {
            band.Polygons.ShouldHaveSingleItem().Length.ShouldBe(4, "a strip of a rectangle is a rectangle");
            PolygonClip.SignedArea(band.Polygons[0]).ShouldBe(64.0 * 15.0 / 32.0, Tolerance);
        }

        // A cell's @left/@top/@right/@bottom are positions; as insets, @right and @bottom become
        // 1 − right and 1 − bottom (GradientBandLayout.Concentric's own documentation).
        ImmutableArray<GradientBand> path = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Concentric(new GradientInsets(0.2, 0.2, 1.0 - 0.8, 1.0 - 0.8))),
            cell,
            target,
            GradientBands.MaxCount);

        Extent(path[0]).ShouldBe((10.0 + 12.8, 20.0 + 3.0, 10.0 + 51.2, 20.0 + 12.0), Tolerant);
        path.SelectMany(static band => band.Polygons)
            .Sum(static polygon => PolygonClip.SignedArea(polygon))
            .ShouldBe(64.0 * 15.0, 1e-9);
    }

    [Fact]
    public void Two_runs_over_the_same_input_are_bit_for_bit_identical()
    {
        // FS-00 §3 R4: a stated count, stated arithmetic and DegreeTrig for the angle — no search,
        // nothing a second run could take differently.
        string first = Spell(Run());
        string second = Spell(Run());

        second.ShouldBe(first);

        static ImmutableArray<GradientBand> Run() => GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Linear(1234567, Scaled: true)),
            Box,
            Outline("star5"),
            GradientBands.MaxCount);
    }

    [Fact]
    public void One_band_is_the_whole_target_at_the_midpoint_which_is_FS_01s_M1_solid()
    {
        // GradientFills.MidpointSolid is the single-band case of the same arithmetic: the bands at
        // count 1 are the target itself in the colour at 0.5, for either layout.
        ImmutableArray<GradientBandStop> stops =
            [new GradientBandStop(0.0, new Rgba(0xFFFFFFFFu)), new GradientBandStop(1.0, new Rgba(0x4472C4FFu))];
        Rgba midpoint = GradientFills.MidpointSolid([new GradientStop(0.0, Rgba.White), new GradientStop(1.0, new Rgba(0x4472C4FFu))])!.Value;

        foreach (GradientBandLayout layout in (GradientBandLayout[])
            [new GradientBandLayout.Linear(5400000, Scaled: false), new GradientBandLayout.Concentric(default)])
        {
            GradientBand only = GradientBands.Band(new BandedGradient(stops, layout), Box, Outline("rect"), 1)
                .ShouldHaveSingleItem();

            only.Color.ShouldBe(midpoint);
            PolygonClip.SignedArea(only.Polygons.ShouldHaveSingleItem()).ShouldBe(5000.0, Tolerance);
        }
    }

    [Fact]
    public void Colour_follows_the_stops_in_position_order_whatever_order_they_were_given_in()
    {
        // FS-01 OPEN-29 (g): ascending position, ties in the order given, the upper stop the first at
        // or above the position — so a stop written out of order still sits where it says, two stops
        // at one position are a hard edge, and a position past the last stop is that stop's colour.
        // Every position below is a binary fraction, so each fraction the interpolation takes is
        // exactly 1 or ½ and every channel lands on the value written beside it — 127.5 rounding
        // away from zero to 128 — rather than an ulp either side of it.
        ImmutableArray<GradientBandStop> stops =
        [
            new GradientBandStop(0.75, new Rgba(0x0000FFFFu)),
            new GradientBandStop(0.25, new Rgba(0xFF0000FFu)),
            new GradientBandStop(0.5, new Rgba(0x00FF00FFu)),
            new GradientBandStop(0.5, new Rgba(0x000000FFu)),
        ];

        GradientBands.ColourAt(stops, 0.125).ShouldBe(new Rgba(0xFF0000FFu), "before the first stop");
        GradientBands.ColourAt(stops, 0.5).ShouldBe(new Rgba(0x00FF00FFu), "the first stop at 0.5 is the answer outright");
        GradientBands.ColourAt(stops, 0.625).ShouldBe(Rgba.FromRgb(0, 0, 128), "past the hard edge, from the second stop at 0.5");
        GradientBands.ColourAt(stops, 0.875).ShouldBe(new Rgba(0x0000FFFFu), "past the last stop");
        GradientBands.ColourAt(stops, 0.375).ShouldBe(Rgba.FromRgb(128, 128, 0), "halfway from red to green");
    }

    [Fact]
    public void What_the_helper_is_asked_for_outside_its_contract_is_refused()
    {
        BandedGradient gradient = new(BlackToWhite, new GradientBandLayout.Linear(0.0, Scaled: false));

        Should.Throw<ArgumentOutOfRangeException>(() => GradientBands.Band(gradient, Box, Outline("rect"), 0));
        Should.Throw<ArgumentOutOfRangeException>(() => GradientBands.Band(gradient, Box, Outline("rect"), 33));
        Should.Throw<ArgumentOutOfRangeException>(() => GradientBands.Band(
            gradient, new IrRect(0.0, 0.0, -1.0, 1.0), Outline("rect"), 32));
        Should.Throw<ArgumentException>(() => GradientBands.Band(
            gradient with { Stops = [] }, Box, Outline("rect"), 32));
        Should.Throw<ArgumentOutOfRangeException>(() => GradientBands.ColourAt(
            [new GradientBandStop(1.5, Rgba.Black)], 0.5));
    }

    /// <summary>The donut preset's ring thickness at its default adjust, on <see cref="Box"/>.</summary>
    /// <remarks><c>dr = ss × adj / 100000</c> with <c>adj</c> 25000 and <c>ss</c> the shorter side, 50.</remarks>
    private const double DonutRing = 12.5;

    /// <summary>One preset's outline in <see cref="Box"/>, flattened at the stated tolerance.</summary>
    private static ImmutableArray<ImmutableArray<(double X, double Y)>> Outline(string preset)
    {
        ShapeOutline.TryBuildPreset(preset, Box.W, Box.H, null, out ImmutableArray<ShapeSubpath> outline, out _)
            .ShouldBeTrue(preset);

        return BezierFlattening.Flatten(outline);
    }

    /// <summary>Ramanujan's second approximation, far inside the tolerance this is a bound for.</summary>
    private static double EllipsePerimeter(double a, double b)
    {
        double h = (a - b) * (a - b) / ((a + b) * (a + b));
        return Math.PI * (a + b) * (1.0 + (3.0 * h / (10.0 + Math.Sqrt(4.0 - (3.0 * h)))));
    }

    /// <summary>A band's bounding box as (left, top, right, bottom).</summary>
    private static (double Left, double Top, double Right, double Bottom) Extent(GradientBand band)
    {
        (double X, double Y)[] points = [.. band.Polygons.SelectMany(static polygon => polygon)];
        return (points.Min(static p => p.X), points.Min(static p => p.Y), points.Max(static p => p.X), points.Max(static p => p.Y));
    }

    /// <summary>Two extents compared corner by corner, within <see cref="Tolerance"/>.</summary>
    private static IEqualityComparer<(double, double, double, double)> Tolerant { get; } = new Near();

    /// <summary>The index of the band whose polygons hold a point, or −1.</summary>
    private static int Holding(ImmutableArray<GradientBand> bands, double x, double y)
    {
        for (int k = 0; k < bands.Length; k++)
        {
            foreach ((double px, double py) in bands[k].Polygons.SelectMany(static polygon => polygon))
            {
                if (Math.Abs(px - x) < 1e-9 && Math.Abs(py - y) < 1e-9)
                {
                    return k;
                }
            }
        }

        return -1;
    }

    /// <summary>Black to white's colour at band <paramref name="k"/>'s centre.</summary>
    private static Rgba Shade(int k) => GradientBands.ColourAt(BlackToWhite, (k + 0.5) / 32.0);

    private static string Spell(ImmutableArray<GradientBand> bands) => string.Join(
        "|",
        bands.Select(static band => band.Color.Value.ToString("x8", CultureInfo.InvariantCulture) + ":" + string.Join(
            ";",
            band.Polygons.Select(static polygon => string.Join(
                " ",
                polygon.Select(static p =>
                    p.X.ToString("R", CultureInfo.InvariantCulture) + "," + p.Y.ToString("R", CultureInfo.InvariantCulture)))))));

    private sealed class Near : IEqualityComparer<(double, double, double, double)>
    {
        public bool Equals((double, double, double, double) x, (double, double, double, double) y) =>
            Math.Abs(x.Item1 - y.Item1) <= Tolerance && Math.Abs(x.Item2 - y.Item2) <= Tolerance
            && Math.Abs(x.Item3 - y.Item3) <= Tolerance && Math.Abs(x.Item4 - y.Item4) <= Tolerance;

        public int GetHashCode((double, double, double, double) obj) => 0;
    }
}
