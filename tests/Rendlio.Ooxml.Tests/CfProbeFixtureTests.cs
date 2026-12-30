using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using Rendlio.Model;

namespace Rendlio.Ooxml.Tests;

/// <summary>
/// The ten FS-04 open-decision probe inputs under <c>spec/fixtures/CF/open-*/</c>, asserted against
/// the committed bytes the probe was run on.
/// </summary>
/// <remarks>
/// <para>
/// These fixtures are <b>probe inputs, not render fixtures</b>: nothing here asserts what Rendlio
/// draws for one, because FS-04's evaluation front has not landed and a probe input is not a
/// specimen of anything. What this class protects is narrower and load-bearing — that each workbook
/// still asks the question its record says it asked.
/// </para>
/// <para>
/// The failure mode is specific. FS-04 §§5.1, 5.4, 5.5, 5.8, 5.9 and 5.10 now carry values measured
/// on these exact bytes and cite
/// the unpublished oracle-probe record FS-04-open-1-8 for them. Change a rule here — one operand,
/// one rank, one row height — and the FS is citing a measurement of a question nobody asked, with
/// nothing failing. So every fixture's rules are pinned, and
/// <see cref="Fs04ProbeEvidenceTests"/> pins the pairing between the bytes, the record and the FS.
/// </para>
/// </remarks>
public sealed class CfProbeFixtureTests
{
    public static TheoryData<string> AllProbes => [.. CfProbeFixtures.All];

    [Theory]
    [MemberData(nameof(AllProbes))]
    public void The_committed_bytes_still_match_the_generator(string fixture)
    {
        // The gate that forces a re-run. The probe's readings describe THESE bytes and the FS cites
        // them as measured on them; if the generator drifts from the tree the citation silently
        // stops being true.
        File.ReadAllBytes(RepoPaths.FixtureInput(fixture)).ShouldBe(CfProbeFixtures.Build(fixture));
    }

    [Theory]
    [MemberData(nameof(AllProbes))]
    public void Every_probe_input_declares_itself_one(string fixture)
    {
        // `spec/fixtures/README.md` §1 turns on a fixture's kind being declared rather than
        // inferred, and the whole `CF/open-*` family is the kind that has no expectation at all.
        // A README that dropped the sentence would leave the next reader treating a question as an
        // assertion.
        string readme = File.ReadAllText(Path.Combine(RepoPaths.Fixture(fixture), "README.md"));

        readme.ShouldContain("oracle-probe input, not a render fixture", Case.Sensitive, fixture);
        readme.ShouldContain("tools/oracle-probe/fs04-open-1-8.ps1", Case.Sensitive, fixture);

        if (CfProbeFixtures.QueuedToRig.Contains(fixture))
        {
            // A queued input must NOT cite the probe record: there is no reading of it in there,
            // and a citation would read as one. What it owes instead is the queue — which rig, and
            // that the FS's fallback stands until the rig answers.
            readme.ShouldNotContain("unpublished oracle-probe record FS-04-open-1-8", Case.Sensitive, fixture);
            readme.ShouldContain("queued to the FS-13", Case.Insensitive, fixture);
            readme.ShouldContain("must not be run ad-hoc", Case.Sensitive, fixture);
            return;
        }

        if (CfProbeFixtures.AnsweredByThePaintProbe.Contains(fixture))
        {
            readme.ShouldContain("tools/oracle-probe/fs04-cf-paint-author.py", Case.Sensitive, fixture);
            return;
        }

        readme.ShouldContain("unpublished oracle-probe record FS-04-open-1-8", Case.Sensitive, fixture);
    }

    [Theory]
    [MemberData(nameof(AllProbes))]
    public void The_feature_registry_lists_every_probe_input(string fixture)
    {
        // gen-features' REG006 catches a fixture directory no entry lists, and REG003 catches a
        // listed path that dangles — but only when the yaml is read. Asserting it here means a
        // probe input added without a registry row fails in the suite that owns it.
        File.ReadAllText(Path.Combine(RepoPaths.Root, "spec", "features.yaml"))
            .ShouldContain(fixture, Case.Sensitive);
    }

    [Theory]
    [MemberData(nameof(AllProbes))]
    public void No_probe_input_carries_an_expectation_it_would_have_to_earn(string fixture)
    {
        // The other half of "not a render fixture": an `expected.ir.json` here would be a golden
        // for an evaluation front that does not exist, produced by nothing.
        Directory.EnumerateFiles(RepoPaths.Fixture(fixture)).Select(Path.GetFileName)
            .Order(StringComparer.Ordinal)
            .ShouldBe(["README.md", "input.xlsx"]);
    }

    [Theory]
    [MemberData(nameof(AllProbes))]
    public void Every_dxfId_a_rule_states_is_supplied_by_the_package(string fixture)
    {
        // Not a style point — a measured openability rule. `cf-blocks-parse-refusal.md` §4.2
        // isolated a dangling `@dxfId` as a cause of desktop Excel refusing a package outright,
        // and an oracle input Excel refuses answers nothing. Asserted over the markup rather than
        // the model because the reader tolerates the dangling case that Excel does not.
        //
        // Over every worksheet part, not `sheet1.xml`: CF/open-13-x14-cfvo-twin declares two, and a
        // dangling dxfId on the second would refuse the package while this census stayed green.
        int supplied = Regex.Count(Part(fixture, "xl/styles.xml"), "<dxf>");

        foreach (string sheet in Worksheets(fixture))
        {
            foreach (Match stated in Regex.Matches(sheet, @"dxfId=""(\d+)"""))
            {
                int.Parse(stated.Groups[1].Value, CultureInfo.InvariantCulture)
                    .ShouldBeLessThan(supplied, $"{fixture}: dxfId {stated.Groups[1].Value} has no dxf");
            }
        }
    }

    [Theory]
    [MemberData(nameof(AllProbes))]
    public void Every_cellIs_rule_states_an_operator(string fixture)
    {
        // The second measured openability rule, `cf-blocks-parse-refusal.md` §4.3: a `cellIs` with
        // no `@operator` is one of exactly four constructs that made Excel refuse a package, and it
        // is selective — no other rule type objects. Every `cellIs` here is one this file's answer
        // depends on.
        foreach (CfRule rule in Rules(fixture).Where(static rule => rule.Type == CfRuleType.CellIs))
        {
            rule.Operator.ShouldNotBeNull($"{fixture}: priority {rule.Priority}");
        }
    }

    // -------------------------------------------------------------------------------------------
    // Per-fixture markup. Each of these pins the thing its open-decision row's answer rests on.
    // -------------------------------------------------------------------------------------------

    [Fact]
    public void Open_1_asks_seven_rules_over_one_column_of_five_value_classes()
    {
        // The record's §3 table is 7 rules × 5 cells. Its conclusion — the class ranking — is
        // carried by exactly three of those cells being a Text or a Boolean under a numeric
        // operand, so the value classes are as much the question as the rules are.
        IReadOnlyList<CfRule> rules = Rules(CfProbeFixtures.MixedTypeOrdering);

        rules.Select(static rule => (rule.Operator, Operands: Describe(rule))).ShouldBe(
        [
            (CfOperator.GreaterThan, "0"),
            (CfOperator.Equal, "\"a\""),
            (CfOperator.LessThan, "\"b\""),
            (CfOperator.NotEqual, "\"a\""),
            (CfOperator.Between, "0|100"),
            (CfOperator.NotBetween, "0|100"),

            // G is the column that separates "mixed never matches" from "the classes are ranked"
            // for `between`; its operands STRADDLE the class boundary and that is the whole point.
            (CfOperator.Between, "0|\"z\""),
        ]);

        string sheet = Part(CfProbeFixtures.MixedTypeOrdering, "xl/worksheets/sheet1.xml");
        sheet.ShouldContain("""<c r="A3" t="inlineStr"><is><t>1</t></is></c>""", Case.Sensitive);
        sheet.ShouldContain("""<c r="A4" t="inlineStr"><is><t>a</t></is></c>""", Case.Sensitive);
        sheet.ShouldContain("""<c r="A5" t="b"><v>1</v></c>""", Case.Sensitive);

        // Row 6 is the absent cell §5.1's blank-coercion bullet is about. An empty `<c/>` is a
        // different construct and would make three of the record's readings describe it instead.
        sheet.ShouldNotContain("r=\"A6\"", Case.Sensitive);
    }

    [Fact]
    public void Open_2_asks_a_reversed_pair_beside_its_correctly_ordered_control()
    {
        // Without the control, "nothing highlighted" is the old FS rule's answer AND what a rule
        // Excel declined to evaluate produces. The record's §4.2 turns on the two being present.
        Rules(CfProbeFixtures.ReversedBetween)
            .Select(static rule => (rule.Operator, Operands: Describe(rule)))
            .ShouldBe(
            [
                (CfOperator.Between, "5|1"),
                (CfOperator.Between, "1|5"),
                (CfOperator.NotBetween, "5|1"),
                (CfOperator.NotBetween, "1|5"),
            ]);
    }

    [Fact]
    public void Open_3_asks_three_numeric_cells_whose_display_differs_from_General_three_ways()
    {
        // Queued to the FS-13 rig, so nothing has read this one yet — which is exactly why the
        // markup needs pinning: a drift before the rig run would leave the rig answering a
        // question the README does not describe.
        IReadOnlyList<CfRule> rules = Rules(CfProbeFixtures.TextRuleNumericSerialization);

        rules.Select(static rule => rule.Type).ShouldAllBe(type => type == CfRuleType.ContainsText);
        rules.Select(static rule => rule.Text).ShouldBe(["2024", "1234.5", "%"]);

        string styles = Part(CfProbeFixtures.TextRuleNumericSerialization, "xl/styles.xml");
        foreach (string code in new[] { "yyyy\\-mm\\-dd", "#,##0.00", "0%" })
        {
            styles.ShouldContain($"formatCode=\"{code}\"", Case.Sensitive);
        }

        // The derived formula Excel's own writer emits. FS-04 §5 ignores it, but its presence is
        // half of why this row is queued (the record's §12), so its absence would change the
        // question.
        Part(CfProbeFixtures.TextRuleNumericSerialization, "xl/worksheets/sheet1.xml")
            .ShouldContain("NOT(ISERROR(SEARCH(", Case.Sensitive);
    }

    [Fact]
    public void Open_4_asks_nine_key_pairs_including_the_two_that_identify_the_mechanism()
    {
        IReadOnlyList<CfRule> rules = Rules(CfProbeFixtures.DuplicateKeying);

        rules.Select(static rule => rule.Type).ShouldBe(
        [
            CfRuleType.DuplicateValues, CfRuleType.DuplicateValues, CfRuleType.DuplicateValues,
            CfRuleType.UniqueValues,
            CfRuleType.DuplicateValues, CfRuleType.DuplicateValues, CfRuleType.DuplicateValues,
            CfRuleType.DuplicateValues, CfRuleType.DuplicateValues,
        ]);

        string sheet = Part(CfProbeFixtures.DuplicateKeying, "xl/worksheets/sheet1.xml");

        // B's seventeen digits are the 15-digit-equality half of the row: at fifteen they would be
        // the same literal and the question would be gone.
        sheet.ShouldContain("<v>0.30000000000000004</v>", Case.Sensitive);

        // H and I. These two are the only cells that separate "the text is parsed as a number"
        // from "the number is serialized as text" — the record's §5.2 rests on them alone, and the
        // second mechanism was the more attractive story, so losing them would not be noticed.
        sheet.ShouldContain("""<c r="H3" t="inlineStr"><is><t>1.0</t></is></c>""", Case.Sensitive);
        sheet.ShouldContain("""<c r="I3" t="inlineStr"><is><t>01</t></is></c>""", Case.Sensitive);

        // F and G, the two cross-class controls that keep the answer from generalising to Boolean.
        sheet.ShouldContain("""<c r="F2" t="b"><v>1</v></c>""", Case.Sensitive);
        sheet.ShouldContain("""<c r="G3" t="b"><v>1</v></c>""", Case.Sensitive);
    }

    [Fact]
    public void Open_5_asks_six_percent_ranks_and_both_zero_ranks_at_two_scope_sizes()
    {
        IReadOnlyList<CfBlock> blocks = Blocks(CfProbeFixtures.Top10PercentRounding);

        // The ranks ARE the discrimination. Drop rank 80 and `max(1, floor)` becomes
        // indistinguishable from a round-half-down; drop rank 1 or the two zeroes and the
        // `k ≤ 0` clause goes unmeasured. §5.5's amendment states a rule, so it needs all of them.
        blocks.SelectMany(static block => block.Rules)
            .Select(static rule => (rule.Rank, rule.Percent))
            .ShouldBe(
            [
                (10, true), (30, true), (50, true),
                (3, false),
                (80, true), (1, true), (100, true), (0, true),
                (0, false),

                // The wide block: the same two zero ranks again, then the explicit rank-10 rules a
                // substitution of the attribute's default would make them identical to.
                (0, true), (0, false), (10, true), (10, false),
            ]);

        // The wide block's SCOPE is half of what it asks, and no projection to (rank, percent) can
        // see it. At n = 7 a substituted default and a branch-asymmetric reading of `@rank="0"`
        // predict the same two counts; only a larger n separates them, so shrinking J–M back to
        // seven rows would leave the assertion above green over a workbook that settles nothing.
        blocks
            .Select(static block => $"{block.Ranges[0].From.ToA1()}:{block.Ranges[0].To.ToA1()}")
            .ShouldBe(
            [
                "A2:A8", "B2:B8", "C2:C8", "D2:D8", "E2:E8", "F2:F8", "G2:G8", "H2:H8", "I2:I8",
                "J2:J21", "K2:K21", "L2:L21", "M2:M21",
            ]);

        // Twenty NUMERIC cells, not twenty rows: n is the count of numeric cells in scope (§4), so
        // a blank anywhere in J–M would make both models predict counts neither column shows.
        string sheet = Part(CfProbeFixtures.Top10PercentRounding, "xl/worksheets/sheet1.xml");
        foreach (int row in Enumerable.Range(2, 20))
        {
            foreach (char column in "JKLM")
            {
                sheet.ShouldContain(
                    string.Create(CultureInfo.InvariantCulture, $"<c r=\"{column}{row}\"><v>"),
                    Case.Sensitive);
            }
        }
    }

    [Fact]
    public void Open_6_asks_two_automatic_axes_and_one_middle_calibration()
    {
        (DataBarSpec Bar, CfDataBarExtension Twin)[] bars = TwinnedBars(CfProbeFixtures.DataBarAutomaticAxis);

        bars.Select(static pair => pair.Twin.AxisPosition).ShouldBe(
        [
            DataBarAxisPosition.Automatic,
            DataBarAxisPosition.Automatic,

            // The `middle` block is not a spare: it separates "Excel caps the automatic axis" from
            // "Excel treats automatic as middle", and it is what confirmed §5.9's other bullet to
            // under 0.01 pt in the same export.
            DataBarAxisPosition.Middle,
        ]);

        // 0/100 makes p(v) equal u(v), so a measured x is directly a proportion — the record's §7
        // arithmetic is stated that way throughout. `gradient` off keeps a bar one rectangle
        // rather than an axial shading.
        foreach ((DataBarSpec bar, CfDataBarExtension twin) in bars)
        {
            twin.MinLength.ShouldBe(0);
            twin.MaxLength.ShouldBe(100);
            twin.Gradient.ShouldBe(false);
            bar.MinLength.ShouldBe(0);
            bar.MaxLength.ShouldBe(100);
        }

        string sheet = Part(CfProbeFixtures.DataBarAutomaticAxis, "xl/worksheets/sheet1.xml");
        sheet.ShouldContain("<v>-1000</v>", Case.Sensitive);

        // Row 8's ruler. Without it a measured x is a number in PDF user space and nothing else.
        sheet.ShouldContain("""<row r="8">""", Case.Sensitive);
    }

    [Fact]
    public void Open_7_asks_four_row_heights_and_four_vertical_alignments()
    {
        IReadOnlyList<CfRule> rules = Rules(CfProbeFixtures.IconGlyphMetrics);

        rules.Select(static rule => rule.Type).ShouldAllBe(type => type == CfRuleType.IconSet);
        rules.Count.ShouldBe(7);
        rules.Select(static rule => rule.IconSet!.ShowValue).ShouldAllBe(shown => !shown);
        rules.Select(static rule => rule.IconSet!.SetName)
            .ShouldAllBe(name => name == "3TrafficLights1");

        // The bands, which the generator derives from IconRowHeights rather than writing out:
        // three size bands down column A, then the placement band's four alignment columns. This
        // is the shape the record's §8.1 table reports a reading per row of.
        Blocks(CfProbeFixtures.IconGlyphMetrics)
            .Select(static block => $"{block.Ranges[0].From.ToA1()}:{block.Ranges[0].To.ToA1()}")
            .ShouldBe(["A2:A4", "A6:A8", "A10:A12", "A14:A16", "B14:B16", "C14:C16", "D14:D16"]);

        string sheet = Part(CfProbeFixtures.IconGlyphMetrics, "xl/worksheets/sheet1.xml");

        // Four heights, not three: one clamped height can only refute a value of §5.10's constant,
        // and 9 pt with 12 pt identify it. The two tall ones confirm the 12 pt ceiling. Asserted
        // through the generator's own list, because that is where the workbook takes them from —
        // a literal here would be a second statement of the same four numbers, free to drift.
        CfProbeFixtures.IconRowHeights.ShouldBe([9d, 12d, 15d, 60d]);
        foreach (double height in CfProbeFixtures.IconRowHeights)
        {
            sheet.ShouldContain(
                string.Create(CultureInfo.InvariantCulture, $"ht=\"{height}\""),
                Case.Sensitive);
        }

        // The placement band. Without the three stated alignments beside the unstated one, "follows
        // the cell" and "centred by §5.10" are the same reading.
        string styles = Part(CfProbeFixtures.IconGlyphMetrics, "xl/styles.xml");
        foreach (string vertical in new[] { "top", "center", "bottom" })
        {
            styles.ShouldContain($"<alignment vertical=\"{vertical}\"/>", Case.Sensitive);
        }
    }

    [Fact]
    public void Open_8_asks_a_constant_column_and_a_spread_control_at_both_scale_lengths()
    {
        ColorScaleSpec[] scales =
        [
            .. Rules(CfProbeFixtures.ColorScaleDegenerate)
                .Select(static rule => rule.ColorScale ?? throw new InvalidOperationException(
                    "Open 8's rules are all colorScale.")),
        ];

        scales.Select(static scale => scale.Colors.Count).ShouldBe([3, 3, 2, 2]);
        scales[0].Cfvos.Select(static cfvo => cfvo.Type)
            .ShouldBe([CfvoType.Min, CfvoType.Percentile, CfvoType.Max]);

        // The candidates a reading has to separate are min, mid, max and no fill; two of them
        // sitting close in sRGB would make the answer an impression rather than a triple.
        scales[0].Colors.ShouldBe(
            [Rgba.FromRgb(0xFF0000u), Rgba.FromRgb(0xFFC000u), Rgba.FromRgb(0x00B050u)]);
        scales[2].Colors.ShouldBe([Rgba.FromRgb(0xFF0000u), Rgba.FromRgb(0x0070C0u)]);

        string sheet = Part(CfProbeFixtures.ColorScaleDegenerate, "xl/worksheets/sheet1.xml");
        sheet.ShouldContain("""<c r="A2"><v>50</v></c>""", Case.Sensitive);
        sheet.ShouldContain("""<c r="B6"><v>100</v></c>""", Case.Sensitive);
    }

    [Fact]
    public void Open_11_states_no_negative_border_colour_on_the_column_that_asks_about_it()
    {
        // The absence IS the fixture, the same way `CF/data-bar-classic-defaults`' absent extLst
        // is. A colour creeping into column A would make another question of it.
        (DataBarSpec Bar, CfDataBarExtension Twin)[] bars =
            TwinnedBars(CfProbeFixtures.NegativeBorderColorAbsent);

        bars.Length.ShouldBe(2);
        foreach ((DataBarSpec _, CfDataBarExtension twin) in bars)
        {
            twin.Border.ShouldBe(true);
            twin.NegativeBarBorderColorSameAsPositive.ShouldBeFalse();
            twin.BorderColor.ShouldNotBeNull();
            twin.NegativeFillColor.ShouldNotBeNull();
        }

        bars[0].Twin.NegativeBorderColor.ShouldBeNull("column A is the question");
        bars[1].Twin.NegativeBorderColor.ShouldNotBeNull("column B is the control");

        // Four candidate answers, four distinct triples: the negative fill, the positive border,
        // the positive fill, and §5.9's hard sRGB(255,0,0).
        new[]
        {
            bars[0].Bar.Fill, bars[0].Twin.BorderColor!.Value, bars[0].Twin.NegativeFillColor!.Value,
            Rgba.FromRgb(0xFF0000u),
        }.Distinct().Count().ShouldBe(4);
    }

    [Fact]
    public void Open_13_asks_both_arms_of_its_own_condition_beside_the_control_that_coincides()
    {
        // FS-04 Open 13's discovery task names data "spanning zero" and its own next sentence says
        // the two readings differ only when `min(V) > 0` or `max(V) < 0`. Over data spanning zero
        // they COINCIDE — `autoMin` is `min(0, min(V))` — so a workbook carrying only the task's
        // first sentence could not settle the row. This one carries three columns and this test is
        // what stops the two discriminating ones being "simplified" back to the inert shape.
        IReadOnlyList<string> sheets = Worksheets(CfProbeFixtures.X14CfvoTwin);
        sheets.Count.ShouldBe(2, "the row names two twin shapes, one per sheet");

        string probe = sheets[0];

        // A: min(V) = 20 > 0.  C: max(V) = -20 < 0.  B: the row's own words, where they coincide.
        probe.ShouldContain("""<c r="A2"><v>20</v></c>""", Case.Sensitive);
        probe.ShouldContain("""<c r="A6"><v>100</v></c>""", Case.Sensitive);
        probe.ShouldContain("""<c r="B2"><v>-100</v></c>""", Case.Sensitive);
        probe.ShouldContain("""<c r="B6"><v>100</v></c>""", Case.Sensitive);
        probe.ShouldContain("""<c r="C2"><v>-100</v></c>""", Case.Sensitive);
        probe.ShouldContain("""<c r="C6"><v>-20</v></c>""", Case.Sensitive);

        // Three classic bars stating min/max, three twins stating autoMin/autoMax. Counted rather
        // than merely present: a twin that lost its pair would leave the row asking nothing.
        Regex.Count(probe, """<cfvo type="min"/><cfvo type="max"/>""").ShouldBe(3);
        Regex.Count(probe, """<x14:cfvo type="autoMin"/><x14:cfvo type="autoMax"/>""").ShouldBe(3);

        // `automatic` is the only §5.9 branch whose geometry depends on where zero falls between
        // barMin and barMax, and so the only one on which the two readings are visible at all.
        Regex.Count(probe, "axisPosition=\"automatic\"").ShouldBe(3);

        // The twin match is what makes this the twinned case: three classic ids, three x14 ids, and
        // every classic rule paired with a twin.
        foreach (CfBlock block in Blocks(CfProbeFixtures.X14CfvoTwin))
        {
            foreach (CfRule rule in block.Rules)
            {
                rule.TwinId.ShouldNotBeNull(
                    $"priority {rule.Priority}: every bar here carries FS-04 §1's twin key");
            }
        }

        // The `xm:f` sheet. Its two carriers disagree on purpose — 20/100 classic against 30/60
        // through the twin — because Excel's own output states the same thresholds twice and no
        // reading of this row can be taken from a file where both answers draw the same bar.
        string formula = sheets[1];
        formula.ShouldContain("""<c r="B1"><v>30</v></c>""", Case.Sensitive);
        formula.ShouldContain("""<cfvo type="min"/><cfvo type="max"/>""", Case.Sensitive);
        formula.ShouldContain("""<x14:cfvo type="formula"><xm:f>$B$1</xm:f></x14:cfvo>""", Case.Sensitive);
        formula.ShouldContain("""<x14:cfvo type="formula"><xm:f>$B$1*2</xm:f></x14:cfvo>""", Case.Sensitive);
    }

    // -------------------------------------------------------------------------------------------

    private static IReadOnlyList<CfRule> Rules(string fixture) =>
        [.. Blocks(fixture).SelectMany(static block => block.Rules)];

    /// <summary>Every conditional-formatting block of every sheet a probe input declares.</summary>
    /// <remarks>
    /// Over <c>Contents</c> rather than <c>Only</c>: <see cref="CfProbeFixtures.X14CfvoTwin"/> is the
    /// first probe input with two sheets, and a census that read the first would have gone quiet
    /// about the second rather than failing — which is the shape of miss these censuses exist to
    /// prevent.
    /// </remarks>
    private static IReadOnlyList<CfBlock> Blocks(string fixture) =>
    [
        .. WorksheetRun.BuildFile(RepoPaths.FixtureInput(fixture)).Contents
            .SelectMany(static content => content.Sheet.ConditionalFormatting),
    ];

    /// <summary>
    /// Each classic <c>dataBar</c> paired with the x14 twin FS-04 §1's key matches it to. Paired by
    /// <c>TwinId</c> rather than by position: the twin match is what makes these two fixtures the
    /// twinned case at all, and a pairing by index would still pass if the ids stopped agreeing.
    /// </summary>
    private static (DataBarSpec Bar, CfDataBarExtension Twin)[] TwinnedBars(string fixture)
    {
        WorksheetRunResult run = WorksheetRun.BuildFile(RepoPaths.FixtureInput(fixture));
        var twins = run.Only.Sheet.ConditionalFormattingExtensions
            .Where(static extension => extension.Id is not null && extension.DataBar is not null)
            .ToDictionary(
                static extension => extension.Id!,
                static extension => extension.DataBar!,
                StringComparer.OrdinalIgnoreCase);

        return
        [
            .. run.Only.Sheet.ConditionalFormatting
                .SelectMany(static block => block.Rules)
                .Select(rule => (
                    Bar: rule.DataBar ?? throw new InvalidOperationException(
                        $"{fixture}: every rule here is a dataBar."),
                    Twin: twins[
                        rule.TwinId ?? throw new InvalidOperationException(
                            $"{fixture}: every dataBar here carries FS-04 §1's twin key.")])),
        ];
    }

    /// <summary>A rule's operands as one string, so an operand pair is asserted as a pair.</summary>
    private static string Describe(CfRule rule) => string.Join(
        '|',
        rule.Operands.Select(static operand => operand.Kind switch
        {
            CfOperandKind.Number => operand.Number!.Value.ToString("R", CultureInfo.InvariantCulture),
            CfOperandKind.Text => $"\"{operand.Str}\"",
            CfOperandKind.Boolean => operand.Bool!.Value ? "TRUE" : "FALSE",
            _ => operand.Kind.ToString(),
        }));

    /// <summary>Every <c>xl/worksheets/sheetN.xml</c> part a probe input carries, in name order.</summary>
    private static IReadOnlyList<string> Worksheets(string fixture)
    {
        using ZipArchive package = ZipFile.OpenRead(RepoPaths.FixtureInput(fixture));
        return
        [
            .. package.Entries
                .Where(static entry => entry.FullName.StartsWith("xl/worksheets/", StringComparison.Ordinal))
                .OrderBy(static entry => entry.FullName, StringComparer.Ordinal)
                .Select(static entry =>
                {
                    using var reader = new StreamReader(entry.Open());
                    return reader.ReadToEnd();
                }),
        ];
    }

    private static string Part(string fixture, string part)
    {
        using ZipArchive package = ZipFile.OpenRead(RepoPaths.FixtureInput(fixture));
        ZipArchiveEntry entry = package.GetEntry(part)
            ?? throw new InvalidOperationException($"{fixture} has no {part}.");
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }
}
