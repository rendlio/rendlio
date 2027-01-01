using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-03 §8.6: which angle a <c>@textRotation</c> is, and which way <see cref="RotatedPlacement"/> turns a line.
/// </summary>
/// <remarks>
/// <b>The angles that matter are 90 and 91.</b> They are adjacent values of the attribute and a quarter turn apart in
/// angle: a mis-reading of the table that agrees at 45 disagrees at one of the four values
/// <see cref="RotationFixtures.AngledRotations"/> lists.
/// </remarks>
public sealed class RotatedPlacementTests
{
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

        // And every one of them is an angle DegreeTrig will answer for.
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

    [Fact]
    public void A_line_is_turned_about_its_beginning_and_keeps_its_length()
    {
        const double LongPt = 40.0;
        for (int degrees = -DegreeTrig.QuarterTurnDegrees; degrees <= DegreeTrig.QuarterTurnDegrees; degrees++)
        {
            var placed = new RotatedPlacement(DegreeTrig.Cos(degrees), DegreeTrig.Sin(degrees), 7.5, 3.25);
            placed.Map(0.0, 0.0).ShouldBe((7.5, 3.25));

            // Both rows of the matrix are about the same angle: a point 27 below the end stays where a rigid turn puts it.
            (double x, double y) = placed.Map(LongPt, 27.0);
            double.Hypot(x - 7.5, y - 3.25).ShouldBe(double.Hypot(LongPt, 27.0), 1e-9, $"{degrees}°");
        }
    }

    [Theory]
    [InlineData(45, 1, -1)]
    [InlineData(-45, 1, 1)]
    [InlineData(90, 0, -1)]
    [InlineData(-90, 0, 1)]
    public void A_positive_angle_turns_counter_clockwise_on_a_page_that_counts_downwards(int degrees, int across, int down)
    {
        var placed = new RotatedPlacement(DegreeTrig.Cos(degrees), DegreeTrig.Sin(degrees), 0.0, 0.0);
        (double x, double y) = placed.Map(40.0, 0.0);

        Math.Sign(x).ShouldBe(across);
        Math.Sign(y).ShouldBe(down);
    }
}
