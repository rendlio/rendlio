using System.Collections.Immutable;
using System.Globalization;
using Rendlio.Ir;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <see cref="GradientBands"/>, FS-19 §4's banding helper: how many bands, what colour each is, which
/// way they run — read off ECMA-376 Part 1 §20.1.8.41's own definition of <c>@ang</c> rather than off
/// intuition — that they partition the outline, what each is painted over so that no edge between two
/// of them shows the page, that the focus band is the <c>a:fillToRect</c>, and the rectangle-target
/// case FS-01 §6.5's M4 cell gradients will call it with.
/// </summary>
public sealed class GradientBandsTests
{
    /// <summary>How many bands these tests ask for; a shape's front asks for <see cref="GradientBands.ShapeCount"/>.</summary>
    private const int Count = 32;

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
        // The helper always cuts the colour band into the count asked for, and over a rectangle that spans its own gradient rectangle
        // every one of them reaches the outline whatever the angle.
        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Linear(angle, Scaled: false)),
            Box,
            Outline("rect"),
            Count);

        bands.Length.ShouldBe(32);
        bands.Count(static band => !band.IsEmpty).ShouldBe(32);
    }

    [Fact]
    public void A_band_takes_the_straight_line_between_its_stops_at_its_centre()
    {
        // FS-01 §6.5's "per-channel sRGB interpolation between stops", at each band's centre, with
        // OPEN-29 (j)'s rounding: three stops on one line are 255 · (k + 0.5) / n.
        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(
                [.. BlackToWhite, new GradientBandStop(0.8, Rgba.FromRgb(204, 204, 204))],
                new GradientBandLayout.Linear(0.0, Scaled: false)),
            Box,
            Outline("rect"),
            Count);

        for (int k = 0; k < bands.Length; k++)
        {
            double exact = 255.0 * (k + 0.5) / 32.0;
            ((double)bands[k].Color.R).ShouldBe(exact, 0.5 + 1e-9, $"band {k}");
            bands[k].Color.ShouldBe(Rgba.FromRgb(bands[k].Color.R, bands[k].Color.R, bands[k].Color.R), $"band {k}");
        }
    }

    /// <summary>
    /// FS-19 §4: two opaque stops at the two ends are a gradient of their own in Excel — a bell in light, so
    /// the first colour leaves slowly and the last arrives slowly. A third stop or an alpha makes it straight
    /// lines again.
    /// </summary>
    [Fact]
    public void Two_opaque_stops_at_the_two_ends_are_a_bell_and_everything_else_straight_lines()
    {
        GradientBandStop red = new(0.0, Rgba.FromRgb(0xFF_0000u));
        GradientBandStop blue = new(1.0, Rgba.FromRgb(0x00_00FFu));

        foreach (double at in (double[])[0.1, 0.25, 0.5, 0.9])
        {
            GradientBands.ColourAt([red, blue], at).ShouldBe(DrawingMlColorTransforms.Bell(red.Color, blue.Color, at));
        }

        GradientBands.ColourAt([red, blue], 0.5).ShouldBe(Rgba.FromRgb(0xBA, 0, 0xBA));
        GradientBands.ColourAt([red, blue with { Position = 0.875 }, blue], 0.4375).ShouldBe(Rgba.FromRgb(128, 0, 128));
        GradientBands.ColourAt([red with { Color = new Rgba(0xFF00_00FEu) }, blue], 0.5).ToString()
            .ShouldBe(new Rgba(0x8000_80FFu).ToString());
    }

    /// <summary>
    /// FS-19 §4: three opaque stops of which the last has the first one's colour. From side to side the other colour
    /// stands in the middle wherever its stop is, with a bell on either side; in rectangles it stands where its stop
    /// is, and the two are mixed as light; in circles all is straight.
    /// </summary>
    [Theory]
    [InlineData(0.1)]
    [InlineData(0.5)]
    [InlineData(0.68)]
    public void There_and_back_again_is_a_gradient_of_its_own(double middle)
    {
        var red = Rgba.FromRgb(0xC0_0000u);
        var gold = Rgba.FromRgb(0xF0_E040u);
        GradientBandStop[] stops = [new(0.0, red), new(middle, gold), new(1.0, red)];

        Colours(new GradientBandLayout.Linear(0.0, Scaled: false), stops).ShouldBe(
            Enumerable.Range(0, 64).Select(static band => (band + 0.5) / 64.0).Select(at =>
                DrawingMlColorTransforms.Bell(red, gold, at < 0.5 ? 2.0 * at : 2.0 - (2.0 * at))));

        // The point itself is the first band.
        Colours(new GradientBandLayout.Concentric(new GradientInsets(0.5, 0.5, 0.5, 0.5)), stops).ShouldBe(
            Enumerable.Range(0, 64).Select(static band => Math.Max(0.0, (band - 0.5) / 63.0)).Select(at =>
                DrawingMlColorTransforms.MixedAsLight(red, gold, at < middle ? at / middle : (1.0 - at) / (1.0 - middle))));

        Rgba[] straight = Colours(new GradientBandLayout.Linear(0.0, Scaled: false), stops, straight: true);
        Colours(new GradientBandLayout.Circular(), stops).ShouldBe(straight);
        straight.ShouldNotBe(Colours(new GradientBandLayout.Linear(0.0, Scaled: false), stops));
    }

    /// <summary>With the middle stop at an end nothing is left of the way there, or of the way back: one bell, also in circles.</summary>
    [Fact]
    public void Back_alone_is_a_bell()
    {
        var red = Rgba.FromRgb(0xC0_0000u);
        var gold = Rgba.FromRgb(0xF0_E040u);

        foreach (GradientBandLayout layout in (GradientBandLayout[])
            [
                new GradientBandLayout.Linear(0.0, Scaled: false), new GradientBandLayout.Circular(),
                new GradientBandLayout.Concentric(new GradientInsets(0.5, 0.5, 0.5, 0.5)),
            ])
        {
            Colours(layout, [new(0.0, red), new(0.0, gold), new(1.0, red)]).ShouldBe(Colours(layout, [new(0.0, gold), new(1.0, red)]));
            Colours(layout, [new(0.0, red), new(1.0, gold), new(1.0, red)]).ShouldBe(Colours(layout, [new(0.0, red), new(1.0, gold)]));
        }
    }

    /// <summary>What lies beside those three stops is straight lines, in Excel as here.</summary>
    /// <param name="stops">Position and colour, one after the other.</param>
    [Theory]
    [InlineData("0 C00000FF 0.5 F0E040FF 1 C10000FF")] // the last colour is one level off
    [InlineData("0 C0000080 0.5 F0E040FF 1 C0000080")] // something shows through
    [InlineData("0 C00000FF 0.5 F0E04080 1 C00000FF")]
    [InlineData("0 C00000FF 0.4 F0E040FF 0.6 F0E040FF 1 C00000FF")]
    [InlineData("0 C00000FF 0.25 F0E040FF 0.5 0020C0FF 0.75 F0E040FF 1 C00000FF")]
    [InlineData("0.1 C00000FF 0.5 F0E040FF 0.9 C00000FF")]
    [InlineData("0 C00000FF 0 F0E040FF 0 F0E040FF 1 C00000FF")]
    [InlineData("0 C00000FF 0 C00000FF 1 F0E040FF")]
    public void Other_stops_are_straight_lines(string stops)
    {
        GradientBandStop[] held =
        [
            .. stops.Split(' ').Chunk(2).Select(static stop => new GradientBandStop(
                double.Parse(stop[0], CultureInfo.InvariantCulture),
                new Rgba(uint.Parse(stop[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture)))),
        ];

        foreach (GradientBandLayout layout in (GradientBandLayout[])
            [new GradientBandLayout.Linear(0.0, Scaled: false), new GradientBandLayout.Concentric(new GradientInsets(0.5, 0.5, 0.5, 0.5))])
        {
            Colours(layout, held).ShouldBe(Colours(layout, held, straight: true));
        }
    }

    private static Rgba[] Colours(GradientBandLayout layout, GradientBandStop[] stops, bool straight = false) =>
        [.. GradientBands.Band(new BandedGradient([.. stops], layout, straight), Box, Outline("rect"), 64).Select(static band => band.Color)];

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
            Count);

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
            Count);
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
            Count);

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
    public void Scaled_45_degrees_keeps_the_other_diagonal_in_one_colour()
    {
        // OPEN-39 (a), read out of Excel's PDF: @scaled stretches the whole field with the box, so at 45° the
        // line of constant colour is parallel to the box's own diagonal and x/w + y/h is what is constant
        // along a boundary. The two corners off the gradient's own diagonal lie on one line, the middle one.
        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Linear(2700000, Scaled: true)),
            Box,
            Outline("rect"),
            Count);

        double step = 2.0 / 32.0;
        for (int k = 0; k < 32; k++)
        {
            foreach ((double x, double y) in bands[k].Polygons.SelectMany(static polygon => polygon))
            {
                ((x / 100.0) + (y / 50.0)).ShouldBeInRange((k * step) - 1e-9, ((k + 1) * step) + 1e-9, $"band {k}");
            }
        }

        Holding(bands, 100.0, 0.0).ShouldBe(Holding(bands, 0.0, 50.0));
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
                Count)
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
                Count)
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
            Count);

        GradientBand middle = bands[16];
        middle.Polygons.Length.ShouldBeGreaterThanOrEqualTo(2, "the ring's piece and the hole's");

        PolygonClipTests.Winding(middle.Polygons, 50.5, 25.0).ShouldBe(0, "the hole's centre");
        PolygonClipTests.Winding(middle.Polygons, 50.5, 2.0).ShouldNotBe(0, "the ring above the hole");

        // And what the band is painted over — it and the next band — is hollowed the same way.
        PolygonClipTests.Winding(middle.Painted, 53.5, 25.0).ShouldBe(0, "the hole, inside the next band");
        PolygonClipTests.Winding(middle.Painted, 53.5, 2.0).ShouldNotBe(0, "the ring, inside the next band");
    }

    [Fact]
    public void Each_band_is_painted_over_the_next_one_too_which_then_covers_the_overlap()
    {
        // GradientBands' remarks: two abutting antialiased fills show the page wherever the edge they
        // share falls inside a pixel, so a band is painted over its own strip and the next one's, and
        // the next band, painted after it, lands on ink. At 90° over the box each band is painted from
        // its own top two strips down — the last band over its own strip, there being nothing after
        // it — while the strip each band shows on, once all are painted, is still its own.
        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Linear(5400000, Scaled: false)),
            Box,
            Outline("rect"),
            Count);

        const double strip = 50.0 / 32.0;
        for (int k = 0; k < 32; k++)
        {
            Extent(bands[k].Painted).ShouldBe((0.0, k * strip, 100.0, Math.Min(k + 2, 32) * strip), Tolerant, $"band {k}");
            Extent(bands[k].Polygons).ShouldBe((0.0, k * strip, 100.0, (k + 1) * strip), Tolerant, $"band {k}");
        }

        Points(bands[31].Painted).ShouldBe(Points(bands[31].Polygons), "nothing comes after the last band to cover it");
    }

    [Fact]
    public void A_ring_is_painted_out_over_the_next_ring_too_and_the_outermost_over_itself_alone()
    {
        // The concentric layout paints outward, focus first, so a band reaches over the ring outside
        // it: the focus out to ring 1's outer edge and ring j out to ring j + 1's — the rectangle
        // (j + 1)/31 of the way from the focus to the box — and each band's area is its own and the
        // next one's. The outermost ring has nothing outside it to reach over.
        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Concentric(new GradientInsets(0.25, 0.2, 0.25, 0.4))),
            Box,
            Outline("rect"),
            Count);

        for (int j = 0; j < 31; j++)
        {
            Extent(bands[j].Painted).ShouldBe(Toward((j + 1) / 31.0), Tolerant, $"band {j}");
            Area(bands[j].Painted).ShouldBe(Area(bands[j].Polygons) + Area(bands[j + 1].Polygons), 1e-9, $"band {j}");
        }

        Points(bands[31].Painted).ShouldBe(Points(bands[31].Polygons));

        // The focus is (25, 10)–(75, 30) in the 100 × 50 box; each side travels to the box's own.
        static (double, double, double, double) Toward(double t) =>
            (25.0 * (1.0 - t), 10.0 * (1.0 - t), 75.0 + (25.0 * t), 30.0 + (20.0 * t));
    }

    [Fact]
    public void A_band_is_not_painted_under_a_translucent_one_because_it_would_show_through()
    {
        // Black to white over the first half, opaque, then white fading out: bands 0–15 are opaque
        // and 16–31 translucent. A band followed by an opaque band is painted over it, which hides
        // it; one followed by a translucent band stops at its own edge — 15 at 16, and every
        // translucent band at the next — because the later band would let it show through.
        ImmutableArray<GradientBandStop> fading =
        [
            new GradientBandStop(0.0, Rgba.Black),
            new GradientBandStop(0.5, Rgba.White),
            new GradientBandStop(1.0, new Rgba(0xFFFFFF00u)),
        ];

        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(fading, new GradientBandLayout.Linear(5400000, Scaled: false)),
            Box,
            Outline("rect"),
            Count);

        const double strip = 50.0 / 32.0;
        for (int k = 0; k < 32; k++)
        {
            bool beforeOpaque = k + 1 < 32 && bands[k + 1].Color.A == byte.MaxValue;
            beforeOpaque.ShouldBe(k < 15, $"band {k + 1}'s alpha");

            Extent(bands[k].Painted).ShouldBe(
                (0.0, k * strip, 100.0, (k + (beforeOpaque ? 2 : 1)) * strip),
                Tolerant,
                $"band {k}");
        }
    }

    [Fact]
    public void A_band_that_shows_nowhere_is_painted_nowhere()
    {
        // At 30° a 100 × 50 donut reaches bands 3–28 of its box (ShapeFrameGradientTests'
        // A_page_of_bands_passes_IrValidator). Band 2 shows nowhere, so it is painted nowhere —
        // although the band after it has ink to be painted over — and bands 29–31 lie past the donut.
        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Linear(1800000, Scaled: false)),
            Box,
            Outline("donut"),
            Count);

        bands[2].IsEmpty.ShouldBeTrue("band 2 shows nowhere");
        bands[3].IsEmpty.ShouldBeFalse("band 3 does");
        for (int k = 0; k < 32; k++)
        {
            bands[k].Painted.IsDefaultOrEmpty.ShouldBe(bands[k].IsEmpty, $"band {k}");
        }

        bands.Count(static band => !band.Painted.IsDefaultOrEmpty).ShouldBe(26);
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
            Count);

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
    public void Each_ring_is_coloured_at_its_own_centre_and_reaches_out_to_the_focus_moved_edge_by_edge_toward_the_box()
    {
        // FS-19 §4: the 31 rings lie "between rectangles interpolated edge by edge from the focus out
        // to the box", and each band is "the stops interpolated at its centre". So ring j spans
        // positions (j − 1)/31 to j/31 and takes the colour at (j − 0.5)/31, and its outer edge is
        // the focus with each of its four sides moved j/31 of the way to the box's — which for this
        // off-centre focus is not a scaling about any one point.
        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Concentric(new GradientInsets(0.25, 0.2, 0.25, 0.4))),
            Box,
            Outline("rect"),
            Count);

        for (int j = 1; j < 32; j++)
        {
            (double Left, double Top, double Right, double Bottom) outer = Toward(j / 31.0);
            (double Left, double Top, double Right, double Bottom) inner = Toward((j - 1) / 31.0);

            Extent(bands[j]).ShouldBe(outer, Tolerant, $"ring {j}");
            bands[j].Color.ShouldBe(GradientBands.ColourAt(BlackToWhite, (j - 0.5) / 31.0), $"ring {j}");
            bands[j].Polygons.Sum(static polygon => PolygonClip.SignedArea(polygon))
                .ShouldBe(Area(outer) - Area(inner), 1e-9, $"ring {j}");
        }

        // The focus is (25, 10)–(75, 30) in the 100 × 50 box; each side travels to the box's own.
        static (double, double, double, double) Toward(double t) =>
            (25.0 * (1.0 - t), 10.0 * (1.0 - t), 75.0 + (25.0 * t), 30.0 + (20.0 * t));

        static double Area((double Left, double Top, double Right, double Bottom) box) =>
            (box.Right - box.Left) * (box.Bottom - box.Top);
    }

    [Fact]
    public void Ink_past_the_rectangle_takes_the_outermost_rings_colour()
    {
        // OPEN-39 (f) for the concentric layout: "the outermost ring" is unbounded, so a target that
        // reaches past the rectangle the gradient is laid over — a callout's tail — takes the last
        // band's colour there rather than none, and the bands still sum to the whole target.
        ImmutableArray<ImmutableArray<(double X, double Y)>> wider = [[(-20.0, 0.0), (100.0, 0.0), (100.0, 50.0), (-20.0, 50.0)]];

        ImmutableArray<GradientBand> bands = GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Concentric(new GradientInsets(0.5, 0.5, 0.5, 0.5))),
            Box,
            wider,
            Count);

        Holding(bands, -20.0, 0.0).ShouldBe(31);
        Holding(bands, -20.0, 50.0).ShouldBe(31);
        bands[31].Color.ShouldBe(GradientBands.ColourAt(BlackToWhite, 30.5 / 31.0));
        bands.SelectMany(static band => band.Polygons)
            .Sum(static polygon => PolygonClip.SignedArea(polygon))
            .ShouldBe(120.0 * 50.0, 1e-6);
    }

    [Theory]
    [MemberData(nameof(ShapeOutlineTests.Presets), MemberType = typeof(ShapeOutlineTests))]
    public void Every_tier_1_presets_filled_paths_are_partitioned_by_the_bands_of_both_layouts(string preset)
    {
        // The partition the four-preset test above holds, over the whole of FS-19 §2.2's table and
        // both constructions: per filled path — each banded on its own, as ShapeFramePainter bands
        // it — the clipped bands' signed areas sum to the flattened path's. Self-intersecting runs
        // (the seals), several paths (cloudCallout) and open runs a fill closes (the arcs) are all in
        // the table, and clipping by half-planes keeps every point's winding number, so the sum
        // holds for each.
        ShapeOutline.TryBuildPreset(preset, Box.W, Box.H, null, out ImmutableArray<ShapeSubpath> outline, out _)
            .ShouldBeTrue(preset);

        GradientBandLayout[] layouts =
        [
            new GradientBandLayout.Linear(1800000, Scaled: false),
            new GradientBandLayout.Linear(2700000, Scaled: true),
            new GradientBandLayout.Concentric(new GradientInsets(0.1, 0.3, 0.5, 0.2)),
            new GradientBandLayout.Concentric(new GradientInsets(0.5, 0.5, 0.5, 0.5)),
        ];

        foreach (ShapeSubpath path in outline.Where(static path => path.Fill != GeometryPathFill.None))
        {
            ImmutableArray<ImmutableArray<(double X, double Y)>> runs =
                BezierFlattening.Flatten(path.Segments, BezierFlattening.TolerancePt);
            double whole = runs.Sum(static run => PolygonClip.SignedArea(run));

            foreach (GradientBandLayout layout in layouts)
            {
                double banded = GradientBands.Band(new BandedGradient(BlackToWhite, layout), Box, runs, Count)
                    .SelectMany(static band => band.Polygons)
                    .Sum(static polygon => PolygonClip.SignedArea(polygon));

                banded.ShouldBe(whole, 1e-6 * Math.Max(1.0, Math.Abs(whole)), $"{preset}, {layout}");
            }
        }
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
            Count);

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
            Count);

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
            Count);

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
            Count);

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
            Count);
    }

    [Fact]
    public void One_band_is_the_whole_target_at_the_midpoint()
    {
        // One band is the target itself in the colour at 0.5, for either layout.
        ImmutableArray<GradientBandStop> stops =
            [new GradientBandStop(0.0, new Rgba(0xFFFFFFFFu)), new GradientBandStop(1.0, new Rgba(0x4472C4FFu))];
        Rgba midpoint = GradientBands.ColourAt(stops, 0.5);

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
        Should.Throw<ArgumentOutOfRangeException>(() => GradientBands.Band(gradient, Box, Outline("rect"), GradientBands.MaxCount + 1));
        Should.Throw<ArgumentOutOfRangeException>(() => GradientBands.Band(
            gradient, new IrRect(0.0, 0.0, -1.0, 1.0), Outline("rect"), 32));
        Should.Throw<ArgumentException>(() => GradientBands.Band(
            gradient with { Stops = [] }, Box, Outline("rect"), 32));
        Should.Throw<ArgumentOutOfRangeException>(() => GradientBands.ColourAt(
            [new GradientBandStop(1.5, Rgba.Black)], 0.5));
    }

    [Fact]
    public void The_rest_of_the_refusals_the_helper_documents_hold_too()
    {
        // The arms of Band's and ColourAt's stated exceptions the test above does not reach: a null
        // gradient, a rectangle that is not finite, a stop below the band, a stop position that is
        // not a number — which the [0, 1] test refuses rather than lets through, because no
        // comparison with NaN is true — and ColourAt's own null and out-of-range arguments.
        BandedGradient gradient = new(BlackToWhite, new GradientBandLayout.Linear(0.0, Scaled: false));

        Should.Throw<ArgumentNullException>(() => GradientBands.Band(null!, Box, Outline("rect"), 32));
        Should.Throw<ArgumentOutOfRangeException>(() => GradientBands.Band(
            gradient, new IrRect(double.NaN, 0.0, 100.0, 50.0), Outline("rect"), 32));
        Should.Throw<ArgumentOutOfRangeException>(() => GradientBands.Band(
            gradient, new IrRect(0.0, 0.0, double.PositiveInfinity, 50.0), Outline("rect"), 32));
        Should.Throw<ArgumentOutOfRangeException>(() => GradientBands.Band(
            gradient with { Stops = [new GradientBandStop(-0.25, Rgba.Black), new GradientBandStop(1.0, Rgba.White)] },
            Box,
            Outline("rect"),
            32));
        Should.Throw<ArgumentOutOfRangeException>(() => GradientBands.Band(
            gradient with { Stops = [new GradientBandStop(double.NaN, Rgba.Black), new GradientBandStop(1.0, Rgba.White)] },
            Box,
            Outline("rect"),
            32));
        Should.Throw<ArgumentNullException>(() => GradientBands.ColourAt(null!, 0.5));
        Should.Throw<ArgumentOutOfRangeException>(() => GradientBands.ColourAt(BlackToWhite, -0.01));
        Should.Throw<ArgumentOutOfRangeException>(() => GradientBands.ColourAt(BlackToWhite, 1.01));
    }

    [Fact]
    public void Insets_whose_edges_cross_bound_the_region_between_the_edges_and_one_that_is_not_a_number_bounds_none()
    {
        // GradientInsets.Of's stated reading. Each edge is placed on its own (§20.1.8.31: "Each edge
        // … is defined by a percentage offset from the corresponding edge"), so a left and a right
        // inset of 75 % put the left edge at 75 and the right at 25 of the 100 × 50 box, and the
        // rectangle is the 50 pt between them; the vertical pair crosses the same way. A NaN inset —
        // which an xsd:double cell attribute can spell — places no edge, and the concentric layout
        // then falls back to the box's centre point, which is exactly a 50 % point focus.
        IrRect across = new GradientInsets(0.75, 0.0, 0.75, 0.0).Of(Box).ShouldNotBeNull();
        (across.X, across.Y, across.X + across.W, across.Y + across.H).ShouldBe((25.0, 0.0, 75.0, 50.0), Tolerant);

        IrRect down = new GradientInsets(0.0, 0.9, 0.0, 0.9).Of(Box).ShouldNotBeNull();
        (down.X, down.Y, down.X + down.W, down.Y + down.H).ShouldBe((0.0, 5.0, 100.0, 45.0), Tolerant);

        new GradientInsets(double.NaN, 0.0, 0.0, 0.0).Of(Box).ShouldBeNull();

        // The crossed focus is the first band as it stands.
        Extent(Concentric(new GradientInsets(0.75, 0.0, 0.75, 0.0))[0]).ShouldBe((25.0, 0.0, 75.0, 50.0), Tolerant);

        // And the unplaced focus bands as the centre point does, to the bit.
        Spell(Concentric(new GradientInsets(double.NaN, 0.0, 0.0, 0.0)))
            .ShouldBe(Spell(Concentric(new GradientInsets(0.5, 0.5, 0.5, 0.5))));

        static ImmutableArray<GradientBand> Concentric(GradientInsets focus) => GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Concentric(focus)),
            Box,
            Outline("rect"),
            Count);
    }

    [Fact]
    public void A_straight_gradient_has_no_bell_between_two_stops_at_the_ends()
    {
        BandedGradient straight = new(BlackToWhite, new GradientBandLayout.Linear(0.0, Scaled: false), Straight: true);

        GradientBands.Band(straight, Box, Outline("rect"), 4).Select(static band => (int)band.Color.R)
            .ShouldBe([32, 96, 159, 223]);
        GradientBands.Band(straight with { Straight = false }, Box, Outline("rect"), 4)[0].Color.R.ShouldNotBe((byte)32);
    }

    [Fact]
    public void Circles_lie_round_the_middle_of_the_rectangle_and_reach_its_corners()
    {
        // The rectangle is twice the 100 × 50 box each way and has its middle in the box's top left corner, 111.8 pt
        // from its own ones: the first of two bands is the quarter of a disc of half that, the second the rest.
        ImmutableArray<GradientBand> bands = Circles(new IrRect(-100.0, -50.0, 200.0, 100.0), 2);

        double radius = Math.Sqrt((100.0 * 100.0) + (50.0 * 50.0)) / 2.0;
        double cut = Math.Sqrt((radius * radius) - (50.0 * 50.0));
        double inside = ((50.0 * cut) + (radius * radius * Math.Asin(50.0 / radius))) / 2.0;
        Area(bands[0].Polygons).ShouldBe(inside, 3.0);
        (Area(bands[0].Polygons) + Area(bands[1].Polygons)).ShouldBe(5000.0, 1e-6);
        Extent(bands[0]).Right.ShouldBe(radius, 0.2);

        // Over the box itself the bands are whole rings, which the hole of a ring does not fill.
        ImmutableArray<GradientBand> rings = Circles(Box, 8);
        rings.Sum(static band => Area(band.Polygons)).ShouldBe(5000.0, 1e-6);
        double one = 111.80339887498948 / 2.0 / 8.0;
        Area(rings[1].Polygons).ShouldBe(Math.PI * 3.0 * one * one, 3.0);

        // Over a smaller rectangle the last band is all that lies farther out.
        ImmutableArray<GradientBand> small = Circles(new IrRect(40.0, 20.0, 20.0, 10.0), 4);
        Area(small[3].Polygons).ShouldBe(5000.0 - (Math.PI * 125.0 * 9.0 / 16.0), 3.0);

        static ImmutableArray<GradientBand> Circles(IrRect rectangle, int count) => GradientBands.Band(
            new BandedGradient(BlackToWhite, new GradientBandLayout.Circular()), rectangle, Outline("rect"), count);
    }

    [Fact]
    public void A_gradient_has_as_many_bands_as_its_colours_and_its_place_are_worth()
    {
        // Black to white in straight lines is 255 steps, two of them a band: 128, and 0.24 pt is the narrowest.
        BandedGradient wide = new(BlackToWhite, new GradientBandLayout.Linear(0.0, Scaled: true), Straight: true);
        GradientBands.CountFor(wide, Box).ShouldBe((128, 32));
        GradientBands.CountFor(wide, new IrRect(0, 0, 12, 50)).ShouldBe((50, 16));
        GradientBands.CountFor(wide, new IrRect(0, 0, 0, 0)).ShouldBe((1, 1));

        // Two greys that are twelve apart are never more than a few bands.
        BandedGradient pale = new(
            [new GradientBandStop(0.0, Rgba.FromRgb(200, 200, 200)), new GradientBandStop(1.0, Rgba.FromRgb(212, 212, 212))],
            new GradientBandLayout.Linear(0.0, Scaled: true),
            Straight: true);
        GradientBands.CountFor(pale, Box).Wanted.ShouldBeLessThanOrEqualTo(64);
        GradientBands.CountFor(pale, Box).Enough.ShouldBeLessThanOrEqualTo(16);

        // The way is the diagonal's at 45 degrees, the longest side's from a point inside, the radius of a circle.
        GradientBands.CountFor(
            wide with { Layout = new GradientBandLayout.Linear(45.0 * DegreeTrig.UnitsPerDegree, Scaled: false) },
            new IrRect(0, 0, 6, 6)).Wanted.ShouldBe(36);
        GradientBands.CountFor(
            wide with { Layout = new GradientBandLayout.Concentric(new GradientInsets(0.5, 0.5, 0.5, 0.5)) },
            new IrRect(0, 0, 12, 6)).Wanted.ShouldBe(25);
        GradientBands.CountFor(
            wide with { Layout = new GradientBandLayout.Circular() },
            new IrRect(0, 0, 6, 8)).Wanted.ShouldBe(21);
    }

    /// <summary>
    /// The edges of bands that something shows through are seen, so there are no more of them than it takes: none
    /// narrower than three pixels at 96 dots per inch.
    /// </summary>
    [Fact]
    public void A_gradient_that_is_not_opaque_has_bands_of_three_pixels_and_no_narrower_ones()
    {
        BandedGradient clear = new(
            [new GradientBandStop(0.0, Rgba.Black), new GradientBandStop(1.0, new Rgba(0x00000000u))],
            new GradientBandLayout.Linear(0.0, Scaled: true),
            Straight: true);
        clear.Translucent.ShouldBeTrue();
        (clear with { Stops = BlackToWhite }).Translucent.ShouldBeFalse();
        GradientBands.CountFor(clear, new IrRect(0, 0, 45, 50)).ShouldBe((20, 20));
    }

    [Fact]
    public void Bands_narrower_than_a_pixel_are_painted_over_as_many_as_a_pixel_holds()
    {
        // Ten bands of 0.15 pt: five lie in the 0.75 pt of a pixel at 96 dots per inch, so each is painted over the
        // five after it, and the page shows between none of them.
        BandedGradient gradient = new(BlackToWhite, new GradientBandLayout.Linear(0.0, Scaled: true), Straight: true);
        var narrow = new IrRect(0.0, 0.0, 1.5, 10.0);
        GradientBands.OverFor(gradient, narrow, 10).ShouldBe(5);
        GradientBands.OverFor(gradient, Box, 32).ShouldBe(1);

        ImmutableArray<ImmutableArray<(double X, double Y)>> target = [[(0.0, 0.0), (1.5, 0.0), (1.5, 10.0), (0.0, 10.0)]];
        ImmutableArray<GradientBand> bands = GradientBands.Band(gradient, narrow, target, 10, over: 5);
        Extent(bands[2].Polygons).Right.ShouldBe(0.45, Tolerance);
        Extent(bands[2].Painted).Right.ShouldBe(1.2, Tolerance);
        Extent(bands[8].Painted).Right.ShouldBe(1.5, Tolerance);

        // A side the focus touches has no way and no bands, so it does not count.
        GradientBands.OverFor(
            gradient with { Layout = new GradientBandLayout.Concentric(new GradientInsets(0.0, 0.0, 1.0, 1.0)) }, Box, 32).ShouldBe(1);
        GradientBands.OverFor(
            gradient with { Layout = new GradientBandLayout.Concentric(new GradientInsets(0.01, 0.0, 0.99, 1.0)) }, Box, 32).ShouldBe(24);
        Should.Throw<ArgumentOutOfRangeException>(() => GradientBands.Band(gradient, Box, target, 10, over: 0));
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
    private static (double Left, double Top, double Right, double Bottom) Extent(GradientBand band) => Extent(band.Polygons);

    /// <summary>Some polygons' bounding box as (left, top, right, bottom).</summary>
    private static (double Left, double Top, double Right, double Bottom) Extent(
        ImmutableArray<ImmutableArray<(double X, double Y)>> polygons)
    {
        (double X, double Y)[] points = Points(polygons);
        return (points.Min(static p => p.X), points.Min(static p => p.Y), points.Max(static p => p.X), points.Max(static p => p.Y));
    }

    /// <summary>Some polygons' summed signed area.</summary>
    private static double Area(ImmutableArray<ImmutableArray<(double X, double Y)>> polygons) =>
        polygons.Sum(static polygon => PolygonClip.SignedArea(polygon));

    /// <summary>Every vertex of some polygons, in order.</summary>
    private static (double X, double Y)[] Points(ImmutableArray<ImmutableArray<(double X, double Y)>> polygons) =>
        [.. polygons.SelectMany(static polygon => polygon)];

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
        bands.Select(static band => band.Color.Value.ToString("x8", CultureInfo.InvariantCulture)
            + ":" + Spell(band.Polygons) + ":" + Spell(band.Painted)));

    private static string Spell(ImmutableArray<ImmutableArray<(double X, double Y)>> polygons) => string.Join(
        ";",
        polygons.Select(static polygon => string.Join(
            " ",
            polygon.Select(static p =>
                p.X.ToString("R", CultureInfo.InvariantCulture) + "," + p.Y.ToString("R", CultureInfo.InvariantCulture)))));

    private sealed class Near : IEqualityComparer<(double, double, double, double)>
    {
        public bool Equals((double, double, double, double) x, (double, double, double, double) y) =>
            Math.Abs(x.Item1 - y.Item1) <= Tolerance && Math.Abs(x.Item2 - y.Item2) <= Tolerance
            && Math.Abs(x.Item3 - y.Item3) <= Tolerance && Math.Abs(x.Item4 - y.Item4) <= Tolerance;

        public int GetHashCode((double, double, double, double) obj) => 0;
    }
}
