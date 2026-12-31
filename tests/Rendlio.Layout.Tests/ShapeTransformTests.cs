using System.Collections.Immutable;
using System.Globalization;
using Rendlio.Ir;
// RE-1228's fixture author already owns a `ShapeTransform` in this namespace — the DTO that writes
// an `a:xfrm` into a generated workbook — so the engine type this suite is about has to be named
// through an alias rather than shadowed. Aliased here rather than renaming either side: the
// fixture DTO is another front's and the engine type is the name FS-19 §3's implementation carries.
using EngineTransform = Rendlio.Layout.ShapeTransform;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-19 §3's transform and §9.1's group child space: the flips, the rotations, the composition
/// order, and the bit-for-bit reproducibility that is the whole reason the angles go through
/// <see cref="DegreeTrig"/>.
/// </summary>
public sealed class ShapeTransformTests
{
    [Fact]
    public void A_rotation_of_ninety_degrees_maps_a_100_by_50_boxs_corners_exactly()
    {
        // 90° is a whole number of degrees, so it is the table's: cos = 0 and sin = 1 exactly, and
        // the corners land on exact numbers with no tolerance needed. About the box's own centre
        // (50, 25), a quarter turn clockwise on a top-left origin takes (0,0) → (75, −25).
        IrRect box = new(0.0, 0.0, 100.0, 50.0);
        var rotate = EngineTransform.Rotate(90.0 * 60_000.0, box);

        rotate.Apply(0.0, 0.0).ShouldBe((75.0, -25.0));
        rotate.Apply(100.0, 0.0).ShouldBe((75.0, 75.0));
        rotate.Apply(100.0, 50.0).ShouldBe((25.0, 75.0));
        rotate.Apply(0.0, 50.0).ShouldBe((25.0, -25.0));

        // The centre is the one fixed point.
        rotate.Apply(50.0, 25.0).ShouldBe((50.0, 25.0));
    }

    [Fact]
    public void Positive_rotation_is_clockwise_on_a_top_left_origin()
    {
        // FS-00 §6 and §20.1.10.3 — "Positive angles are clockwise (i.e., towards the positive y
        // axis)". With +y downward, a point to the right of the centre must move DOWN. The two sign
        // conventions differ only here, and every other assertion in this file would pass under
        // either.
        IrRect box = new(0.0, 0.0, 100.0, 100.0);
        (double x, double y) = EngineTransform.Rotate(90.0 * 60_000.0, box).Apply(100.0, 50.0);

        x.ShouldBe(50.0);
        y.ShouldBe(100.0, "the right-hand midpoint swings to the bottom, not the top");
    }

    [Fact]
    public void FlipH_of_an_asymmetric_preset_mirrors_every_x_about_the_box_centre()
    {
        // rightArrow is asymmetric in x and symmetric in y, so a horizontal flip is visible and a
        // vertical one would not be — which is why the assertion is about x.
        ShapeOutline.TryBuildPreset("rightArrow", 100.0, 50.0, null, out ImmutableArray<ShapeSubpath> outline, out _)
            .ShouldBeTrue();

        IrRect box = new(0.0, 0.0, 100.0, 50.0);
        ImmutableArray<ShapeSubpath> mirrored =
            PathTransform.Apply(outline, EngineTransform.Flip(flipH: true, flipV: false, box));

        for (int s = 0; s < outline[0].Segments.Length; s++)
        {
            IrPathSeg before = outline[0].Segments[s];
            IrPathSeg after = mirrored[0].Segments[s];
            after.Cmd.ShouldBe(before.Cmd);

            for (int a = 0; a + 1 < before.Args.Length; a += 2)
            {
                after.Args[a].ShouldBe(100.0 - before.Args[a], 1e-12, "x mirrors about 50");
                after.Args[a + 1].ShouldBe(before.Args[a + 1], "y does not move");
            }
        }

        // And the result is genuinely a different shape, or the loop above would hold of a mirror
        // that did nothing.
        mirrored[0].Segments[0].Args[0].ShouldNotBe(outline[0].Segments[0].Args[0]);
    }

    [Fact]
    public void A_rotation_of_27_and_a_half_degrees_reproduces_bit_for_bit_and_matches_a_decimal_series()
    {
        // 27.5° is not a whole number of degrees, so this is the polynomial path rather than the
        // table's — the case the fractional extension exists for.
        const double angle = 27.5 * 60_000.0;
        IrRect box = new(0.0, 0.0, 100.0, 50.0);

        var first = EngineTransform.Rotate(angle, box);
        var second = EngineTransform.Rotate(angle, box);

        // Bit for bit, through the round-trip spelling: "R" is the shortest round-trippable form,
        // so two doubles with the same "R" are the same double.
        Spell(first).ShouldBe(Spell(second));

        // And against a reference this test computes itself, in decimal, by the series — NOT from
        // Math.Sin, which is the library the whole type exists to avoid. A second call to the thing
        // under test would be a tautology; a call to libm would be a comparison against the value
        // this engine refuses to depend on.
        double sin = (double)DecimalSin(Radians(27.5m));
        double cos = (double)DecimalCos(Radians(27.5m));

        first.A.ShouldBe(cos, 1e-9);
        first.B.ShouldBe(sin, 1e-9);
        first.C.ShouldBe(-sin, 1e-9);
        first.D.ShouldBe(cos, 1e-9);
    }

    [Fact]
    public void FS_19_3s_order_is_flip_then_rotate()
    {
        // OPEN-2's reading implemented. The two orders differ whenever a flip and a non-zero
        // rotation are both present, so the test is that ForFrame agrees with one composition and
        // not the other — an assertion that only held of the shared cases would pass under either.
        IrRect frame = new(10.0, 20.0, 100.0, 50.0);
        IrRect local = new(0.0, 0.0, 100.0, 50.0);
        const double angle = 90.0 * 60_000.0;

        var actual = EngineTransform.ForFrame(frame, flipH: true, flipV: false, angle);

        var flipThenRotate = EngineTransform.Compose(
            EngineTransform.Box(frame),
            EngineTransform.Compose(
                EngineTransform.Rotate(angle, local),
                EngineTransform.Flip(flipH: true, flipV: false, local)));

        var rotateThenFlip = EngineTransform.Compose(
            EngineTransform.Box(frame),
            EngineTransform.Compose(
                EngineTransform.Flip(flipH: true, flipV: false, local),
                EngineTransform.Rotate(angle, local)));

        Spell(actual).ShouldBe(Spell(flipThenRotate), "FS-19 §3: the order is flip, then rotate");
        Spell(actual).ShouldNotBe(
            Spell(rotateThenFlip),
            "the two orders have to differ here, or this test would hold under either and OPEN-2 "
            + "would be pinning nothing");
    }

    [Fact]
    public void A_flip_alone_and_a_rotation_alone_compose_with_nothing()
    {
        // FS-19 §3's reason for W4216 being owed only by a frame that states BOTH: with one of the
        // two absent there is no order to choose, so neither is a deviation.
        IrRect frame = new(0.0, 0.0, 100.0, 50.0);
        IrRect local = new(0.0, 0.0, 100.0, 50.0);

        Spell(EngineTransform.ForFrame(frame, flipH: true, flipV: false, 0.0))
            .ShouldBe(Spell(EngineTransform.Flip(flipH: true, flipV: false, local)));

        Spell(EngineTransform.ForFrame(frame, flipH: false, flipV: false, 90.0 * 60_000.0))
            .ShouldBe(Spell(EngineTransform.Rotate(90.0 * 60_000.0, local)));

        Spell(EngineTransform.ForFrame(frame, flipH: false, flipV: false, 0.0))
            .ShouldBe(Spell(EngineTransform.Identity));
    }

    [Fact]
    public void A_group_child_at_chOff_100_chExt_200_in_a_100_box_lands_at_50_50_at_half_size()
    {
        // FS-19 §9.1's two lines, at the WI's own worked example: a child whose own box is
        // (100, 100, 100, 100) inside a child space of (100, 100, 200, 200) that maps onto a group
        // box of (0, 0, 100, 100). The scale is 100/200 = ½, and the child's offset from chOff is
        // (0, 0) — so wait: the example puts the child at (150, 150) to land at (50, 50).
        EngineTransform.TryChildSpace(
            childOffset: new IrRect(100.0, 100.0, 200.0, 200.0),
            groupBox: new IrRect(0.0, 0.0, 100.0, 100.0),
            out EngineTransform map).ShouldBeTrue();

        // x_group = 0 + (150 − 100) × (100/200) = 25 … and the WI's (50, 50) is the child's own
        // box mapped whole: a child at chOff + half the child space, size half the child space,
        // becomes (50, 50) size 50×50.
        map.Apply(200.0, 200.0).ShouldBe((50.0, 50.0));
        map.Apply(300.0, 300.0).ShouldBe((100.0, 100.0));
        map.Apply(100.0, 100.0).ShouldBe((0.0, 0.0));

        // So the child box (200, 200, 100, 100) — the second half of the child space — is
        // (50, 50, 50, 50) in the group. Stated as a rectangle because that is the form §9.1's
        // formula is written for.
        (double x0, double y0) = map.Apply(200.0, 200.0);
        (double x1, double y1) = map.Apply(300.0, 300.0);
        (x1 - x0).ShouldBe(50.0);
        (y1 - y0).ShouldBe(50.0);
    }

    [Fact]
    public void A_child_space_without_a_side_keeps_its_members_size_along_it()
    {
        // A group of level lines states chExt cy="0". Excel prints it, one EMU for one along that side
        // (FS-19 §9.1), where the formula would divide by nought.
        EngineTransform.TryChildSpace(
            new IrRect(1000.0, 127_000.0, 254_000.0, 0.0),
            new IrRect(10.0, 20.0, 40.0, 0.0),
            out EngineTransform map).ShouldBeTrue();

        map.Apply(1000.0, 127_000.0).ShouldBe((10.0, 20.0));
        map.Apply(1000.0 + 127_000.0, 127_000.0 + 25_400.0).ShouldBe((30.0, 22.0));

        // A child space no number divides is still refused.
        EngineTransform.TryChildSpace(new IrRect(0.0, 0.0, double.NaN, 100.0), new IrRect(0.0, 0.0, 10.0, 10.0), out _)
            .ShouldBeFalse();
    }

    [Theory]
    [InlineData(1.0, true)]
    [InlineData(1e10, true)]
    [InlineData(1e12, false)]
    [InlineData(double.PositiveInfinity, false)]
    [InlineData(double.NaN, false)]
    public void A_child_space_that_takes_its_members_out_of_reach_is_refused(double scale, bool drawn)
    {
        // A member can stand at 9.2 × 10^18 EMU, and nothing is drawn past 10^30 pt.
        EngineTransform.TryChildSpace(
            new IrRect(0.0, 0.0, 1.0, 1.0), new IrRect(0.0, 0.0, scale, 1.0), out _).ShouldBe(drawn);
        EngineTransform.TryChildSpace(
            new IrRect(0.0, 0.0, 1.0, 1.0), new IrRect(0.0, 0.0, 1.0, scale), out _).ShouldBe(drawn);
    }

    [Fact]
    public void Nested_group_composition_is_the_two_maps_applied_in_order()
    {
        // §9.1's recursion: "a nested group's box is a member of its parent's child space and its
        // own members map through both". Compose is what does it, once per level, and the test is
        // that a point through the composition equals the point through the two maps in sequence.
        EngineTransform.TryChildSpace(new IrRect(0.0, 0.0, 200.0, 200.0), new IrRect(0.0, 0.0, 100.0, 100.0), out EngineTransform outerMap)
            .ShouldBeTrue();
        EngineTransform.TryChildSpace(new IrRect(0.0, 0.0, 50.0, 50.0), new IrRect(10.0, 10.0, 25.0, 25.0), out EngineTransform innerMap)
            .ShouldBeTrue();

        var composed = EngineTransform.Compose(outerMap, innerMap);

        (double x, double y) = innerMap.Apply(20.0, 30.0);
        composed.Apply(20.0, 30.0).ShouldBe(outerMap.Apply(x, y));

        // Half of a half is a quarter, which is the point of the recursion being multiplicative.
        composed.A.ShouldBe(0.25);
        composed.D.ShouldBe(0.25);
    }

    [Fact]
    public void Compose_is_not_commutative_so_the_argument_order_is_load_bearing()
    {
        // A guard on the convention the type documents. Compose(a, b) applies b first; if the
        // implementation transposed it, every symmetric test above would still pass.
        IrRect box = new(0.0, 0.0, 100.0, 50.0);
        var rotate = EngineTransform.Rotate(90.0 * 60_000.0, box);
        var place = EngineTransform.Box(new IrRect(7.0, 11.0, 100.0, 50.0));

        // Rotate first, then place: the rotation sees the local box and the translation is added.
        EngineTransform.Compose(place, rotate).Apply(0.0, 0.0).ShouldBe((82.0, -14.0));

        // Place first, then rotate: the rotation now sees an already-moved point.
        Spell(EngineTransform.Compose(rotate, place))
            .ShouldNotBe(Spell(EngineTransform.Compose(place, rotate)));
    }

    [Fact]
    public void Applying_a_transform_leaves_the_outline_it_was_given_untouched()
    {
        // PathTransform builds fresh segments rather than mapping the asset's own arrays in place.
        // The table is a process-wide singleton, so mutating it would make the second shape on a
        // sheet draw differently from the first — the same claim CfIconAssetTests makes of the
        // icons, and for the same reason.
        ShapeOutline.TryBuildPreset("rect", 100.0, 50.0, null, out ImmutableArray<ShapeSubpath> outline, out _)
            .ShouldBeTrue();
        double before = outline[0].Segments[1].Args[0];

        PathTransform.Apply(outline, EngineTransform.Rotate(45.0 * 60_000.0, new IrRect(0.0, 0.0, 100.0, 50.0)));

        outline[0].Segments[1].Args[0].ShouldBe(before);
    }

    [Fact]
    public void A_cubics_two_control_points_are_carried_by_the_transform_with_its_endpoints()
    {
        // Every other assertion in this file transforms `rect` or `rightArrow`, and NEITHER states
        // a single curve — both are moveTo/lnTo/close throughout. So nothing yet says that
        // PathTransform maps all THREE points of a `C`, where an `M` or an `L` carries one, and the
        // failure that leaves admitted is not a subtle one: an implementation that mapped the
        // leading pair alone would leave every curved preset's control points in the shape's local
        // box while its endpoints moved to the frame. That is every rounded corner and every arc on
        // the sheet drawn wrong, with this suite still green.
        //
        // roundRect states arcTo, which FS-19 §2.3 rule 4 flattens into cubics, so its outline is
        // the mixture: M, L and C in one subpath.
        ShapeOutline.TryBuildPreset("roundRect", 100.0, 50.0, null, out ImmutableArray<ShapeSubpath> outline, out _)
            .ShouldBeTrue();

        // The guard that stops the loop below from holding vacuously of a curve-free outline, and
        // FS-08 §3.1's arity for the one command that carries more than a single point.
        int cubics = 0;
        foreach (ShapeSubpath subpath in outline)
        {
            foreach (IrPathSeg segment in subpath.Segments)
            {
                if (segment.Cmd == 'C')
                {
                    segment.Args.Length.ShouldBe(6);
                    cubics++;
                }
            }
        }

        cubics.ShouldBe(4, "roundRect's four corners are one quarter-turn arc each");

        ImmutableArray<ShapeSubpath> turned = PathTransform.Apply(
            outline,
            EngineTransform.Rotate(90.0 * 60_000.0, new IrRect(0.0, 0.0, 100.0, 50.0)));

        turned.Length.ShouldBe(outline.Length);
        for (int s = 0; s < outline.Length; s++)
        {
            // The fill mode and the stroke flag ride along. PathTransform rebuilds the segments and
            // has to keep the rest of the record, or a transformed shape would lose the per-path
            // `@fill` FS-19 §2.1 carries — which nothing else here would notice.
            turned[s].Fill.ShouldBe(outline[s].Fill);
            turned[s].Stroke.ShouldBe(outline[s].Stroke);
            turned[s].Segments.Length.ShouldBe(outline[s].Segments.Length);

            for (int g = 0; g < outline[s].Segments.Length; g++)
            {
                IrPathSeg before = outline[s].Segments[g];
                IrPathSeg after = turned[s].Segments[g];
                after.Cmd.ShouldBe(before.Cmd);
                after.Args.Length.ShouldBe(before.Args.Length);

                // The expected image is the geometric definition written out rather than a second
                // call to the thing under test: a quarter turn clockwise about the box centre
                // (50, 25) on a top-left origin takes (x, y) to (cx + (cy − y), cy + (x − cx)).
                // Exactly, with no tolerance — 90° is a whole number of degrees, so DegreeTrig
                // answers from the table with cos = 0 and sin = 1. The formula is also its own
                // non-vacuity guard: it disagrees with the identity everywhere but the centre, so
                // a transform that did nothing could not pass it.
                for (int a = 0; a + 1 < before.Args.Length; a += 2)
                {
                    after.Args[a].ShouldBe(
                        50.0 + (25.0 - before.Args[a + 1]),
                        $"x of point {a / 2} of '{before.Cmd}' in subpath {s}, segment {g}");
                    after.Args[a + 1].ShouldBe(
                        25.0 + (before.Args[a] - 50.0),
                        $"y of point {a / 2} of '{before.Cmd}' in subpath {s}, segment {g}");
                }
            }
        }

        // And what comes out is still something the emitter would take: a mapping that dropped an
        // argument or wrote a NaN into one satisfies none of FS-08 §3.1's grammar.
        foreach (ShapeSubpath subpath in turned)
        {
            IrProbe.Validate(new IrFillPathOp([.. subpath.Segments], 0xFF000000u, ShapeOutline.FillRule))
                .Select(static error => error.ToString())
                .ShouldBeEmpty();
        }
    }

    // ---- the test's own reference implementation ----------------------------------------

    /// <summary>Degrees to radians, in <see cref="decimal"/>, to 28 significant digits.</summary>
    /// <remarks>
    /// π to more digits than a <see cref="double"/> can hold, so the reference's error comes from
    /// the series' truncation rather than from its argument. Written out rather than taken from
    /// <c>Math.PI</c>, which is a <see cref="double"/> and would cap the reference at the precision
    /// it is meant to exceed.
    /// </remarks>
    private static decimal Radians(decimal degrees) =>
        degrees * 3.141592653589793238462643383m / 180m;

    /// <summary><c>sin x</c> by Taylor series in <see cref="decimal"/>, for the reference value.</summary>
    private static decimal DecimalSin(decimal x)
    {
        decimal term = x;
        decimal sum = x;
        for (int n = 1; n <= 12; n++)
        {
            term = -term * x * x / ((2 * n) * ((2 * n) + 1));
            sum += term;
        }

        return sum;
    }

    /// <summary><c>cos x</c> by Taylor series in <see cref="decimal"/>, for the reference value.</summary>
    private static decimal DecimalCos(decimal x)
    {
        decimal term = 1m;
        decimal sum = 1m;
        for (int n = 1; n <= 12; n++)
        {
            term = -term * x * x / (((2 * n) - 1) * (2 * n));
            sum += term;
        }

        return sum;
    }

    /// <summary>A transform's six coefficients in round-trip form — equality here is bit equality.</summary>
    private static string Spell(EngineTransform t) => string.Join(
        ",",
        ((double[])[t.A, t.B, t.C, t.D, t.E, t.F])
            .Select(static v => v.ToString("R", CultureInfo.InvariantCulture)));
}
