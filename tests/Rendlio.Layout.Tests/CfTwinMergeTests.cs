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
    public void An_attribute_the_twin_omits_overrides_nothing()
    {
        // The sentence this whole design exists for. A twin stating not one attribute leaves a spec
        // byte-identical to the twinless one — so x14's own defaults (minLength 0, maxLength 100,
        // axisPosition automatic, negativeBarColorSameAsPositive 0) reach nothing, and a bar with a
        // silent twin renders exactly as the same bar with no twin at all.
        MergedBar([Bar(1, TwinId, "C1:C10")], [Twin(TwinId, "C1:C10")]).ShouldBe(ClassicBar());

        LayoutRepoPaths.Doc(Fs04).ShouldContain(
            "an attribute the x14 element omits overrides nothing",
            Case.Sensitive);
    }

    [Fact]
    public void A_twin_stating_one_attribute_moves_that_attribute_and_no_other()
    {
        // The matrix, one cell at a time: for each overridable member, a twin stating only it. A
        // merge reading a member off the wrong side, or writing a default for a member the twin
        // left alone, fails on the row that names it rather than on a wall of values.
        (string Member, CfDataBarExtension States, DataBarSpec Expected)[] rows =
        [
            ("MinLength", Unstated with { MinLength = 0 }, ClassicBar() with { MinLength = 0 }),
            ("MaxLength", Unstated with { MaxLength = 100 }, ClassicBar() with { MaxLength = 100 }),
            ("Border", Unstated with { Border = true }, ClassicBar() with { Border = true }),
            ("Gradient", Unstated with { Gradient = false }, ClassicBar() with { Gradient = false }),
            (
                "Direction",
                Unstated with { Direction = DataBarDirection.LeftToRight },
                ClassicBar() with { Direction = DataBarDirection.LeftToRight }),
            (
                "AxisPosition",
                Unstated with { AxisPosition = DataBarAxisPosition.Automatic },
                ClassicBar() with { AxisPosition = DataBarAxisPosition.Automatic }),
            (
                "NegativeSameAsPositive",
                Unstated with { NegativeBarColorSameAsPositive = false },
                ClassicBar() with { NegativeSameAsPositive = false }),
            (
                "NegativeBorderSameAsPositive",
                Unstated with { NegativeBarBorderColorSameAsPositive = false },
                ClassicBar() with { NegativeBorderSameAsPositive = false }),
            (
                "BorderColor",
                Unstated with { BorderColor = Rgba.FromRgb(0x112233u) },
                ClassicBar() with { BorderColor = Rgba.FromRgb(0x112233u) }),
            (
                "NegativeFill",
                Unstated with { NegativeFillColor = Rgba.FromRgb(0x445566u) },
                ClassicBar() with { NegativeFill = Rgba.FromRgb(0x445566u) }),
            (
                "NegativeBorderColor",
                Unstated with { NegativeBorderColor = Rgba.FromRgb(0x778899u) },
                ClassicBar() with { NegativeBorderColor = Rgba.FromRgb(0x778899u) }),
            (
                "AxisColor",
                Unstated with { AxisColor = Rgba.FromRgb(0xAABBCCu) },
                ClassicBar() with { AxisColor = Rgba.FromRgb(0xAABBCCu) }),
        ];

        foreach ((string member, CfDataBarExtension states, DataBarSpec expected) in rows)
        {
            MergedBar([Bar(1, TwinId, "C1:C10")], [Twin(states, TwinId, "C1:C10")]).ShouldBe(expected, member);
        }

        // Twelve rows, and §1 names twelve overridable facts: the two lengths and the ten members
        // with no classic source. A member added to DataBarSpec without a row here would be merged
        // by nothing and asserted by nothing.
        rows.Length.ShouldBe(12);
    }

    [Fact]
    public void An_x14_attribute_stating_its_own_default_still_overrides()
    {
        // "Stated" is the test, not "different from the x14 default". `maxLength="100"` is x14's own
        // default written out, and §1 makes it override the classic 90 — the distinction the
        // nullable members exist to carry, and the one a default-materialising parse destroyed.
        DataBarSpec merged = MergedBar(
            [Bar(1, TwinId, "C1:C10")],
            [Twin(Unstated with { MinLength = 0, MaxLength = 100 }, TwinId, "C1:C10")]);

        (merged.MinLength, merged.MaxLength).ShouldBe((0, 100));
    }

    [Fact]
    public void The_classic_cfvos_and_showValue_survive_the_merge()
    {
        // Neither has an override rule in §1. `@showValue` is not on the x14 read list at all;
        // whether the twin's two x14:cfvo children replace the classic pair is FS-04 Open 13, whose
        // documented fallback is that they do not — so the twin's autoMin/autoMax are carried
        // unread rather than resolved into a threshold the FS never said to use.
        CfDataBarExtension withCfvos = Unstated with
        {
            Cfvos =
            [
                new Cfvo(CfvoType.AutoMin, Val: null, Gte: true, Formula: null),
                new Cfvo(CfvoType.AutoMax, Val: null, Gte: true, Formula: null),
            ],
        };

        DataBarSpec merged = MergedBar([Bar(1, TwinId, "C1:C10")], [Twin(withCfvos, TwinId, "C1:C10")]);

        merged.Min.ShouldBe(new Cfvo(CfvoType.Min, Val: null, Gte: true, Formula: null));
        merged.Max.ShouldBe(new Cfvo(CfvoType.Max, Val: null, Gte: true, Formula: null));
        merged.ShowValue.ShouldBeTrue();
    }

    [Fact]
    public void A_twin_stating_its_own_thresholds_is_an_approximation_against_the_rules_own_feature()
    {
        // The report half of the fallback above, and the reason it is not silent: §1's own bullet
        // for it — "the bar renders from the CLASSIC pair, and the rule counts one approximated
        // occurrence against the feature its type is registered under, with Open 13 named in the
        // detail". Before `xm:f` was on §1's read list a twin stating formula thresholds was
        // refused whole (W2501, unsupported), so the file at least heard about it; keeping the bar
        // without this entry would trade a loud refusal for a silent substitution, which FS-00 §3
        // forbids outright.
        CfDataBarExtension withCfvos = Unstated with
        {
            Cfvos =
            [
                new Cfvo(CfvoType.AutoMin, Val: null, Gte: true, Formula: null),
                new Cfvo(CfvoType.AutoMax, Val: null, Gte: true, Formula: null),
            ],
        };
        var report = new ReportBuilder(CfWarnings.Messages);

        CfTwinMerge.Instance.Merge(
            [Bar(1, TwinId, "C1:C10")],
            [Twin(withCfvos, TwinId, "C1:C10")],
            "Sheet1",
            report);

        CompatibilityReport built = CfRun.Seal(report);
        FeatureEntry entry = Feature(built, Features.F_CF_DataBar);

        entry.Status.ShouldBe(FeatureStatus.Approximated);
        entry.Count.ShouldBe(1);
        entry.Detail.ShouldBe(CfTwinMerge.TwinThresholdsDetail);

        // "with Open 13 named in the detail" — the row is the actionable half, since a reader who
        // meets this entry can look up what is still unanswered about their bar.
        CfTwinMerge.TwinThresholdsDetail.ShouldContain("Open 13", Case.Sensitive);

        // FS-04's table has no warning code for the shape, and §1 mints none: the actionable text
        // is the entry's detail, the way it is for every other x14 gap this merge reports.
        built.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_rule_that_draws_no_bar_records_no_approximation_for_the_twins_thresholds()
    {
        // §1's other scope half, and the shape that reaches it: the twin key matches on @id and on
        // cells and never on type, and the parse attaches a <dataBar> child to whatever rule states
        // one — so this merge is handed a `colorScale` rule carrying a classic DataBarSpec. §5
        // draws a bar for a `dataBar` rule alone (CfRuleCollection's visual pass returns on any
        // other type), so the pair this merge declined reached nothing that rendered:
        // `approximated` is FS-09 §3's "rendered, but a documented deviation applies", and there is
        // no inexact bar here to charge — against F-CF-color-scale, whose scale nothing touched,
        // least of all. The refusal path below still dispatches on the rule's type, because
        // withholding a rule withholds whatever that rule would have drawn.
        CfRule rule = Rule(CfRuleType.ColorScale, 1, TwinId, Ranges("C1:C10"), bar: ClassicBar());
        CfDataBarExtension withCfvos = Unstated with
        {
            Border = true,
            Cfvos = [new Cfvo(CfvoType.AutoMin, Val: null, Gte: true, Formula: null)],
        };
        var report = new ReportBuilder(CfWarnings.Messages);

        IReadOnlyList<CfRule> merged =
            CfTwinMerge.Instance.Merge([rule], [Twin(withCfvos, TwinId, "C1:C10")], "Sheet1", report);

        // The merge itself is untouched — the twin matched this rule and its @border overrode —
        // so what the scope removed is the entry and not the match that would carry it.
        merged.ShouldHaveSingleItem().DataBar.ShouldNotBeNull().Border.ShouldBeTrue();

        CompatibilityReport built = CfRun.Seal(report);
        built.Features.ShouldBeEmpty();
        built.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_twin_restating_the_classic_pair_declines_nothing_and_reports_nothing()
    {
        // The scope of the entry above, and the half that keeps it from firing on every x14 bar in
        // the wild: §1's bullet is worded for a twin "stating formula, autoMin or autoMax cfvos
        // over a classic min/max pair" — the shapes whose reading differs (Open 13: autoMin is
        // min(0, min(V))). A twin that restates the classic pair asks for the thresholds the bar
        // already renders from, so nothing was declined; `approximated` means "rendered inexactly"
        // (FS-09 §3), and this bar is exact. CF/data-bar-x14 is fourteen rules of exactly this
        // shape, which is what makes the distinction worth a test rather than a comment.
        CfDataBarExtension restated = Unstated with
        {
            Cfvos =
            [
                new Cfvo(CfvoType.Min, Val: null, Gte: true, Formula: null),
                new Cfvo(CfvoType.Max, Val: null, Gte: true, Formula: null),
            ],
        };
        var report = new ReportBuilder(CfWarnings.Messages);

        CfTwinMerge.Instance.Merge(
            [Bar(1, TwinId, "C1:C10")],
            [Twin(restated, TwinId, "C1:C10")],
            "Sheet1",
            report);

        CompatibilityReport built = CfRun.Seal(report);

        built.Features.ShouldBeEmpty();
        built.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void A_twin_stating_one_threshold_of_the_classic_pair_and_not_the_other_is_reported()
    {
        // The pair is compared as a pair: a twin that restates `min` and then states `autoMax` is
        // declining half of what the file asked for, which is as much a substitution as declining
        // both. Written because an equality test over the first element alone would pass here.
        CfDataBarExtension half = Unstated with
        {
            Cfvos =
            [
                new Cfvo(CfvoType.Min, Val: null, Gte: true, Formula: null),
                new Cfvo(CfvoType.AutoMax, Val: null, Gte: true, Formula: null),
            ],
        };
        var report = new ReportBuilder(CfWarnings.Messages);

        CfTwinMerge.Instance.Merge(
            [Bar(1, TwinId, "C1:C10")],
            [Twin(half, TwinId, "C1:C10")],
            "Sheet1",
            report);

        Feature(CfRun.Seal(report), Features.F_CF_DataBar).Status.ShouldBe(FeatureStatus.Approximated);
    }

    [Fact]
    public void A_twin_stating_formula_thresholds_is_reported_where_it_used_to_be_refused()
    {
        // §1's bullet names three shapes — "a twin stating `formula`, `autoMin` or `autoMax` cfvos
        // over a classic min/max pair" — and the three tests above drive only the two `auto` ones.
        // `formula` is the arm that changed hands: an x14:cfvo states it in an `xm:f` child, which
        // was off §1's read list until RE-1177, so this twin used to carry unread content and this
        // merge used to refuse the rule whole (W2501, unsupported, formatting stripped). Now the
        // rule renders, and this entry is the whole difference between "renders from the classic
        // pair" and a substitution the report never mentions.
        CfDataBarExtension stated = Unstated with
        {
            Cfvos =
            [
                new Cfvo(CfvoType.Formula, Val: null, Gte: true, Formula: "MIN($B$1:$B$9)"),
                new Cfvo(CfvoType.Formula, Val: null, Gte: true, Formula: "MAX($B$1:$B$9)*0.8"),
            ],
        };
        var report = new ReportBuilder(CfWarnings.Messages);

        CfRule merged = CfTwinMerge.Instance
            .Merge([Bar(1, TwinId, "C1:C10")], [Twin(stated, TwinId, "C1:C10")], "Sheet1", report)
            .ShouldHaveSingleItem();

        // The rule survives whole, and the classic pair is what it renders from.
        DataBarSpec bar = merged.DataBar.ShouldNotBeNull();

        bar.Min.ShouldBe(new Cfvo(CfvoType.Min, Val: null, Gte: true, Formula: null));
        bar.Max.ShouldBe(new Cfvo(CfvoType.Max, Val: null, Gte: true, Formula: null));
        merged.DxfId.ShouldBe(Bar(1, TwinId, "C1:C10").DxfId);

        CompatibilityReport built = CfRun.Seal(report);

        Feature(built, Features.F_CF_DataBar).Status.ShouldBe(FeatureStatus.Approximated);

        // And the refusal it replaced is gone — asserted as the absence of any warning, because
        // W2501 arriving here again would mean the rule was withheld and the entry is describing a
        // bar that was never drawn.
        built.Warnings.ShouldBeEmpty();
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
    public void The_id_half_alone_does_not_merge()
    {
        // "Neither half decides alone." One GUID written into two blocks would otherwise merge
        // across ranges — the id agrees here and the cells do not, and the classic rule keeps every
        // attribute it stated.
        CfRule rule = Bar(1, TwinId, "C1:C10");
        var report = new ReportBuilder(CfWarnings.Messages);

        CfTwinMerge.Instance
            .Merge([rule], [Twin(Unstated with { Border = true }, TwinId, "E1:E5")], "Sheet1", report)
            .ShouldBe([rule]);

        ReportWarning warning = Warnings(report).ShouldHaveSingleItem();
        warning.Code.ShouldBe(CfWarnings.UnmatchableTwin);
        warning.Severity.ShouldBe(WarningSeverity.Warn);
        warning.Message.ShouldContain(TwinId, Case.Sensitive);
        warning.Message.ShouldContain("one classic rule states this id, over different cells", Case.Sensitive);

        // W2514 is located at the twin, not at the rule it failed to select: the rule is not what
        // went wrong, and E1:E5 is where a reader has to look.
        warning.Location.ShouldNotBeNull().Ref.ShouldBe("E1:E5");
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
        // The fourth detail arm, so all four are reachable: the id matches more than once and the
        // cells match nowhere. Worth separating from "one classic rule … over different cells",
        // because the two say different things about what a producer did wrong.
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
    public void Two_twins_selecting_one_rule_are_applied_in_document_order()
    {
        // The mirror of "more than one classic rule": two x14:cfRules stating one GUID over one
        // block, which §1 says nothing about. Applying §1's override per twin is the only reading a
        // rule-list pass has, so the later twin's attributes are what remain — and the order is the
        // file's, not a hash's, which is what makes it deterministic rather than merely defined.
        DataBarSpec merged = MergedBar(
            [Bar(1, TwinId, "C1:C10")],
            [
                Twin(Unstated with { MinLength = 0, Border = true }, TwinId, "C1:C10"),
                Twin(Unstated with { MinLength = 5 }, TwinId, "C1:C10"),
            ]);

        merged.MinLength.ShouldBe(5);

        // And the first twin's other attribute is still there: each twin overrides what it states,
        // so the second does not reset the first back to the classic column.
        merged.Border.ShouldBeTrue();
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
        // minLength="0" only — so 0/90/1 is §1's override rule in one triple, and the 90 is what a
        // merge taking x14's own default would have destroyed.
        (merged.MinLength, merged.MaxLength, merged.ShowValue).ShouldBe((0, 90, true));
        merged.Border.ShouldBeTrue();
        merged.Gradient.ShouldBeFalse();
        merged.Direction.ShouldBe(DataBarDirection.RightToLeft);
        merged.AxisPosition.ShouldBe(DataBarAxisPosition.Middle);
        merged.NegativeSameAsPositive.ShouldBeTrue();
        merged.NegativeBorderSameAsPositive.ShouldBeFalse();
        merged.BorderColor.ShouldBe(Rgba.FromRgb(0x638EC6u));
        merged.NegativeFill.ShouldBe(Rgba.FromRgb(0xFF0000u));

        // x14:negativeBorderColor is absent from the twin and §1 gives it no default (Open 11), so
        // the merge stands in for it with nothing rather than with a colour.
        merged.NegativeBorderColor.ShouldBeNull();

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

    [Fact]
    public void A_twin_stating_its_thresholds_in_xm_f_crosses_the_parse_seam_and_is_reported_once()
    {
        // Where the two halves of RE-1177 actually meet, and the only test in this assembly that
        // makes them meet: the parse decides that an `xm:f` is read content and fills
        // Cfvo.Formula, and this merge decides what a twin stating its own thresholds costs. Every
        // other test on both sides hands its own side a model it wrote — so a parse that stopped
        // clearing the unread flag, or one that never filled Formula, would leave both suites green
        // while a real file went back to being refused whole. No committed workbook carries this
        // shape (PARSE/cf-blocks-parse's only `xm:f` sits inside an x14:iconSet the walk never
        // enters), so the bytes are built here.
        CfRunResult run = CfRun.Of(FormulaTwinWorkbook(), CfRun.Limits);

        // The parse half. `None` is the assertion that matters: before §1's read list reached
        // `xm:f` this twin carried unread content, and Apply would have taken Refuse below.
        CfRuleExtension twin = run.Sheet.ConditionalFormattingExtensions.ToList().ShouldHaveSingleItem();

        twin.UnreadContent.ShouldBe(CfUnreadX14Content.None);
        twin.DataBar.ShouldNotBeNull().Cfvos.ShouldBe([
            new Cfvo(CfvoType.Formula, Val: null, Gte: true, Formula: "MIN($A$1:$A$4)"),
            new Cfvo(CfvoType.AutoMax, Val: null, Gte: true, Formula: null),
        ]);

        // The merge half. The rule still renders, and it renders from the classic pair.
        DataBarSpec bar = run.Rules.ToList().ShouldHaveSingleItem().DataBar.ShouldNotBeNull();

        bar.Min.Type.ShouldBe(CfvoType.Min);
        bar.Max.Type.ShouldBe(CfvoType.Max);

        // The twin's other two attributes did override, so the match really happened — without this
        // the two assertions above would also pass on a twin the key never selected.
        bar.MinLength.ShouldBe(0);
        bar.Gradient.ShouldBeFalse();

        // And the bar did render: §5.9's visual pass records a solid bar `rendered`, which is what
        // makes the entry below "rendered, but a documented deviation applies" (FS-09 §3) rather
        // than a deviation charged to something that drew nothing.
        run.HasFeature(Features.F_CF_DataBar, FeatureStatus.Rendered).ShouldBeTrue();

        // The substitution is in the report exactly once, with Open 13's detail. The count is a
        // real assertion only because the twin states `gradient="0"`: a gradient bar raises a
        // second (F-CF-data-bar, approximated) of its own from §5.9's W2506, whose aggregation
        // with this one is FS-09 OPEN-7 and not this test's subject.
        FeatureEntry approximated = run.Feature(Features.F_CF_DataBar, FeatureStatus.Approximated);

        approximated.Detail.ShouldBe(CfTwinMerge.TwinThresholdsDetail);
        approximated.Count.ShouldBe(1);

        // W2501 is the code this path used to raise; its absence is what "no longer refused" means.
        run.Count(CfWarnings.OperandNotLiteralOrCellRef).ShouldBe(0);
        run.Count(CfWarnings.UnmatchableTwin).ShouldBe(0);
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
