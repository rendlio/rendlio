using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.6 steps 2 and 3 as <see cref="RotatedBlock"/> implements them: the bounding box, the
/// corner extrema, the transform, and the signed-angle mapping the whole section rests on.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two arithmetics held together.</b> §8.6 states <c>w′</c> and <c>h′</c> as formulas (step 2)
/// and the placement as a walk over the rotated corners (step 3). <see cref="RotatedBlock"/> does
/// both, separately, because the FS says both — so "the corners really do span <c>w′</c> by
/// <c>h′</c>" is a claim about the section that these tests make at every angle in the domain. A
/// single implementation deriving one from the other could not be wrong in a way anything noticed.
/// </para>
/// <para>
/// <b>The angles that matter are 90 and 91.</b> They are adjacent <c>@textRotation</c> values and a
/// quarter turn apart in angle, because §8.6 maps 1–90 to <c>+v</c> and 91–180 to <c>−(v − 90)</c>.
/// Every plausible mis-reading of that table — one sign, one half applied to the wrong range, the
/// two halves meeting at 180 instead of at 0 — agrees with the FS at 45 and disagrees at one of the
/// four values <see cref="RotationFixtures.AngledRotations"/> lists.
/// </para>
/// </remarks>
public sealed class RotatedBlockTests
{
    /// <summary>A block wider than it is tall — one line of ordinary text, in points.</summary>
    private const double WidePt = 40.0;

    /// <summary>Its height — two 11 pt lines, near enough.</summary>
    private const double TallPt = 27.0;

    /// <summary>Every angle FS-03 §8.6 can produce.</summary>
    public static TheoryData<int> EveryAngle
    {
        get
        {
            var data = new TheoryData<int>();
            for (int degrees = -DegreeTrig.QuarterTurnDegrees; degrees <= DegreeTrig.QuarterTurnDegrees; degrees++)
            {
                data.Add(degrees);
            }

            return data;
        }
    }

    /// <summary>Every <c>@textRotation</c> the attribute admits, angled and not.</summary>
    public static TheoryData<int> EveryTextRotation
    {
        get
        {
            var data = new TheoryData<int>();
            for (int rotation = 0; rotation <= CellAlignment.MaxRotation; rotation++)
            {
                data.Add(rotation);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(EveryTextRotation))]
    public void The_signed_angle_is_FS_03_s_own_table_and_lands_inside_DegreeTrig_s_domain(int rotation)
    {
        // §8.6: "1..90 = counterclockwise degrees; 91..180 = clockwise by (value − 90)", signed as
        // "v ≤ 90 → θ = +v CCW, v ≥ 91 → θ = −(v − 90)". Stated here as the FS words it, against
        // FS-01's mapping, so the two are checked rather than one being read off the other.
        int expected = rotation <= 90 ? rotation : -(rotation - 90);

        CellAlignment alignment = CellAlignment.Default with { TextRotation = rotation };
        alignment.AngleDegrees.ShouldBe(expected, $"@textRotation={rotation}");

        // And every one of them is an angle DegreeTrig will answer for, which is what makes
        // RotatedBlock total over the attribute's own range.
        Should.NotThrow(() => DegreeTrig.Sin(expected));

        // The angled arm is every value but 0 — the stacked 255 has no angle and is not in this set.
        CellContentLayout.AngledRotation(alignment).ShouldBe(rotation == 0 ? null : expected);
    }

    [Fact]
    public void Stacked_text_has_no_angle_and_is_not_this_section_s()
    {
        CellAlignment stacked = CellAlignment.Default with { TextRotation = CellAlignment.StackedRotation };

        stacked.AngleDegrees.ShouldBeNull();
        CellContentLayout.AngledRotation(stacked).ShouldBeNull();
    }

    [Theory]
    [MemberData(nameof(EveryAngle))]
    public void Step_2_s_two_formulas_are_what_the_box_measures(int degrees)
    {
        // The FS text, transcribed here and evaluated against the same cos/sin the code uses, so
        // what is compared is the arithmetic and not the trigonometry.
        double cos = Math.Abs(DegreeTrig.Cos(degrees));
        double sin = Math.Abs(DegreeTrig.Sin(degrees));

        var block = RotatedBlock.Of(WidePt, TallPt, degrees);

        block.WidthPt.ShouldBe((WidePt * cos) + (TallPt * sin), $"w′ at {degrees}°");
        block.HeightPt.ShouldBe((WidePt * sin) + (TallPt * cos), $"h′ at {degrees}°");
    }

    [Theory]
    [MemberData(nameof(EveryAngle))]
    public void Step_3_s_rotated_corners_span_exactly_step_2_s_box(int degrees)
    {
        // The claim the two steps make together. The block is placed at an arbitrary anchor and its
        // four corners are mapped; their extent must be w′ by h′, and their least corner must land
        // on the anchor — which is what "translate so the transformed corner extrema coincide with
        // the anchored box" means.
        const double anchorLeft = 7.5;
        const double anchorTop = 3.25;

        var block = RotatedBlock.Of(WidePt, TallPt, degrees);
        RotatedPlacement placed = block.AnchoredAt(anchorLeft, anchorTop);

        (double XPt, double YPt)[] corners =
        [
            placed.Map(0.0, 0.0),
            placed.Map(WidePt, 0.0),
            placed.Map(0.0, TallPt),
            placed.Map(WidePt, TallPt),
        ];

        double left = corners.Min(static corner => corner.XPt);
        double right = corners.Max(static corner => corner.XPt);
        double top = corners.Min(static corner => corner.YPt);
        double bottom = corners.Max(static corner => corner.YPt);

        left.ShouldBe(anchorLeft, 1e-9, $"left at {degrees}°");
        top.ShouldBe(anchorTop, 1e-9, $"top at {degrees}°");
        (right - left).ShouldBe(block.WidthPt, 1e-9, $"width at {degrees}°");
        (bottom - top).ShouldBe(block.HeightPt, 1e-9, $"height at {degrees}°");
    }

    [Theory]
    [MemberData(nameof(EveryAngle))]
    public void The_rotation_is_rigid_so_the_block_s_own_diagonal_survives_it(int degrees)
    {
        // A rotation preserves distance. This is the one property that would catch a matrix whose
        // two rows disagreed about the angle — a `cos`/`sin` transposed on one axis, say — which the
        // bounding box alone cannot see, because |cos| and |sin| appear in it symmetrically.
        RotatedPlacement placed = RotatedBlock.Of(WidePt, TallPt, degrees).AnchoredAt(0.0, 0.0);

        (double XPt, double YPt) origin = placed.Map(0.0, 0.0);
        (double XPt, double YPt) opposite = placed.Map(WidePt, TallPt);

        double dx = opposite.XPt - origin.XPt;
        double dy = opposite.YPt - origin.YPt;

        Math.Sqrt((dx * dx) + (dy * dy))
            .ShouldBe(Math.Sqrt((WidePt * WidePt) + (TallPt * TallPt)), 1e-9, $"{degrees}°");
    }

    [Fact]
    public void A_positive_angle_turns_counter_clockwise_on_a_y_down_page()
    {
        // §8.6's 1–90 is "counterclockwise degrees", and FS-00 §6 puts +y DOWN — so the block's
        // top-right corner has to move UP, which on this page means to a SMALLER y. This is the one
        // assertion that would catch step 3's sign being read the other way round; every symmetric
        // property above passes for either sign.
        RotatedPlacement placed = RotatedBlock.Of(WidePt, TallPt, 45).AnchoredAt(0.0, 0.0);

        (double XPt, double YPt) origin = placed.Map(0.0, 0.0);
        (double XPt, double YPt) topRight = placed.Map(WidePt, 0.0);

        topRight.XPt.ShouldBeGreaterThan(origin.XPt);
        topRight.YPt.ShouldBeLessThan(origin.YPt);

        // And a negative angle — @textRotation 91–180 — turns the other way.
        RotatedPlacement clockwise = RotatedBlock.Of(WidePt, TallPt, -45).AnchoredAt(0.0, 0.0);
        clockwise.Map(WidePt, 0.0).YPt.ShouldBeGreaterThan(clockwise.Map(0.0, 0.0).YPt);
    }

    [Fact]
    public void An_unrotated_block_is_its_own_box_and_the_transform_is_the_identity()
    {
        var block = RotatedBlock.Of(WidePt, TallPt, 0);

        block.WidthPt.ShouldBe(WidePt);
        block.HeightPt.ShouldBe(TallPt);
        block.MinXPt.ShouldBe(0.0);
        block.MinYPt.ShouldBe(0.0);

        // Anchored at the origin, every point maps to itself — so §8.6 and §8.3 agree about a cell
        // that states `textRotation="0"`, which is the overwhelming majority of cells.
        RotatedPlacement placed = block.AnchoredAt(0.0, 0.0);
        placed.Map(13.0, 5.0).ShouldBe((13.0, 5.0));
    }

    [Theory]
    [InlineData(90)]
    [InlineData(-90)]
    public void A_quarter_turn_swaps_the_two_sides_exactly(int degrees)
    {
        // cos(90°) is 0 in the table rather than 6e-17, so the swap is exact rather than nearly so —
        // which matters because h′ is what §3.2 step 4 will round UP to a whole 96-dpi pixel, and a
        // ceiling has no tolerance to absorb the difference with.
        var block = RotatedBlock.Of(WidePt, TallPt, degrees);

        block.WidthPt.ShouldBe(TallPt);
        block.HeightPt.ShouldBe(WidePt);
    }

    [Fact]
    public void The_two_halves_of_textRotation_mirror_each_other()
    {
        // @textRotation 45 and 135 are +45 and −45: the same box, reflected. That the boxes are
        // EQUAL and the transforms are NOT is the shape of §8.6's table.
        var counterClockwise = RotatedBlock.Of(WidePt, TallPt, 45);
        var clockwise = RotatedBlock.Of(WidePt, TallPt, -45);

        clockwise.WidthPt.ShouldBe(counterClockwise.WidthPt);
        clockwise.HeightPt.ShouldBe(counterClockwise.HeightPt);
        clockwise.SinTheta.ShouldBe(-counterClockwise.SinTheta);
        clockwise.CosTheta.ShouldBe(counterClockwise.CosTheta);
    }

    [Theory]
    [MemberData(nameof(EveryAngle))]
    public void The_auto_row_height_seam_is_the_box_s_own_height(int degrees)
    {
        // §3.2 step 3 will read h′ through this method and §8.6 reads it off the box; one expression, so
        // the height a row grows to and the box a cell is drawn in cannot drift apart.
        RotatedBlock.ContentHeightPt(WidePt, TallPt, degrees)
            .ShouldBe(RotatedBlock.Of(WidePt, TallPt, degrees).HeightPt, $"{degrees}°");
    }

    [Fact]
    public void Turning_a_wide_line_upright_is_what_grows_a_row()
    {
        // The reason §3.2 step 3 has a rotated arm at all: a single line far wider than it is tall
        // needs a row nearly its own advance high once it stands up, and needs its own line height
        // when it does not.
        RotatedBlock.ContentHeightPt(WidePt, TallPt, 0).ShouldBe(TallPt);
        RotatedBlock.ContentHeightPt(WidePt, TallPt, 90).ShouldBe(WidePt);
        RotatedBlock.ContentHeightPt(WidePt, TallPt, 45).ShouldBeGreaterThan(TallPt);
    }

    [Fact]
    public void A_block_of_no_width_is_admitted_and_a_negative_one_is_not()
    {
        // A cell whose every line was empty — text of nothing but hard breaks — has no advance and
        // still occupies §8.3's block height, so zero is a value a page reaches.
        var empty = RotatedBlock.Of(0.0, TallPt, 45);
        empty.WidthPt.ShouldBe(TallPt * Math.Abs(DegreeTrig.Sin(45)));
        empty.HeightPt.ShouldBe(TallPt * Math.Abs(DegreeTrig.Cos(45)));

        Should.Throw<ArgumentOutOfRangeException>(() => RotatedBlock.Of(-1.0, TallPt, 45));
        Should.Throw<ArgumentOutOfRangeException>(() => RotatedBlock.Of(WidePt, double.NaN, 45));
        Should.Throw<ArgumentOutOfRangeException>(() => RotatedBlock.Of(WidePt, double.PositiveInfinity, 45));
    }

    [Fact]
    public void An_angle_the_attribute_cannot_produce_is_refused()
    {
        // RotatedBlock takes the SIGNED angle, so 91 and 180 are `@textRotation` values that have no
        // business reaching it — a caller that forgot CellAlignment.AngleDegrees.
        Should.Throw<ArgumentOutOfRangeException>(() => RotatedBlock.Of(WidePt, TallPt, 91));
        Should.Throw<ArgumentOutOfRangeException>(() => RotatedBlock.Of(WidePt, TallPt, 180));
        Should.Throw<ArgumentOutOfRangeException>(() => RotatedBlock.ContentHeightPt(WidePt, TallPt, 255));
    }
}
