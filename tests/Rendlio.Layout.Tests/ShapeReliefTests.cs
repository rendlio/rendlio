using Rendlio.Model;
using Rendlio.Ooxml;
using static Rendlio.Layout.Tests.PaintedShape;
using ModelGeometryPath = Rendlio.Model.GeometryPath;
using ModelShapeFill = Rendlio.Model.ShapeFill;
using ModelShapeLine = Rendlio.Model.ShapeLine;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §6.1: what the light of an <c>a:scene3d</c> and the bevel of an <c>a:sp3d</c> leave of a shape, its soft edge, its
/// inner shadow and its reflection. What each rig and each form of a bevel looks like is <c>LAY/shape-relief</c>'s.
/// </summary>
public sealed class ShapeReliefTests
{
    private static readonly ShapeLight FromTheTop = new(LightRig.ThreePoint);
    private static readonly ShapeDepth Bevelled = new(Bevel: new ShapeBevel(127_000, 76_200, BevelPreset.Circle), Solid: true);

    /// <summary>A light without a bevel changes the colour alone: the shape stays a fill and a line.</summary>
    [Fact]
    public void A_light_alone_changes_the_colours()
    {
        ShapePaintOp[] ops = Painted(ShapeEffects.None with { Light = FromTheTop });

        ops.Length.ShouldBe(2);
        uint fill = ops[0].ShouldBeOfType<ShapeFillOp>().Rgba;
        fill.ShouldBe(ops[1].ShouldBeOfType<ShapeStrokeOp>().Style.Rgba);
        fill.ShouldNotBe(0x4472_C4FFu);
        new FaceLighting(FromTheTop, ShapeMaterial.WarmMatte, 0).Level(new Rgba(0x4472_C4FFu)).Value.ShouldBe(fill);

        // White stays white, and black has the light alone that is thrown back as such.
        new FaceLighting(FromTheTop, ShapeMaterial.Matte, 0).Level(Rgba.Black).ShouldBe(Rgba.Black);
    }

    /// <summary>A body without a light is flat: Excel prints an <c>a:sp3d</c> only beside an <c>a:scene3d</c>.</summary>
    [Fact]
    public void A_bevel_without_a_light_shows_nothing() =>
        Painted(ShapeEffects.None with { Depth = Bevelled })[0].ShouldBeOfType<ShapeFillOp>().Rgba.ShouldBe(0x4472_C4FFu);

    /// <summary>
    /// Under a light from the top left the bevel is light above and dark on the right and below, as wide as it states, and
    /// the face inside it has one colour. A light turned half round is light below.
    /// </summary>
    [Fact]
    public void A_bevel_is_light_where_it_faces_the_light()
    {
        ShapePaintOp lit = Painted(ShapeEffects.None with { Light = FromTheTop, Depth = Bevelled }, lined: false).ShouldHaveSingleItem();
        int face = Bright(lit, 60.0, 45.0);
        Bright(lit, 60.0, 31.0).ShouldBe(face, "the bevel is 10 points wide");
        Bright(lit, 60.0, 24.0).ShouldBeGreaterThan(face + 30);
        Bright(lit, 60.0, 68.0).ShouldBeLessThan(face - 30);
        Bright(lit, 108.0, 45.0).ShouldBeLessThan(Bright(lit, 12.0, 45.0));

        ShapePaintOp below = Painted(ShapeEffects.None with { Light = FromTheTop with { Direction = 10_800_000 }, Depth = Bevelled }, lined: false)
            .ShouldHaveSingleItem();
        Bright(below, 60.0, 66.0).ShouldBeGreaterThan(Bright(below, 60.0, 24.0) + 60);
    }

    /// <summary>The slope counts from the outer edge of the line, and the corners of the shape are pointed.</summary>
    [Fact]
    public void A_bevel_begins_at_the_outer_edge_of_the_line()
    {
        ShapePaintOp lit = Painted(ShapeEffects.None with { Light = FromTheTop, Depth = Bevelled }).ShouldHaveSingleItem();

        // A point beyond the box: the line is two wide.
        Pixel(lit, 9.5, 19.5).A.ShouldBe((byte)255);
        Pixel(lit, 8.5, 19.5).A.ShouldBe((byte)0);
        int face = Bright(lit, 60.0, 45.0);
        Bright(lit, 60.0, 29.5).ShouldBeInRange(face - 2, face + 2);
        Bright(lit, 60.0, 25.0).ShouldBeGreaterThan(face + 10);
    }

    /// <summary>A light turns with the shape, and not with a mirror (measured).</summary>
    [Fact]
    public void A_light_turns_with_the_shape_and_not_with_a_mirror()
    {
        ShapeEffects looks = ShapeEffects.None with { Light = FromTheTop, Depth = Bevelled };
        ShapePaintOp upright = Lit(null);

        ShapePaintOp mirrored = Lit(Model.ShapeTransform.Empty with { FlipVertical = true });
        Bright(mirrored, 60.0, 24.0).ShouldBe(Bright(upright, 60.0, 24.0));

        ShapePaintOp turned = Lit(Model.ShapeTransform.Empty with { Rotation = 10_800_000 });
        Math.Abs(Bright(turned, 60.0, 66.0) - Bright(upright, 60.0, 24.0)).ShouldBeLessThan(2);

        ShapePaintOp Lit(Model.ShapeTransform? transform) =>
            Painted(looks, lined: false, content => content with { Transform = transform }).ShouldHaveSingleItem();
    }

    /// <summary>The twelve rigs whose names begin with <c>legacy</c> stay where they are when the shape turns (measured); the others turn.</summary>
    [Fact]
    public void A_legacy_light_does_not_turn_with_the_shape()
    {
        string[] turning =
        [
            .. Enum.GetValues<LightRig>()
                .Where(static rig => Shines(rig, 0) != Shines(rig, 5_400_000) || Shines(rig, 0) != Shines(rig, 10_800_000))
                .Select(static rig => rig.ToString()),
        ];
        turning.ShouldBe(Enum.GetNames<LightRig>().Where(static name => !name.StartsWith("Legacy", StringComparison.Ordinal)));

        ShapeEffects looks = ShapeEffects.None with { Light = new ShapeLight(LightRig.LegacyNormal2), Depth = Bevelled };
        ShapePaintOp upright = Painted(looks, lined: false).ShouldHaveSingleItem();
        ShapePaintOp turned = Painted(
            looks, lined: false, static content => content with { Transform = Model.ShapeTransform.Empty with { Rotation = 10_800_000 } })
            .ShouldHaveSingleItem();
        Math.Abs(Bright(upright, 60.0, 24.0) - Bright(upright, 60.0, 66.0)).ShouldBeGreaterThan(20);
        Math.Abs(Bright(turned, 60.0, 24.0) - Bright(upright, 60.0, 24.0)).ShouldBeLessThan(2);

        static string Shines(LightRig rig, long turn)
        {
            var lighting = new FaceLighting(new ShapeLight(rig), ShapeMaterial.WarmMatte, turn);
            return $"{lighting.At(0x80, 0x80, 0x80, 1.0, 0.0, -1.0)} {lighting.At(0x80, 0x80, 0x80, 1.0, 1.0, 0.0)}";
        }
    }

    /// <summary>
    /// What was painted once stands for another frame only where that one has the same light: two shapes can have one place and
    /// look different, because a light turns with the shape and not with a mirror.
    /// </summary>
    [Fact]
    public void Two_shapes_at_one_place_have_each_its_own_light()
    {
        ShapeEffects looks = ShapeEffects.None with { Light = FromTheTop, Depth = Bevelled };
        Model.ShapeTransform mirrored = Model.ShapeTransform.Empty with { FlipHorizontal = true };
        Model.ShapeTransform turned = Model.ShapeTransform.Empty with { FlipVertical = true, Rotation = 10_800_000 };
        PictureSources workbook = TestPictures.None;

        int first = Above(mirrored, workbook);
        int second = Above(turned, workbook);

        first.ShouldBe(Above(mirrored, TestPictures.None));
        second.ShouldBe(Above(turned, TestPictures.None));
        Math.Abs(first - second).ShouldBeGreaterThan(60);

        int Above(Model.ShapeTransform transform, PictureSources sources) => Bright(
            Painted(looks, lined: false, content => content with { Transform = transform }, sources).ShouldHaveSingleItem(), 60.0, 24.0);
    }

    /// <summary>
    /// As above for the line of a shape without a fill, whose bevel has two edges, beside that of a shape with a fill that no path
    /// shows.
    /// </summary>
    [Fact]
    public void A_line_alone_and_the_line_of_a_body_are_not_taken_for_each_other()
    {
        var hollow = new ShapeGeometry.Custom([], [], null, [Path(PathFillMode.None, closes: true, (0, 0), (100, 0), (100, 100), (0, 100))]);
        ShapeEffects looks = ShapeEffects.None with
        {
            Light = FromTheTop,
            Depth = new ShapeDepth(Bevel: new ShapeBevel(63_500, 63_500, BevelPreset.Circle), Solid: true),
        };
        PictureSources workbook = TestPictures.None;

        string body = Looked(Blue, workbook);
        string alone = Looked(ModelShapeFill.Nothing, workbook);

        body.ShouldBe(Looked(Blue, TestPictures.None));
        alone.ShouldBe(Looked(ModelShapeFill.Nothing, TestPictures.None));
        alone.ShouldNotBe(body);

        string Looked(ModelShapeFill fill, PictureSources sources)
        {
            ShapePaintOp[] lit = Painted(
                looks,
                change: content => content with { Geometry = hollow, Fill = fill, Line = ModelShapeLine.Empty with { Width = 254_000, Fill = Blue } },
                sources: sources);
            return string.Join(" ", Enumerable.Range(11, 18).Select(y => Bright(lit[^1], 60.0, y)));
        }
    }

    /// <summary>
    /// Lines alone are a body of as many parts as they have paths. Each part is asked for the pixels around it alone, and each has
    /// its own bevel where it stands.
    /// </summary>
    [Fact]
    public void Every_path_of_a_line_has_its_bevel()
    {
        ShapePaintOp lit = Lines(3, ResourceLimits.Defaults).ShouldHaveSingleItem();

        foreach (double middle in new[] { 20.0, 45.0, 70.0 })
        {
            int crest = Bright(lit, 60.0, middle);
            Bright(lit, 60.0, middle - 3.5).ShouldBeGreaterThan(crest + 10, $"above the line at {middle}");
            Bright(lit, 60.0, middle + 3.5).ShouldBeLessThan(crest - 10, $"below the line at {middle}");
            Pixel(lit, 60.0, middle + 7.0).A.ShouldBe((byte)0);
        }

        // Two lines that cross: beside the crossing each looks as it does alone, in whichever order they stand in the file.
        ModelGeometryPath falling = Path(PathFillMode.Normal, closes: false, (0, 0), (100, 100));
        ModelGeometryPath rising = Path(PathFillMode.Normal, closes: false, (0, 100), (100, 0));
        int[] alone = Across(Lines(ResourceLimits.Defaults, falling));
        alone.Distinct().Count().ShouldBeGreaterThan(3);
        Across(Lines(ResourceLimits.Defaults, falling, rising)).ShouldBe(alone);
        Across(Lines(ResourceLimits.Defaults, rising, falling)).ShouldBe(alone);

        static int[] Across(ShapePaintOp[] ops) =>
            [.. Enumerable.Range(0, 9).Select(at => Bright(ops.ShouldHaveSingleItem(), 30.0, 26.5 + at))];
    }

    /// <summary>The pixels of those parts are counted before they are looked at: a small file can have a thousand of them.</summary>
    [Fact]
    public void The_parts_of_a_body_count_towards_the_limit_on_edited_pixels()
    {
        ResourceLimits limits = ResourceLimits.Defaults with { MaxEditedPixels = 600_000 };

        Lines(2, limits).ShouldHaveSingleItem();
        Should.Throw<ResourceLimitException>(() => Lines(200, limits)).Kind.ShouldBe(LimitKind.EditedPixels);
    }

    private static ShapePaintOp[] Lines(int count, ResourceLimits limits) => Lines(
        limits,
        [
            .. Enumerable.Range(0, count).Select(at => 100 * at / (count - 1))
                .Select(static down => Path(PathFillMode.Normal, closes: false, (0, down), (100, down))),
        ]);

    /// <summary>Lines of ten points without a fill, lit, with a bevel of three.</summary>
    private static ShapePaintOp[] Lines(ResourceLimits limits, params ModelGeometryPath[] paths) => Painted(
        ShapeEffects.None with
        {
            Light = FromTheTop,
            Depth = new ShapeDepth(Bevel: new ShapeBevel(38_100, 38_100, BevelPreset.Circle), Solid: true),
        },
        change: content => content with
        {
            Geometry = new ShapeGeometry.Custom([], [], null, paths),
            Fill = ModelShapeFill.Nothing,
            Line = ModelShapeLine.Empty with { Width = 127_000, Fill = Blue },
        },
        limits: limits);

    /// <summary>A path with these corners, in hundredths of the frame.</summary>
    private static ModelGeometryPath Path(PathFillMode fill, bool closes, params (int X, int Y)[] corners) => new(
        100,
        100,
        fill,
        Stroke: true,
        ExtrusionOk: true,
        [
            .. corners.Select(static (corner, at) => at == 0
                ? new PathCommand(PathCommandKind.MoveTo, "moveTo", [$"{corner.X}", $"{corner.Y}"])
                : new PathCommand(PathCommandKind.LineTo, "lnTo", [$"{corner.X}", $"{corner.Y}"])),
            .. closes ? new[] { new PathCommand(PathCommandKind.Close, "close", []) } : [],
        ]);

    /// <summary>
    /// A shape that is a body loses its soft edge and its inner shadow: one with a height, or with a bevel on a face, and
    /// a light. Without the one or the other it keeps them.
    /// </summary>
    /// <param name="lit">Whether it has a light.</param>
    /// <param name="solid">Whether it is a body.</param>
    /// <param name="kept">Whether the edge is soft.</param>
    [Theory]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    [InlineData(false, true, true)]
    public void A_body_has_no_soft_edge_and_no_inner_shadow(bool lit, bool solid, bool kept)
    {
        ShapeEffects body = ShapeEffects.None with { Light = lit ? FromTheTop : null, Depth = new ShapeDepth(Solid: solid) };

        ShapePaintOp soft = Painted(body with { SoftEdge = 127_000 }, lined: false).ShouldHaveSingleItem();
        soft.ShouldBeOfType(kept ? typeof(ShapePictureOp) : typeof(ShapeFillOp));

        var black = ShapeColor.Of(Rgba.Black);
        Painted(body with { InnerShadow = new ShapeShadow(black, 0, 101_600, 5_400_000) }, lined: false).Length.ShouldBe(kept ? 2 : 1);
    }

    /// <summary>What a reflection shows is the shape without its light and its bevel (measured).</summary>
    [Fact]
    public void A_reflection_has_no_light()
    {
        ShapePaintOp[] ops = Painted(
            ShapeEffects.None with
            {
                Light = FromTheTop,
                Depth = Bevelled,
                Reflection = new ShapeReflection(
                    0, 100_000, 0, 100_000, 100_000, 0, 0, -100_000, RectangleAlignment.Bottom, RotatesWithShape: true),
            },
            lined: false);

        ops.Length.ShouldBe(2);
        Pixel(ops[0], 60.0, 72.0).ShouldBe(((byte)0x44, (byte)0x72, (byte)0xC4, (byte)0xFF));
        Pixel(ops[0], 60.0, 95.0).ShouldBe(((byte)0x44, (byte)0x72, (byte)0xC4, (byte)0xFF));
        Pixel(ops[1], 60.0, 68.0).ShouldNotBe(Pixel(ops[1], 60.0, 45.0));
    }

    /// <summary>A line without a fill is the body itself: its bevel has two edges, and lies within its width.</summary>
    [Fact]
    public void A_line_alone_has_a_bevel_along_both_its_edges()
    {
        ModelShapeLine thick = ModelShapeLine.Empty with { Width = 254_000, Fill = Blue };
        ShapeEffects looks = ShapeEffects.None with
        {
            Light = FromTheTop,
            Depth = new ShapeDepth(Bevel: new ShapeBevel(63_500, 63_500, BevelPreset.Circle), Solid: true),
        };
        ShapePaintOp lit = Painted(looks, change: content => content with { Fill = ModelShapeFill.Nothing, Line = thick }).ShouldHaveSingleItem();

        // The upper side of the line is 20 wide, from 10 to 30: its crest is at 20, and nothing lies inside the frame.
        int crest = Bright(lit, 60.0, 20.0);
        Bright(lit, 60.0, 13.0).ShouldBeGreaterThan(crest + 30);
        Bright(lit, 60.0, 28.5).ShouldBeLessThan(crest - 30);
        Pixel(lit, 60.0, 45.0).A.ShouldBe((byte)0);
    }

    /// <summary>A path that does not end where it began is a part of the body, but what it encloses is not painted: its line is.</summary>
    /// <param name="sampled">Whether the fill is a pattern, which is laid as pixels, and not one colour.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_open_path_of_a_body_has_no_fill(bool sampled)
    {
        var bent = new ShapeGeometry.Custom(
            [],
            [],
            null,
            [
                new ModelGeometryPath(
                    Width: null,
                    Height: null,
                    PathFillMode.Normal,
                    Stroke: true,
                    ExtrusionOk: true,
                    [
                        new PathCommand(PathCommandKind.MoveTo, "moveTo", ["l", "t"]),
                        new PathCommand(PathCommandKind.LineTo, "lnTo", ["hc", "b"]),
                        new PathCommand(PathCommandKind.LineTo, "lnTo", ["r", "t"]),
                    ]),
            ]);
        ModelShapeFill fill = sampled ? new ModelShapeFill.Pattern("pct50", ShapeColor.Of(Rgba.Black), ShapeColor.Of(Rgba.White)) : Blue;
        ShapeContent Bent(ShapeContent content) => content with { Geometry = bent, Fill = fill };

        ShapePaintOp lit = Painted(ShapeEffects.None with { Light = FromTheTop, Depth = Bevelled }, change: Bent).ShouldHaveSingleItem();
        Pixel(lit, 60.0, 35.0).A.ShouldBe((byte)0);
        Pixel(lit, 35.0, 45.0).A.ShouldBe((byte)255);

        // Under a light alone, without a bevel, it is filled as ever.
        Painted(ShapeEffects.None with { Light = FromTheTop }, change: Bent).Length.ShouldBe(sampled ? 1 : 2);
    }

    /// <summary>The body is what its paths enclose together: where two of them lie on each other is no body, and nothing is drawn.</summary>
    [Fact]
    public void Where_two_paths_of_a_body_lie_on_each_other_is_nothing()
    {
        var two = new ShapeGeometry.Custom([], [], null, [Box(0, 70), Box(40, 100)]);

        ShapePaintOp lit = Painted(
            ShapeEffects.None with { Light = FromTheTop, Depth = new ShapeDepth(Bevel: new ShapeBevel(50_800, 50_800, BevelPreset.Circle), Solid: true) },
            lined: false,
            content => content with { Geometry = two }).ShouldHaveSingleItem();

        Pixel(lit, 30.0, 45.0).A.ShouldBe((byte)255);
        Pixel(lit, 65.0, 45.0).A.ShouldBe((byte)0);
        Pixel(lit, 95.0, 45.0).A.ShouldBe((byte)255);

        static ModelGeometryPath Box(int left, int right) => new(
            100,
            100,
            PathFillMode.Normal,
            Stroke: true,
            ExtrusionOk: true,
            [
                new PathCommand(PathCommandKind.MoveTo, "moveTo", [$"{left}", "0"]),
                new PathCommand(PathCommandKind.LineTo, "lnTo", [$"{right}", "0"]),
                new PathCommand(PathCommandKind.LineTo, "lnTo", [$"{right}", "100"]),
                new PathCommand(PathCommandKind.LineTo, "lnTo", [$"{left}", "100"]),
                new PathCommand(PathCommandKind.Close, "close", []),
            ]);
    }

    /// <summary>How far in a bevel each form still rises, and that none does where it ends.</summary>
    [Fact]
    public void Every_form_of_a_bevel_has_a_slope()
    {
        foreach (BevelPreset form in Enum.GetValues<BevelPreset>())
        {
            double[] slopes = [.. Enumerable.Range(0, 101).Select(at => BevelProfiles.SlopeAt(form, at / 100.0))];
            slopes.ShouldAllBe(static slope => double.IsFinite(slope));
            slopes.Max(Math.Abs).ShouldBeGreaterThan(0.2, form.ToString());
        }

        // A quarter of a circle is steep at the edge and level at its top.
        BevelProfiles.SlopeAt(BevelPreset.Circle, 0.5).ShouldBe(0.5 / Math.Sqrt(0.75), 1e-9);
        BevelProfiles.SlopeAt(BevelPreset.Circle, 1.0).ShouldBe(0.0, 1e-9);
        BevelProfiles.SlopeAt(BevelPreset.Circle, 0.0).ShouldBeGreaterThan(100.0);
    }

    /// <summary>Every light rig of the standard is in the table, and no two of them light a slope alike.</summary>
    [Fact]
    public void Every_rig_lights_a_slope_in_its_own_way()
    {
        LightRig[] rigs = Enum.GetValues<LightRig>();
        rigs.Length.ShouldBe(27);

        rigs.Select(static rig => string.Join(
                " ",
                new (double Right, double Down)[] { (0.0, 0.0), (0.0, -1.0), (1.0, 0.0), (-1.0, 1.0) }.Select(slope =>
                    new FaceLighting(new ShapeLight(rig), ShapeMaterial.WarmMatte, 0).At(0x80, 0x80, 0x80, 1.0, slope.Right, slope.Down))))
            .Distinct()
            .Count()
            .ShouldBeGreaterThan(24);
    }

    /// <summary>How far each pixel lies inside a body, and which way out is, with the edges meeting on the line between two sides.</summary>
    [Fact]
    public void A_pixel_knows_its_nearest_edge()
    {
        using var governor = new ResourceGovernor(ResourceLimits.Defaults, CancellationToken.None);
        var grid = new InkGrid(0.0, 0.0, 2.0, 80, 60);
        BodyEdge body = new([(5.0, 5.0), (35.0, 5.0), (35.0, 25.0), (5.0, 25.0)], Closes: true, Beyond: 1.0);
        EdgeDistances distances = EdgeDistances.Of([body], grid, governor).ShouldNotBeNull();

        // Two points below the upper side and half a pixel, and the line stands out a point more.
        (double distance, double outX, double outY) = distances.At(40, 14);
        distance.ShouldBe(3.25, 0.001);
        (outX, outY).ShouldBe((0.0, -1.0));

        // Nearer to the right side than to the upper one, and the other way round a pixel on.
        distances.At(67, 20).OutX.ShouldBe(1.0);
        distances.At(60, 12).OutY.ShouldBe(-1.0);

        // Outside it the distance is negative, and out is still away.
        (distance, outX, _) = distances.At(74, 30);
        distance.ShouldBe(1.0 - 2.25, 0.001);
        outX.ShouldBe(1.0);

        EdgeDistances.Of([new BodyEdge([(5.0, 5.0)], Closes: true, Beyond: 0.0)], grid, governor).ShouldBeNull();
    }

    private static int Bright(ShapePaintOp op, double x, double y)
    {
        (byte r, byte g, byte b, _) = Pixel(op, x, y);
        return (r + g + b) / 3;
    }
}
