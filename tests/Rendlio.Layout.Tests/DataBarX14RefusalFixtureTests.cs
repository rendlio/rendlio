using Rendlio.Model;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §5.9's three unlanded bullets, over the two committed workbooks that actually state them:
/// <c>CF/open-6-data-bar-automatic-axis</c> — an <c>automatic</c> axis twice and a <c>middle</c> one
/// — and <c>CF/open-11-negative-border-color-absent</c>, whose two bars are bordered.
/// </summary>
/// <remarks>
/// <para><b>The gap this file closes.</b>
/// <see cref="DataBarClassicFixtureTests.A_bar_this_front_cannot_draw_is_reported_by_nobody"/>
/// reaches <see cref="CfDataBar.Renders"/>' false arm by editing the classic fixture's merged specs
/// in memory, because that workbook has no <c>extLst</c>. So the whole refusal — the silence in the
/// report and the geometry builder's throw — rested on a spec this module handed itself. These two
/// workbooks state the attributes in their own bytes, and FS-04 §1's twin merge is what has to carry
/// them from the <c>x14:dataBar</c> element to the spec §5.9 reads.</para>
/// <para><b>Why the merge is asserted here rather than taken on trust.</b> A merge that silently
/// dropped <c>@axisPosition</c> would leave <see cref="CfDataBar.Renders"/> answering <c>true</c>,
/// and this front would then band the bar, count it <c>approximated</c> and draw §5.9's
/// <c>none</c> geometry for a rule that asks for an axis — a wrong rectangle rather than a gap,
/// which is the failure FS-00 §7 ranks worst. An entry-counting assertion cannot tell that apart
/// from the correct answer, so the precondition is stated first and the silence second.</para>
/// <para>Neither id is in <see cref="CfFixtureNames.All"/>'s sibling list by accident: they are
/// there now, so FS-04's determinism and culture sweeps run over the one twin-merged shape the CF
/// fixture set has.</para>
/// </remarks>
public sealed class DataBarX14RefusalFixtureTests
{
    /// <summary>The probe's usable width (FS-04 §5.9, Open 9 §3.2), so a refusal is asked for a real cell.</summary>
    private const double Usable = 132.6;

    /// <summary>The fill both workbooks' classic elements state.</summary>
    private static readonly Rgba Blue = Rgba.FromRgb(0x00_00FFu);

    /// <summary>Their <c>x14:negativeFillColor</c>.</summary>
    private static readonly Rgba Magenta = Rgba.FromRgb(0xFF_00FFu);

    [Fact]
    public void The_twin_merge_hands_this_front_the_axis_positions_those_bars_state()
    {
        // FS-04 §1's twin merge, read at the point §5.9 consumes it: three rules, and the third is
        // `middle` rather than a second `automatic` — a merge keyed on the block instead of on the
        // rule would give all three the first twin's value and hide the difference.
        IReadOnlyList<DataBarSpec> bars = Bars(CfFixtureNames.DataBarAutomaticAxis);

        bars.Select(static bar => bar.AxisPosition).ShouldBe(
        [
            DataBarAxisPosition.Automatic,
            DataBarAxisPosition.Automatic,
            DataBarAxisPosition.Middle,
        ]);

        foreach (DataBarSpec bar in bars)
        {
            // The rest of what these twins state, so that "declined" is a statement about a spec
            // that really carries the x14 element's attributes. @gradient="0" is the one to read
            // twice: it means a bar this front DID draw would be reported `rendered` and owe no
            // W2506, so the silence asserted below is not W2506's absence wearing a disguise.
            bar.Gradient.ShouldBeFalse();
            bar.NegativeSameAsPositive.ShouldBeFalse();
            bar.NegativeFill.ShouldBe(Magenta);
            bar.AxisColor.ShouldBe(Rgba.Black);
            bar.Border.ShouldBeFalse();
            bar.Fill.ShouldBe(Blue);

            // Stated on the classic element here, not defaulted: 0/100 is what these files write.
            (bar.MinLength, bar.MaxLength).ShouldBe((0, 100));
        }
    }

    [Fact]
    public void The_twin_merge_hands_this_front_the_border_those_bars_state()
    {
        // §5.9's `Border` bullet, from bytes. Both rules set it; only the second states an
        // x14:negativeBorderColor, which is the shape FS-04 Open 11 exists for and which the x14
        // child inherits — the null and the colour arrive here as two different specs.
        IReadOnlyList<DataBarSpec> bars = Bars(CfFixtureNames.NegativeBorderColorAbsent);

        bars.ShouldAllBe(bar => bar.Border);
        bars.ShouldAllBe(bar => bar.NegativeBorderSameAsPositive == false);
        bars.Select(static bar => bar.BorderColor).ShouldAllBe(color => color == Rgba.FromRgb(0x00_B050u));
        bars.Select(static bar => bar.NegativeBorderColor)
            .ShouldBe([null, Rgba.FromRgb(0xFF_C000u)]);
    }

    [Theory]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis)]
    [InlineData(CfFixtureNames.NegativeBorderColorAbsent)]
    public void Every_bar_of_both_workbooks_is_one_this_front_declines(string fixture) =>

        // The predicate both the report pass and the geometry builder consult, asked of merged specs
        // this module did not author. Every rule of both files needs a bullet the x14 child owns.
        Bars(fixture).ShouldAllBe(bar => !CfDataBar.Renders(bar));

    [Theory]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis)]
    [InlineData(CfFixtureNames.NegativeBorderColorAbsent)]
    public void A_declined_bar_owes_the_report_no_data_bar_occurrence(string fixture)
    {
        // FS-04 §3's collection pass reports nothing for a bar this front cannot draw: counting one
        // `rendered` would be the module claiming to have honoured a §5.9 bullet it declines. Every
        // rule in both workbooks is a dataBar, so the claim is stated over the whole CF area rather
        // than over F-CF-data-bar alone — an occurrence under any other CF id would be this front
        // saying something about these rules by another name. The F-PARSE and F-STY entries the
        // same report carries are FS-01's, raised before FS-04 sees the sheet.
        CfRunResult run = CfRun.Of(fixture);

        run.Rules.ShouldAllBe(rule => rule.Type == CfRuleType.DataBar);
        run.Features.Where(static entry => entry.Id.StartsWith("F-CF-", StringComparison.Ordinal))
            .ShouldBeEmpty();
        run.Warnings.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis, "A2", -1000.0, -1000.0, 10.0)]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis, "B6", 10.0, -10.0, 10.0)]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis, "C4", 0.0, -1000.0, 10.0)]
    [InlineData(CfFixtureNames.NegativeBorderColorAbsent, "A2", -100.0, -100.0, 100.0)]
    [InlineData(CfFixtureNames.NegativeBorderColorAbsent, "B6", 100.0, -100.0, 100.0)]
    public void A_declined_bar_still_takes_the_cells_slot_with_section_4s_bounds(
        string fixture,
        string reference,
        double value,
        double barMin,
        double barMax)
    {
        // The seam the x14 child inherits, and the reason the refusal lives in the geometry builder
        // rather than in the evaluator: §3 step 5 gives the cell to the first dataBar rule whose
        // range covers it, which is a fact about the FILE and not about what this front can draw.
        // So the slot is claimed and §4's bounds are resolved for it — dropping the plan instead
        // would hand the cell to a later rule that Excel never applies.
        CfDataBarPlan plan = CfRun.Of(fixture).At(reference).DataBar.ShouldNotBeNull();

        plan.Value.ShouldBe(value);
        plan.BarMin.ShouldBe(barMin);
        plan.BarMax.ShouldBe(barMax);
    }

    [Theory]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis, "A2", "AxisPosition = automatic")]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis, "C2", "AxisPosition = middle")]
    [InlineData(CfFixtureNames.NegativeBorderColorAbsent, "A2", "AxisPosition = automatic")]
    public void Building_geometry_for_a_declined_bar_names_the_bullet_it_needs(
        string fixture,
        string reference,
        string bullet)
    {
        // Asked of the evaluator's OWN plan rather than a constructed one, which is what makes this
        // the end-to-end statement: parse, merge, evaluate, then refuse — with the message naming
        // which half of §5.9 is missing rather than leaving a reader to guess.
        //
        // `open-11`'s bars are bordered AND `automatic`, and the axis is what is named: §5.9 states
        // the axis bullets before the border one and the message follows that order.
        CfDataBarPlan plan = CfRun.Of(fixture).At(reference).DataBar.ShouldNotBeNull();

        NotSupportedException thrown = Should.Throw<NotSupportedException>(() =>
            CfDataBar.Build(plan, Usable, 15));

        thrown.Message.ShouldContain(bullet, Case.Sensitive);
        thrown.Message.ShouldContain("§5.9", Case.Sensitive);
    }

    [Theory]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis)]
    [InlineData(CfFixtureNames.NegativeBorderColorAbsent)]
    public void Both_workbooks_decline_identically_run_twice(string fixture)
    {
        // FS-00 §3 R4 on the refusal itself. `CfEvaluatorTests`' two determinism sweeps compare
        // resolved facets and reports; neither reads a spec's axis, its border or the message a
        // refusal carries, so a merge that answered differently on a second parse would pass both.
        Describe(fixture).ShouldBe(Describe(fixture));
    }

    /// <summary>Both fixtures' merged specs and their refusals, as one string.</summary>
    private static string Describe(string fixture)
    {
        CfRunResult run = CfRun.Of(fixture);
        return string.Join('\n', run.Rules.Select(static rule =>
        {
            DataBarSpec bar = rule.DataBar!;
            string refusal = Should.Throw<NotSupportedException>(() =>
                CfDataBar.Build(new CfDataBarPlan(rule, bar, 1, 0, 2), Usable, 15)).Message;

            return $"p={rule.Priority} axis={bar.AxisPosition} dir={bar.Direction} "
                + $"border={bar.Border} grad={bar.Gradient} renders={CfDataBar.Renders(bar)} {refusal}";
        }));
    }

    /// <summary>A fixture's merged data-bar specs, in FS-04 §3 step 2's order.</summary>
    private static IReadOnlyList<DataBarSpec> Bars(string fixture) =>
        [.. CfRun.Of(fixture).Rules.Select(static rule => rule.DataBar.ShouldNotBeNull())];
}
