using System.Globalization;
using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §5.9's arithmetic, function by function: §4's bounds and their guard, <c>u(v)</c> and
/// <c>p(v)</c>, the negative-fill ladder, the gradient's tip and its sixteen bands, and the
/// cell-local geometry they compose into.
/// </summary>
/// <remarks>
/// <para>Every spec here is FS-04 §1's <b>classic default column</b> unless a test says otherwise,
/// because that is what a twinless bar carries and what §5.9's <c>none</c> branch is reached
/// through. The committed workbook's own numbers are asserted in
/// <see cref="DataBarClassicFixtureTests"/>; these are the section's formulas at values chosen to
/// separate readings that a single fixture cell could not tell apart.</para>
/// <para>Dimensions are injected. FS-03 owns the cell interior and its pagination has not landed, so
/// <c>usable</c> and the interior height are arguments — which is also how §5.9 states them.</para>
/// </remarks>
public sealed class CfDataBarTests
{
    /// <summary>The probe's own usable width (FS-04 §5.9, Open 9 §3.2), so the numbers line up.</summary>
    private const double Usable = 132.6;

    /// <summary>Pure blue, the fill the committed workbook states.</summary>
    private static readonly Rgba Blue = Rgba.FromRgb(0x00_00FFu);

    [Theory]
    [InlineData(0, 0.0)]
    [InlineData(25, 0.25)]
    [InlineData(50, 0.5)]
    [InlineData(75, 0.75)]
    [InlineData(100, 1.0)]
    public void The_fraction_is_the_values_place_in_the_span(double value, double expected) =>

        // §5.9: u(v) = (clamp(v, barMin, barMax) − barMin) / (barMax − barMin).
        CfDataBar.Fraction(value, 0, 100).ShouldBe(expected);

    [Theory]
    [InlineData(-1000)]
    [InlineData(-0.0001)]
    public void A_value_below_the_span_clamps_to_zero(double value) =>
        CfDataBar.Fraction(value, 0, 100).ShouldBe(0.0);

    [Theory]
    [InlineData(100.0001)]
    [InlineData(1e9)]
    public void A_value_above_the_span_clamps_to_one(double value) =>
        CfDataBar.Fraction(value, 0, 100).ShouldBe(1.0);

    [Fact]
    public void The_span_may_be_negative_at_both_ends()
    {
        // barMin/barMax are §4's resolutions and nothing constrains their sign — a column of
        // negative numbers resolves min/max below zero. u is a place inside the span, not a
        // proportion of the value, so the midpoint of −100…−50 is a half.
        CfDataBar.Fraction(-75, -100, -50).ShouldBe(0.5);
        CfDataBar.Fraction(-100, -100, -50).ShouldBe(0.0);
        CfDataBar.Fraction(-50, -100, -50).ShouldBe(1.0);
    }

    [Fact]
    public void A_span_the_guard_has_not_been_through_is_a_programming_error() =>

        // The divisor would be zero or negative. Bounds() has already moved barMax for every
        // caller, so this refuses a mistake in this module rather than a shape a file can state.
        Should.Throw<ArgumentOutOfRangeException>(static () => CfDataBar.Fraction(5, 10, 10));

    [Theory]
    [InlineData(0.0, 13.26)]
    [InlineData(0.25, 39.78)]
    [InlineData(0.5, 66.3)]
    [InlineData(0.75, 92.82)]
    [InlineData(1.0, 119.34)]
    public void The_classic_ten_ninety_puts_the_bar_between_a_tenth_and_nine_tenths(
        double fraction,
        double expected)
    {
        // §5.9: p(v) = (MinLength + u(v) × (MaxLength − MinLength)) / 100 × usable, with 10/90 as
        // §1's classic column leaves them. The first row is the one that matters most: the MINIMUM
        // value's bar is a tenth of usable wide, not zero-width. x14's 0/100 would make it zero.
        CfDataBar.Length(10, 90, fraction, Usable).ShouldBe(expected, 1e-9);
    }

    [Fact]
    public void The_x14_lengths_would_have_given_the_minimum_no_bar_at_all()
    {
        // The tripwire, as arithmetic: 0/100 and 10/90 disagree by 13.26 pt at u = 0 on this cell.
        // A merge that let x14's element defaults reach a twinless spec would land on the first
        // number here, and §1's twin-merge bullet forbids exactly that.
        CfDataBar.Length(0, 100, 0.0, Usable).ShouldBe(0.0);
        CfDataBar.Length(10, 90, 0.0, Usable).ShouldBe(13.26, 1e-9);

        // And the base-free statement the probe calls sharpest: 90/10 = 9, whatever usable is.
        (CfDataBar.Length(10, 90, 1.0, Usable) / CfDataBar.Length(10, 90, 0.0, Usable))
            .ShouldBe(9.0, 1e-9);
    }

    [Fact]
    public void The_length_is_the_files_own_lengths_and_is_not_defaulted_here()
    {
        // A twin may state anything; §5.9 reads MinLength/MaxLength as §1's merge left them. 0/100
        // is what an x14 element that states them gives, and 40/40 is a producer pinning every bar
        // to one width — both are the formula, not a special case.
        CfDataBar.Length(0, 100, 0.5, Usable).ShouldBe(66.3, 1e-9);
        CfDataBar.Length(40, 40, 0.0, Usable).ShouldBe(CfDataBar.Length(40, 40, 1.0, Usable));
    }

    [Fact]
    public void The_bounds_are_section_4s_resolutions()
    {
        // min/max over a column of 10, 20, 30 — the cfvo pair §1 gives a classic dataBar.
        CfDataBar.Bounds(ClassicBar(), Over(10, 20, 30)).ShouldBe((10.0, 30.0));
    }

    [Fact]
    public void The_guard_moves_bar_max_and_never_a_value()
    {
        // §5.9: "if barMax ≤ barMin → barMax = barMin + 1". Every value then clamps to the top of a
        // one-unit span, which is the point of it: u stays defined.
        DataBarSpec degenerate = ClassicBar() with
        {
            Min = new Cfvo(CfvoType.Num, 10, Gte: true, Formula: null),
            Max = new Cfvo(CfvoType.Num, 2, Gte: true, Formula: null),
        };

        CfDataBar.Bounds(degenerate, Over(10, 20, 30)).ShouldBe((10.0, 11.0));

        // The equal case too, which is the one a column of identical values reaches through min/max.
        CfDataBar.Bounds(ClassicBar(), Over(7, 7, 7)).ShouldBe((7.0, 8.0));
    }

    [Fact]
    public void A_domain_holding_no_number_resolves_to_no_bounds()
    {
        // CfCfvo.Resolve's null, carried up. Unreachable from a painted bar — a bar is only built
        // for a cell holding a number, and that cell is inside its own rule's domain — so this pins
        // the shape rather than a rendering decision.
        CfDataBar.Bounds(ClassicBar(), Over()).ShouldBeNull();
    }

    [Fact]
    public void The_plan_carries_the_guarded_bounds_and_nothing_derived()
    {
        CfDataBarPlan plan = CfDataBar.Plan(Rule(), ClassicBar(), 20, Over(10, 20, 30))
            .ShouldNotBeNull();

        plan.Value.ShouldBe(20);
        plan.BarMin.ShouldBe(10);
        plan.BarMax.ShouldBe(30);
        plan.Bar.ShouldBe(ClassicBar());

        CfDataBar.Plan(Rule(), ClassicBar(), 20, Over()).ShouldBeNull();
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(0.0)]
    public void A_non_negative_value_takes_the_positive_fill(double value) =>

        // §5.9's test is v < 0, so zero is a positive bar. The boundary is worth pinning: it is the
        // one value at which a `<= 0` reading would paint a different colour, and only on data that
        // spans zero — where it is also the least likely cell to be looked at.
        CfDataBar.FillFor(ClassicBar(), value).ShouldBe(Blue);

    [Fact]
    public void Negative_zero_is_not_a_negative_value() =>

        // IEEE-754's other zero, which `v < 0` answers the same way for. Its own test because the
        // theory analyser reads it as a duplicate of 0.0 — which is the point: the two are equal
        // under every comparison this section makes, and only a sign-bit test would separate them.
        CfDataBar.FillFor(ClassicBar(), -0.0).ShouldBe(Blue);

    [Fact]
    public void A_twinless_bars_negative_values_take_the_positive_fill_too()
    {
        // §1's classic column sets NegativeSameAsPositive TRUE and leaves NegativeFill null, so the
        // ladder's second rung answers. Measured (Open 9): this is one of the two readings that
        // reversed what had been implemented from x14's defaults — those would have painted red.
        CfDataBar.FillFor(ClassicBar(), -50).ShouldBe(Blue);
    }

    [Fact]
    public void A_stated_negative_colour_wins_over_the_flag()
    {
        // §5.9's ladder in order: "NegativeFill when it is not null, else the positive Fill when
        // NegativeSameAsPositive is set, else sRGB(255,0,0)". A rung read out of order would let the
        // flag hide a colour the file states.
        var green = Rgba.FromRgb(0x00_8000u);
        DataBarSpec stated = ClassicBar() with { NegativeFill = green };

        CfDataBar.FillFor(stated, -1).ShouldBe(green);
        CfDataBar.FillFor(stated with { NegativeSameAsPositive = false }, -1).ShouldBe(green);
        CfDataBar.FillFor(stated, 1).ShouldBe(Blue);
    }

    [Theory]
    [InlineData(0.0, "zero itself")]
    [InlineData(-0.0, "negative zero")]
    [InlineData(1e-320, "the smallest positive subnormal")]
    public void The_boundary_is_v_below_zero_and_not_v_at_or_below_it(double value, string what)
    {
        // The rows above cannot see this: a twinless bar's negative colour IS its positive one, so
        // `v >= 0` and `v > 0` paint the same thing for every value of it. Stated against a spec
        // whose two colours differ, which is the only shape the boundary is observable in — and it
        // matters most on data spanning zero, where the zero cell is a real cell of the range.
        DataBarSpec twoColours = ClassicBar() with
        {
            NegativeFill = Rgba.FromRgb(0xFF_0000u),
            NegativeSameAsPositive = false,
        };

        CfDataBar.FillFor(twoColours, value).ShouldBe(Blue, customMessage: what);
        CfDataBar.FillFor(twoColours, -1e-320).ShouldBe(Rgba.FromRgb(0xFF_0000u));
    }

    [Fact]
    public void With_neither_a_colour_nor_the_flag_a_negative_bar_is_red() =>
        CfDataBar.FillFor(ClassicBar() with { NegativeSameAsPositive = false }, -1)
            .ShouldBe(Rgba.FromRgb(0xFF_0000u));

    [Fact]
    public void The_gradient_tip_is_the_fill_eighty_five_percent_of_the_way_to_white()
    {
        // §5.9: tip.ch = fill.ch + (255 − fill.ch) × 0.85. For pure blue that is 216.75 on two
        // channels, which rounds to 217 — the value FS-04's own Open 9 row says this formula
        // predicts, against the 216 Excel wrote. The mismatch is recorded and filed; this asserts
        // the FS, which is the requirement.
        CfDataBar.GradientTip(Blue).ShouldBe(Rgba.FromRgb(217, 217, 255));

        // White has nowhere to travel, and black travels the whole 0.85.
        CfDataBar.GradientTip(Rgba.White).ShouldBe(Rgba.White);
        CfDataBar.GradientTip(Rgba.Black).ShouldBe(Rgba.FromRgb(217, 217, 217));
    }

    [Fact]
    public void A_tip_landing_on_a_midpoint_rounds_away_from_zero()
    {
        // FS-04 OPEN-28: §5.9 states no rounding and an 8-bit channel needs one. A channel lands
        // exactly on x.5 whenever fill.ch ≡ 5 (mod 20) — 5 → 217.5 and 25 → 220.5 — and the two
        // candidate modes disagree on the second by one. The documented fallback is the module-wide
        // per-channel blend, which rounds half away from zero; a channel that is not a midpoint (51
        // → 224.4) is the control, since both modes agree there.
        CfDataBar.GradientTip(Rgba.FromRgb(5, 25, 51)).ShouldBe(Rgba.FromRgb(218, 221, 224));
    }

    [Fact]
    public void The_sixteen_band_colours_run_from_the_fill_to_the_tip()
    {
        // §5.9: "strip i (0 at the axis/leading end) colour = lerp(fill, tip, i/15)". The divisor is
        // 15, so strip 0 IS the fill and strip 15 IS the tip — a divisor of 16 would leave the tip
        // unreached and shift all sixteen.
        CfDataBar.BandFill(Blue, 0).ShouldBe(Blue);
        CfDataBar.BandFill(Blue, 15).ShouldBe(CfDataBar.GradientTip(Blue));

        // And one in the middle: lerp(0, 217, 7/15) = 101.27 on the two travelling channels, while
        // blue is 255 at both ends and so at every strip between them.
        CfDataBar.BandFill(Blue, 7).ShouldBe(Rgba.FromRgb(101, 101, 255));
    }

    [Fact]
    public void The_band_colours_are_monotone_and_all_sixteen_are_opaque()
    {
        // The property behind the row above, across the whole ramp: a lerp read backwards, or an
        // index off by one, breaks it somewhere even if the two endpoints still land.
        byte previous = 0;
        for (int index = 0; index < CfDataBar.GradientBandCount; index++)
        {
            Rgba band = CfDataBar.BandFill(Blue, index);

            band.B.ShouldBe((byte)255, customMessage: $"band {index} blue");
            band.IsOpaque.ShouldBeTrue($"band {index}");
            band.R.ShouldBeGreaterThanOrEqualTo(previous, $"band {index}");
            previous = band.R;
        }
    }

    [Fact]
    public void A_band_index_outside_the_sixteen_is_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(static () => CfDataBar.BandFill(Blue, -1));
        Should.Throw<ArgumentOutOfRangeException>(static () => CfDataBar.BandFill(Blue, 16));
    }

    [Fact]
    public void The_none_branch_draws_from_the_leading_edge_and_draws_no_axis()
    {
        // §5.9: "AxisPosition = none: bar = [0, p(v)] from leading edge … no axis line". All three
        // facts, on data that spans zero — which is where `automatic` would put an axis at p(0) and
        // start the bar there instead.
        CfDataBarGeometry geometry = Build(0, -100, 100);

        geometry.Start.ShouldBe(0.0);
        geometry.End.ShouldBe(66.3, 1e-9);
        geometry.Axis.ShouldBeNull();
    }

    [Fact]
    public void The_band_is_the_interior_height_inset_three_quarters_of_a_point_each_side()
    {
        CfDataBarGeometry tall = Build(20, 20, 100, interiorHeight: 60);
        CfDataBarGeometry shortRow = Build(20, 20, 100, interiorHeight: 9);

        tall.Top.ShouldBe(0.75);
        tall.Bottom.ShouldBe(59.25);
        (tall.Bottom - tall.Top).ShouldBe(58.5);

        // The inset is absolute, so a short row keeps the same 1.5 pt of margin and not the same
        // proportion — which is what makes it visible at 9 pt at all.
        shortRow.Top.ShouldBe(0.75);
        shortRow.Bottom.ShouldBe(8.25);
    }

    [Fact]
    public void Nothing_is_clamped_for_a_row_too_short_to_hold_the_band()
    {
        // §5.9 states the inset flatly and states no minimum height; §5.10's measured answer to the
        // same collision is to draw unclipped. So the band inverts rather than being suppressed, and
        // that is a fact this module reports honestly instead of hiding.
        Build(20, 20, 100, interiorHeight: 1).Bottom.ShouldBe(0.25);
    }

    [Fact]
    public void A_gradient_bar_is_sixteen_bands_that_tile_it_exactly()
    {
        CfDataBarGeometry geometry = Build(100, 0, 100);

        geometry.Bands.Count.ShouldBe(16);
        geometry.Bands[0].Left.ShouldBe(geometry.Start);
        geometry.Bands[^1].Right.ShouldBe(geometry.End);

        for (int index = 1; index < geometry.Bands.Count; index++)
        {
            geometry.Bands[index].Left.ShouldBe(
                geometry.Bands[index - 1].Right,
                customMessage: $"band {index} does not start where band {index - 1} ends");
        }

        // "16 EQUAL vertical strips": every one is a sixteenth of the bar.
        double width = (geometry.End - geometry.Start) / 16;
        geometry.Bands.Select(band => band.Right - band.Left)
            .ShouldAllBe(measured => Math.Abs(measured - width) < 1e-9);
    }

    [Fact]
    public void A_solid_bar_is_one_band_covering_the_whole_of_it()
    {
        // "Solid (Gradient clear): one FillRect" — only reachable through a twin, and the seam the
        // x14 child shares with this one.
        CfDataBarGeometry geometry = Build(100, 0, 100, gradient: false);

        CfBarBand band = geometry.Bands.ShouldHaveSingleItem();
        band.Left.ShouldBe(geometry.Start);
        band.Right.ShouldBe(geometry.End);
        band.Fill.ShouldBe(Blue);
    }

    [Fact]
    public void A_negative_bars_bands_are_the_negative_fills_ramp()
    {
        // The ladder and the gradient meet here: a twinless bar's negative cell is drawn in the
        // POSITIVE colour, so its band 0 is the fill and its band 15 is the fill's own tip.
        CfDataBarGeometry geometry = Build(-100, -100, 100);

        geometry.Bands[0].Fill.ShouldBe(Blue);
        geometry.Bands[^1].Fill.ShouldBe(CfDataBar.GradientTip(Blue));
    }

    [Theory]
    [InlineData(-50.0, 33.15, 66.3)]
    [InlineData(0.0, 66.3, 66.3)]
    [InlineData(50.0, 66.3, 99.45)]
    public void Automatic_over_data_spanning_zero_anchors_at_p_of_zero_and_draws_the_axis(
        double value,
        double start,
        double end)
    {
        // "else bar spans [min(p(0),p(v)), max(p(0),p(v))] and a vertical axis Line is drawn at
        // x = p(0)". On 0/100 over −100…100 that is 66.3, half of `usable` — the one number a
        // reading of this branch as `none` would leave at zero, and the zero cell's bar is
        // zero-width here where `none` gives it half the ramp.
        CfDataBarGeometry geometry = Build(Axis(DataBarAxisPosition.Automatic), value, -100, 100);

        geometry.Start.ShouldBe(start, 1e-9);
        geometry.End.ShouldBe(end, 1e-9);
        geometry.Axis.ShouldNotBeNull().X.ShouldBe(66.3, 1e-9);
    }

    [Theory]
    [InlineData(0.0, 13.26)]
    [InlineData(50.0, 66.3)]
    [InlineData(100.0, 119.34)]
    public void Automatic_over_positive_only_data_insets_the_bar_and_draws_no_axis(
        double value,
        double end)
    {
        // "if barMin ≥ 0 → bar = [p(barMin), p(v)]" — and §5.9 spells the consequence out: on the
        // classic 10/90 a bar starts 0.10 × usable in from the leading edge and the MINIMUM value's
        // bar is zero-width. That is the pair the `none` branch gets exactly backwards, so both
        // ends are asserted and the axis is asserted absent.
        CfDataBarGeometry geometry = Build(
            ClassicBar() with { AxisPosition = DataBarAxisPosition.Automatic },
            value,
            0,
            100);

        geometry.Start.ShouldBe(13.26, 1e-9);
        geometry.End.ShouldBe(end, 1e-9);
        geometry.Axis.ShouldBeNull();
    }

    [Theory]
    [InlineData(-100.0, 0.0)]
    [InlineData(-50.0, 66.3)]
    [InlineData(0.0, 132.6)]
    public void Automatic_over_data_up_to_zero_ends_at_p_of_bar_max_and_draws_no_axis(
        double value,
        double start)
    {
        // "if barMax ≤ 0 → bar = [p(v), p(barMax)]" — the fixed end is the upper one, so the
        // maximum value's bar is the zero-width one here. No Line: §5.9 states one only for the
        // arm where the data spans zero.
        CfDataBarGeometry geometry = Build(Axis(DataBarAxisPosition.Automatic), value, -100, 0);

        geometry.Start.ShouldBe(start, 1e-9);
        geometry.End.ShouldBe(132.6, 1e-9);
        geometry.Axis.ShouldBeNull();
    }

    [Fact]
    public void The_gradient_of_an_up_to_zero_bar_starts_at_its_leading_end()
    {
        // FS-04 OPEN-31's documented fallback, pinned so that the reading is a decision on record
        // rather than an accident of the loop's direction. §5.9 puts strip 0 "at the axis/leading
        // end" and this branch has neither: it draws no Line, and its bar's lower end is p(v),
        // which does not touch the interior's leading edge. The fallback is the end NEARER that
        // edge, so the fill sits at Start and the tip at End — the same direction every other
        // axis-less branch runs in.
        CfDataBarGeometry geometry = Build(Axis(DataBarAxisPosition.Automatic), -50, -100, 0);

        geometry.Bands[0].Left.ShouldBe(geometry.Start, 1e-9);
        geometry.Bands[0].Fill.ShouldBe(Blue);
        geometry.Bands[^1].Right.ShouldBe(geometry.End, 1e-9);
        geometry.Bands[^1].Fill.ShouldBe(CfDataBar.GradientTip(Blue));
    }

    [Theory]
    [InlineData(-100.0, 0.0, 66.3)]
    [InlineData(-50.0, 33.15, 66.3)]
    [InlineData(0.0, 66.3, 66.3)]
    [InlineData(50.0, 66.3, 99.45)]
    [InlineData(100.0, 66.3, 132.6)]
    public void Middle_grows_both_ways_from_half_the_usable_width(double value, double start, double end)
    {
        // "axisX = 0.5×usable; M = max(barMax, −barMin); positive v → [axisX, axisX + v/M ×
        // 0.5×usable]; negative v → [axisX − |v|/M × 0.5×usable, axisX]", over symmetric data where
        // M is 100 either way. The axis is drawn for every value, unlike `automatic`'s.
        CfDataBarGeometry geometry = Build(Axis(DataBarAxisPosition.Middle), value, -100, 100);

        geometry.Start.ShouldBe(start, 1e-9);
        geometry.End.ShouldBe(end, 1e-9);
        geometry.Axis.ShouldNotBeNull().X.ShouldBe(66.3, 1e-9);
    }

    [Fact]
    public void Middles_magnitude_takes_the_lower_bound_when_it_is_the_further_from_zero()
    {
        // `M = max(barMax, −barMin)` over −100…−10, where the two candidates are −10 and 100. Read
        // as `barMax` alone — the shape a hurried implementation writes, because every other length
        // in §5.9 is driven by the upper bound — M would be −10 and every bar would come out on the
        // wrong side of the axis at ten times the length.
        Build(Axis(DataBarAxisPosition.Middle), -10, -100, -10).Start.ShouldBe(59.67, 1e-9);
        Build(Axis(DataBarAxisPosition.Middle), -100, -100, -10).Start.ShouldBe(0.0, 1e-9);

        // 10…40, where the upper bound is the further from zero: M = max(40, −10) = 40, so the
        // maximum reaches the cell's edge and the minimum a quarter of the way past the axis.
        Build(Axis(DataBarAxisPosition.Middle), 40, 10, 40).End.ShouldBe(132.6, 1e-9);
        Build(Axis(DataBarAxisPosition.Middle), 10, 10, 40).End.ShouldBe(82.875, 1e-9);
    }

    [Fact]
    public void Middle_reads_neither_the_lengths_nor_the_clamp()
    {
        // §5.9 states `middle` in terms of `v` and `M` and not in terms of `p(v)`, so — alone among
        // the three branches — it takes no MinLength/MaxLength and no clamp of the value into the
        // cfvo span. Implemented as written: the 10/90 spec and the 0/100 one agree exactly, and a
        // value past barMax legitimately overhangs half the cell rather than stopping at its edge.
        DataBarSpec lengths = ClassicBar() with { AxisPosition = DataBarAxisPosition.Middle };

        Describe(Build(lengths, 50, -100, 100))
            .ShouldBe(Describe(Build(Axis(DataBarAxisPosition.Middle), 50, -100, 100)));

        Build(Axis(DataBarAxisPosition.Middle), 200, -100, 100).End.ShouldBe(198.9, 1e-9);
    }

    [Fact]
    public void Right_to_left_mirrors_the_bar_and_reverses_its_strips()
    {
        // "Direction = rightToLeft → mirror all x within the cell (x → usable − x)". The bar the
        // `none` branch draws at [0, 33.15] becomes [99.45, 132.6] — and the gradient's strip 0,
        // which §5.9 puts at the leading end, is the RIGHTMOST strip once the leading edge is at
        // x = usable. Both halves are asserted: a mirror applied to the rectangle and not to the
        // bands would leave the fill at the wrong end with the same outline.
        CfDataBarGeometry geometry = Build(
            Axis(DataBarAxisPosition.None) with { Direction = DataBarDirection.RightToLeft },
            25,
            0,
            100);

        geometry.Start.ShouldBe(99.45, 1e-9);
        geometry.End.ShouldBe(132.6, 1e-9);
        geometry.Bands[0].Right.ShouldBe(geometry.End, 1e-9);
        geometry.Bands[0].Fill.ShouldBe(Blue);
        geometry.Bands[^1].Left.ShouldBe(geometry.Start, 1e-9);
        geometry.Bands.ShouldAllBe(band => band.Left <= band.Right);
    }

    [Fact]
    public void Right_to_left_mirrors_the_axis_line_too()
    {
        // "applied uniformly to bars, borders and the axis line". Over −100…20 the axis sits at
        // 83⅓ % of the width, so the mirror moves it to 16⅔ % — deliberately lopsided data,
        // because over a symmetric range p(0) is half the width and the mirror is the identity.
        CfDataBarGeometry geometry = Build(
            Axis(DataBarAxisPosition.Automatic) with { Direction = DataBarDirection.RightToLeft },
            20,
            -100,
            20);

        geometry.Axis.ShouldNotBeNull().X.ShouldBe(22.1, 1e-9);
        geometry.Start.ShouldBe(0.0, 1e-9);
        geometry.End.ShouldBe(22.1, 1e-9);
    }

    [Theory]
    [InlineData(DataBarDirection.Context)]
    [InlineData(DataBarDirection.LeftToRight)]
    public void Context_and_left_to_right_are_the_same_geometry(DataBarDirection direction)
    {
        // §5.9 resolves `context` to LTR at M1 and defers RTL to M5 (FS-04 §Scope), so the two are
        // one branch and neither reads the sheet's own RTL flag — which nothing here is given.
        Describe(Build(Axis(DataBarAxisPosition.Automatic) with { Direction = direction }, 50, -100, 100))
            .ShouldBe(Describe(Build(Axis(DataBarAxisPosition.Automatic), 50, -100, 100)));
    }

    [Fact]
    public void A_bar_that_states_no_border_has_no_outline()
    {
        // The `Border` bullet is conditional on the flag, and §1's classic default column clears it
        // — so a twinless bar's outline is absent rather than transparent, and the paint site has
        // one thing to test.
        Build(100, 0, 100).Outline.ShouldBeNull();
    }

    [Theory]
    [InlineData(50.0, true, true, false, 0x00_B050u)]
    [InlineData(-50.0, true, true, false, 0x00_B050u)]
    [InlineData(-50.0, false, true, true, 0xFF_C000u)]
    [InlineData(50.0, true, false, false, 0x00_00FFu)]
    [InlineData(-50.0, true, false, false, 0xFF_00FFu)]
    [InlineData(-50.0, false, true, false, 0xFF_00FFu)]
    public void The_outline_ladder_picks_a_member_by_sign_and_falls_back_to_the_bars_own_fill(
        double value,
        bool negativeBorderSameAsPositive,
        bool statesBorderColor,
        bool statesNegativeBorderColor,
        uint expected)
    {
        // §5.9's Border bullet, rung by rung. The flag chooses WHICH member is read — `BorderColor`
        // when it is set, `NegativeBorderColor` when it is not — and a null in the chosen member
        // falls to "the bar's own fill colour", which for a negative bar is the fill that bar
        // actually uses. Row 4 is that fallback on the positive side; row 5 is it on the negative
        // side through a null `BorderColor`, which is the reading "same as positive" does NOT
        // change (it selects the same member, and that member is null); row 6 is the same fallback
        // through a null `NegativeBorderColor`, which is FS-04 Open 11's own shape and its
        // documented answer.
        DataBarSpec bar = ClassicBar() with
        {
            Border = true,
            BorderColor = statesBorderColor ? Rgba.FromRgb(0x00_B050u) : null,
            NegativeBorderSameAsPositive = negativeBorderSameAsPositive,
            NegativeBorderColor = statesNegativeBorderColor ? Rgba.FromRgb(0xFF_C000u) : null,
            NegativeFill = Rgba.FromRgb(0xFF_00FFu),
            NegativeSameAsPositive = false,
        };

        CfDataBar.OutlineFor(bar, value).ShouldBe(Rgba.FromRgb(expected));
        Build(bar, value, -100, 100).Outline.ShouldBe(Rgba.FromRgb(expected));
    }

    [Fact]
    public void The_axis_colour_is_the_specs_own_or_black()
    {
        // "colour = AxisColor, null → sRGB(0,0,0)". §1 leaves the member unset on every bar with no
        // twin and gives the x14 element no default for it either, so black is what a twin stating
        // an axis and no colour reaches.
        DataBarSpec stated = Axis(DataBarAxisPosition.Middle) with { AxisColor = Rgba.FromRgb(0x00_8080u) };

        CfDataBar.AxisColorFor(stated).ShouldBe(Rgba.FromRgb(0x00_8080u));
        CfDataBar.AxisColorFor(Axis(DataBarAxisPosition.Middle)).ShouldBe(Rgba.Black);

        Build(stated, 50, -100, 100).Axis.ShouldNotBeNull().Color.ShouldBe(Rgba.FromRgb(0x00_8080u));
        Build(Axis(DataBarAxisPosition.Middle), 50, -100, 100).Axis.ShouldNotBeNull()
            .Color.ShouldBe(Rgba.Black);
    }

    [Fact]
    public void The_stroke_constants_are_the_ones_5_9_states()
    {
        // Three numbers the section states and nothing else in this module can derive: the axis
        // Line's "width 0.75 pt, dash [1.5,1.5]" and the border rectangle's "0.75 pt". Pinned
        // because the paint site reads them and a silent edit to either would be invisible in every
        // geometry assertion here — none of them is a coordinate.
        CfDataBar.AxisWidthPt.ShouldBe(0.75);
        CfDataBar.BorderWidthPt.ShouldBe(0.75);
        CfDataBar.AxisDashPt.ShouldBe([1.5, 1.5]);
    }

    [Theory]
    [InlineData(DataBarAxisPosition.Automatic, DataBarDirection.Context, false)]
    [InlineData(DataBarAxisPosition.Middle, DataBarDirection.Context, false)]
    [InlineData(DataBarAxisPosition.None, DataBarDirection.RightToLeft, false)]
    [InlineData(DataBarAxisPosition.None, DataBarDirection.Context, true)]
    [InlineData(DataBarAxisPosition.Middle, DataBarDirection.RightToLeft, true)]
    public void No_shape_of_the_merged_spec_is_refused(
        DataBarAxisPosition axis,
        DataBarDirection direction,
        bool border)
    {
        // The four shapes this front used to throw for, and the one that carries three at once.
        // §5.9 has no unsupported branch now that its x14 bullets are drawn, so a refusal here
        // would be the module declining a rule the compat report already counts `rendered`.
        DataBarSpec bar = ClassicBar() with
        {
            AxisPosition = axis,
            Direction = direction,
            Border = border,
        };

        CfDataBarGeometry geometry = Build(bar, 50, -100, 100);

        geometry.Start.ShouldBeLessThanOrEqualTo(geometry.End);
        (geometry.Axis is not null).ShouldBe(axis != DataBarAxisPosition.None);
        (geometry.Outline is not null).ShouldBe(border);
    }

    [Fact]
    public void Build_refuses_a_null_plan_and_a_negative_interior()
    {
        Should.Throw<ArgumentNullException>(static () => CfDataBar.Build(null!, Usable, 15));
        Should.Throw<ArgumentOutOfRangeException>(() =>
            CfDataBar.Build(new CfDataBarPlan(Rule(), ClassicBar(), 50, 0, 100), -1, 15));
        Should.Throw<ArgumentOutOfRangeException>(() =>
            CfDataBar.Build(new CfDataBarPlan(Rule(), ClassicBar(), 50, 0, 100), Usable, -1));
    }

    [Fact]
    public void Every_entry_point_refuses_a_null_argument()
    {
        Should.Throw<ArgumentNullException>(static () => CfDataBar.FillFor(null!, 1));
        Should.Throw<ArgumentNullException>(static () => CfDataBar.OutlineFor(null!, 1));
        Should.Throw<ArgumentNullException>(static () => CfDataBar.AxisColorFor(null!));
        Should.Throw<ArgumentNullException>(static () => CfDataBar.Bounds(null!, Over(1)));
        Should.Throw<ArgumentNullException>(static () => CfDataBar.Bounds(ClassicBar(), null!));
        Should.Throw<ArgumentNullException>(static () => CfDataBar.Plan(null!, ClassicBar(), 1, Over(1)));
    }

    [Fact]
    public void The_same_inputs_give_the_same_geometry_twice()
    {
        // FS-00 §3 R4. Everything here is a function of its arguments, and this is what says so out
        // loud — a memo, a cached band array or an ambient culture reaching the arithmetic would
        // show up as a difference between two calls that differ in nothing.
        CfDataBarGeometry first = Build(37.5, -100, 100);
        CfDataBarGeometry second = Build(37.5, -100, 100);

        Describe(first).ShouldBe(Describe(second));
    }

    /// <summary>The geometry as text, for the determinism comparison.</summary>
    private static string Describe(CfDataBarGeometry geometry)
    {
        string[] parts =
        [
            Round(geometry.Start),
            Round(geometry.End),
            Round(geometry.Top),
            Round(geometry.Bottom),
            geometry.Axis is CfBarAxis axis ? Round(axis.X) + "/" + axis.Color : "-",
            geometry.Outline?.ToString() ?? "-",
            .. geometry.Bands.Select(static band =>
                Round(band.Left) + "," + Round(band.Right) + "," + band.Fill),
        ];

        return string.Join('|', parts);
    }

    /// <summary>A double at full precision, culture-free (FS-00 §3 R4).</summary>
    private static string Round(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>Geometry for one value over one span, at the probe's usable width.</summary>
    private static CfDataBarGeometry Build(
        double value,
        double barMin,
        double barMax,
        double interiorHeight = 15,
        bool gradient = true) =>
        CfDataBar.Build(
            new CfDataBarPlan(Rule(), ClassicBar() with { Gradient = gradient }, value, barMin, barMax),
            Usable,
            interiorHeight);

    /// <summary>Geometry for one value over one span against a stated spec, at the probe's width.</summary>
    private static CfDataBarGeometry Build(
        DataBarSpec bar,
        double value,
        double barMin,
        double barMax,
        double interiorHeight = 15) =>
        CfDataBar.Build(new CfDataBarPlan(Rule(), bar, value, barMin, barMax), Usable, interiorHeight);

    /// <summary>
    /// The merged spec an x14 twin stating <c>minLength="0" maxLength="100"</c> and one
    /// <c>@axisPosition</c> leaves — the shape every axis assertion here is stated for.
    /// </summary>
    /// <remarks>
    /// 0/100 so that <c>p(v)</c> is directly <c>u(v) × usable</c> and an expectation is a
    /// proportion of <see cref="Usable"/> rather than a number with the 10/90 ramp folded into it.
    /// The one assertion that wants the classic 10/90 — <c>automatic</c>'s inset, which §5.9 states
    /// as "0.10 × usable" — asks for <see cref="ClassicBar"/> instead and says so.
    /// </remarks>
    private static DataBarSpec Axis(DataBarAxisPosition axis) => ClassicBar() with
    {
        AxisPosition = axis,
        MinLength = 0,
        MaxLength = 100,
    };

    /// <summary>Statistics over a column of numbers, the way §4 computes a rule's.</summary>
    private static CfRangeStatistics Over(params double[] values) =>
        CfSheet.Over(CfSheet.OfColumn("A", values), "A1", "A9");

    /// <summary>FS-04 §1's classic default column, as the parse leaves a <c>dataBar</c> with no twin.</summary>
    private static DataBarSpec ClassicBar() => new(
        Min: new Cfvo(CfvoType.Min, Val: null, Gte: true, Formula: null),
        Max: new Cfvo(CfvoType.Max, Val: null, Gte: true, Formula: null),
        Fill: Blue,
        MinLength: 10,
        MaxLength: 90,
        ShowValue: true,
        Gradient: true,
        Border: false,
        BorderColor: null,
        NegativeFill: null,
        NegativeBorderColor: null,
        AxisColor: null,
        Direction: DataBarDirection.Context,
        AxisPosition: DataBarAxisPosition.None,
        NegativeSameAsPositive: true,
        NegativeBorderSameAsPositive: true);

    /// <summary>A <c>dataBar</c> rule, for the members that take one but read nothing off it.</summary>
    private static CfRule Rule() => new(
        Priority: 1,
        Type: CfRuleType.DataBar,
        StopIfTrue: false,
        DxfId: null,
        Ranges: [new CellRange(new CellRef(1, 1), new CellRef(9, 1))],
        Operator: null,
        Text: null,
        TimePeriod: null,
        Rank: null,
        Percent: false,
        Bottom: false,
        AboveAverage: false,
        EqualAverage: false,
        StdDev: null,
        Operands: [],
        ColorScale: null,
        DataBar: ClassicBar(),
        IconSet: null,
        TwinId: null);
}
