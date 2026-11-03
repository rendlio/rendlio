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
            Min = new Cfvo(CfvoType.Num, 10, Gte: true),
            Max = new Cfvo(CfvoType.Num, 2, Gte: true),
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
        geometry.AxisX.ShouldBeNull();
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
    [InlineData(DataBarAxisPosition.None, DataBarDirection.Context, false, true)]
    [InlineData(DataBarAxisPosition.None, DataBarDirection.LeftToRight, false, true)]
    [InlineData(DataBarAxisPosition.Automatic, DataBarDirection.Context, false, false)]
    [InlineData(DataBarAxisPosition.Middle, DataBarDirection.Context, false, false)]
    [InlineData(DataBarAxisPosition.None, DataBarDirection.RightToLeft, false, false)]
    [InlineData(DataBarAxisPosition.None, DataBarDirection.Context, true, false)]
    public void Renders_covers_the_none_branch_left_to_right_and_unbordered(
        DataBarAxisPosition axis,
        DataBarDirection direction,
        bool border,
        bool expected)
    {
        // §5.9's Context row is not a gap: the section resolves it to LTR at M1 and defers RTL to
        // M5, so a bar carrying it is fully specified. The other three rows each need a bullet the
        // x14 child owns, and none of them is reachable without an x14 twin.
        CfDataBar.Renders(ClassicBar() with
        {
            AxisPosition = axis,
            Direction = direction,
            Border = border,
        }).ShouldBe(expected);
    }

    [Theory]
    [InlineData(DataBarAxisPosition.Automatic, DataBarDirection.Context, false, "AxisPosition = automatic")]
    [InlineData(DataBarAxisPosition.Middle, DataBarDirection.Context, false, "AxisPosition = middle")]
    [InlineData(DataBarAxisPosition.None, DataBarDirection.RightToLeft, false, "Direction = rightToLeft")]
    [InlineData(DataBarAxisPosition.None, DataBarDirection.Context, true, "Border")]
    public void Building_a_bar_the_x14_child_owns_refuses_and_names_the_bullet(
        DataBarAxisPosition axis,
        DataBarDirection direction,
        bool border,
        string bullet)
    {
        // A refusal rather than an approximation: a wrong rectangle drawn silently is what FS-00 §7
        // forbids hardest, and the message has to say which bullet so a reader is not left guessing
        // which half of §5.9 is missing.
        DataBarSpec bar = ClassicBar() with
        {
            AxisPosition = axis,
            Direction = direction,
            Border = border,
        };

        NotSupportedException thrown = Should.Throw<NotSupportedException>(() =>
            CfDataBar.Build(new CfDataBarPlan(Rule(), bar, 50, 0, 100), Usable, 15));

        thrown.Message.ShouldContain(bullet, Case.Sensitive);
        thrown.Message.ShouldContain("§5.9", Case.Sensitive);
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
        Should.Throw<ArgumentNullException>(static () => CfDataBar.Renders(null!));
        Should.Throw<ArgumentNullException>(static () => CfDataBar.FillFor(null!, 1));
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
            geometry.AxisX is double axis ? Round(axis) : "-",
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

    /// <summary>Statistics over a column of numbers, the way §4 computes a rule's.</summary>
    private static CfRangeStatistics Over(params double[] values) =>
        CfSheet.Over(CfSheet.OfColumn("A", values), "A1", "A9");

    /// <summary>FS-04 §1's classic default column, as the parse leaves a <c>dataBar</c> with no twin.</summary>
    private static DataBarSpec ClassicBar() => new(
        Min: new Cfvo(CfvoType.Min, Val: null, Gte: true),
        Max: new Cfvo(CfvoType.Max, Val: null, Gte: true),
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
