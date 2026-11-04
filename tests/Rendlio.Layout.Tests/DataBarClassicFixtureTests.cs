using System.Globalization;
using Rendlio.Model;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// <c>spec/fixtures/CF/data-bar-classic</c> — FS-04 §5.9's geometry asserted against the committed
/// bytes: bar start and end within ±0.05 pt of the section's formula for a stated cell interior,
/// the minimum value's own bar, a negative bar in the positive colour, no axis line over data that
/// spans zero, and the sixteen bands the classic <c>Gradient</c> default makes every one of them.
/// </summary>
/// <remarks>
/// <para><b>Interior dimensions are inputs.</b> §5.9's <c>usable</c> is the cell interior's width
/// and FS-03 owns it; that front's pagination has not landed, so the dimensions are stated here and
/// the geometry is pinned <em>for them</em>. <see cref="Usable"/> is not arbitrary: it is the width
/// the Open 9 probe's own five bar widths fit, so the expectations below can be compared with what
/// Excel actually drew for this workbook — which
/// <see cref="The_bars_land_where_Excel_drew_them_for_these_bytes"/> does.</para>
/// <para><b>The workbook is <c>CF/data-bar-classic-defaults</c>' workbook</b>, byte for byte. That
/// is what makes the comparison above possible at all, and the fixture's README says why it is a
/// copy rather than a second authored file.</para>
/// <para><b>Both halves of the WI's fixture ask live here</b>: the geometry assertions on
/// <see cref="CfFixtureNames.DataBarClassic"/>, and the evaluation-level assertions on the committed
/// probe input under <see cref="CfFixtureNames.DataBarClassicDefaults"/> — that its four twinless
/// rules resolve §1's five classic defaults and render through the <c>none</c> branch. They are the
/// same bytes, so the second set is stated over the second id deliberately: it is that fixture's
/// claim, and it must red if that fixture is what changes.</para>
/// </remarks>
public sealed class DataBarClassicFixtureTests
{
    /// <summary>
    /// The cell interior width every geometry assertion is stated for, in points — the
    /// <c>usable</c> the Open 9 probe's five widths fit (write-up §3.2, <c>p(u) = 13.224 + 106.08u</c>).
    /// </summary>
    private const double Usable = 132.6;

    /// <summary>The fill all four rules state: pure blue, <c>FF0000FF</c>.</summary>
    private static readonly Rgba Blue = Rgba.FromRgb(0x00_00FFu);

    /// <summary>
    /// Every data cell of the fixture: its address, its cached value, the interior height its row
    /// states, and the bar §5.9 draws for it — <c>Start</c> and <c>End</c> in points at
    /// <see cref="Usable"/>.
    /// </summary>
    /// <remarks>
    /// The expectations are §5.9's formula worked through, not this module's output recorded: with
    /// 10/90 and <c>u = 0, ¼, ½, ¾, 1</c> the five widths are 10 %, 30 %, 50 %, 70 % and 90 % of
    /// 132.6. Every bar starts at 0 — the <c>none</c> branch's leading edge — which is the half a
    /// width-only expectation would not pin.
    /// </remarks>
    public static TheoryData<string, double, double, double> Cells => new()
    {
        // A2:A6 — positive only, barMin 0 / barMax 100. The whole 10/90 ramp.
        { "A2", 0, 15, 13.26 },
        { "A3", 25, 15, 39.78 },
        { "A4", 50, 15, 66.3 },
        { "A5", 75, 15, 92.82 },
        { "A6", 100, 15, 119.34 },

        // B2:B6 — the same rule over data spanning zero, barMin −100 / barMax 100. Same fractions,
        // so the same five widths: the difference between the two columns is the data and not the
        // geometry, which is what makes the axis and the negative colour readable off them.
        { "B2", -100, 15, 13.26 },
        { "B3", -50, 15, 39.78 },
        { "B4", 0, 15, 66.3 },
        { "B5", 50, 15, 92.82 },
        { "B6", 100, 15, 119.34 },

        // C9:C10 — 60 pt rows, barMin 20 / barMax 100: only the two ends of the ramp.
        { "C9", 20, 60, 13.26 },
        { "C10", 100, 60, 119.34 },

        // D13:D14 — 9 pt rows, same bounds. The row height cannot move a bar's x.
        { "D13", 20, 9, 13.26 },
        { "D14", 100, 9, 119.34 },
    };

    /// <summary>
    /// What desktop Excel drew for these very bytes: the bar rectangle widths read off the exported
    /// PDF's content stream in <c>docs/internal/oracle-probes/FS-04-open-9.md</c> §3.1.
    /// </summary>
    public static TheoryData<string, double> ExcelWidths => new()
    {
        { "A2", 13.224 },
        { "A3", 39.744 },
        { "A4", 66.264 },
        { "A5", 92.784 },
        { "A6", 119.3 },
        { "B2", 13.224 },
        { "B3", 39.744 },
        { "B4", 66.264 },
        { "B5", 92.784 },
        { "B6", 119.3 },
        { "C9", 13.2 },
        { "C10", 119.28 },
        { "D13", 13.224 },
        { "D14", 119.3 },
    };

    [Fact]
    public void The_sheet_states_four_twinless_classic_data_bar_rules()
    {
        // The shape every assertion below rests on: four dataBar rules, one per block, in priority
        // order — and no x14 twin anywhere, which is what makes §1's CLASSIC default column the
        // thing that answers for the five attributes only x14 states.
        CfRunResult run = Run();

        run.Rules.Select(static rule => (rule.Priority, rule.Type)).ShouldBe(
        [
            (1, CfRuleType.DataBar),
            (2, CfRuleType.DataBar),
            (3, CfRuleType.DataBar),
            (4, CfRuleType.DataBar),
        ]);

        run.Rules.Select(static rule => rule.TwinId).ShouldAllBe(static id => id == null);
        run.Sheet.ConditionalFormattingExtensions.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(CfFixtureNames.DataBarClassic)]
    [InlineData(CfFixtureNames.DataBarClassicDefaults)]
    public void Every_rule_carries_FS_04_1s_classic_default_column(string fixture)
    {
        // The five §1 gives a classic `dataBar` a default for and x14 an element of its own, plus
        // the three with a classic source. Two of the five REVERSED what had been implemented from
        // x14's defaults (Open 9), and those two are the ones that decide this section's branch and
        // its negative colour — so they are named individually rather than compared as a record.
        foreach (DataBarSpec bar in Bars(CfRun.Of(fixture)))
        {
            bar.Gradient.ShouldBeTrue();
            bar.Border.ShouldBeFalse();
            bar.Direction.ShouldBe(DataBarDirection.Context);
            bar.AxisPosition.ShouldBe(DataBarAxisPosition.None);
            bar.NegativeSameAsPositive.ShouldBeTrue();

            // 10/90/1 — the tripwire. An x14 twin injected on load would give 0/100.
            bar.MinLength.ShouldBe(10);
            bar.MaxLength.ShouldBe(90);
            bar.ShowValue.ShouldBeTrue();

            // And the four colours §1 leaves unset, which is what sends the negative bar down the
            // ladder's second rung rather than its first.
            bar.BorderColor.ShouldBeNull();
            bar.NegativeFill.ShouldBeNull();
            bar.NegativeBorderColor.ShouldBeNull();
            bar.AxisColor.ShouldBeNull();
            bar.Fill.ShouldBe(Blue);
        }
    }

    [Theory]
    [InlineData(CfFixtureNames.DataBarClassic)]
    [InlineData(CfFixtureNames.DataBarClassicDefaults)]
    public void Every_rule_renders_through_the_none_branch(string fixture)
    {
        // §5.9: "a bar with no twin … renders through the `none` branch". Stated as the three
        // members that select that branch and then as what the branch produces — no axis line for
        // any value, and no outline — because the members alone would not catch a builder that read
        // them and drew something else.
        foreach (DataBarSpec bar in Bars(CfRun.Of(fixture)))
        {
            bar.AxisPosition.ShouldBe(DataBarAxisPosition.None);
            bar.Direction.ShouldNotBe(DataBarDirection.RightToLeft);
            bar.Border.ShouldBeFalse();
        }

        foreach ((string reference, double interiorHeight) in Addresses())
        {
            CfDataBarGeometry geometry = Geometry(reference, interiorHeight);

            geometry.Axis.ShouldBeNull(reference);
            geometry.Outline.ShouldBeNull(reference);
            geometry.Start.ShouldBe(0.0, customMessage: reference);
        }
    }

    [Theory]
    [MemberData(nameof(Cells))]
    public void The_bar_starts_at_the_leading_edge_and_ends_where_5_9s_formula_puts_it(
        string reference,
        double value,
        double interiorHeight,
        double end)
    {
        // FS-04's Fixtures table: "bar start and end x ±0.05 pt". Both, because a width-only
        // assertion cannot tell the `none` branch's [0, p(v)] from `automatic`'s
        // [p(barMin), p(v)] — the two differ by a 13.26 pt inset on this data and agree on nothing
        // except the width of the maximum cell.
        CfDataBarGeometry geometry = Geometry(reference, interiorHeight);

        Value(reference).ShouldBe(value);
        geometry.Start.ShouldBe(0.0, 0.05, customMessage: reference);
        geometry.End.ShouldBe(end, 0.05, customMessage: reference);
    }

    [Theory]
    [InlineData("A2", "the minimum of a positive-only block")]
    [InlineData("B2", "the minimum of a block spanning zero")]
    [InlineData("C9", "the minimum at 60 pt")]
    [InlineData("D13", "the minimum at 9 pt")]
    public void The_minimum_values_bar_is_a_tenth_of_usable_and_is_not_inset(string reference, string what)
    {
        // The reading the FS spells out twice, because it is the one an x14-shaped implementation
        // gets wrong in both directions at once: on classic 10/90 the minimum's bar is a TENTH of
        // usable, not zero-width, and it starts at the leading edge rather than 0.10 × usable in.
        CfDataBarGeometry geometry = Geometry(reference, interiorHeight: 15);

        geometry.Start.ShouldBe(0.0, customMessage: what);
        geometry.End.ShouldBe(Usable / 10, 0.05, customMessage: what);
        geometry.End.ShouldBeGreaterThan(0.0, what);
    }

    [Theory]
    [InlineData("B2", -100.0)]
    [InlineData("B3", -50.0)]
    public void A_negative_bar_is_drawn_in_the_positive_fill(string reference, double value)
    {
        // §5.9's ladder over §1's classic column: NegativeSameAsPositive is TRUE and NegativeFill is
        // null, so a negative cell takes the positive Fill. Under x14's defaults — which is what
        // this module carried before Open 9 — it would be sRGB(255,0,0), so this is the assertion
        // that separates the two readings on real bytes.
        CfDataBarGeometry geometry = Geometry(reference, interiorHeight: 15);

        Value(reference).ShouldBe(value);
        geometry.Bands[0].Fill.ShouldBe(Blue);
        geometry.Bands.ShouldAllBe(band => band.Fill.R == band.Fill.G && band.Fill.B == 255);
    }

    [Theory]
    [InlineData("B2")]
    [InlineData("B3")]
    [InlineData("B4")]
    [InlineData("B5")]
    [InlineData("B6")]
    public void Data_spanning_zero_draws_no_axis_line(string reference)
    {
        // "AxisPosition = none: … no axis line". Column B is the only block that can show one — it
        // runs −100 to 100 — so a module that had defaulted to `automatic` would draw a dashed rule
        // at p(0) here and nowhere else.
        CfDataBarGeometry geometry = Geometry(reference, interiorHeight: 15);

        geometry.Axis.ShouldBeNull();

        // And the consequence that goes with it: the zero cell's bar is half the ramp, not nothing.
        // `automatic` anchors it at p(0) with width |p(v) − p(0)|, which is zero for B4.
        if (string.Equals(reference, "B4", StringComparison.Ordinal))
        {
            geometry.End.ShouldBe(66.3, 0.05);
        }
    }

    [Fact]
    public void Every_bar_is_sixteen_bands_running_from_the_fill_to_its_tip()
    {
        // Gradient is §1's classic default, so banding is not a property of this workbook — it is
        // what every twinless bar does. Sixteen strips, strip 0 the fill and strip 15 the tip,
        // tiling exactly the bar the theory above pinned. Over all fourteen cells, because "every"
        // is the claim: a negative cell, a zero cell and a clamped one all take the same ramp.
        foreach ((string reference, double interiorHeight) in Addresses())
        {
            CfDataBarGeometry geometry = Geometry(reference, interiorHeight);

            geometry.Bands.Count.ShouldBe(16, reference);
            geometry.Bands[0].Left.ShouldBe(geometry.Start, customMessage: reference);
            geometry.Bands[^1].Right.ShouldBe(geometry.End, customMessage: reference);

            for (int index = 0; index < geometry.Bands.Count; index++)
            {
                geometry.Bands[index].Fill.ShouldBe(
                    CfDataBar.BandFill(Blue, index),
                    customMessage: $"{reference} band {index}");
            }
        }
    }

    [Fact]
    public void The_strip_colours_are_5_9s_ramp_to_the_last_channel_value()
    {
        // The endpoints written out, so that the row above cannot pass by comparing this module's
        // arithmetic with itself: the fill is pure blue and the tip is 0 + (255 − 0) × 0.85 = 216.75
        // on two channels. §5.9's constant predicts 217 where Open 9's probe read 216 off Excel's
        // own shading function; that mismatch is recorded and filed, and the FS is what is asserted.
        IReadOnlyList<CfBarBand> bands = Geometry("A6", interiorHeight: 15).Bands;

        bands[0].Fill.ShouldBe(Blue);
        bands[^1].Fill.ShouldBe(Rgba.FromRgb(217, 217, 255));
        bands.ShouldAllBe(band => band.Fill.IsOpaque);
    }

    [Theory]
    [InlineData("A2", 15.0, 14.25)]
    [InlineData("C9", 60.0, 59.25)]
    [InlineData("D13", 9.0, 8.25)]
    public void The_bar_is_banded_vertically_at_three_quarters_of_a_point_each_side(
        string reference,
        double interiorHeight,
        double bottom)
    {
        // "Bar band vertically: cell interior height inset 0.75 pt top and bottom." An absolute
        // inset, so the three row heights this workbook states keep the same 1.5 pt of margin and
        // not the same proportion of it — which is the difference a proportional reading would show
        // at 9 pt and hide at 60.
        CfDataBarGeometry geometry = Geometry(reference, interiorHeight);

        geometry.Top.ShouldBe(0.75, customMessage: reference);
        geometry.Bottom.ShouldBe(bottom, customMessage: reference);
    }

    [Theory]
    [MemberData(nameof(ExcelWidths))]
    public void The_bars_land_where_Excel_drew_them_for_these_bytes(string reference, double measured)
    {
        // Corroboration, not the requirement: FS-04 §5.9 is what this module implements, and the
        // row above asserts it. This says the two agree on the workbook Excel actually rendered —
        // which is only askable because these bytes ARE the Open 9 probe input.
        //
        // The tolerance is 0.07 pt and the largest residual is 0.06, on the 60 pt block. §5.9's own
        // formula predicts 13.26 pt where the probe fitted 13.224 (a 0.036 pt residual it calls
        // "well inside Excel's own coordinate quantisation"), and the same export is where Excel was
        // measured snapping data-bar geometry to whole device pixels — recorded against FS-04 Open
        // 11. So this is a sanity bound on a quantised measurement, deliberately looser than the
        // ±0.05 pt the FS asks of the formula.
        double interiorHeight = reference.StartsWith('C') ? 60 : reference.StartsWith('D') ? 9 : 15;
        CfDataBarGeometry geometry = Geometry(reference, interiorHeight);

        (geometry.End - geometry.Start).ShouldBe(measured, 0.07, customMessage: reference);
    }

    [Theory]
    [InlineData(CfFixtureNames.DataBarClassic)]
    [InlineData(CfFixtureNames.DataBarClassicDefaults)]
    public void The_four_banded_rules_are_reported_approximated_with_W2506(string fixture)
    {
        // FS-09 §3 at §3 step 6's cadence: one occurrence per RULE, not per cell — four rules over
        // fourteen cells give four. W2506's own row makes `DataBarSpec.Gradient` the trigger, which
        // is a fact about the rule, so it is raised when the sheet's rules are collected.
        CfRunResult run = CfRun.Of(fixture);

        run.Count(CfWarnings.GradientBarBanded).ShouldBe(4);
        run.Feature(Features.F_CF_DataBar, FeatureStatus.Approximated).Count.ShouldBe(4);
        run.HasFeature(Features.F_CF_DataBar, FeatureStatus.Rendered).ShouldBeFalse();
        run.HasFeature(Features.F_CF_DataBar, FeatureStatus.Unsupported).ShouldBeFalse();

        run.Warnings.Select(static warning => warning.Code).Distinct()
            .ShouldBe([CfWarnings.GradientBarBanded]);
        run.Warnings.ShouldAllBe(static warning => warning.Severity == WarningSeverity.Info);

        // One per rule and located at the rule, which is what makes the count readable: four blocks,
        // four entries, and none of them naming a cell.
        run.Warnings.Select(static warning => warning.Location?.Ref)
            .ShouldBe(["A2:A6", "B2:B6", "C9:C10", "D13:D14"]);
    }

    [Fact]
    public void A_solid_bar_is_reported_rendered_and_owes_no_warning()
    {
        // "Solid (`Gradient` clear): one FillRect" — nothing about it is approximated, so no W2506
        // and no detail (FS-09 §3: a detail says which documented deviation applies, and there is
        // none). Reached by clearing the flag on this fixture's own merged specs, because a solid
        // bar needs an x14 twin stating @gradient="0" and no committed workbook holds one — the x14
        // child's fixture will, and this arm is here to be inherited rather than rewritten.
        CompatibilityReport report = Reported(static bar => bar with { Gradient = false });

        report.Warnings.ShouldBeEmpty();

        FeatureEntry entry = Occurrences(report).ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Rendered);
        entry.Count.ShouldBe(4);
        entry.Detail.ShouldBeNull();
    }

    [Theory]
    [InlineData(DataBarAxisPosition.Automatic, DataBarDirection.Context, false)]
    [InlineData(DataBarAxisPosition.Middle, DataBarDirection.Context, false)]
    [InlineData(DataBarAxisPosition.None, DataBarDirection.RightToLeft, false)]
    [InlineData(DataBarAxisPosition.None, DataBarDirection.Context, true)]
    public void A_bar_carrying_an_x14_bullet_is_reported_like_any_other(
        DataBarAxisPosition axis,
        DataBarDirection direction,
        bool border)
    {
        // The four shapes this front used to decline, now that §5.9's x14 bullets are drawn: the
        // status turns on `Gradient` alone, so each of them is counted `approximated` with W2506
        // exactly as the unedited fixture's bars are. Silence here would be the compat report
        // failing to mention a bar the paint pass draws, which is the failure that replaced the
        // earlier one — an entry claiming a bullet the module declined.
        CompatibilityReport report = Reported(bar => bar with
        {
            AxisPosition = axis,
            Direction = direction,
            Border = border,
        });

        report.Warnings.Select(static warning => warning.Code)
            .ShouldBe([.. Enumerable.Repeat(CfWarnings.GradientBarBanded, 4)]);

        FeatureEntry entry = Occurrences(report).ShouldHaveSingleItem();
        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Count.ShouldBe(4);
    }

    [Fact]
    public void An_approximation_and_no_refusal_puts_the_run_at_FS_09_4s_warnings_verdict()
    {
        // Every rule is applied and every bar is drawn, so nothing is `unsupported`; the sixteen
        // bands are a documented deviation, so the run is not clean either. Exit 1.
        ConversionResult result = Run().Report.Result;

        result.Status.ShouldBe(ReportStatus.Warnings);
        result.ExitCode.ShouldBe(1);
    }

    [Fact]
    public void ShowValue_is_set_so_no_cells_text_is_suppressed()
    {
        // §5.9's last bullet, in the direction this workbook states: all four rules omit
        // @showValue, §1 defaults it to 1, and the resolved facet record says the cell's TextRun ops
        // stay. The other direction is pinned on CF/priority-stop, whose two bars disagree about the
        // flag (CfEvaluatorRuleShapeTests).
        CfRunResult run = Run();

        foreach ((string reference, double _) in Addresses())
        {
            run.At(reference).SuppressTextOps.ShouldBeFalse(reference);
        }
    }

    [Fact]
    public void Only_the_block_that_covers_a_cell_gives_it_a_bar()
    {
        // The four blocks are four separate ranges, so a bar's bounds are its own rule's statistics
        // and not the sheet's. A1 is outside every block; C2 is inside column C but above C9.
        CfRunResult run = Run();

        run.At("A1").DataBar.ShouldBeNull();
        run.At("C2").DataBar.ShouldBeNull();
        run.At("A2").DataBar.ShouldNotBeNull().Rule.Priority.ShouldBe(1);
        run.At("B2").DataBar.ShouldNotBeNull().Rule.Priority.ShouldBe(2);
        run.At("C9").DataBar.ShouldNotBeNull().Rule.Priority.ShouldBe(3);
        run.At("D13").DataBar.ShouldNotBeNull().Rule.Priority.ShouldBe(4);
    }

    [Theory]
    [InlineData("A2", 0.0, 100.0)]
    [InlineData("B2", -100.0, 100.0)]
    [InlineData("C9", 20.0, 100.0)]
    [InlineData("D13", 20.0, 100.0)]
    public void Each_blocks_bounds_are_its_own_ranges_min_and_max(
        string reference,
        double barMin,
        double barMax)
    {
        // §4: "all statistics for a rule are computed once over the union of THAT RULE's ranges".
        // The four blocks hold different data, so a domain read as the sheet's would give all four
        // −100…100 and move every bar in columns A, C and D.
        CfDataBarPlan plan = Run().At(reference).DataBar.ShouldNotBeNull();

        plan.BarMin.ShouldBe(barMin);
        plan.BarMax.ShouldBe(barMax);
    }

    [Fact]
    public void The_same_workbook_gives_the_same_geometry_twice()
    {
        // FS-00 §3 R4, end to end: parse, evaluate, resolve §4's bounds, build fourteen geometries.
        Describe().ShouldBe(Describe());
    }

    [Fact]
    public void The_geometry_fixture_and_the_probe_input_are_the_same_bytes()
    {
        // Stated here as well as beside the generator, because it is what licenses this class
        // asserting §5.9's geometry and §1's defaults over one workbook under two ids — and what
        // makes the shared excel-verdicts hash honest.
        File.ReadAllBytes(LayoutRepoPaths.FixtureInput(CfFixtureNames.DataBarClassic))
            .ShouldBe(File.ReadAllBytes(
                LayoutRepoPaths.FixtureInput(CfFixtureNames.DataBarClassicDefaults)));
    }

    /// <summary>
    /// The fourteen data cells with the interior height each row states, in the order
    /// <see cref="Cells"/> lists them.
    /// </summary>
    private static IEnumerable<(string Reference, double InteriorHeight)> Addresses() =>
        Cells.Select(static row => ((string)row[0]!, (double)row[2]!));

    /// <summary>§5.9's geometry for one cell of the fixture, at a stated interior.</summary>
    private static CfDataBarGeometry Geometry(string reference, double interiorHeight) =>
        CfDataBar.Build(
            Run().At(reference).DataBar.ShouldNotBeNull(),
            Usable,
            interiorHeight);

    /// <summary>The cell's cached numeric value, so an expectation names the data it is about.</summary>
    private static double Value(string reference) =>
        Run().At(reference).DataBar.ShouldNotBeNull().Value;

    /// <summary>The four merged specs, in priority order.</summary>
    private static IReadOnlyList<DataBarSpec> Bars(CfRunResult run) =>
        [.. run.Rules.Select(static rule => rule.DataBar!)];

    /// <summary>The <c>F-CF-data-bar</c> entries a report carries, whatever their status.</summary>
    private static IReadOnlyList<FeatureEntry> Occurrences(CompatibilityReport report) =>
    [
        .. report.Features.Where(static entry =>
            string.Equals(entry.Id, Features.F_CF_DataBar, StringComparison.Ordinal)),
    ];

    /// <summary>
    /// The report FS-04 §3's collection pass produces for this fixture with every bar's spec edited.
    /// </summary>
    /// <remarks>
    /// The sheet comes from the real parse and only the four <c>DataBar</c> members are replaced, so
    /// what is being exercised is still this workbook's rules — the edit stands in for the x14 twin
    /// that would state the attribute, which no committed workbook does yet.
    /// </remarks>
    private static CompatibilityReport Reported(Func<DataBarSpec, DataBarSpec> edit)
    {
        CfRunResult run = Run();
        var report = new ReportBuilder(CfWarnings.Messages);

        Sheet edited = run.Sheet with
        {
            ConditionalFormatting =
            [
                .. run.Sheet.ConditionalFormatting.Select(block => block with
                {
                    Rules =
                    [
                        .. block.Rules.Select(rule => rule.DataBar is DataBarSpec bar
                            ? rule with { DataBar = edit(bar) }
                            : rule),
                    ],
                }),
            ],
        };

        _ = CfEvaluator.Create(edited, run.Styles, report, CfRun.Context, CfRun.Limits);
        return CfRun.Seal(report);
    }

    /// <summary>Every cell's geometry as one string — the determinism check's subject.</summary>
    private static string Describe()
    {
        CfRunResult run = Run();
        string[] lines =
        [
            .. Cells.Select(row =>
            {
                string reference = (string)row[0]!;
                CfDataBarGeometry geometry = CfDataBar.Build(
                    run.At(reference).DataBar!,
                    Usable,
                    (double)row[2]!);

                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"{reference} {geometry.Start:R} {geometry.End:R} {geometry.Top:R} "
                    + $"{geometry.Bottom:R} {Axis(geometry)} {geometry.Outline?.ToString() ?? "-"} "
                    + $"{string.Join(',', geometry.Bands.Select(static band => band.Fill.ToString()))}");
            }),
        ];

        return string.Join('\n', lines);
    }

    /// <summary>A geometry's axis as text — its x and its colour, or a dash where it draws none.</summary>
    private static string Axis(CfDataBarGeometry geometry) => geometry.Axis is CfBarAxis axis
        ? string.Create(CultureInfo.InvariantCulture, $"{axis.X:R}/{axis.Color}")
        : "-";

    private static CfRunResult Run() => CfRun.Of(CfFixtureNames.DataBarClassic);
}
