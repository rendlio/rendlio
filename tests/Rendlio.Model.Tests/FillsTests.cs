namespace Rendlio.Model.Tests;

/// <summary>
/// FS-01 §6.5's fill arithmetic: <see cref="PatternFills"/>'s coverage table and coverage blend,
/// <see cref="GradientFills"/>'s midpoint solid and interpolation, and the two
/// <see cref="Fill"/> records built on them.
/// </summary>
/// <remarks>
/// Every expected byte here was computed from §6.5's rule by hand and is spelled as a literal, so
/// nothing in this file can agree with the implementation by construction. The blend's own
/// invariant — that every coverage is a multiple of <c>1/16</c>, which is what makes the
/// <see cref="double"/> arithmetic exact rather than merely close — is asserted rather than left in
/// a comment.
/// </remarks>
public sealed class FillsTests
{
    /// <summary>§6.5's coverage table, transcribed from the FS rather than from the code.</summary>
    public static TheoryData<PatternType, double> Coverages =>
        new()
        {
            { PatternType.None, 0.0 },
            { PatternType.Solid, 1.0 },
            { PatternType.Gray0625, 0.0625 },
            { PatternType.Gray125, 0.125 },
            { PatternType.LightGray, 0.25 },
            { PatternType.MediumGray, 0.5 },
            { PatternType.DarkGray, 0.75 },
            { PatternType.LightHorizontal, 0.25 },
            { PatternType.LightVertical, 0.25 },
            { PatternType.LightDown, 0.25 },
            { PatternType.LightUp, 0.25 },
            { PatternType.LightGrid, 0.4375 },
            { PatternType.LightTrellis, 0.4375 },
            { PatternType.DarkHorizontal, 0.5 },
            { PatternType.DarkVertical, 0.5 },
            { PatternType.DarkDown, 0.5 },
            { PatternType.DarkUp, 0.5 },
            { PatternType.DarkGrid, 0.75 },
            { PatternType.DarkTrellis, 0.75 },
        };

    /// <summary>
    /// One rounding tie per distinct coverage: a greyscale <c>(fg, bg)</c> pair whose blend lands
    /// on an exact <c>x.5</c>, and the channel §6.5's "half away from zero" produces.
    /// </summary>
    /// <remarks>
    /// <para>These are the rows that make the rounding mode falsifiable. Under
    /// <see cref="MidpointRounding.ToEven"/> — .NET's default for
    /// <see cref="Math.Round(double)"/> — five of the six would come out <c>0</c> instead of
    /// <c>1</c>, and <c>lightGrid</c>'s would come out <c>4</c> either way, which is why it is here
    /// as the control.</para>
    /// <para>Derivation: with coverage <c>k/16</c> the blend is <c>(fg×k + bg×(16−k))/16</c>, which
    /// is <c>16×bg + (fg−bg)×k</c> over 16 — so a tie needs <c>(fg−bg)×k ≡ 8 (mod 16)</c>. A
    /// difference of 8 ties at odd <c>k</c> (<c>gray0625</c>, <c>lightGrid</c>), 4 at
    /// <c>k = 2</c>, 2 at <c>k ∈ {4, 12}</c> and 1 at <c>k = 8</c>.</para>
    /// </remarks>
    public static TheoryData<PatternType, byte, byte, byte> RoundingTies =>
        new()
        {
            { PatternType.Gray0625, 8, 0, 1 },      // 8×1/16      = 0.5  -> 1
            { PatternType.Gray125, 4, 0, 1 },       // 4×2/16      = 0.5  -> 1
            { PatternType.LightGray, 2, 0, 1 },     // 2×4/16      = 0.5  -> 1
            { PatternType.LightGrid, 8, 0, 4 },     // 8×7/16      = 3.5  -> 4
            { PatternType.MediumGray, 1, 0, 1 },    // 1×8/16      = 0.5  -> 1
            { PatternType.DarkGray, 0, 2, 1 },      // 2×4/16      = 0.5  -> 1
        };

    [Theory]
    [MemberData(nameof(Coverages))]
    public void Every_coverage_is_the_one_section_6_5_tabulates(PatternType pattern, double coverage) =>
        PatternFills.Coverage(pattern).ShouldBe(coverage);

    [Fact]
    public void The_coverage_table_covers_every_declared_pattern_and_nothing_else()
    {
        // Two directions. The enum has exactly §6.5's nineteen members, and the theory above names
        // every one of them — so a member added without a coverage, or a coverage added for a
        // member the section does not declare, fails here rather than at some paint site later.
        PatternType[] declared = Enum.GetValues<PatternType>();
        declared.Length.ShouldBe(19);

        IEnumerable<PatternType> tabulated = Coverages.Select(row => (PatternType)row[0]!);
        tabulated.ShouldBe(declared, ignoreOrder: true);
    }

    [Fact]
    public void Every_coverage_is_a_multiple_of_one_sixteenth()
    {
        // PatternFills.Blend's exactness argument rests on this and on nothing else: c and 1-c are
        // then both exact binary fractions, every product has denominator 16 and magnitude below
        // 256, and the rounding is applied to the true value. A coverage outside the sixteenths
        // would silently turn "exact" into "close", so the invariant is a test and not a comment.
        foreach (PatternType pattern in Enum.GetValues<PatternType>())
        {
            double sixteenths = PatternFills.Coverage(pattern) * 16.0;
            sixteenths.ShouldBe(Math.Round(sixteenths), $"{pattern} coverage is not a multiple of 1/16");
        }
    }

    [Theory]
    [MemberData(nameof(RoundingTies))]
    public void The_blend_rounds_half_away_from_zero(
        PatternType pattern,
        byte foreground,
        byte background,
        byte expected)
    {
        Rgba? blended = PatternFills.Blend(
            pattern,
            Rgba.FromRgb(foreground, foreground, foreground),
            Rgba.FromRgb(background, background, background));

        blended.ShouldBe(Rgba.FromRgb(expected, expected, expected));
    }

    [Fact]
    public void The_blend_is_per_channel_and_opaque()
    {
        // STY/pattern-fills-all's own pair, at its own most interesting coverage: 0.4375 is the
        // only value in the table that is neither a half nor a quarter, so a channel computed as
        // "nearest simple fraction" comes out wrong here and nowhere else.
        Rgba? blended = PatternFills.Blend(
            PatternType.LightGrid,
            Rgba.FromRgb(0xFF, 0x80, 0x00),
            Rgba.FromRgb(0x00, 0x40, 0xFF));

        // R = round(255×7/16) = round(111.5625) = 112
        // G = round(128×7/16 + 64×9/16) = 92
        // B = round(255×9/16) = round(143.4375) = 143
        blended.ShouldBe(Rgba.FromRgb(0x70, 0x5C, 0x8F));
        blended!.Value.IsOpaque.ShouldBeTrue();
    }

    [Fact]
    public void A_none_pattern_paints_nothing_and_ignores_both_colours()
    {
        // §6.5: "none | 0 | no fill (gridlines show through)". Coverage 0 would give an opaque
        // bgColor painted over the gridlines, which is not the same thing at all.
        PatternFills.Blend(PatternType.None, Rgba.FromRgb(0xFF, 0x00, 0x00), Rgba.Black).ShouldBeNull();
        new Fill.Pattern(PatternType.None, Rgba.FromRgb(0xFF, 0x00, 0x00), Rgba.Black).M1Solid.ShouldBeNull();
    }

    [Fact]
    public void A_solid_pattern_paints_its_foreground_and_ignores_its_background()
    {
        var green = Rgba.FromRgb(0x00, 0xFF, 0x00);
        var red = Rgba.FromRgb(0xFF, 0x00, 0x00);

        new Fill.Pattern(PatternType.Solid, green, red).M1Solid.ShouldBe(green);

        // §6.5's trap: a solid fill whose fgColor was omitted takes the black default and bgColor
        // is NOT substituted for it, so the cell prints black. Excel's object model reports white
        // here; Excel's print paints black, and the print governs (OPEN-7).
        new Fill.Pattern(PatternType.Solid, Rgba.Black, red).M1Solid.ShouldBe(Rgba.Black);
    }

    [Fact]
    public void The_omitted_colour_defaults_produce_section_6_5s_own_fill_one()
    {
        // Fill 1 of every Excel-written workbook is a bare `gray125`, so its blend is entirely
        // §6.5's omitted-colour defaults: opaque black over opaque white at c = 0.125, which is
        // round(255×14/16) = round(223.125) = 223 in each channel (OPEN-7).
        Fill.Pattern fill = new(PatternType.Gray125, Rgba.Black, Rgba.White);

        fill.M1Solid.ShouldBe(Rgba.FromRgb(0xDF, 0xDF, 0xDF));
    }

    [Fact]
    public void Exactly_seventeen_of_the_nineteen_patterns_are_approximated()
    {
        PatternType[] approximated = [.. Enum.GetValues<PatternType>().Where(PatternFills.IsApproximated)];

        approximated.Length.ShouldBe(17);
        approximated.ShouldNotContain(PatternType.None);
        approximated.ShouldNotContain(PatternType.Solid);
    }

    [Fact]
    public void A_pattern_outside_the_nineteen_is_refused()
    {
        // Unreachable from a parse — the reader maps only the nineteen spellings — so this keeps
        // the table total rather than covering a case a workbook can trigger.
        Should.Throw<ArgumentOutOfRangeException>(() => PatternFills.Coverage((PatternType)99));
        Should.Throw<ArgumentOutOfRangeException>(
            () => PatternFills.Blend((PatternType)99, Rgba.Black, Rgba.White));
    }

    [Fact]
    public void The_default_fill_is_a_none_pattern_over_section_6_5s_defaults()
    {
        // What `fillId` 0 is in a workbook with no fills table, and what a `fill` element with no
        // child states.
        Fill.None.Type.ShouldBe(PatternType.None);
        Fill.None.Foreground.ShouldBe(Rgba.Black);
        Fill.None.Background.ShouldBe(Rgba.White);
        Fill.None.M1Solid.ShouldBeNull();
    }

    [Fact]
    public void A_gradient_with_no_stops_names_no_colour()
    {
        // §6.5 interpolates "the two stops surrounding position 0.5" and there is not one stop, so
        // there is nothing to paint (FS-01 OPEN-29). The record still stands — the file did declare
        // a gradientFill, and W2004 still reports it.
        GradientFills.MidpointSolid([]).ShouldBeNull();
        Gradient([]).M1Solid.ShouldBeNull();
    }

    [Fact]
    public void A_single_stop_is_the_whole_colour_wherever_it_sits()
    {
        var colour = Rgba.FromRgb(0x33, 0x66, 0x99);

        Gradient([new(0.0, colour)]).M1Solid.ShouldBe(colour);
        Gradient([new(0.5, colour)]).M1Solid.ShouldBe(colour);
        Gradient([new(1.0, colour)]).M1Solid.ShouldBe(colour);
    }

    [Fact]
    public void A_stop_exactly_on_the_midpoint_is_the_answer_outright()
    {
        // The "first at or above 0.5" rule returns that stop's own colour rather than interpolating
        // it with itself, which also means no zero-denominator case exists.
        var middle = Rgba.FromRgb(0x44, 0xAA, 0x66);

        Gradient([new(0.0, Rgba.Black), new(0.5, middle), new(1.0, Rgba.White)])
            .M1Solid
            .ShouldBe(middle);
    }

    [Fact]
    public void Stops_all_on_one_side_of_the_midpoint_clamp_to_the_nearest()
    {
        var low = Rgba.FromRgb(0xFF, 0x00, 0x00);
        var high = Rgba.FromRgb(0x00, 0xFF, 0x00);

        // Every stop strictly below 0.5 -> the last of them.
        Gradient([new(0.0, low), new(0.25, high)]).M1Solid.ShouldBe(high);

        // Every stop at or above 0.5 -> the first of them.
        Gradient([new(0.625, low), new(1.0, high)]).M1Solid.ShouldBe(low);
    }

    [Fact]
    public void Document_order_does_not_change_the_midpoint()
    {
        // §6.5 declares no ordering for the `stop` children, so the answer has to come from the
        // positions. Positions are eighths on purpose: (0.5 - 0.125) / (0.875 - 0.125) is exactly
        // 0.5, where the same shape written with tenths would evaluate to 0.49999999999999994 and
        // pin a rounding artefact of the test's own numbers.
        GradientStop cyan = new(0.125, Rgba.FromRgb(0x00, 0xFF, 0xFF));
        GradientStop magenta = new(0.875, Rgba.FromRgb(0xFF, 0x00, 0xFF));

        var expected = Rgba.FromRgb(0x80, 0x80, 0xFF);
        Gradient([cyan, magenta]).M1Solid.ShouldBe(expected);
        Gradient([magenta, cyan]).M1Solid.ShouldBe(expected);
    }

    [Fact]
    public void Duplicate_positions_neither_divide_by_zero_nor_depend_on_which_is_first()
    {
        // Two stops at one position is markup §6.5 states no rule for. The sort is stable and the
        // upper stop is the FIRST at or above 0.5, so a tie group at 0.5 yields its first member
        // and the interpolation is never reached.
        GradientStop first = new(0.5, Rgba.FromRgb(0x11, 0x22, 0x33));
        GradientStop second = new(0.5, Rgba.FromRgb(0x99, 0x88, 0x77));

        Gradient([first, second]).M1Solid.ShouldBe(first.Color);
        Gradient([second, first]).M1Solid.ShouldBe(second.Color);

        // And with a stop below them, so the "last strictly below" arm is the one that has to
        // avoid the zero span.
        Gradient([new(0.25, Rgba.Black), first, second]).M1Solid.ShouldBe(first.Color);
    }

    [Fact]
    public void The_interpolation_is_per_channel_and_rounds_half_away_from_zero()
    {
        // 0 -> 255 at t = 0.5 is exactly 127.5 in every channel: 128 under §6.5's rule, 128 under
        // banker's rounding too, and 127 under truncation — which is the failure this catches.
        GradientFills.Interpolate(Rgba.Black, Rgba.White, 0.5)
            .ShouldBe(Rgba.FromRgb(0x80, 0x80, 0x80));

        GradientFills.Interpolate(Rgba.FromRgb(0x10, 0x20, 0x30), Rgba.FromRgb(0x90, 0xB0, 0xD0), 0.5)
            .ShouldBe(Rgba.FromRgb(0x50, 0x68, 0x80));

        GradientFills.Interpolate(Rgba.Black, Rgba.White, 0.0).ShouldBe(Rgba.Black);
        GradientFills.Interpolate(Rgba.Black, Rgba.White, 1.0).ShouldBe(Rgba.White);
        GradientFills.Interpolate(Rgba.Black, Rgba.White, 0.5).IsOpaque.ShouldBeTrue();

        // 127.5 is an EVEN x.5, so the two rows above cannot tell "half away from zero" from
        // banker's rounding. The odd-x.5 theory below is what does that.
    }

    [Theory]
    [InlineData(0, 5, 3)]       // 2.5 -> 3 away from zero, 2 to even
    [InlineData(0, 3, 2)]       // 1.5 -> 2 away from zero, 2 to even (the control)
    [InlineData(2, 9, 6)]       // 5.5 -> 6 away from zero, 6 to even (the control)
    [InlineData(0, 7, 4)]       // 3.5 -> 4 away from zero, 4 to even (the control)
    [InlineData(4, 9, 7)]       // 6.5 -> 7 away from zero, 6 to even
    [InlineData(0, 1, 1)]       // 0.5 -> 1 away from zero, 0 to even
    public void The_interpolation_rounds_half_away_from_zero_where_the_modes_disagree(
        byte from,
        byte to,
        byte expected)
    {
        // The gradient's rounding mode is FS-01 OPEN-29 (j) — §6.5 states "rounded half away from
        // zero" for the pattern blend and only "sRGB linear interpolation" for the gradient, so the
        // mode is a reading and has to be falsifiable. Three of these rows land on an ODD x.5,
        // where MidpointRounding.ToEven gives a different byte; the three even-x.5 controls are
        // here so a reader can see which rows are doing the work.
        GradientFills.Interpolate(
                Rgba.FromRgb(from, from, from),
                Rgba.FromRgb(to, to, to),
                0.5)
            .ShouldBe(Rgba.FromRgb(expected, expected, expected));
    }

    [Fact]
    public void The_interpolation_refuses_a_fraction_that_is_not_a_fraction()
    {
        // All unreachable from a parse — a stop's position is inside §6.5's 0..1 and finite before
        // it reaches the model — so these refuse a programming error rather than a document. NaN is
        // included because the two range checks are the only thing standing between it and a
        // channel cast that would silently produce 0.
        Should.Throw<ArgumentOutOfRangeException>(
            () => GradientFills.Interpolate(Rgba.Black, Rgba.White, -0.001));
        Should.Throw<ArgumentOutOfRangeException>(
            () => GradientFills.Interpolate(Rgba.Black, Rgba.White, 1.001));
        Should.Throw<ArgumentOutOfRangeException>(
            () => GradientFills.Interpolate(Rgba.Black, Rgba.White, double.NaN));
        Should.Throw<ArgumentOutOfRangeException>(
            () => GradientFills.Interpolate(Rgba.Black, Rgba.White, double.PositiveInfinity));
        Should.Throw<ArgumentOutOfRangeException>(
            () => GradientFills.Interpolate(Rgba.Black, Rgba.White, double.NegativeInfinity));
    }

    [Fact]
    public void A_null_stop_list_is_refused_where_it_was_supplied()
    {
        // The midpoint is computed in the record's constructor precisely so this surfaces here
        // rather than as a null dereference inside a property getter three stages downstream.
        Should.Throw<ArgumentNullException>(() => GradientFills.MidpointSolid(null!));
        Should.Throw<ArgumentNullException>(() => Gradient(null!));
    }

    [Fact]
    public void A_gradient_keeps_every_member_section_6_5_asks_for()
    {
        // None of the geometry is read at M1. All of it has to survive the parse anyway, so the M4
        // banding front never re-reads styles.xml.
        Fill.Gradient gradient = new(
            GradientType.Path,
            Degree: 90,
            Left: 0.25,
            Right: 0.5,
            Top: 0.75,
            Bottom: 0.125,
            Stops: [new(0.25, Rgba.Black), new(0.75, Rgba.White)]);

        gradient.Type.ShouldBe(GradientType.Path);
        gradient.Degree.ShouldBe(90);
        gradient.Left.ShouldBe(0.25);
        gradient.Right.ShouldBe(0.5);
        gradient.Top.ShouldBe(0.75);
        gradient.Bottom.ShouldBe(0.125);
        gradient.Stops.Select(stop => stop.Position).ShouldBe([0.25, 0.75]);
        gradient.M1Solid.ShouldBe(Rgba.FromRgb(0x80, 0x80, 0x80));
    }

    /// <summary>A linear gradient carrying nothing but the stops under test.</summary>
    private static Fill.Gradient Gradient(IReadOnlyList<GradientStop> stops) =>
        new(GradientType.Linear, Degree: 0, Left: 0, Right: 0, Top: 0, Bottom: 0, stops);
}
