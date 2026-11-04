using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/color-scale</c> — FS-04 §5.8 asserted against the committed bytes: the
/// thresholds, the monotone clamp, step 1's normative ordering, and the exact 8-bit sRGB every
/// numeric cell of nine scales is filled with.
/// </summary>
/// <remarks>
/// <para>One scale per column and one column per question, so a colour that is wrong is wrong for a
/// named reason. The expected values are written out as channel triples rather than derived from
/// the section's formula — a test that re-implemented <c>lerp</c> would agree with any
/// implementation of it, including a wrong one — and each column's arithmetic is shown in the
/// comment above its rows so the numbers can be checked by hand against §5.8.</para>
/// <para>Every colour below is opaque: §5.8 states alpha 255 for the interpolation and FS-01 §6.7
/// resolves the stated endpoints opaque, so <see cref="Rgba.FromRgb(byte, byte, byte)"/> is the
/// whole expected value.</para>
/// </remarks>
public sealed class ColorScaleFixtureTests
{
    /// <summary>The priority each column's colour scale states.</summary>
    private const int MinMax = 1;
    private const int Num = 2;
    private const int Percentile = 3;
    private const int Percent = 4;
    private const int FormulaLiteral = 5;
    private const int ClampDown = 6;
    private const int ClampUp = 7;
    private const int DegenerateTwo = 8;
    private const int DegenerateThree = 9;

    /// <summary>The dxf rule under column A, which claims <c>font.bold</c> and <c>fill</c>.</summary>
    private const int CompetingDxf = 20;

    /// <summary>
    /// The <c>c(m−1)</c> of every scale but column E's — sRGB(0, 0, 255), and the answer FS-04
    /// Open 8 measured for a degenerate domain.
    /// </summary>
    private static readonly Rgba High = Rgba.FromRgb(0, 0, 255);

    /// <summary>The nine scales' <c>@sqref</c>, in priority order — a field because CA1861 is on.</summary>
    private static readonly string[] ScaleRanges =
        ["A1:A9", "B1:B5", "C1:C5", "D1:D5", "E1:E3", "F1:F4", "G1:G3", "H1:H3", "I1:I3"];

    [Fact]
    public void The_sheet_states_nine_colour_scales_and_the_dxf_that_competes_with_the_first()
    {
        // The rules as FS-01 parsed them, before any of §5.8 runs: nine colorScale rules in
        // priority order, each with the cfvo types and colour count its column needs. A fixture
        // whose markup drifted would otherwise answer a different question than this file claims.
        CfRunResult run = Run();

        run.Rules.Select(static rule => (rule.Priority, rule.Type, Stops(rule))).ShouldBe(
        [
            (MinMax, CfRuleType.ColorScale, "Min,Max"),
            (Num, CfRuleType.ColorScale, "Num=20,Num=60"),
            (Percentile, CfRuleType.ColorScale, "Min,Percentile=50,Max"),
            (Percent, CfRuleType.ColorScale, "Percent=0,Percent=25,Percent=100"),
            (FormulaLiteral, CfRuleType.ColorScale, "Formula=0,Num=2"),
            (ClampDown, CfRuleType.ColorScale, "Num=0,Num=80,Num=40"),
            (ClampUp, CfRuleType.ColorScale, "Num=20,Num=5,Num=60"),
            (DegenerateTwo, CfRuleType.ColorScale, "Min,Max"),
            (DegenerateThree, CfRuleType.ColorScale, "Min,Percentile=50,Max"),
            (CompetingDxf, CfRuleType.NotContainsBlanks, string.Empty),
        ]);

        // Equal counts, which is what makes §5.8's m defined for all nine — OPEN-26's refusal is
        // the other case, and this fixture deliberately holds none of it.
        foreach (ColorScaleSpec scale in run.Rules.Select(Scale).OfType<ColorScaleSpec>())
        {
            scale.Colors.Count.ShouldBe(scale.Cfvos.Count);
        }
    }

    [Theory]

    // §4 resolution, then §5.8's clamp. The two clamp columns are the rows that differ from what
    // their cfvos state: F's mid 80 is pulled down onto its max 40, G's mid 5 pushed up onto its
    // min 20. Everything else resolves and stays.
    [InlineData(MinMax, new[] { 0d, 100d }, "min/max over 0..100")]
    [InlineData(Num, new[] { 20d, 60d }, "the literals, which the data reaches at neither end")]
    [InlineData(Percentile, new[] { 0d, 20d, 100d }, "percentile 50 of [0,10,20,30,100] is v[2]")]
    [InlineData(Percent, new[] { 20d, 30d, 60d }, "min + p/100 x (max - min) over 20..60")]
    [InlineData(FormulaLiteral, new[] { 0d, 2d }, "a formula cfvo whose @val is a bare literal")]
    [InlineData(ClampDown, new[] { 0d, 40d, 40d }, "clamp(80, 0, 40) = 40")]
    [InlineData(ClampUp, new[] { 20d, 20d, 60d }, "clamp(5, 20, 60) = 20")]
    [InlineData(DegenerateTwo, new[] { 7d, 7d }, "every value equal")]
    [InlineData(DegenerateThree, new[] { 7d, 7d, 7d }, "every value equal, three stops")]
    public void The_thresholds_are_section_4s_resolution_clamped_monotone(
        int priority,
        double[] expected,
        string what)
    {
        Thresholds(priority).ShouldBe(expected, customMessage: what);
    }

    [Theory]

    // Column A — 2-colour min/max, red -> blue, over 0, 25, 50, 75, 100.
    //   A1  v <= t0                                      -> c0
    //   A2  f = 0.25  R 255-63.75 = 191.25 -> 191 | B 63.75 -> 64
    //   A3  f = 0.50  R 127.5 -> 128       | B 127.5 -> 128
    //   A4  f = 0.75  R 63.75 -> 64        | B 191.25 -> 191
    //   A5  v >= t1                                      -> c1
    [InlineData("A1", 255, 0, 0, "the minimum takes c0")]
    [InlineData("A2", 191, 0, 64, "a quarter of the way")]
    [InlineData("A3", 128, 0, 128, "the midpoint")]
    [InlineData("A4", 64, 0, 191, "three quarters")]
    [InlineData("A5", 0, 0, 255, "the maximum takes c1")]

    // Column B — 2-colour num 20 / num 60, over 0, 20, 40, 60, 80. Step 1 answers four of five.
    [InlineData("B1", 255, 0, 0, "below t0")]
    [InlineData("B2", 255, 0, 0, "exactly t0")]
    [InlineData("B3", 128, 0, 128, "the midpoint of the stated interval")]
    [InlineData("B4", 0, 0, 255, "exactly t1")]
    [InlineData("B5", 0, 0, 255, "above t1")]

    // Column C — 3-colour min / percentile 50 / max, red -> green -> blue, over 0, 10, 20, 30, 100.
    //   C2  i = 0, f = 0.5    R 127.5 -> 128 | G 127.5 -> 128
    //   C3  i = 0, f = 1                                 -> c1 exactly
    //   C4  i = 1, f = 0.125  G 255-31.875 = 223.125 -> 223 | B 31.875 -> 32
    [InlineData("C1", 255, 0, 0, "the minimum")]
    [InlineData("C2", 128, 128, 0, "halfway to the mid")]
    [InlineData("C3", 0, 255, 0, "on the mid threshold")]
    [InlineData("C4", 0, 223, 32, "an eighth past the mid")]
    [InlineData("C5", 0, 0, 255, "the maximum")]

    // Column D — 3-colour percent 0 / 25 / 100 over 20..60, so t = 20, 30, 60.
    //   D3  i = 1, f = 1/3    G 255-85 = 170 | B 85
    //   D4  i = 1, f = 2/3    G 85           | B 170
    [InlineData("D1", 255, 0, 0, "percent 0 is the minimum, not zero")]
    [InlineData("D2", 0, 255, 0, "on the percent-25 threshold")]
    [InlineData("D3", 0, 170, 85, "a third past it")]
    [InlineData("D4", 0, 85, 170, "two thirds past it")]
    [InlineData("D5", 0, 0, 255, "percent 100 is the maximum")]

    // Column F — the clamp pulls the mid down onto the max, so the whole scale is [0, 40].
    //   Unclamped this cell would be f = 20/80 = 0.25 and sRGB(191, 64, 0).
    [InlineData("F1", 255, 0, 0, "the minimum")]
    [InlineData("F2", 128, 128, 0, "halfway to the CLAMPED mid, not to the stated 80")]
    [InlineData("F3", 0, 0, 255, "on the collapsed mid/max pair")]
    [InlineData("F4", 0, 0, 255, "above it")]

    // Column G — the clamp pushes the mid up onto the min, so the whole scale is [20, 60].
    //   Unclamped this cell would be i = 1 over [5, 60], f = 35/55, and sRGB(0, 93, 162).
    [InlineData("G1", 255, 0, 0, "the minimum")]
    [InlineData("G2", 0, 128, 128, "halfway from the CLAMPED mid to the max")]
    [InlineData("G3", 0, 0, 255, "the maximum")]
    public void A_numeric_cell_is_filled_with_section_5_8s_exact_sRGB(
        string reference,
        byte red,
        byte green,
        byte blue,
        string what)
    {
        Run().ScaleFill(reference).ShouldBe(Rgba.FromRgb(red, green, blue), customMessage: what);
    }

    [Theory]

    // §5.8 step 3 rounds, and the section states no midpoint mode; this child's clarification does.
    // Against a black c0 at f = 0.5, column E's c1 puts two channels exactly on a half whose
    // half-to-even answer differs -- 126.5 -> 126 and 124.5 -> 124 -- and a third, 127.5 -> 128,
    // where the two modes agree. The third is the control: it fails too if the arithmetic is wrong
    // rather than the rounding.
    [InlineData("E1", 0, 0, 0, "c0, black")]
    [InlineData("E2", 127, 125, 128, "126.5, 124.5 and 127.5 rounded half away from zero")]
    [InlineData("E3", 253, 249, 255, "c1")]
    public void A_channel_landing_on_a_half_rounds_away_from_zero(
        string reference,
        byte red,
        byte green,
        byte blue,
        string what)
    {
        Run().ScaleFill(reference).ShouldBe(Rgba.FromRgb(red, green, blue), customMessage: what);
    }

    [Theory]

    // FS-04 Open 8, resolved by measurement: when every value in scope is equal the clamp collapses
    // every threshold onto one and BOTH of step 1's tests hold. Excel paints the maximum colour, so
    // the order of the two tests is normative -- reversing them gives sRGB(255, 0, 0) here.
    [InlineData("H1", "2-colour")]
    [InlineData("H2", "2-colour")]
    [InlineData("H3", "2-colour")]
    [InlineData("I1", "3-colour")]
    [InlineData("I2", "3-colour")]
    [InlineData("I3", "3-colour")]
    public void A_domain_whose_values_are_all_equal_takes_the_maximum_colour(string reference, string arity)
    {
        Run().ScaleFill(reference).ShouldBe(High, customMessage: arity);
    }

    [Theory]

    // §5.8: "Only NUMERIC cells receive a fill." Text, Boolean and Error are inside column A's
    // sqref and inside its statistics domain, and none of them is filled -- which is visible as a
    // difference rather than as an absence, because the dxf rule under the scale fills them
    // instead.
    [InlineData("A6", "an inline string")]
    [InlineData("A7", "a cached boolean")]
    [InlineData("A8", "a cached error")]
    public void A_non_numeric_cell_takes_the_dxfs_fill_because_the_scale_declined_it(
        string reference,
        string what)
    {
        CfFacetClaim fill = Run().At(reference).Claim(CfFacet.Fill).ShouldNotBeNull(what);

        fill.Priority.ShouldBe(CompetingDxf, what);
        fill.Dxf.ShouldNotBeNull(what);
        fill.ScaleFill.ShouldBeNull(what);
    }

    [Fact]
    public void A_blank_cell_the_scale_covers_matches_nothing_at_all()
    {
        // Row 9 states no cell, so A9 is FS-01 §4.1's Blank. The scale declines it for §5.8's
        // reason and `notContainsBlanks` for §5.3's, which is the one cell of the column with no
        // claim of any kind.
        Run().At("A9").ShouldBe(CfResolvedFacets.None);
    }

    [Fact]
    public void The_scale_claims_the_fill_facet_at_its_own_priority_and_leaves_the_dxf_the_bold()
    {
        // §6: "a matched colorScale claims the `fill` facet at its rule's priority" -- the same
        // facet the dxf's <fill> claims, so the two compete for one. The scale is at priority 1 and
        // the dxf at 20, so the scale wins the fill and the dxf keeps font.bold; the claim carries
        // the interpolated colour and no dxf, because §5.8's arithmetic is where its value is from.
        CfResolvedFacets resolved = Run().At("A2");

        resolved.Claims.Select(static claim => (claim.Facet, claim.Priority))
            .ShouldBe([(CfFacet.Fill, MinMax), (CfFacet.FontBold, CompetingDxf)]);

        CfFacetClaim fill = resolved.Claim(CfFacet.Fill).ShouldNotBeNull();
        fill.Rule.Type.ShouldBe(CfRuleType.ColorScale);
        fill.Dxf.ShouldBeNull();
        fill.ScaleFill.ShouldBe(Rgba.FromRgb(191, 0, 64));
    }

    [Theory]

    // §6 step 3, over the same nine columns: the colour the claim carries is the colour the cell
    // composes to. This is the assertion that would have caught §5.8's answer being computed and
    // then dropped — every per-cell test above reads the claim, and a claim nothing composes is a
    // colour no cell is painted with.
    [InlineData("A1")]
    [InlineData("A3")]
    [InlineData("B3")]
    [InlineData("C4")]
    [InlineData("D3")]
    [InlineData("E2")]
    [InlineData("F2")]
    [InlineData("G2")]
    [InlineData("H1")]
    [InlineData("I1")]
    public void The_composed_cell_takes_the_colour_its_claim_carries(string reference)
    {
        CfRunResult run = Run();
        Rgba scale = run.ScaleFill(reference).ShouldNotBeNull(reference);

        run.ComposedAt(reference).Fill.ShouldBe(scale, customMessage: reference);
    }

    [Fact]
    public void The_composed_cell_A2_takes_the_exact_colour_and_keeps_the_base_it_did_not_claim()
    {
        // The one cell written out rather than compared against itself: sRGB(191, 0, 64) is §5.8's
        // answer for A2 and it has to reach the composed format as that number, not merely as
        // whatever the claim happened to hold. The bold beside it is the dxf's — the scale won
        // `fill` at priority 1 and the dxf at 20 kept `font.bold`, so composing proves the claim
        // SET rather than that both agreed.
        CfCellFormat composed = Run().ComposedAt("A2");

        composed.Fill.ShouldBe(Rgba.FromRgb(191, 0, 64));
        composed.Bold.ShouldBe(true);
    }

    [Theory]

    // §5.8 declines a non-numeric cell, so the dxf under it wins `fill` and the composed colour is
    // the dxf's own. The negative half of the theory above: a composer that painted a scale colour
    // here would be painting a cell §5.8 did not answer for.
    //
    // The colour is opaque BLACK, not the FFEB9C the dxf's markup shows. That dxf states a `solid`
    // patternFill carrying only a `bgColor`, and FS-01 §6.5's own measured rule for that shape is
    // that it paints black — the omitted `fgColor` takes §6.7 rule 1's text default and the
    // background is never substituted for it (Fill.Pattern's remarks; OPEN-7 resolved). Asserted as
    // the number rather than against the dxf, so this reads as the cross-module fact it is.
    [InlineData("A6", "an inline string")]
    [InlineData("A7", "a cached boolean")]
    [InlineData("A8", "a cached error")]
    public void A_non_numeric_cell_composes_the_dxfs_fill_and_not_a_scale_colour(
        string reference,
        string what)
    {
        Run().ComposedAt(reference).Fill.ShouldBe(Rgba.Black, customMessage: what);
    }

    [Fact]
    public void Every_scale_is_reported_rendered_once_and_the_run_raises_no_warning()
    {
        // FS-09: one occurrence per rule, not per cell it fills -- the cadence §3 step 6 and W2503
        // already set. Nine scales, count nine, one location each, and no detail: nothing in this
        // workbook is a deviation, and a `rendered` entry that carried one would be naming a
        // deviation that is not there. A run that warned about it would be doing the same.
        CfRunResult run = Run();
        FeatureEntry entry = run.Feature(Features.F_CF_ColorScale, FeatureStatus.Rendered);

        entry.Count.ShouldBe(9);
        entry.Detail.ShouldBeNull();
        entry.LocationsTruncated.ShouldBeFalse();
        entry.Locations.ShouldBe(
        [
            .. ScaleRanges.Select(static sqref =>
                ReportLocation.ForCell(CfFixtureNames.ColorScaleSheet, sqref)),
        ]);

        run.HasFeature(Features.F_CF_ColorScale, FeatureStatus.Unsupported).ShouldBeFalse();
        run.Warnings.Select(static warning => warning.Code).ShouldBeEmpty();
    }

    [Fact]
    public void The_same_sheet_fills_the_same_colours_twice()
    {
        // FS-00 §3 R4, and not a formality: §5.8's thresholds are built lazily on the first cell
        // that asks for them, so "the ramp was already there" is a second path through this code --
        // and a percentile forces §4's sort, which is a third.
        Describe().ShouldBe(Describe());
    }

    [Fact]
    public void The_colours_do_not_depend_on_which_cell_asked_first()
    {
        // The other half of the laziness: one evaluator answering the whole scope has to agree with
        // one evaluator per cell. A ramp accumulated as cells were visited, rather than built over
        // the rule's own domain, would differ here and nowhere else.
        CfRunResult shared = Run();

        foreach (string reference in Scope())
        {
            CfRun.Of(CfFixtureNames.ColorScale)
                .ScaleFill(reference)
                .ShouldBe(shared.ScaleFill(reference), customMessage: reference);
        }
    }

    /// <summary>A rule's <c>colorScale</c>, or <see langword="null"/> when it states none.</summary>
    private static ColorScaleSpec? Scale(CfRule rule) => rule.ColorScale;

    /// <summary>One rule's <c>cfvo</c>s as <c>Type[=val]</c>, comma-separated in document order.</summary>
    private static string Stops(CfRule rule) => rule.ColorScale is not ColorScaleSpec scale
        ? string.Empty
        : string.Join(',', scale.Cfvos.Select(static cfvo => cfvo.Val is double value
            ? string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{cfvo.Type}={value}")
            : cfvo.Type.ToString()));

    /// <summary>§5.8's resolved and clamped thresholds for one of the sheet's rules.</summary>
    private static IReadOnlyList<double> Thresholds(int priority)
    {
        CfRunResult run = Run();
        CfRule rule = run.Rules.Single(candidate => candidate.Priority == priority);
        ColorScaleSpec scale = rule.ColorScale.ShouldNotBeNull();

        return CfColorScaleRamp
            .Build(scale, run.Evaluator.StatisticsFor(rule))
            .ShouldNotBeNull()
            .Thresholds;
    }

    /// <summary>Every cell any of the nine scales covers, in address order.</summary>
    private static IEnumerable<string> Scope()
    {
        (char Column, int Rows)[] columns =
            [('A', 9), ('B', 5), ('C', 5), ('D', 5), ('E', 3), ('F', 4), ('G', 3), ('H', 3), ('I', 3)];

        return columns.SelectMany(static column => Enumerable
            .Range(1, column.Rows)
            .Select(row => string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"{column.Column}{row}")));
    }

    /// <summary>The scope's fills as one string — the determinism check's subject.</summary>
    private static string Describe()
    {
        CfRunResult run = Run();
        return string.Join(
            '\n',
            Scope().Select(reference => reference + " " + (run.ScaleFill(reference)?.ToString() ?? "-")));
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.ColorScale);
}
