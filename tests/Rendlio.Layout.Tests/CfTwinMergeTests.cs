using System.Globalization;
using Rendlio.Harness;
using Rendlio.Model;
using Rendlio.Ooxml;
using Rendlio.Report;

namespace Rendlio.Layout.Tests;

/// <summary>
/// FS-04 §1's twin merge: which classic rule an <c>x14:cfRule</c> selects, what its attributes
/// override once it has, W2514 for a twin that selects no single rule, and the routing of content
/// §1's read list does not name.
/// </summary>
/// <remarks>
/// <para>The rules here are hand-built, unlike elsewhere in this assembly, because the one
/// committed workbook carrying an x14 half — <c>PARSE/cf-blocks-parse</c> — carries exactly two
/// twins, and the matrix below needs a stated/unstated pair per member and five different match
/// outcomes. That fixture is still asserted end to end at the bottom of this class, through the
/// real FS-01 front over committed bytes, so nothing here rests only on a model a test wrote.</para>
/// <para>Every classic bar starts from <see cref="ClassicBar"/>, which is §1's classic default
/// column as the parse produces it for an element with no twin — 10/90/1, gradient, no border,
/// context, axis <c>none</c>, negatives in the positive colour. That is deliberate: the merge takes
/// its no-override values off the classic spec, so a test starting from anything else would pass
/// while the parse and the FS disagreed.</para>
/// </remarks>
public sealed class CfTwinMergeTests
{
    private const string Fs04 = "docs/FS/FS-04-conditional-formatting.md";

    /// <summary>The fixture whose x14 half FS-04 §1 is read against (FS-01 §3 parses it).</summary>
    private const string BlocksFixture = "PARSE/cf-blocks-parse";

    private const string TwinId = "{B025F937-C7B1-47D3-B67F-A62EFF666E3E}";

    private const string OtherId = "{FC87AEE6-9EDD-4A0A-B7FB-166176984837}";

    [Fact]
    public void A_twin_agreeing_on_both_halves_overrides_every_attribute_it_states()
    {
        // §1's twin-merge bullet, all twelve members at once, against a twin that states every one
        // of them — and states a different value from the classic column for each, so a member left
        // unmerged fails rather than coincidentally matching.
        CfDataBarExtension states = Unstated with
        {
            MinLength = 0,
            MaxLength = 100,
            Border = true,
            Gradient = false,
            Direction = DataBarDirection.RightToLeft,
            AxisPosition = DataBarAxisPosition.Middle,
            NegativeBarColorSameAsPositive = false,
            NegativeBarBorderColorSameAsPositive = false,
            BorderColor = Rgba.FromRgb(0x638EC6u),
            NegativeFillColor = Rgba.FromRgb(0xFF0000u),
            NegativeBorderColor = Rgba.FromRgb(0x00FF00u),
            AxisColor = Rgba.FromRgb(0x0000FFu),
        };

        DataBarSpec merged = MergedBar([Bar(1, TwinId, "C1:C10")], [Twin(states, TwinId, "C1:C10")]);

        merged.ShouldBe(ClassicBar() with
        {
            MinLength = 0,
            MaxLength = 100,
            Border = true,
            Gradient = false,
            Direction = DataBarDirection.RightToLeft,
            AxisPosition = DataBarAxisPosition.Middle,
            NegativeSameAsPositive = false,
            NegativeBorderSameAsPositive = false,
            BorderColor = Rgba.FromRgb(0x638EC6u),
            NegativeFill = Rgba.FromRgb(0xFF0000u),
            NegativeBorderColor = Rgba.FromRgb(0x00FF00u),
            AxisColor = Rgba.FromRgb(0x0000FFu),
        });
    }

    [Fact]
    public void A_twin_that_leaves_an_attribute_out_means_x14s_default_and_not_the_classic_one()
    {
        // Excel writes no attribute that equals x14's default, so this silent twin is the common one: a
        // bar with an axis, whose negative values have a colour of their own.
        DataBarSpec merged = MergedBar([Bar(1, TwinId, "C1:C10")], [Twin(TwinId, "C1:C10")]);

        merged.ShouldBe(ClassicBar() with
        {
            AxisPosition = DataBarAxisPosition.Automatic,
            NegativeSameAsPositive = false,
            NegativeFill = Rgba.White,
            AxisColor = Rgba.White,
        });
    }

    [Theory]
    [InlineData(10, 90, null, null, 10, 90)]
    [InlineData(10, 90, 0, 100, 0, 100)]
    [InlineData(10, 90, 30, 70, 10, 90)]
    [InlineData(0, 100, 30, 70, 0, 100)]
    [InlineData(20, 60, 0, 100, 20, 60)]
    [InlineData(20, 60, 30, 70, 20, 60)]
    public void The_lengths_are_the_classic_ones_unless_the_twin_says_the_whole_room(
        int classicLeast,
        int classicMost,
        int? twinLeast,
        int? twinMost,
        int least,
        int most)
    {
        // Nine pairs of elements under three axis positions, sheets LenAuto to LenNone of the probe.
        CfRule rule = Bar(1, TwinId, "C1:C10");
        rule = rule with { DataBar = rule.DataBar! with { MinLength = classicLeast, MaxLength = classicMost } };
        DataBarSpec merged = MergedBar(
            [rule],
            [Twin(Unstated with { MinLength = twinLeast, MaxLength = twinMost }, TwinId, "C1:C10")]);

        (merged.MinLength, merged.MaxLength).ShouldBe((least, most));
    }

    [Theory]
    [InlineData(CfvoType.AutoMin, CfvoType.AutoMax, CfvoType.AutoMin, CfvoType.AutoMax)]
    [InlineData(CfvoType.AutoMin, CfvoType.Num, CfvoType.AutoMin, CfvoType.Max)]
    [InlineData(CfvoType.Percent, CfvoType.Percentile, CfvoType.Min, CfvoType.Max)]
    [InlineData(CfvoType.Formula, CfvoType.AutoMax, CfvoType.Min, CfvoType.AutoMax)]
    public void The_thresholds_are_the_classic_ones_unless_the_twin_makes_them_automatic(
        CfvoType twinLow,
        CfvoType twinHigh,
        CfvoType low,
        CfvoType high)
    {
        CfDataBarExtension states = Unstated with { Cfvos = [Threshold(twinLow), Threshold(twinHigh)] };
        var report = new ReportBuilder(CfWarnings.Messages);
        DataBarSpec merged = CfTwinMerge.Instance
            .Merge([Bar(1, TwinId, "C1:C10")], [Twin(states, TwinId, "C1:C10")], "Sheet1", report)
            .ShouldHaveSingleItem()
            .DataBar.ShouldNotBeNull();

        (merged.Min.Type, merged.Max.Type).ShouldBe((low, high));

        // Excel does not use the others either, so there is nothing to say about them.
        CompatibilityReport built = CfRun.Seal(report);
        built.Warnings.ShouldBeEmpty();
        built.Features.ShouldBeEmpty();

        static Cfvo Threshold(CfvoType type) => new(type, Val: 50, Gte: true, Formula: null);
    }

    [Fact]
    public void A_twins_colours_are_handed_out_in_their_order_to_what_the_flags_ask_for()
    {
        // Ten combinations are on the probe's sheet BarColour; these are the three that tell the rule.
        CfDataBarExtension states = Unstated with { Border = true, NegativeBarBorderColorSameAsPositive = false };
        var one = Rgba.FromRgb(0x111111u);
        var two = Rgba.FromRgb(0x222222u);
        var three = Rgba.FromRgb(0x333333u);

        // The border colour is not stated: each of the others moves up by one, and the axis is white.
        DataBarSpec shifted = Merge(states with { NegativeFillColor = one, NegativeBorderColor = two, AxisColor = three });
        (shifted.BorderColor, shifted.NegativeFill, shifted.NegativeBorderColor, shifted.AxisColor)
            .ShouldBe((one, two, three, Rgba.White));

        // Without a border the negative border is not asked for, whatever its own flag says.
        DataBarSpec plain = Merge(states with { Border = false, NegativeFillColor = one, AxisColor = two });
        (plain.BorderColor, plain.NegativeFill, plain.NegativeBorderColor, plain.AxisColor).ShouldBe((null, one, null, two));

        // No axis and no colour of its own for a negative value: nothing is asked for.
        DataBarSpec none = Merge(Unstated with
        {
            NegativeBarColorSameAsPositive = true,
            AxisPosition = DataBarAxisPosition.None,
            NegativeFillColor = one,
        });
        (none.BorderColor, none.NegativeFill, none.NegativeBorderColor, none.AxisColor).ShouldBe((null, null, null, null));

        static DataBarSpec Merge(CfDataBarExtension states) =>
            MergedBar([Bar(1, TwinId, "C1:C10")], [Twin(states, TwinId, "C1:C10")]);
    }

    [Fact]
    public void The_id_alone_merges_and_the_rule_keeps_its_own_range()
    {
        // Sheet TwinRange of the probe: a twin over A1:A3, and one over cells the rule does not touch.
        // Excel draws both over the whole of the rule's own range.
        var report = new ReportBuilder(CfWarnings.Messages);
        CfRule merged = CfTwinMerge.Instance
            .Merge([Bar(1, TwinId, "C1:C10")], [Twin(Unstated with { Gradient = false }, TwinId, "Z1:Z5")], "Sheet1", report)
            .ShouldHaveSingleItem();

        merged.DataBar.ShouldNotBeNull().Gradient.ShouldBeFalse();
        merged.Ranges.ShouldBe(Ranges("C1:C10"));
        Warnings(report).ShouldBeEmpty();
    }

    [Fact]
    public void A_twin_carrying_no_x14_dataBar_leaves_the_rule_alone()
    {
        // A matched twin with nothing to override with. §1 states the merge over the data-bar
        // members and nothing else, so an x14:cfRule holding no x14:dataBar changes no member —
        // and, holding only content §1's read list covers, reports nothing either.
        IReadOnlyList<CfRule> rules = [Bar(1, TwinId, "C1:C10")];
        var report = new ReportBuilder(CfWarnings.Messages);

        CfTwinMerge.Instance.Merge(rules, [NoBar(TwinId, "C1:C10")], "Sheet1", report).ShouldBe(rules);
        Warnings(report).ShouldBeEmpty();
    }

    [Fact]
    public void A_classic_rule_carrying_no_dataBar_is_left_alone_by_a_dataBar_twin()
    {
        // The other half of the same rule: there is nothing on a cellIs rule for an x14:dataBar's
        // attributes to land on, and §1 states no member of any other visual child that x14 feeds.
        CfRule rule = Rule(CfRuleType.CellIs, 1, TwinId, Ranges("C1:C10"));
        var report = new ReportBuilder(CfWarnings.Messages);

        CfTwinMerge.Instance
            .Merge([rule], [Twin(Unstated with { Border = true }, TwinId, "C1:C10")], "Sheet1", report)
            .ShouldBe([rule]);
        Warnings(report).ShouldBeEmpty();
    }

    [Fact]
    public void The_sqref_half_alone_does_not_merge()
    {
        // The other miss: the cells agree and the GUID does not. Every rule in a block carries the
        // block's @sqref, so xm:sqref alone cannot choose between them.
        CfRule rule = Bar(1, TwinId, "C1:C10");
        var report = new ReportBuilder(CfWarnings.Messages);

        CfTwinMerge.Instance
            .Merge([rule], [Twin(Unstated with { Border = true }, OtherId, "C1:C10")], "Sheet1", report)
            .ShouldBe([rule]);

        Warnings(report).ShouldHaveSingleItem()
            .Message.ShouldContain("no classic rule states this id", Case.Sensitive);
    }

    [Fact]
    public void A_twin_stating_no_id_is_unmatchable_however_its_sqref_is_spelt()
    {
        // §1: "An x14:cfRule with no @id … is not merged." Tested against a rule the sqref alone
        // would have selected, so the refusal is the id's and not the ranges'.
        CfRule rule = Bar(1, TwinId, "C1:C10");
        var report = new ReportBuilder(CfWarnings.Messages);

        CfTwinMerge.Instance
            .Merge([rule], [Twin(Unstated with { Border = true }, id: null, "C1:C10")], "Sheet1", report)
            .ShouldBe([rule]);

        ReportWarning warning = Warnings(report).ShouldHaveSingleItem();
        warning.Message.ShouldContain("the x14:cfRule states no @id", Case.Sensitive);
        warning.Message.ShouldContain("twin ''", Case.Sensitive);
    }

    [Fact]
    public void A_twin_selecting_more_than_one_classic_rule_merges_neither()
    {
        // Two rules of one block, both carrying the same twin ext — the shape §1's "more than one"
        // arm is about. Neither merges: picking one by document order would style a rule the file
        // never keyed, and styling both would apply one x14 half twice.
        CfRule first = Bar(1, TwinId, "C1:C10");
        CfRule second = Bar(2, TwinId, "C1:C10");
        var report = new ReportBuilder(CfWarnings.Messages);

        CfTwinMerge.Instance
            .Merge([first, second], [Twin(Unstated with { Border = true }, TwinId, "C1:C10")], "Sheet1", report)
            .ShouldBe([first, second]);

        Warnings(report).ShouldHaveSingleItem()
            .Message.ShouldContain("2 classic rules state this id over the same cells", Case.Sensitive);
    }

    [Fact]
    public void Several_rules_stating_the_id_over_other_cells_are_counted_in_the_detail()
    {
        // The id matches more than once and the cells match nowhere, so nothing tells the rules apart.
        var report = new ReportBuilder(CfWarnings.Messages);

        CfTwinMerge.Instance.Merge(
            [Bar(1, TwinId, "C1:C10"), Bar(2, TwinId, "D1:D10")],
            [Twin(TwinId, "E1:E5")],
            "Sheet1",
            report);

        Warnings(report).ShouldHaveSingleItem()
            .Message.ShouldContain("2 classic rules state this id, none over the same cells", Case.Sensitive);
    }

    [Fact]
    public void A_classic_rule_whose_twin_id_names_no_x14_rule_reports_nothing()
    {
        // §1: "The converse is not an error and reports nothing — a classic rule whose TwinId names
        // no x14:cfRule (a producer may keep the ext after the x14 half is deleted) simply has no
        // twin." So the pass walks the twins, never the rules looking for a missing partner.
        CfRule orphan = Bar(1, TwinId, "C1:C10");
        CfRule keyed = Bar(2, OtherId, "D1:D10");
        var report = new ReportBuilder(CfWarnings.Messages);

        IReadOnlyList<CfRule> merged = CfTwinMerge.Instance.Merge(
            [orphan, keyed],
            [Twin(Unstated with { Border = true }, OtherId, "D1:D10")],
            "Sheet1",
            report);

        merged[0].ShouldBe(orphan);
        merged[1].DataBar.ShouldNotBeNull().Border.ShouldBeTrue();
        Warnings(report).ShouldBeEmpty();

        LayoutRepoPaths.Doc(Fs04).ShouldContain("The converse is not an error and reports nothing", Case.Sensitive);
    }

    [Fact]
    public void An_xm_sqref_spelt_in_two_pieces_selects_the_block_it_names()
    {
        // §1's worked example, through the merge rather than through CfTwinKey: the twin's sqref is
        // written in two pieces and the block's in one. List equality would refuse it with W2514
        // and drop the twin's styling.
        DataBarSpec merged = MergedBar(
            [Bar(1, TwinId, "A1:A4")],
            [Twin(Unstated with { AxisPosition = DataBarAxisPosition.Middle }, TwinId, "A1:A2", "A3:A4")]);

        merged.AxisPosition.ShouldBe(DataBarAxisPosition.Middle);
    }

    [Fact]
    public void A_matched_twin_carrying_unread_content_on_an_iconSet_rule_still_renders()
    {
        // §5.10's stated M1 semantics: "x14 per-position custom icons (x14:cfIcon) → M4; at M1 the
        // built-in @iconSet set is used, status approximated, W2507". So the rule is untouched and
        // the warning names the set it renders from.
        CfRule rule = Rule(CfRuleType.IconSet, 1, TwinId, Ranges("C1:C10"), icons: Icons());
        var report = new ReportBuilder(CfWarnings.Messages);

        CfTwinMerge.Instance
            .Merge([rule], [IconTwin(TwinId, "C1:C10")], "Sheet1", report)
            .ShouldBe([rule]);

        CompatibilityReport built = CfRun.Seal(report);
        ReportWarning warning = built.Warnings.ShouldHaveSingleItem();
        warning.Code.ShouldBe(CfWarnings.CustomIconsUnsupported);
        warning.Message.ShouldContain("3TrafficLights1", Case.Sensitive);

        Feature(built, Features.F_CF_IconCustom).Status.ShouldBe(FeatureStatus.Approximated);
    }

    [Fact]
    public void A_matched_twin_carrying_unread_content_elsewhere_leaves_the_rule_applying_nothing()
    {
        // §1 and §4 route the rest of "any other x14-only rule content" to W2501, whose semantics
        // are "rule not applied". A pre-pass cannot stop a rule matching, so it withholds
        // everything a match would produce: the visual child, the dxf whose facets §6 step 2 would
        // claim, and the stopIfTrue whose truncation is itself an effect.
        CfRule rule = Bar(1, TwinId, "C1:C10", dxfId: 3, stopIfTrue: true);
        var report = new ReportBuilder(CfWarnings.Messages);

        CfRule merged = CfTwinMerge.Instance
            .Merge([rule], [Unread(TwinId, "C1:C10")], "Sheet1", report)
            .ShouldHaveSingleItem();

        merged.DataBar.ShouldBeNull();
        merged.DxfId.ShouldBeNull();
        merged.StopIfTrue.ShouldBeFalse();

        // Everything that identifies the rule survives — §1 refuses what it applies, not that it is
        // there, and §3 step 2's sort still has to place it.
        merged.Priority.ShouldBe(1);
        merged.Type.ShouldBe(CfRuleType.DataBar);
        merged.Ranges.ShouldBe(rule.Ranges);

        CompatibilityReport built = CfRun.Seal(report);
        built.Warnings.ShouldHaveSingleItem().Code.ShouldBe(CfWarnings.OperandNotLiteralOrCellRef);
        Feature(built, Features.F_CF_DataBar).Status.ShouldBe(FeatureStatus.Unsupported);
    }

    [Fact]
    public void The_refused_rule_is_reported_against_its_own_kinds_feature()
    {
        // "The owning rule's F-CF-* occurrence": the id comes from FS-04's registry table by rule
        // type, so a colorScale refused over x14 content is not counted against data bars.
        CfRule rule = Rule(CfRuleType.ColorScale, 1, TwinId, Ranges("C1:C10"));
        var report = new ReportBuilder(CfWarnings.Messages);

        CfTwinMerge.Instance.Merge([rule], [Unread(TwinId, "C1:C10")], "Sheet1", report);

        Feature(CfRun.Seal(report), Features.F_CF_ColorScale).Status.ShouldBe(FeatureStatus.Unsupported);
    }

    [Fact]
    public void An_unmatchable_twin_carrying_unread_content_draws_both_reports()
    {
        // §1's order-of-checks clause: "the match is tested first and independently of what the
        // twin holds, so an x14:cfRule that is both unmatchable and outside this section's read
        // list draws W2514 for the failed match AND W2507/W2501 for the content. Both,
        // deliberately."
        var report = new ReportBuilder(CfWarnings.Messages);

        CfTwinMerge.Instance.Merge([Bar(1, TwinId, "C1:C10")], [Unread(OtherId, "E1:E5")], "Sheet1", report);

        Warnings(report).Select(static warning => warning.Code)
            .ShouldBe([CfWarnings.OperandNotLiteralOrCellRef, CfWarnings.UnmatchableTwin]);

        LayoutRepoPaths.Doc(Fs04).ShouldContain("Both, deliberately", Case.Sensitive);
    }

    [Fact]
    public void An_unmatchable_twin_whose_content_FS_04_1_reads_draws_W2514_alone()
    {
        // The control for the test above: the second report is the content's, not the failed
        // match's, so a twin holding only what §1 reads owes exactly one.
        var report = new ReportBuilder(CfWarnings.Messages);

        CfTwinMerge.Instance.Merge([Bar(1, TwinId, "C1:C10")], [Twin(OtherId, "E1:E5")], "Sheet1", report);

        Warnings(report).ShouldHaveSingleItem().Code.ShouldBe(CfWarnings.UnmatchableTwin);
    }

    [Fact]
    public void Of_two_twins_of_one_rule_the_later_one_stands()
    {
        // Two x14:cfRules stating one GUID, which §1 says nothing about: the order is the file's and
        // not a hash's, which is what makes the answer the same twice.
        DataBarSpec merged = MergedBar(
            [Bar(1, TwinId, "C1:C10")],
            [Twin(Unstated with { Gradient = false }, TwinId, "C1:C10"), Twin(Unstated with { Border = true }, TwinId, "C1:C10")]);

        merged.Border.ShouldBeTrue();
        merged.Gradient.ShouldBeTrue();
    }

    [Fact]
    public void The_merge_never_adds_drops_or_reorders_a_rule()
    {
        // The seam's contract, over a list where every outcome happens at once: one rule merged,
        // one refused, one orphaned, one untouched, and a twin that matches nothing.
        IReadOnlyList<CfRule> rules =
        [
            Bar(4, TwinId, "C1:C10"),
            Bar(3, OtherId, "D1:D10"),
            Bar(2, "{ORPHAN}", "F1:F10"),
            Bar(1, twinId: null, "G1:G10"),
        ];
        var report = new ReportBuilder(CfWarnings.Messages);

        IReadOnlyList<CfRule> merged = CfTwinMerge.Instance.Merge(
            rules,
            [
                Twin(Unstated with { Border = true }, TwinId, "C1:C10"),
                Unread(OtherId, "D1:D10"),
                Twin("{NOBODY}", "Z1"),
            ],
            "Sheet1",
            report);

        merged.Count.ShouldBe(4);
        merged.Select(static rule => rule.Priority).ShouldBe([4, 3, 2, 1]);
        merged[0].DataBar.ShouldNotBeNull().Border.ShouldBeTrue();
        merged[1].DataBar.ShouldBeNull();
        merged[2].ShouldBe(rules[2]);
        merged[3].ShouldBe(rules[3]);
    }

    [Fact]
    public void Merging_the_same_sheet_twice_gives_identical_rules_and_reports()
    {
        // FS-00 §3 R4. The pass allocates a copy, walks a sorted set of cut lines and formats two
        // message holes, each a place an implementation can pick up an ordering or a culture — so
        // the whole outcome is compared, warnings included.
        IReadOnlyList<CfRule> rules = [Bar(1, TwinId, "C1:C10"), Bar(2, OtherId, "D1:D10")];
        CfRuleExtension[] twins =
        [
            Twin(Unstated with { AxisPosition = DataBarAxisPosition.Middle }, TwinId, "C5:C10", "C1:C4"),
            Unread(OtherId, "E1:E5"),
            Twin(id: null, "D1:D10"),
        ];

        Describe(rules, twins).ShouldBe(Describe(rules, twins));
    }

    [Fact]
    public void Null_arguments_are_refused()
    {
        var report = new ReportBuilder(CfWarnings.Messages);

        Should.Throw<ArgumentNullException>(() => CfTwinMerge.Instance.Merge(null!, [], "Sheet1", report));
        Should.Throw<ArgumentNullException>(() => CfTwinMerge.Instance.Merge([], null!, "Sheet1", report));
        Should.Throw<ArgumentNullException>(() => CfTwinMerge.Instance.Merge([], [], "Sheet1", null!));
        Should.Throw<ArgumentException>(() => CfTwinMerge.Instance.Merge([], [], string.Empty, report));
    }

    [Fact]
    public void The_committed_fixtures_twin_merges_and_its_unmatchable_one_reports_both()
    {
        // End to end, through the real FS-01 front over committed bytes: PARSE/cf-blocks-parse
        // carries a classic dataBar on C1:C10 keyed to a twin that agrees on both halves, and a
        // second twin on E1:E5 that no classic rule keys and whose content §1 does not read.
        CfRunResult run = CfRun.Of(BlocksFixture);

        DataBarSpec merged = run.Rules
            .Where(static rule => rule.DataBar is not null)
            .ToList()
            .ShouldHaveSingleItem()
            .DataBar
            .ShouldNotBeNull();

        // The classic element states no @minLength, @maxLength or @showValue and the twin states
        // minLength="0" only — so 0/90/1 is §1's rule for the lengths in one triple.
        (merged.MinLength, merged.MaxLength, merged.ShowValue).ShouldBe((0, 90, true));
        merged.Border.ShouldBeTrue();
        merged.Gradient.ShouldBeFalse();
        merged.Direction.ShouldBe(DataBarDirection.RightToLeft);
        merged.AxisPosition.ShouldBe(DataBarAxisPosition.Middle);
        merged.NegativeSameAsPositive.ShouldBeTrue();
        merged.NegativeBorderSameAsPositive.ShouldBeFalse();
        merged.BorderColor.ShouldBe(Rgba.FromRgb(0x638EC6u));

        // The twin's flags ask for no negative fill and for a negative border, and it states the first and
        // not the second: Excel takes the next colour there is for what is asked for.
        merged.NegativeFill.ShouldBeNull();
        merged.NegativeBorderColor.ShouldBe(Rgba.FromRgb(0xFF0000u));

        // The unmatchable twin and both of its reports. W2501 is pinned just below, by subject
        // rather than by a bare count, because three separate paths raise it on this workbook.
        run.Count(CfWarnings.UnmatchableTwin).ShouldBe(1);
        run.Warning(CfWarnings.UnmatchableTwin).Message.ShouldContain(
            "no classic rule states this id",
            Case.Sensitive);
        run.Warning(CfWarnings.UnmatchableTwin).Location.ShouldNotBeNull().Ref.ShouldBe("E1:E5");

        // W2501 is raised twice on this workbook and only one of them is the merge's. The other is
        // §4's: the H1:H5 colour scale states `val="A1+1"`, a threshold carrying a relative
        // reference, which Open 44 refuses BEFORE the engine is asked and which therefore keeps
        // this code at every milestone. This fixture's nine `cellIs` rules also include a function
        // call and a sheet-qualified reference — both CfOperandKind.Expression — and those two no
        // longer draw W2501 at all: §5.1 evaluates a computed operand, and a preflight that refuses
        // one raises W2502 with the cause named. Asserted by subject and location rather than by
        // count alone: a merge that started raising a second W2501 of its own would still be caught
        // here, which a bare 2 would let through.
        IReadOnlyList<ReportWarning> operands =
        [
            .. run.Warnings.Where(static warning => string.Equals(
                warning.Code,
                CfWarnings.OperandNotLiteralOrCellRef,
                StringComparison.Ordinal)),
        ];

        operands.Count.ShouldBe(2);

        // And the two that moved are where they went, so "no longer W2501" is not the same sentence
        // as "no longer reported". One W2502 per refused rule, each naming its own operand.
        run.Count(CfWarnings.ExpressionNeedsRecalc).ShouldBe(2);

        ReportWarning twin = operands.Single(static warning =>
            warning.Message.Contains(CfTwinMerge.UnreadContentSubject, StringComparison.Ordinal));
        twin.Location.ShouldNotBeNull().Ref.ShouldBe("E1:E5");

        ReportWarning cfvo = operands.Single(static warning =>
            warning.Message.Contains("cfvo 2 (formula)", StringComparison.Ordinal));
        cfvo.Location.ShouldNotBeNull().Ref.ShouldBe("H1:H5");
    }

    [Fact]
    public void The_committed_fixture_really_hands_two_x14_carriers_to_the_merge()
    {
        // Non-vacuity for the test above: if the fixture stopped carrying two twins, or FS-01
        // stopped handing them over, every assertion there would still pass against an empty merge.
        // Asserted at the seam the merge is fed from rather than inside it.
        CfRunResult run = CfRun.Of(BlocksFixture);

        run.Sheet.ConditionalFormattingExtensions.Count.ShouldBe(2);
        run.Sheet.ConditionalFormattingExtensions[0].DataBar.ShouldNotBeNull().MinLength.ShouldBe(0);
        run.Sheet.ConditionalFormattingExtensions[1].UnreadContent
            .ShouldBe(CfUnreadX14Content.IconSet);
    }

    /// <summary>
    /// One sheet, one classic <c>dataBar</c> rule on <c>A1:A4</c>, and the <c>x14:cfRule</c> twin
    /// that keys to it — whose first <c>x14:cfvo</c> states its threshold in an <c>xm:f</c>.
    /// </summary>
    /// <returns>The container bytes.</returns>
    /// <remarks>
    /// <para>The two <c>ext</c> uris are FS-04 §1's own, quoted from the section rather than taken
    /// from the parse front's constants — which this assembly cannot see anyway, and which would
    /// make the fixture agree with the reader by construction instead of with the FS.</para>
    /// <para>The twin states <c>gradient="0"</c>, which is not decoration: §1's classic default
    /// column makes a bar with no twin a gradient one, and §5.9 records a second
    /// <c>(F-CF-data-bar, approximated)</c> for every gradient bar it draws (W2506). A solid bar
    /// leaves the aggregate with one occurrence, so the caller's count assertion is about the twin
    /// and not about the two entries FS-09 OPEN-7 is open over.</para>
    /// </remarks>
    private static byte[] FormulaTwinWorkbook()
    {
        const string twin = "{6E1E9AD0-2E3C-4E1E-9A3F-1E5B0C2D4A77}";
        const string classicTwinUri = "{B025F937-C7B1-47D3-B67F-A62EFF666E3E}";
        const string x14Uri = "{78C0D931-6437-407d-A8EE-F0AAD7539E65}";

        string fs04 = LayoutRepoPaths.Doc(Fs04);
        fs04.ShouldContain(classicTwinUri, Case.Sensitive);
        fs04.ShouldContain(x14Uri, Case.Sensitive);

        string worksheet = string.Create(
            CultureInfo.InvariantCulture,
            $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="{OoxmlNamespaces.SpreadsheetMl}"><sheetData><row r="1"><c r="A1"><v>1</v></c></row><row r="2"><c r="A2"><v>2</v></c></row><row r="3"><c r="A3"><v>3</v></c></row><row r="4"><c r="A4"><v>4</v></c></row></sheetData><conditionalFormatting sqref="A1:A4"><cfRule type="dataBar" priority="1"><dataBar><cfvo type="min"/><cfvo type="max"/><color rgb="FF638EC6"/></dataBar><extLst><ext uri="{classicTwinUri}" xmlns:x14="{OoxmlNamespaces.SpreadsheetMlX14}"><x14:id>{twin}</x14:id></ext></extLst></cfRule></conditionalFormatting><extLst><ext uri="{x14Uri}" xmlns:x14="{OoxmlNamespaces.SpreadsheetMlX14}" xmlns:xm="{OoxmlNamespaces.ExcelMonikers}"><x14:conditionalFormattings><x14:conditionalFormatting><x14:cfRule type="dataBar" id="{twin}"><x14:dataBar minLength="0" gradient="0"><x14:cfvo type="formula"><xm:f>MIN($A$1:$A$4)</xm:f></x14:cfvo><x14:cfvo type="autoMax"/></x14:dataBar></x14:cfRule><xm:sqref>A1:A4</xm:sqref></x14:conditionalFormatting></x14:conditionalFormattings></ext></extLst></worksheet>""");

        return ZipBuilder.Build(
            ZipEntrySpec.Text(
                "[Content_Types].xml",
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="{OoxmlNamespaces.ContentTypes}"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>"""),
            ZipEntrySpec.Text(
                "_rels/.rels",
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{OoxmlNamespaces.PackageRelationships}"><Relationship Id="rId1" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/officeDocument" Target="xl/workbook.xml"/></Relationships>"""),
            ZipEntrySpec.Text(
                "xl/workbook.xml",
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="{OoxmlNamespaces.SpreadsheetMl}" xmlns:r="{OoxmlNamespaces.OfficeDocumentRelationships}"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>"""),
            ZipEntrySpec.Text(
                "xl/_rels/workbook.xml.rels",
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="{OoxmlNamespaces.PackageRelationships}"><Relationship Id="rId1" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/worksheet" Target="worksheets/sheet1.xml"/><Relationship Id="rId2" Type="{OoxmlNamespaces.OfficeDocumentRelationships}/styles" Target="styles.xml"/></Relationships>"""),
            ZipEntrySpec.Text("xl/worksheets/sheet1.xml", worksheet),
            ZipEntrySpec.Text(
                "xl/styles.xml",
                $"""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="{OoxmlNamespaces.SpreadsheetMl}"><fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>"""));
    }

    /// <summary>Every warning the builder recorded, in the order the report publishes them.</summary>
    private static IReadOnlyList<ReportWarning> Warnings(ReportBuilder report) => CfRun.Seal(report).Warnings;

    /// <summary>The one entry for a feature id, failing the test when there is not exactly one.</summary>
    private static FeatureEntry Feature(CompatibilityReport report, string id) =>
        report.Features.Where(entry => string.Equals(entry.Id, id, StringComparison.Ordinal))
            .ToList()
            .ShouldHaveSingleItem();

    /// <summary>The merged bar of a one-rule merge, failing the test when it did not merge.</summary>
    private static DataBarSpec MergedBar(IReadOnlyList<CfRule> rules, IReadOnlyList<CfRuleExtension> twins) =>
        CfTwinMerge.Instance
            .Merge(rules, twins, "Sheet1", new ReportBuilder(CfWarnings.Messages))
            .ShouldHaveSingleItem()
            .DataBar
            .ShouldNotBeNull();

    /// <summary>The whole outcome of one merge as text, for the determinism comparison.</summary>
    private static string Describe(IReadOnlyList<CfRule> rules, IReadOnlyList<CfRuleExtension> twins)
    {
        var report = new ReportBuilder(CfWarnings.Messages);
        IReadOnlyList<CfRule> merged = CfTwinMerge.Instance.Merge(rules, twins, "Sheet1", report);

        return string.Join(
            '\n',
            merged.Select(static rule => $"{rule.Priority} {rule.Type} {rule.DataBar} {rule.DxfId} {rule.StopIfTrue}")
                .Concat(Warnings(report).Select(static warning =>
                    $"{warning.Code} {warning.Severity} {warning.Message} {warning.Location?.Ref}")));
    }

    /// <summary>FS-04 §1's classic default column, as the parse leaves a <c>dataBar</c> with no twin.</summary>
    private static DataBarSpec ClassicBar() => new(
        Min: new Cfvo(CfvoType.Min, Val: null, Gte: true, Formula: null),
        Max: new Cfvo(CfvoType.Max, Val: null, Gte: true, Formula: null),
        Fill: Rgba.FromRgb(0x638EC6u),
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

    /// <summary>An <c>iconSet</c> spec at §1's defaults.</summary>
    private static IconSetSpec Icons() => new(
        "3TrafficLights1",
        [
            new Cfvo(CfvoType.Percent, 0.0, Gte: true, Formula: null),
            new Cfvo(CfvoType.Percent, 33.0, Gte: true, Formula: null),
            new Cfvo(CfvoType.Percent, 67.0, Gte: true, Formula: null),
        ],
        ShowValue: true,
        Reverse: false);

    /// <summary>An <c>x14:dataBar</c> stating not one attribute — every nullable member null.</summary>
    /// <remarks>
    /// <c>NegativeBarBorderColorSameAsPositive</c> is not nullable and its unstated value is the one
    /// §1's merge applies where no twin states it, so <see langword="true"/> IS "the element said
    /// nothing" for that flag.
    /// </remarks>
    private static CfDataBarExtension Unstated => new(
        MinLength: null,
        MaxLength: null,
        Border: null,
        Gradient: null,
        Direction: null,
        AxisPosition: null,
        NegativeBarColorSameAsPositive: null,
        NegativeBarBorderColorSameAsPositive: true,
        BorderColor: null,
        NegativeFillColor: null,
        NegativeBorderColor: null,
        AxisColor: null,
        Cfvos: []);

    /// <summary>A carrier holding an <c>x14:dataBar</c> that states nothing.</summary>
    private static CfRuleExtension Twin(string? id, params string[] ranges) => Twin(Unstated, id, ranges);

    /// <summary>A carrier holding the <c>x14:dataBar</c> given.</summary>
    private static CfRuleExtension Twin(CfDataBarExtension bar, string? id, params string[] ranges) =>
        new(id, CfRuleType.DataBar, Ranges(ranges), bar, UnreadContent: CfUnreadX14Content.None);

    /// <summary>A carrier holding no <c>x14:dataBar</c> at all.</summary>
    private static CfRuleExtension NoBar(string? id, params string[] ranges) =>
        new(id, CfRuleType.DataBar, Ranges(ranges), DataBar: null, UnreadContent: CfUnreadX14Content.None);

    /// <summary>A carrier flagged as holding content FS-04 §1's read list does not name.</summary>
    private static CfRuleExtension Unread(string? id, params string[] ranges) =>
        new(id, CfRuleType.DataBar, Ranges(ranges), Unstated, UnreadContent: CfUnreadX14Content.Other);

    /// <summary>An <c>x14:iconSet</c> twin — no <c>x14:dataBar</c>, and content §1 does not read.</summary>
    private static CfRuleExtension IconTwin(string? id, params string[] ranges) =>
        new(id, CfRuleType.IconSet, Ranges(ranges), DataBar: null, UnreadContent: CfUnreadX14Content.IconSet);

    private static CfRule Bar(
        int priority,
        string? twinId,
        string range,
        int? dxfId = null,
        bool stopIfTrue = false) => Rule(
        CfRuleType.DataBar,
        priority,
        twinId,
        Ranges(range),
        bar: ClassicBar(),
        dxfId: dxfId,
        stopIfTrue: stopIfTrue);

    private static CfRule Rule(
        CfRuleType type,
        int priority,
        string? twinId,
        IReadOnlyList<CellRange> ranges,
        DataBarSpec? bar = null,
        IconSetSpec? icons = null,
        int? dxfId = null,
        bool stopIfTrue = false) => new(
        Priority: priority,
        Type: type,
        StopIfTrue: stopIfTrue,
        DxfId: dxfId,
        Ranges: ranges,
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
        DataBar: bar,
        IconSet: icons,
        TwinId: twinId);

    private static CellRange[] Ranges(params string[] references) =>
        [.. references.Select(static reference =>
        {
            int colon = reference.IndexOf(':', StringComparison.Ordinal);
            return colon < 0
                ? new CellRange(A1.Parse(reference), A1.Parse(reference))
                : new CellRange(A1.Parse(reference[..colon]), A1.Parse(reference[(colon + 1)..]));
        })];
}
