using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/data-bar-x14</c> — FS-04 §5.9's x14 half asserted against the committed
/// bytes: the three axis positions over positive-only, negative-only and zero-spanning data, both
/// gradient arms, the negative-fill and border ladders, the <c>rightToLeft</c> mirror, and §1's twin
/// key at golden level.
/// </summary>
/// <remarks>
/// <para><b>Interior dimensions are inputs.</b> §5.9's <c>usable</c> is the cell interior's width
/// and FS-03 owns it; that front's pagination has not landed, so the dimensions are stated here and
/// the geometry is pinned <em>for them</em>. <see cref="Usable"/> is the classic fixture's own —
/// the width the Open 9 probe's five bar widths fit — and the fourteen columns are all 24 characters
/// wide, so every number below is directly comparable with
/// <see cref="DataBarClassicFixtureTests"/>'s.</para>
/// <para><b>Every expectation is §5.9's formula worked through</b>, not this module's output
/// recorded. Where two readings of the section would agree on a cell the fixture states a second
/// cell where they do not: the <c>middle</c> blocks run over asymmetric data because
/// <c>automatic</c> and <c>middle</c> coincide on symmetric data, and the mirrored blocks likewise,
/// because <c>usable − x</c> is the identity at half the width.</para>
/// <para><b>This is the golden-level pin for FS-04 §1's twin-merge child too.</b> Column K's
/// <c>xm:sqref</c> is spelt in two pieces against a classic <c>@sqref</c> of one and must merge;
/// column L's names four of its block's five rows and must not, leaving W2514 and the classic
/// attributes. Both are stated as geometry as well as as attributes, because a merge that silently
/// dropped <c>@axisPosition</c> would leave this front drawing a plausible rectangle for the wrong
/// branch.</para>
/// </remarks>
public sealed class DataBarX14FixtureTests
{
    /// <summary>
    /// The cell interior width every geometry assertion is stated for, in points — the
    /// <c>usable</c> the Open 9 probe's five widths fit (write-up §3.2), and the width of all
    /// fourteen of this workbook's columns.
    /// </summary>
    private const double Usable = 132.6;

    /// <summary>The interior height every row of this workbook has: the 15 pt sheet default.</summary>
    private const double InteriorHeight = 15;

    /// <summary>FS-04's Fixtures table: "bar start and end x ±0.05 pt".</summary>
    private const double Tolerance = 0.05;

    /// <summary>The fill all fourteen classic elements state: pure blue, <c>FF0000FF</c>.</summary>
    private static readonly Rgba Blue = Rgba.FromRgb(0x00_00FFu);

    /// <summary>
    /// Every data cell: its address, its cached value, and the bar §5.9 draws for it — <c>Start</c>
    /// and <c>End</c> in points at <see cref="Usable"/>.
    /// </summary>
    public static TheoryData<string, double, double, double> Cells => new()
    {
        // A — automatic over data spanning zero, 0/100. The bar spans [min(p(0),p(v)),
        // max(p(0),p(v))] with p(0) = 66.3, so the ZERO cell's bar is the zero-width one and the
        // extremes reach the two edges. Under `none` A4 would be half the ramp and A2 nothing.
        { "A2", -100, 0, 66.3 },
        { "A3", -50, 33.15, 66.3 },
        { "A4", 0, 66.3, 66.3 },
        { "A5", 50, 66.3, 99.45 },
        { "A6", 100, 66.3, 132.6 },

        // B — automatic over positive-only data on the classic 10/90 the twin does not override:
        // barMin ≥ 0, so every bar starts at p(barMin) = 0.10 × usable and the MINIMUM's bar is the
        // zero-width one. This is the block that fails if x14's own 0/100 defaults materialise.
        { "B2", 0, 13.26, 13.26 },
        { "B3", 25, 13.26, 39.78 },
        { "B4", 50, 13.26, 66.3 },
        { "B5", 75, 13.26, 92.82 },
        { "B6", 100, 13.26, 119.34 },

        // C — automatic over data running up to zero, 0/100: barMax ≤ 0, so the bar is
        // [p(v), p(barMax)] and it is the MAXIMUM's bar that is zero-width. The mirror image of B,
        // and the arm a reading of `automatic` as one formula gets backwards.
        { "C2", -100, 0, 132.6 },
        { "C3", -75, 33.15, 132.6 },
        { "C4", -50, 66.3, 132.6 },
        { "C5", -25, 99.45, 132.6 },
        { "C6", 0, 132.6, 132.6 },

        // D — middle over the same lopsided data column G runs under `automatic`. axisX is half the
        // width whatever the data, and M = max(20, 100) = 100 — so the positive side reaches a fifth
        // of the half-width where `automatic` would have put the axis at 110.5 and filled it.
        { "D2", -100, 0, 66.3 },
        { "D3", -50, 33.15, 66.3 },
        { "D4", 0, 66.3, 66.3 },
        { "D5", 10, 66.3, 72.93 },
        { "D6", 20, 66.3, 79.56 },

        // E — middle over negative-only data: every bar is on the axis's left, and M is 100 from
        // −barMin against a barMax of −10.
        { "E2", -100, 0, 66.3 },
        { "E3", -75, 16.575, 66.3 },
        { "E4", -50, 33.15, 66.3 },
        { "E5", -25, 49.725, 66.3 },
        { "E6", -10, 59.67, 66.3 },

        // F — none, mirrored, on the 0/100 the twin DOES state over a classic 10/90. Every bar ends
        // at the interior's right edge because that is where `rightToLeft` puts the leading one; the
        // minimum's is zero-width, which is the half that fails if the override is dropped.
        { "F2", 0, 132.6, 132.6 },
        { "F3", 25, 99.45, 132.6 },
        { "F4", 50, 66.3, 132.6 },
        { "F5", 75, 33.15, 132.6 },
        { "F6", 100, 0, 132.6 },

        // G — automatic, mirrored, over −100…20: p(0) is 110.5 of 132.6, so the mirror moves the
        // axis to 22.1 and every bar with it. Symmetric data would have hidden the mirror entirely.
        { "G2", -100, 22.1, 132.6 },
        { "G3", -50, 22.1, 77.35 },
        { "G4", 0, 22.1, 22.1 },
        { "G5", 10, 11.05, 22.1 },
        { "G6", 20, 0, 22.1 },

        // H, I, J, N — the four bordered blocks, all `none` over the same data at 0/100, so the four
        // differ in their outline colour and in nothing else. The rectangle is asserted once per
        // block anyway: an outline is drawn on the bar's own rect, so a wrong rect is a wrong
        // outline.
        { "H2", -100, 0, 0 },
        { "H3", -50, 0, 33.15 },
        { "H4", 0, 0, 66.3 },
        { "H5", 50, 0, 99.45 },
        { "H6", 100, 0, 132.6 },
        { "I2", -100, 0, 0 },
        { "I3", -50, 0, 33.15 },
        { "I4", 0, 0, 66.3 },
        { "I5", 50, 0, 99.45 },
        { "I6", 100, 0, 132.6 },
        { "J2", -100, 0, 0 },
        { "J3", -50, 0, 33.15 },
        { "J4", 0, 0, 66.3 },
        { "J5", 50, 0, 99.45 },
        { "J6", 100, 0, 132.6 },
        { "N2", -100, 0, 0 },
        { "N3", -50, 0, 33.15 },
        { "N4", 0, 0, 66.3 },
        { "N5", 50, 0, 99.45 },
        { "N6", 100, 0, 132.6 },

        // K — middle over positive-only data, and §1's split xm:sqref. M = max(40, −10) = 40, so
        // the maximum reaches the right edge. A twin that failed to merge would leave `none` and
        // put K2's bar at [0, 0] instead of [66.3, 82.875].
        { "K2", 10, 66.3, 82.875 },
        { "K3", 20, 66.3, 99.45 },
        { "K4", 30, 66.3, 116.025 },
        { "K5", 40, 66.3, 132.6 },

        // L — the unmatchable twin's block, which therefore renders on §1's classic default column:
        // `none`, 10/90, from the leading edge. Identical to CF/data-bar-classic's column A, which
        // is the point — the twin asked for `middle` and a border and got neither.
        { "L2", 0, 0, 13.26 },
        { "L3", 25, 0, 39.78 },
        { "L4", 50, 0, 66.3 },
        { "L5", 75, 0, 92.82 },
        { "L6", 100, 0, 119.34 },

        // M — none over negative-only data at 0/100: the bar runs from the leading edge and the
        // whole block is drawn in the negative fill.
        { "M2", -100, 0, 0 },
        { "M3", -75, 0, 36.8333 },
        { "M4", -50, 0, 73.6667 },
        { "M5", -25, 0, 110.5 },
        { "M6", -10, 0, 132.6 },
    };

    [Fact]
    public void The_sheet_states_fourteen_twinned_data_bar_rules()
    {
        // The shape every assertion below rests on: fourteen dataBar rules in priority order, each
        // carrying §1's twin-key ext, and fourteen x14:cfRule carriers to match them against.
        CfRunResult run = Run();

        run.Rules.Select(static rule => (rule.Priority, rule.Type))
            .ShouldBe([.. Enumerable.Range(1, 14).Select(static at => (at, CfRuleType.DataBar))]);

        run.Rules.Select(static rule => rule.TwinId).ShouldAllBe(static id => id != null);
        run.Sheet.ConditionalFormattingExtensions.Count.ShouldBe(14);
    }

    [Theory]
    [InlineData("A", DataBarAxisPosition.Automatic, DataBarDirection.Context, false, true)]
    [InlineData("B", DataBarAxisPosition.Automatic, DataBarDirection.Context, false, false)]
    [InlineData("C", DataBarAxisPosition.Automatic, DataBarDirection.Context, false, false)]
    [InlineData("D", DataBarAxisPosition.Middle, DataBarDirection.Context, false, true)]
    [InlineData("E", DataBarAxisPosition.Middle, DataBarDirection.Context, false, false)]
    [InlineData("F", DataBarAxisPosition.None, DataBarDirection.RightToLeft, false, true)]
    [InlineData("G", DataBarAxisPosition.Automatic, DataBarDirection.RightToLeft, false, false)]
    [InlineData("H", DataBarAxisPosition.None, DataBarDirection.Context, true, false)]
    [InlineData("I", DataBarAxisPosition.None, DataBarDirection.Context, true, false)]
    [InlineData("J", DataBarAxisPosition.None, DataBarDirection.Context, true, false)]
    [InlineData("K", DataBarAxisPosition.Middle, DataBarDirection.Context, false, false)]
    [InlineData("L", DataBarAxisPosition.None, DataBarDirection.Context, false, true)]
    [InlineData("M", DataBarAxisPosition.None, DataBarDirection.Context, false, true)]
    [InlineData("N", DataBarAxisPosition.None, DataBarDirection.Context, true, false)]
    public void Each_twin_is_merged_onto_its_own_rule_and_no_other(
        string column,
        DataBarAxisPosition axis,
        DataBarDirection direction,
        bool border,
        bool gradient)
    {
        // FS-04 §1's twin merge, read where §5.9 consumes it. Fourteen blocks, fourteen twins, and
        // no two adjacent ones asking for the same thing — a merge keyed on the sheet or on the
        // block rather than on the rule would give every rule one twin's attributes, and the four
        // columns of this table are exactly the members that decide §5.9's branch.
        //
        // L is the unmatchable twin's rule, and its row is §1's other half: `none`, LTR, no border
        // and the classic Gradient default, none of which its twin asked for.
        DataBarSpec bar = Bar(column);

        bar.AxisPosition.ShouldBe(axis, column);
        bar.Direction.ShouldBe(direction, column);
        bar.Border.ShouldBe(border, column);
        bar.Gradient.ShouldBe(gradient, column);
        bar.Fill.ShouldBe(Blue, column);
    }

    [Fact]
    public void An_omitted_x14_length_leaves_the_classic_one_and_a_stated_one_replaces_it()
    {
        // §1: "the x14 attributes it STATES override the classic ones (including
        // minLength/maxLength); an attribute the x14 element omits overrides nothing" — so x14's own
        // 0/100 defaults are never materialised. B and F are the two halves of that sentence:
        // neither classic element states a length, B's twin states none either and must stay on the
        // classic 10/90, F's states 0/100 and must take them. Every other block states 0/100 on the
        // classic element, where the two readings agree and the tripwire would not fire.
        (Bar("B").MinLength, Bar("B").MaxLength).ShouldBe((10, 90));
        (Bar("F").MinLength, Bar("F").MaxLength).ShouldBe((0, 100));
        (Bar("L").MinLength, Bar("L").MaxLength).ShouldBe((10, 90));

        foreach (string column in new[] { "A", "C", "D", "E", "G", "H", "I", "J", "K", "M", "N" })
        {
            (Bar(column).MinLength, Bar(column).MaxLength).ShouldBe((0, 100), column);
        }
    }

    [Theory]
    [MemberData(nameof(Cells))]
    public void The_bar_lands_where_5_9s_branch_puts_it(
        string reference,
        double value,
        double start,
        double end)
    {
        // FS-04's Fixtures table: "axis x, bar rects … ±0.05 pt for stated interior dims". Both
        // ends, because a width-only assertion cannot tell `none`'s [0, p(v)] from `automatic`'s
        // [p(barMin), p(v)] nor either from a mirrored bar of the same length.
        CfDataBarGeometry geometry = Geometry(reference);

        Value(reference).ShouldBe(value, customMessage: reference);
        geometry.Start.ShouldBe(start, Tolerance, customMessage: reference);
        geometry.End.ShouldBe(end, Tolerance, customMessage: reference);
        geometry.Top.ShouldBe(0.75, customMessage: reference);
        geometry.Bottom.ShouldBe(InteriorHeight - 0.75, customMessage: reference);
    }

    [Theory]
    [InlineData("A", 66.3, 0x00_8080u)]
    [InlineData("D", 66.3, 0x00_0000u)]
    [InlineData("E", 66.3, 0x00_8080u)]
    [InlineData("G", 22.1, 0x00_8080u)]
    [InlineData("K", 66.3, 0x00_0000u)]
    public void The_axis_is_drawn_where_5_9_puts_it_in_the_colour_5_9_gives_it(
        string column,
        double x,
        uint argb)
    {
        // "a vertical axis Line is drawn at x = p(0) (colour = AxisColor, null → sRGB(0,0,0))" for
        // `automatic` over data spanning zero, and "axis Line at axisX as above" for `middle`. Every
        // cell of the block draws the same line, which is what makes it the block's property and not
        // the cell's — D and K state no x14:axisColor and so reach the black, and G's is the
        // mirrored one.
        foreach (string reference in References(column))
        {
            CfBarAxis axis = Geometry(reference).Axis.ShouldNotBeNull(reference);

            axis.X.ShouldBe(x, Tolerance, customMessage: reference);
            axis.Color.ShouldBe(Rgba.FromRgb(argb), customMessage: reference);
        }
    }

    [Theory]
    [InlineData("B")]
    [InlineData("C")]
    [InlineData("F")]
    [InlineData("H")]
    [InlineData("I")]
    [InlineData("J")]
    [InlineData("L")]
    [InlineData("M")]
    [InlineData("N")]
    public void No_axis_is_drawn_where_5_9_states_none(string column)
    {
        // The `none` branch's "no axis line" for every value including one that spans zero (H–J and
        // N), and `automatic`'s two single-sign arms (B and C), which state a bar and no Line. A
        // module that drew one here would put a dashed rule down the middle of nine columns.
        foreach (string reference in References(column))
        {
            Geometry(reference).Axis.ShouldBeNull(reference);
        }
    }

    [Theory]
    [InlineData("H", 0x00_B050u, 0x00_B050u)]
    [InlineData("I", 0x00_B050u, 0xFF_C000u)]
    [InlineData("J", 0x00_B050u, 0xFF_00FFu)]
    [InlineData("N", 0x00_00FFu, 0xFF_00FFu)]
    public void The_outline_is_5_9s_border_ladder_rung_by_rung(
        string column,
        uint positive,
        uint negative)
    {
        // §5.9's Border bullet over the four blocks that state `border="1"`, one rung each:
        // H leaves negativeBarBorderColorSameAsPositive at its default 1, so both outlines are the
        // stated borderColor; I clears it and states a negativeBorderColor; J clears it and states
        // none, which is FS-04 Open 11's shape and takes that row's documented fallback — the
        // NEGATIVE bar's own fill, and so neither the positive border nor the positive fill; N
        // states no borderColor at all, which is the bullet's other null, and outlines each bar in
        // whichever fill that bar uses.
        foreach (string reference in References(column))
        {
            uint expected = Value(reference) < 0 ? negative : positive;
            Geometry(reference).Outline.ShouldBe(Rgba.FromRgb(expected), customMessage: reference);
        }
    }

    [Theory]
    [InlineData("A")]
    [InlineData("B")]
    [InlineData("C")]
    [InlineData("D")]
    [InlineData("E")]
    [InlineData("F")]
    [InlineData("G")]
    [InlineData("K")]
    [InlineData("L")]
    [InlineData("M")]
    public void A_block_that_states_no_border_draws_no_outline(string column)
    {
        // Ten of the fourteen, including the unmatchable twin's block — whose twin DID ask for a
        // border. §1's refusal is what keeps that ask off the spec, and an outline here would be
        // the merge having applied half of a twin it reported as unmatchable.
        foreach (string reference in References(column))
        {
            Geometry(reference).Outline.ShouldBeNull(reference);
        }
    }

    [Theory]
    [InlineData("A", 0x00_00FFu, 0xFF_00FFu)]
    [InlineData("C", 0x00_00FFu, 0xFF_0000u)]
    [InlineData("E", 0x00_00FFu, 0xFF_00FFu)]
    [InlineData("L", 0x00_00FFu, 0x00_00FFu)]
    [InlineData("M", 0x00_00FFu, 0xFF_00FFu)]
    public void The_fill_is_5_9s_negative_ladder(string column, uint positive, uint negative)
    {
        // "NegativeFill when it is not null, else the positive Fill when NegativeSameAsPositive is
        // set, else sRGB(255,0,0)" — the three rungs, on three blocks. C is the only one to reach
        // the third: it clears negativeBarColorSameAsPositive and states no x14:negativeFillColor,
        // so its bars are red. L reaches the second through §1's classic column, which sets the flag
        // and leaves the colour null. And v = 0 takes the POSITIVE fill: §5.9's test is v < 0.
        foreach (string reference in References(column))
        {
            uint expected = Value(reference) < 0 ? negative : positive;

            // Strip 0 is the fill itself on both arms — BandFill(fill, 0) is fill, and a solid
            // bar's single band is it — so one assertion covers gradient and solid alike.
            Geometry(reference).Bands[0].Fill.ShouldBe(Rgba.FromRgb(expected), customMessage: reference);
        }
    }

    [Theory]
    [InlineData("A", 16)]
    [InlineData("D", 16)]
    [InlineData("F", 16)]
    [InlineData("L", 16)]
    [InlineData("M", 16)]
    [InlineData("B", 1)]
    [InlineData("C", 1)]
    [InlineData("E", 1)]
    [InlineData("G", 1)]
    [InlineData("H", 1)]
    [InlineData("I", 1)]
    [InlineData("J", 1)]
    [InlineData("K", 1)]
    [InlineData("N", 1)]
    public void A_gradient_block_is_sixteen_strips_and_a_solid_one_is_a_single_rect(
        string column,
        int bands)
    {
        // "render 16 equal vertical strips along the bar length" against "Solid (Gradient clear):
        // one FillRect". `gradient="0"` is only reachable through a twin that states it, which is
        // why nine of these rows exist at all — no other committed workbook has a solid bar. Either
        // way the strips tile [Start, End] exactly.
        foreach (string reference in References(column))
        {
            CfDataBarGeometry geometry = Geometry(reference);

            geometry.Bands.Count.ShouldBe(bands, reference);
            geometry.Bands.ShouldAllBe(band => band.Left <= band.Right);
            geometry.Bands.Min(static band => band.Left).ShouldBe(geometry.Start, reference);
            geometry.Bands.Max(static band => band.Right).ShouldBe(geometry.End, reference);

            // FS-04's Fixtures table asks this workbook for "all 16 strip colours exact", so every
            // strip is checked rather than the ramp's two ends: `lerp(fill, tip, i/15)` off strip 0,
            // which the ladder above has already pinned. The fourteen INTERIOR strips are the part
            // no other assertion here reaches — an off-by-one in the loop leaves strip 0 the fill
            // and strip 15 the tip and moves only these. It matters most on the blocks whose ramp
            // is NOT blue: C runs from red and M from magenta, and DataBarClassicFixtureTests'
            // sixteen-strip loop is over the positive blue fill alone, so those two ramps are
            // pinned strip-by-strip nowhere else. A solid block's single band takes the same
            // expression — BandFill(fill, 0) is the fill — so the loop covers both arms.
            for (int index = 0; index < geometry.Bands.Count; index++)
            {
                geometry.Bands[index].Fill.ShouldBe(
                    CfDataBar.BandFill(geometry.Bands[0].Fill, index),
                    customMessage: $"{reference} strip {index}");
            }
        }
    }

    [Theory]
    [InlineData("A2", false)]
    [InlineData("A6", true)]
    [InlineData("D2", false)]
    [InlineData("D6", true)]
    [InlineData("F3", false)]
    [InlineData("L3", true)]
    [InlineData("M3", true)]
    public void The_gradients_first_strip_sits_at_the_axis_or_leading_end(
        string reference,
        bool atTheLowerX)
    {
        // "strip i (0 at the axis/leading end)". Where the branch draws a Line that end is the axis,
        // which for a NEGATIVE value is the bar's higher x — so A2's and D2's fill sits at the right
        // and their tips point left, while A6's and D6's do the opposite. F is mirrored, so its
        // leading end is the interior's right edge; L and M are ordinary left-anchored bars.
        CfDataBarGeometry geometry = Geometry(reference);
        CfBarBand first = geometry.Bands[0];
        CfBarBand last = geometry.Bands[^1];

        if (atTheLowerX)
        {
            first.Left.ShouldBe(geometry.Start, Tolerance, customMessage: reference);
            last.Right.ShouldBe(geometry.End, Tolerance, customMessage: reference);
        }
        else
        {
            first.Right.ShouldBe(geometry.End, Tolerance, customMessage: reference);
            last.Left.ShouldBe(geometry.Start, Tolerance, customMessage: reference);
        }

        // And the ramp runs fill → tip in strip order, whichever way the strips lie on the x axis.
        geometry.Bands.Count.ShouldBe(16, reference);
        last.Fill.ShouldBe(CfDataBar.GradientTip(first.Fill), customMessage: reference);
    }

    [Fact]
    public void A_twin_sqref_spelt_in_two_pieces_merges_against_a_single_range()
    {
        // FS-04 §1's range half, at golden level: "the range half is compared as a CELL SET, not
        // element-wise — `A1:A2 A3:A4` is the same twin range as `A1:A4`". Column K's classic block
        // is one range and its twin's xm:sqref is two, so a list-equality comparison would refuse
        // the twin with W2514 and leave the block on the classic attributes — `none` rather than
        // `middle`, and a bar at [0, 0] rather than [66.3, 82.875] for K2. Both halves are asserted
        // so that "merged" is not read off the absence of a warning.
        CfRunResult run = Run();

        run.Sheet.ConditionalFormattingExtensions
            .Single(extension => extension.Ranges.Count == 2)
            .Ranges.Count.ShouldBe(2);

        Bar("K").AxisPosition.ShouldBe(DataBarAxisPosition.Middle);
        Bar("K").Gradient.ShouldBeFalse();

        // One W2514 in the whole run, and the other test pins it at column L — so K's twin did not
        // merely fail quietly, it matched.
        run.Count(CfWarnings.UnmatchableTwin).ShouldBe(1);
    }

    [Fact]
    public void An_unmatchable_twin_is_reported_and_leaves_the_classic_attributes_alone()
    {
        // "An x14:cfRule … whose @id and xm:sqref together select no classic rule or more than one
        // is not merged: W2514, and the block's classic rules render from their own attributes."
        // Column L's twin names four of the block's five rows, so the id half agrees and the range
        // half does not — which is the case a merge keyed on the GUID alone would get wrong, and
        // which W2514's {detail} has to be able to tell from "no rule states this id".
        CfRunResult run = Run();
        ReportWarning warning = run.Warning(CfWarnings.UnmatchableTwin);

        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Location?.Ref.ShouldBe("L2:L5");
        warning.Message.ShouldContain("over different cells", Case.Sensitive);
        warning.Message.ShouldContain("0E5A7C3D9012", Case.Sensitive);

        // And nothing the twin asked for reached the rule: it stated `middle` and a border.
        DataBarSpec bar = Bar("L");
        bar.AxisPosition.ShouldBe(DataBarAxisPosition.None);
        bar.Border.ShouldBeFalse();
        bar.BorderColor.ShouldBeNull();
        bar.Gradient.ShouldBeTrue();
        bar.NegativeSameAsPositive.ShouldBeTrue();
        bar.NegativeBorderSameAsPositive.ShouldBeTrue();
    }

    [Fact]
    public void The_report_counts_five_banded_rules_and_nine_solid_ones()
    {
        // FS-09 §3 at §3 step 6's cadence: one occurrence per RULE, not per cell. Five twins state
        // `gradient="1"` or leave the classic default in place (A, D, F, M and the unmatchable
        // twin's L), so five bars are banded — W2506 and `approximated`. The other nine state
        // `gradient="0"` and are `rendered` with no detail, which is a status no committed workbook
        // could reach before this one.
        CfRunResult run = Run();

        run.Count(CfWarnings.GradientBarBanded).ShouldBe(5);
        run.Feature(Features.F_CF_DataBar, FeatureStatus.Approximated).Count.ShouldBe(5);
        run.Feature(Features.F_CF_DataBar, FeatureStatus.Rendered).Count.ShouldBe(9);
        run.HasFeature(Features.F_CF_DataBar, FeatureStatus.Unsupported).ShouldBeFalse();

        // Located at the rule, so the five entries name blocks and none of them names a cell.
        run.Warnings
            .Where(static warning => string.Equals(
                warning.Code, CfWarnings.GradientBarBanded, StringComparison.Ordinal))
            .Select(static warning => warning.Location?.Ref)
            .ShouldBe(["A2:A6", "D2:D6", "F2:F6", "L2:L6", "M2:M6"]);

        // Six warnings and no other code: five W2506 and the one W2514 above.
        run.Warnings.Count.ShouldBe(6);
        run.Warnings.Select(static warning => warning.Code).Distinct().Order(StringComparer.Ordinal)
            .ShouldBe([CfWarnings.GradientBarBanded, CfWarnings.UnmatchableTwin]);
    }

    [Fact]
    public void An_approximation_and_a_refused_twin_put_the_run_at_FS_09_4s_warnings_verdict()
    {
        // Every rule is applied and every bar is drawn, so nothing is `unsupported`; five bars are
        // a documented approximation and one twin was refused, so the run is not clean. Exit 1.
        ConversionResult result = Run().Report.Result;

        result.Status.ShouldBe(ReportStatus.Warnings);
        result.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void No_cells_text_is_suppressed()
    {
        // §5.9's last bullet in the direction this workbook states it: @showValue is not on §1's
        // x14 read list at all, so it comes from the classic element, which omits it — 1 for all
        // fourteen. The other direction is pinned on CF/priority-stop.
        CfRunResult run = Run();

        foreach ((string reference, double _, double _, double _) in Addresses())
        {
            run.At(reference).SuppressTextOps.ShouldBeFalse(reference);
        }
    }

    [Fact]
    public void The_same_workbook_gives_the_same_geometry_twice()
    {
        // FS-00 §3 R4, end to end: parse, merge fourteen twins, evaluate, resolve §4's bounds and
        // build sixty-nine geometries — including the axis colours and the outline colours, which
        // no other determinism sweep in this module reads.
        Describe().ShouldBe(Describe());
    }

    /// <summary>Every data cell of the fixture, in the order <see cref="Cells"/> lists them.</summary>
    private static IEnumerable<(string Reference, double Value, double Start, double End)> Addresses() =>
        Cells.Select(static row => ((string)row[0]!, (double)row[1]!, (double)row[2]!, (double)row[3]!));

    /// <summary>The addresses of one block, in row order.</summary>
    private static IEnumerable<string> References(string column) =>
        Addresses()
            .Select(static entry => entry.Reference)
            .Where(reference => reference.StartsWith(column, StringComparison.Ordinal));

    /// <summary>§5.9's geometry for one cell of the fixture, at the stated interior.</summary>
    private static CfDataBarGeometry Geometry(string reference) =>
        CfDataBar.Build(Run().At(reference).DataBar.ShouldNotBeNull(reference), Usable, InteriorHeight);

    /// <summary>The cell's cached numeric value, so an expectation names the data it is about.</summary>
    private static double Value(string reference) =>
        Run().At(reference).DataBar.ShouldNotBeNull(reference).Value;

    /// <summary>One block's merged spec, found by the column its rule covers.</summary>
    private static DataBarSpec Bar(string column) =>
        Run().At(column + "2").DataBar.ShouldNotBeNull(column).Bar;

    /// <summary>Every cell's geometry as one string — the determinism check's subject.</summary>
    private static string Describe()
    {
        CfRunResult run = Run();
        string[] lines =
        [
            .. Addresses().Select(entry =>
            {
                CfDataBarGeometry geometry = CfDataBar.Build(
                    run.At(entry.Reference).DataBar!,
                    Usable,
                    InteriorHeight);

                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"{entry.Reference} {geometry.Start:R} {geometry.End:R} {geometry.Top:R} "
                    + $"{geometry.Bottom:R} "
                    + $"{(geometry.Axis is CfBarAxis at ? $"{at.X:R}/{at.Color}" : "-")} "
                    + $"{geometry.Outline?.ToString() ?? "-"} "
                    + $"{string.Join(',', geometry.Bands.Select(static band => band.Fill.ToString()))}");
            }),
        ];

        return string.Join('\n', lines);
    }

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.DataBarX14);
}
