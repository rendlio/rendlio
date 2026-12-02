using System.Globalization;
using System.Text;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §5.9's x14 bullets over the two committed <b>probe inputs</b> this front asserts against:
/// <c>CF/open-6-data-bar-automatic-axis</c> — an <c>automatic</c> axis twice and a <c>middle</c> one
/// — and <c>CF/open-11-negative-border-color-absent</c>, whose two bars are bordered.
/// </summary>
/// <remarks>
/// <para><b>Two, not a census of the workbooks that state those bullets.</b> A third does:
/// <c>CF/open-13-x14-cfvo-twin</c> (RE-1179) carries four <c>x14:dataBar</c> elements stating
/// <c>@axisPosition</c>, <c>x14:negativeFillColor</c> and <c>x14:axisColor</c>
/// (<c>CfProbeFixtures.X14Bar</c> and <c>X14FormulaBar</c>). It is out of scope here by the same
/// rule that keeps it out of <see cref="CfFixtureNames.All"/> — it is a rig input, so no module
/// asserts what Rendlio draws for it, and its markup is pinned in <c>CfProbeFixtureTests</c>
/// instead. The clause was "the two … that state them" until RE-1179 authored it and made that
/// a count of three.</para>
/// <para><b>What these two workbooks add that <c>CF/data-bar-x14</c> cannot.</b> They are the only
/// committed x14 bars desktop Excel has actually <em>rendered</em>: the OPEN-6 probe exported this
/// first workbook to PDF and measured the axis off the page's own content stream
/// (<c>docs/internal/oracle-probes/FS-04-open-1-8.md</c> §7). So the assertions below are not only
/// "§5.9's formula, worked through" — two of them compare that formula against what Excel drew for
/// the very bytes in the tree. The render fixture states far more shapes and has no such
/// corroboration for any of them.</para>
/// <para><b>The merge is asserted before the geometry, deliberately.</b> A merge that silently
/// dropped <c>@axisPosition</c> would leave this front drawing §5.9's <c>none</c> geometry for a
/// rule that asks for an axis — a wrong rectangle rather than a gap, which FS-00 §7 ranks worst, and
/// which a geometry assertion alone could not attribute. So each half is stated: what the merge
/// hands over, then what §5.9 makes of it.</para>
/// <para>Neither id is in <see cref="CfFixtureNames.All"/>'s sibling list by accident: they are
/// there so FS-04's determinism and culture sweeps run over twin-merged shapes too.</para>
/// </remarks>
public sealed class DataBarX14ProbeFixtureTests
{
    /// <summary>
    /// The usable width both probe workbooks' columns have, in points — <b>measured</b>, not
    /// derived: OPEN-6's write-up §7.1 read it off the bars themselves ("the leftmost bar starts at
    /// 153.86 and the rightmost ends at 252.53"), which is what lets §7.2's readings be compared
    /// with this module's output at all.
    /// </summary>
    private const double Usable = 98.67;

    /// <summary>The fill both workbooks' classic elements state.</summary>
    private static readonly Rgba Blue = Rgba.FromRgb(0x00_00FFu);

    /// <summary>Their <c>x14:negativeFillColor</c>.</summary>
    private static readonly Rgba Magenta = Rgba.FromRgb(0xFF_00FFu);

    /// <summary>OPEN-11's <c>x14:borderColor</c>, stated by both of its columns.</summary>
    private static readonly Rgba Green = Rgba.FromRgb(0x00_B050u);

    /// <summary>Its <c>x14:negativeBorderColor</c> — stated by the control column only.</summary>
    private static readonly Rgba Amber = Rgba.FromRgb(0xFF_C000u);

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
            // The rest of what these twins state, so that the geometry below is a statement about a
            // spec that really carries the x14 element's attributes. @gradient="0" is the one to
            // read twice: it makes every bar of this workbook a single FillRect, which is what the
            // `rendered` status and the empty warning list downstream turn on.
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
        // x14:negativeBorderColor, which is the shape FS-04 Open 11 exists for — the null and the
        // colour arrive here as two different specs.
        IReadOnlyList<DataBarSpec> bars = Bars(CfFixtureNames.NegativeBorderColorAbsent);

        bars.ShouldAllBe(bar => bar.Border);
        bars.ShouldAllBe(bar => bar.NegativeBorderSameAsPositive == false);
        bars.Select(static bar => bar.BorderColor).ShouldAllBe(color => color == Green);
        bars.Select(static bar => bar.NegativeBorderColor).ShouldBe([null, Amber]);
    }

    [Theory]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis, "A2", -1000.0, -1000.0, 10.0)]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis, "B6", 10.0, -10.0, 10.0)]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis, "C4", 0.0, -1000.0, 10.0)]
    [InlineData(CfFixtureNames.NegativeBorderColorAbsent, "A2", -100.0, -100.0, 100.0)]
    [InlineData(CfFixtureNames.NegativeBorderColorAbsent, "B6", 100.0, -100.0, 100.0)]
    public void Every_bars_slot_carries_the_cells_value_and_section_4s_bounds(
        string fixture,
        string reference,
        double value,
        double barMin,
        double barMax)
    {
        // §3 step 5 gives the cell to the first dataBar rule whose range covers it and §4 resolves
        // that rule's own bounds for it. Asserted before any geometry: every coordinate below is a
        // function of these three numbers, so a wrong bound would move a bar without moving the
        // shape of the answer.
        CfDataBarPlan plan = CfRun.Of(fixture).At(reference).DataBar.ShouldNotBeNull();

        plan.Value.ShouldBe(value);
        plan.BarMin.ShouldBe(barMin);
        plan.BarMax.ShouldBe(barMax);
    }

    [Fact]
    public void The_automatic_axis_lands_where_Excel_drew_it_for_these_bytes()
    {
        // OPEN-6's own reading, and the strongest corroboration this module has for §5.9's
        // `automatic` bullet: over −1000…10 the minimum value's bar spans [0, p(0)], so its WIDTH
        // is the axis position, which is a measurement that does not depend on how the axis line is
        // rendered. The probe read 97.704 pt of a 98.67 pt usable width; §5.9's pure proportion
        // predicts 1000/1010 × 98.67 = 97.6931. Both inside ±0.05 pt of each other.
        CfDataBarGeometry minimum = Geometry(CfFixtureNames.DataBarAutomaticAxis, "A2");

        minimum.Start.ShouldBe(0.0, 1e-9);
        minimum.End.ShouldBe(97.6931, 1e-4);
        minimum.End.ShouldBe(97.704, 0.05);
        minimum.Axis.ShouldNotBeNull().X.ShouldBe(97.6931, 1e-4);

        // The symmetric control, where every candidate reading had to land on half the width — so a
        // miss here would have condemned the probe's frame rather than the FS (write-up §7.4).
        Geometry(CfFixtureNames.DataBarAutomaticAxis, "B2").Axis.ShouldNotBeNull()
            .X.ShouldBe(Usable / 2, 1e-9);

        // And the fact §5.9 records in the same breath as the measurement: at this ratio the
        // positive side is a fraction of a point wide and Excel emitted no rectangle for it, but
        // "nothing below licenses dropping a bar for being narrow". So this front draws it.
        CfDataBarGeometry narrow = Geometry(CfFixtureNames.DataBarAutomaticAxis, "A6");
        narrow.Start.ShouldBe(97.6931, 1e-4);
        narrow.End.ShouldBe(Usable, 1e-9);
        (narrow.End - narrow.Start).ShouldBeGreaterThan(0.0);
    }

    [Fact]
    public void The_middle_axis_and_its_two_smallest_bars_land_where_Excel_drew_them()
    {
        // The same export's column C, which the probe calls "confirmed, incidentally and exactly":
        // §5.9 puts the axis at 0.5 × usable = 49.335 and Excel's line midpoint was 49.32 from the
        // band's leading edge; with M = max(barMax, −barMin) = 1000 it predicts 0.2467 pt for v = 5
        // and 0.4933 pt for v = 10, and Excel drew 0.24 and 0.48.
        Geometry(CfFixtureNames.DataBarAutomaticAxis, "C2").Axis.ShouldNotBeNull()
            .X.ShouldBe(49.335, 1e-9);

        CfDataBarGeometry five = Geometry(CfFixtureNames.DataBarAutomaticAxis, "C5");
        CfDataBarGeometry ten = Geometry(CfFixtureNames.DataBarAutomaticAxis, "C6");

        five.Start.ShouldBe(49.335, 1e-9);
        (five.End - five.Start).ShouldBe(0.246675, 1e-9);
        (ten.End - ten.Start).ShouldBe(0.49335, 1e-9);

        // The negative end of the same column, which the axis reading alone does not cover:
        // −1000 is the whole half-width and −500 is half of it.
        (Geometry(CfFixtureNames.DataBarAutomaticAxis, "C2").End
            - Geometry(CfFixtureNames.DataBarAutomaticAxis, "C2").Start).ShouldBe(49.335, 1e-9);
        (Geometry(CfFixtureNames.DataBarAutomaticAxis, "C3").End
            - Geometry(CfFixtureNames.DataBarAutomaticAxis, "C3").Start).ShouldBe(24.6675, 1e-9);
    }

    [Theory]
    [InlineData("A2", -100.0, false)]
    [InlineData("A6", 100.0, true)]
    [InlineData("B2", -100.0, false)]
    [InlineData("B6", 100.0, true)]
    public void The_bordered_workbook_outlines_each_bar_by_5_9s_ladder(
        string reference,
        double value,
        bool positive)
    {
        // FS-04 Open 11's shape and its control, at golden level. Both columns clear
        // `negativeBarBorderColorSameAsPositive`, so a negative bar reads `NegativeBorderColor` —
        // which column A does not state. Its documented fallback is the negative bar's own fill,
        // and the workbook exists so that the eventual rig reading is a colour and not an
        // impression: the four candidates are four distinct triples, and A's answer here (magenta)
        // is neither the positive border (green) nor the positive fill (blue).
        Rgba expected = positive
            ? Green
            : string.Equals(reference[..1], "A", StringComparison.Ordinal) ? Magenta : Amber;

        CfDataBarGeometry geometry = Geometry(CfFixtureNames.NegativeBorderColorAbsent, reference);

        Value(CfFixtureNames.NegativeBorderColorAbsent, reference).ShouldBe(value);
        geometry.Outline.ShouldBe(expected, customMessage: reference);
        geometry.Bands.ShouldHaveSingleItem().Fill.ShouldBe(positive ? Blue : Magenta);
    }

    [Theory]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis, 3)]
    [InlineData(CfFixtureNames.NegativeBorderColorAbsent, 2)]
    public void Every_solid_bar_of_both_workbooks_is_reported_rendered_and_owes_no_warning(
        string fixture,
        int rules)
    {
        // "Solid (Gradient clear): one FillRect" — nothing about the fill is approximated, so no
        // W2506 and no detail on the rendered entry, once per RULE. Every rule in both workbooks is
        // a dataBar stating @gradient="0".
        //
        // The second entry is FS-04 §1's other x14 bullet, and these two workbooks are the shape it
        // is worded for: every twin here states `autoMin`/`autoMax` over a classic `min`/`max`
        // pair, which Open 13's fallback declines — "the bar renders from the classic pair, and the
        // rule counts one approximated occurrence against the feature its type is registered under,
        // with Open 13 named in the detail". Both entries are the same rules counted for different
        // facts, which is why each carries the full rule count rather than a share of it. A status
        // under any other CF id would be this front saying something about these rules by another
        // name; the F-PARSE and F-STY entries the same report carries are FS-01's, raised before
        // FS-04 sees the sheet.
        CfRunResult run = CfRun.Of(fixture);

        run.Rules.ShouldAllBe(rule => rule.Type == CfRuleType.DataBar);
        run.Warnings.ShouldBeEmpty();

        FeatureEntry entry = run.Feature(Features.F_CF_DataBar, FeatureStatus.Rendered);
        entry.Count.ShouldBe(rules);
        entry.Detail.ShouldBeNull();

        FeatureEntry thresholds = run.Feature(Features.F_CF_DataBar, FeatureStatus.Approximated);
        thresholds.Count.ShouldBe(rules);
        thresholds.Detail.ShouldBe(CfTwinMerge.TwinThresholdsDetail);

        run.Features.Where(static feature => feature.Id.StartsWith("F-CF-", StringComparison.Ordinal))
            .Select(static feature => feature.Status)
            .ShouldBe([FeatureStatus.Rendered, FeatureStatus.Approximated], ignoreOrder: true);
    }

    [Theory]
    [InlineData(CfFixtureNames.DataBarAutomaticAxis)]
    [InlineData(CfFixtureNames.NegativeBorderColorAbsent)]
    public void Both_workbooks_build_identically_run_twice(string fixture) =>

        // FS-00 §3 R4 over the merge and the geometry together. `CfEvaluatorTests`' two determinism
        // sweeps compare resolved facets and reports; neither reads a spec's axis, its border or a
        // coordinate, so a merge that answered differently on a second parse would pass both.
        Describe(fixture).ShouldBe(Describe(fixture));

    /// <summary>Both fixtures' merged specs and every cell's geometry, as one string.</summary>
    private static string Describe(string fixture)
    {
        CfRunResult run = CfRun.Of(fixture);
        var text = new StringBuilder();

        foreach (CfRule rule in run.Rules)
        {
            DataBarSpec bar = rule.DataBar.ShouldNotBeNull();
            text.Append(CultureInfo.InvariantCulture, $"p={rule.Priority} axis={bar.AxisPosition} ");
            text.Append(CultureInfo.InvariantCulture, $"dir={bar.Direction} border={bar.Border} ");
            text.Append(CultureInfo.InvariantCulture, $"grad={bar.Gradient}\n");
        }

        foreach (CellRange range in run.Rules.SelectMany(static rule => rule.Ranges))
        {
            for (int row = range.From.Row1; row <= range.To.Row1; row++)
            {
                string reference = new CellRef(row, range.From.Col1).ToA1();
                CfDataBarGeometry geometry = Geometry(fixture, reference);

                text.Append(CultureInfo.InvariantCulture, $"{reference} {geometry.Start:R} {geometry.End:R} ");
                text.Append(
                    CultureInfo.InvariantCulture,
                    $"{(geometry.Axis is CfBarAxis at ? $"{at.X:R}/{at.Color}" : "-")} ");
                text.Append(CultureInfo.InvariantCulture, $"{geometry.Outline?.ToString() ?? "-"} ");
                text.Append(
                    CultureInfo.InvariantCulture,
                    $"{string.Join(',', geometry.Bands.Select(static band => band.Fill.ToString()))}\n");
            }
        }

        return text.ToString();
    }

    /// <summary>§5.9's geometry for one cell of a probe workbook, at its measured usable width.</summary>
    private static CfDataBarGeometry Geometry(string fixture, string reference) =>
        CfDataBar.Build(
            CfRun.Of(fixture).At(reference).DataBar.ShouldNotBeNull(),
            Usable,
            interiorHeight: 15);

    /// <summary>The cell's cached numeric value, so an expectation names the data it is about.</summary>
    private static double Value(string fixture, string reference) =>
        CfRun.Of(fixture).At(reference).DataBar.ShouldNotBeNull().Value;

    /// <summary>A fixture's merged data-bar specs, in FS-04 §3 step 2's order.</summary>
    private static IReadOnlyList<DataBarSpec> Bars(string fixture) =>
        [.. CfRun.Of(fixture).Rules.Select(static rule => rule.DataBar.ShouldNotBeNull())];
}
